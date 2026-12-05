// #Misfits Change - Persistent currency system
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Content.Server.Chat.Managers;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Mind;
using Content.Shared._Misfits.Currency;
using Content.Shared._Misfits.Currency.Components;
using Content.Shared.Chat;
using Content.Shared.Ghost;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Stacks;
using Robust.Server.GameObjects;
using Robust.Shared.ContentPack;
using Robust.Shared.Player;

namespace Content.Server._Misfits.Currency.Systems;

/// <summary>
/// Handles consuming currency items and adding them to a player's persistent balance.
/// </summary>
public sealed class PersistentCurrencySystem : EntitySystem
{
    [Dependency] private readonly IServerDbManager _db = default!;
    [Dependency] private readonly IResourceManager _resourceManager = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedStackSystem _stack = default!;
    [Dependency] private readonly MindSystem _mind = default!;
    [Dependency] private readonly IChatManager _chatManager = default!; // #Misfits Change - for private deposit notifications

    // #Misfits Change - Sawmill for wallet logging
    private ISawmill _log = default!;

    /// <summary>
    /// Last queued database operation per character. Saves and loads for one character run in call order,
    /// otherwise an older balance can commit after a newer one.
    /// </summary>
    private readonly Dictionary<(Guid, string), Task> _dbQueue = new();

    // Entities with a database load in flight.
    private readonly HashSet<EntityUid> _loading = new();

    // Credits that arrived while a wallet's load was in flight. That load's read is queued ahead of the
    // credit's write, so the row it returns is missing them.
    private readonly Dictionary<EntityUid, List<(CurrencyType Type, int Amount)>> _loadingCredits = new();

    /// <summary>
    /// Maps CurrencyType to the entity prototype ID to spawn when withdrawing.
    /// </summary>
    private static readonly Dictionary<CurrencyType, string> CurrencyPrototypes = new()
    {
        { CurrencyType.Bottlecaps, "N14CurrencyCap" },
        // #Misfits Change - NCRDollars, LegionDenarii, and PrewarMoney are now tracked persistently again
        { CurrencyType.NCRDollars, "N14CurrencyNCRDollar" },
        { CurrencyType.LegionDenarii, "N14CurrencyLegionDenarius" },
        { CurrencyType.PrewarMoney, "N14CurrencyPrewar" },
    };

    // #Nuclear14 Add - display names for chat/wallet messages, keyed by currency type
    private static readonly Dictionary<CurrencyType, string> CurrencyDisplayNames = new()
    {
        { CurrencyType.Bottlecaps, "Bottlecaps" },
        { CurrencyType.NCRDollars, "NCR Dollars" },
        { CurrencyType.LegionDenarii, "Legion Denarii" },
        { CurrencyType.PrewarMoney, "Pre-War Money" },
    };

    public override void Initialize()
    {
        base.Initialize();

        // #Misfits Change - initialise the sawmill before any other setup
        _log = Logger.GetSawmill("persistent_currency");

        SubscribeLocalEvent<ConsumableCurrencyComponent, UseInHandEvent>(OnUseCurrency);
        SubscribeLocalEvent<PersistentCurrencyComponent, PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<PersistentCurrencyComponent, ComponentShutdown>(OnCurrencyShutdown);
        SubscribeLocalEvent<PersistentCurrencyComponent, OpenCurrencyWalletEvent>(OnOpenWallet);
        SubscribeNetworkEvent<WithdrawCurrencyRequest>(OnWithdrawRequest);
        SubscribeNetworkEvent<OpenWalletHudMessage>(OnHudOpenWallet); // #Misfits Change - HUD button support
        SubscribeNetworkEvent<DepositHeldCurrencyRequest>(OnDepositHeldRequest); // #Misfits Change - wallet Deposit In Hand button

        // #Misfits Fix - Use PlayerSpawnCompleteEvent to load currency; ComponentStartup and
        // PlayerAttachedEvent fire before mind attachment so TryGetMind always fails.
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawnComplete);

        // One-time migration from legacy JSON file to database
        MigrateJsonToDatabase();
    }

    // #Misfits Change - Z key now silently deposits held currency and posts a private chat confirmation
    // instead of opening the wallet window.
    private void OnOpenWallet(Entity<PersistentCurrencyComponent> ent, ref OpenCurrencyWalletEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;

        if (!TryComp<ActorComponent>(ent, out var actor))
            return;

        var uid = ent.Owner;
        var comp = ent.Comp;
        var session = actor.PlayerSession;

        if (!CheckLoaded(comp, session))
            return;

        // Find a ConsumableCurrencyComponent item in any held hand
        EntityUid? heldItem = null;
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            // Deposited items stay in hand until the end of the tick, don't credit them twice.
            if (HasComp<ConsumableCurrencyComponent>(held) && !EntityManager.IsQueuedForDeletion(held))
            {
                heldItem = held;
                break;
            }
        }

        if (heldItem == null)
        {
            // Nothing to deposit — inform the player privately
            var nothingMsg = Loc.GetString("misfits-currency-no-currency");
            _chatManager.ChatMessageToOne(ChatChannel.Server, nothingMsg, nothingMsg, EntityUid.Invalid, false, session.Channel);
            return;
        }

        if (!TryComp<ConsumableCurrencyComponent>(heldItem.Value, out var currency))
            return;

        // Calculate amount (stack-aware)
        var amount = currency.ValuePerUnit;
        if (TryComp<StackComponent>(heldItem.Value, out var stackComp))
            amount *= stackComp.Count;

        // #Misfits Change - all tracked currency types are again supported for deposit -Tytos
        if (!CurrencyDisplayNames.TryGetValue(currency.CurrencyType, out var typeName))
        {
            var unsupportedMsg = Loc.GetString("misfits-currency-unsupported-type");
            _chatManager.ChatMessageToOne(ChatChannel.Server, unsupportedMsg, unsupportedMsg, EntityUid.Invalid, false, session.Channel);
            return;
        }

        SetBalance(comp, currency.CurrencyType, GetBalance(comp, currency.CurrencyType) + amount);

        var total = GetBalance(comp, currency.CurrencyType);

        Dirty(uid, comp);

        SaveCurrency(comp);

        // Remove the deposited item
        QueueDel(heldItem.Value);

        // Send a private chat message only the player can see
        var depositMsg = Loc.GetString("misfits-currency-deposited", ("amount", amount), ("type", typeName), ("total", total));
        _chatManager.ChatMessageToOne(ChatChannel.Server, depositMsg, depositMsg, EntityUid.Invalid, false, session.Channel);
    }

    // #Misfits Change - handles wallet open request from the dedicated HUD button
    private void OnHudOpenWallet(OpenWalletHudMessage msg, EntitySessionEventArgs args)
    {
        var player = args.SenderSession;
        if (player.AttachedEntity is not { } uid)
            return;

        // A ghost holds its body's mind. Loading here would move the wallet off the body.
        if (HasComp<GhostComponent>(uid))
            return;

        // #Misfits Change - ensure the component exists so new players can open the wallet before touching any currency
        var comp = EnsureComp<PersistentCurrencyComponent>(uid);

        LoadCurrencyAsync(uid, comp, player);

        if (!TryComp<ActorComponent>(uid, out var actor))
            return;

        var stateMsg = new CurrencyWalletStateMessage
        {
            Bottlecaps = comp.Bottlecaps,
            NcrDollars = comp.NcrDollars,
            LegionDenarii = comp.LegionDenarii,
            PrewarMoney = comp.PrewarMoney,
            OpenWindow = true,
        };

        RaiseNetworkEvent(stateMsg, actor.PlayerSession.Channel);
    }

    // #Misfits Change - Deposit In Hand button: deposit whatever ConsumableCurrency item the player is holding
    private void OnDepositHeldRequest(DepositHeldCurrencyRequest msg, EntitySessionEventArgs args)
    {
        var player = args.SenderSession;
        if (player.AttachedEntity is not { } uid)
            return;

        if (!TryComp<PersistentCurrencyComponent>(uid, out var comp) || !CheckLoaded(comp, player))
            return;

        // Find a ConsumableCurrencyComponent item in any held hand
        EntityUid? heldItem = null;
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (HasComp<ConsumableCurrencyComponent>(held) && !EntityManager.IsQueuedForDeletion(held))
            {
                heldItem = held;
                break;
            }
        }

        if (heldItem == null)
        {
            var noCurrencyMsg = Loc.GetString("misfits-currency-no-currency");
            _chatManager.ChatMessageToOne(ChatChannel.Server, noCurrencyMsg, noCurrencyMsg, EntityUid.Invalid, false, player.Channel);
            return;
        }

        if (!TryComp<ConsumableCurrencyComponent>(heldItem.Value, out var currency))
            return;

        // Determine deposit amount (stack-aware)
        var amount = currency.ValuePerUnit;
        if (TryComp<StackComponent>(heldItem.Value, out var stack))
            amount *= stack.Count;

        // #Nuclear14 Change - all tracked currency types are now supported for deposit
        if (!CurrencyDisplayNames.TryGetValue(currency.CurrencyType, out var typeName))
        {
            var unsupportedMsg = Loc.GetString("misfits-currency-unsupported-type");
            _chatManager.ChatMessageToOne(ChatChannel.Server, unsupportedMsg, unsupportedMsg, EntityUid.Invalid, false, player.Channel);
            return;
        }

        SetBalance(comp, currency.CurrencyType, GetBalance(comp, currency.CurrencyType) + amount);

        var total = GetBalance(comp, currency.CurrencyType);
        var depositMsg = Loc.GetString("misfits-currency-deposited", ("amount", amount), ("type", typeName), ("total", total));
        _chatManager.ChatMessageToOne(ChatChannel.Server, depositMsg, depositMsg, EntityUid.Invalid, false, player.Channel);

        Dirty(uid, comp);

        SaveCurrency(comp);

        // Delete the held currency item
        QueueDel(heldItem.Value);

        // Send refreshed state back so the window updates immediately
        if (!TryComp<ActorComponent>(uid, out var actor))
            return;

        RaiseNetworkEvent(new CurrencyWalletStateMessage
        {
            Bottlecaps = comp.Bottlecaps,
            NcrDollars = comp.NcrDollars,
            LegionDenarii = comp.LegionDenarii,
            PrewarMoney = comp.PrewarMoney,
        }, actor.PlayerSession.Channel);
    }

    private void OnWithdrawRequest(WithdrawCurrencyRequest msg, EntitySessionEventArgs args)
    {
        var player = args.SenderSession;
        if (player.AttachedEntity is not { } uid)
            return;

        if (!TryComp<PersistentCurrencyComponent>(uid, out var comp) || !CheckLoaded(comp, player))
            return;

        if (msg.Amount <= 0)
            return;

        // Check balance
        var balance = GetBalance(comp, msg.CurrencyType);
        if (balance < msg.Amount)
        {
            var insufficientMsg = Loc.GetString("misfits-currency-insufficient");
            _chatManager.ChatMessageToOne(ChatChannel.Server, insufficientMsg, insufficientMsg, EntityUid.Invalid, false, player.Channel);
            return;
        }

        // Deduct
        SetBalance(comp, msg.CurrencyType, balance - msg.Amount);
        Dirty(uid, comp);

        // Save
        SaveCurrency(comp);

        // Spawn the currency items
        if (!CurrencyPrototypes.TryGetValue(msg.CurrencyType, out var protoId))
            return;

        var spawned = Spawn(protoId, Transform(uid).Coordinates);

        // Set stack count if applicable
        if (TryComp<StackComponent>(spawned, out var stackComp) && msg.Amount > 1)
            _stack.SetCount(spawned, msg.Amount);

        // Try to put in hand
        _hands.TryPickupAnyHand(uid, spawned);

        var typeName = CurrencyDisplayNames.GetValueOrDefault(msg.CurrencyType, "Bottlecaps");
        var withdrawMsg = Loc.GetString("misfits-currency-withdrew", ("amount", msg.Amount), ("type", typeName));
        _chatManager.ChatMessageToOne(ChatChannel.Server, withdrawMsg, withdrawMsg, EntityUid.Invalid, false, player.Channel);

        // Send updated state to client
        var stateMsg = new CurrencyWalletStateMessage
        {
            Bottlecaps = comp.Bottlecaps,
            NcrDollars = comp.NcrDollars,
            LegionDenarii = comp.LegionDenarii,
            PrewarMoney = comp.PrewarMoney,
        };

        RaiseNetworkEvent(stateMsg, player.Channel);
    }

    private int GetBalance(PersistentCurrencyComponent comp, CurrencyType type)
    {
        // #Misfits Tytos Change - Bottlecaps, NCR Dollars, Legion Denarii, and Pre-War Money are all tracked persistently
        return type switch
        {
            CurrencyType.Bottlecaps => comp.Bottlecaps,
            CurrencyType.NCRDollars => comp.NcrDollars,
            CurrencyType.LegionDenarii => comp.LegionDenarii,
            CurrencyType.PrewarMoney => comp.PrewarMoney,
            _ => 0,
        };
    }

    private void SetBalance(PersistentCurrencyComponent comp, CurrencyType type, int value)
    {
        // #Misfits Change - Bottlecaps, NCR Dollars, Legion Denarii, and Pre-War Money are all tracked persistently -Tytos
        switch (type)
        {
            case CurrencyType.Bottlecaps:
                comp.Bottlecaps = value;
                break;
            case CurrencyType.NCRDollars:
                comp.NcrDollars = value;
                break;
            case CurrencyType.LegionDenarii:
                comp.LegionDenarii = value;
                break;
            case CurrencyType.PrewarMoney:
                comp.PrewarMoney = value;
                break;
        }
    }

    private void OnUseCurrency(Entity<ConsumableCurrencyComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || EntityManager.IsQueuedForDeletion(ent))
            return;

        var user = args.User;

        if (!TryComp<ActorComponent>(user, out var userActor)
            || !TryComp<PersistentCurrencyComponent>(user, out var currencyComp)
            || !CheckLoaded(currencyComp, userActor.PlayerSession))
            return;

        // Get the amount to add (from stack or single item)
        int amount = ent.Comp.ValuePerUnit;
        if (TryComp<StackComponent>(ent, out var stack))
        {
            amount *= stack.Count;
        }

        // #Misfits Change - all tracked currency types can now be consumed into the wallet
        if (!CurrencyDisplayNames.TryGetValue(ent.Comp.CurrencyType, out var typeName))
            return;

        SetBalance(currencyComp, ent.Comp.CurrencyType, GetBalance(currencyComp, ent.Comp.CurrencyType) + amount);

        var total = GetBalance(currencyComp, ent.Comp.CurrencyType);
        if (TryComp<ActorComponent>(user, out var actorComp))
        {
            var depositMsg = Loc.GetString("misfits-currency-deposited", ("amount", amount), ("type", typeName), ("total", total));
            _chatManager.ChatMessageToOne(ChatChannel.Server, depositMsg, depositMsg, EntityUid.Invalid, false, actorComp.PlayerSession.Channel);
        }

        Dirty(user, currencyComp);

        SaveCurrency(currencyComp);

        // Delete the currency item
        QueueDel(ent);

        // #Misfits Change - refresh the wallet window if the player has it open
        if (TryComp<ActorComponent>(user, out var actor))
        {
            RaiseNetworkEvent(new CurrencyWalletStateMessage
            {
                Bottlecaps = currencyComp.Bottlecaps,
                NcrDollars = currencyComp.NcrDollars,
                LegionDenarii = currencyComp.LegionDenarii,
                PrewarMoney = currencyComp.PrewarMoney,
            }, actor.PlayerSession.Channel);
        }

        args.Handled = true;
    }

    // #Misfits Fix - Load currency on spawn, when mind is guaranteed to be ready.
    private void OnPlayerSpawnComplete(PlayerSpawnCompleteEvent args)
    {
        // #Misfits Fix - EnsureComp (mirrors PersistentPlayerDataSystem) so ANY player species
        // mob gets a wallet, even if its prototype forgot to declare PersistentCurrency.
        // Previously TryComp silently skipped e.g. the C-27 chassis (inherits BaseMobSpecies,
        // not BaseMobSpeciesOrganic), so its balance was never loaded or saved between rounds.
        var comp = EnsureComp<PersistentCurrencyComponent>(args.Mob);

        if (args.Player.AttachedEntity == args.Mob)
            LoadCurrencyAsync(args.Mob, comp, args.Player);
    }

    private void OnCurrencyShutdown(Entity<PersistentCurrencyComponent> ent, ref ComponentShutdown args)
    {
        // #Misfits Fix - Flush the balance to the DB on entity deletion so the wallet is never
        // lost at round end, even if the last change didn't trigger an explicit SaveCurrency.
        // Mirrors PersistentPlayerDataSystem.OnShutdown.
        SaveCurrency(ent.Comp);
    }

    private void OnPlayerAttached(Entity<PersistentCurrencyComponent> ent, ref PlayerAttachedEvent args)
    {
        // Handles reconnects and late-attachment; LoadCurrencyAsync is idempotent (checks Loaded)
        LoadCurrencyAsync(ent, ent.Comp, args.Player);
    }

    private async void LoadCurrencyAsync(EntityUid uid, PersistentCurrencyComponent comp, ICommonSession session)
    {
        if (comp.Loaded || _loading.Contains(uid))
            return;

        if (!_mind.TryGetMind(uid, out _, out var mind))
            return;

        var characterName = mind.CharacterName;
        if (string.IsNullOrEmpty(characterName))
            return;

        var userId = session.UserId.ToString();
        var playerId = session.UserId.UserId;

        // A character has one live wallet. Flush and retire the one on a previous body (respawn, polymorph),
        // or its stale balance would be saved over this one later.
        var wallets = AllEntityQuery<PersistentCurrencyComponent>();
        while (wallets.MoveNext(out var other))
        {
            if (other == comp || !other.Loaded || other.UserId != userId || other.CharacterName != characterName)
                continue;

            SaveCurrency(other);
            other.Loaded = false;
        }

        comp.UserId = userId;
        comp.CharacterName = characterName;

        CharacterCurrency? row = null;
        List<(CurrencyType Type, int Amount)>? credits;
        _loading.Add(uid);
        try
        {
            await RunOrdered(playerId, characterName,
                async () => row = await _db.GetCharacterCurrencyAsync(playerId, characterName));
        }
        catch (Exception ex)
        {
            // Stay unloaded: saving now would overwrite the stored balance with zeros.
            _log.Error($"Failed to load currency for {characterName}: {ex}");
            return;
        }
        finally
        {
            _loading.Remove(uid);
            _loadingCredits.Remove(uid, out credits);
        }

        if (TerminatingOrDeleted(uid) || comp.Deleted)
            return;

        comp.Bottlecaps = row?.Bottlecaps ?? 0;
        comp.NcrDollars = row?.NcrDollars ?? 0; // #Cythisiax Add
        comp.Silver = row?.Silver ?? 0; // #Cythisiax Add
        comp.Gold = row?.Gold ?? 0; // #Cythisiax Add
        comp.LegionDenarii = row?.LegionDenarii ?? 0; // #Nuclear14 Add
        comp.PrewarMoney = row?.PrewarMoney ?? 0; // #Nuclear14 Add
        comp.Loaded = true;

        if (credits != null)
        {
            foreach (var (type, amount) in credits)
            {
                SetBalance(comp, type, GetBalance(comp, type) + amount);
            }

            // Queued behind the credits' own writes and equal to their result, so it only matters if one failed.
            SaveCurrency(comp);
        }

        Dirty(uid, comp);

        // #Misfits Fix - Send updated wallet state to client after async load completes.
        // Without this the wallet window shows 0 if opened before the load finishes.
        if (TryComp<ActorComponent>(uid, out var actor))
        {
            RaiseNetworkEvent(new CurrencyWalletStateMessage
            {
                Bottlecaps = comp.Bottlecaps,
                NcrDollars = comp.NcrDollars,
                LegionDenarii = comp.LegionDenarii,
                PrewarMoney = comp.PrewarMoney,
            }, actor.PlayerSession.Channel);
        }
    }

    private bool CheckLoaded(PersistentCurrencyComponent comp, ICommonSession session)
    {
        if (comp.Loaded)
            return true;

        var msg = Loc.GetString("misfits-currency-not-loaded");
        _chatManager.ChatMessageToOne(ChatChannel.Server, msg, msg, EntityUid.Invalid, false, session.Channel);
        return false;
    }

    /// <summary>
    /// Queues a save of the current balances. Does nothing until the wallet has loaded.
    /// </summary>
    public async void SaveCurrency(PersistentCurrencyComponent comp)
    {
        if (!comp.Loaded || comp.CharacterName is not { } name || !Guid.TryParse(comp.UserId, out var playerId))
            return;

        var (caps, ncr, silver, gold) = (comp.Bottlecaps, comp.NcrDollars, comp.Silver, comp.Gold);
        var (denarii, prewar) = (comp.LegionDenarii, comp.PrewarMoney);

        try
        {
            await RunOrdered(playerId, name,
                () => _db.UpsertCharacterCurrencyAsync(playerId, name, caps, ncr, silver, gold, denarii, prewar));
        }
        catch (Exception ex)
        {
            _log.Error($"Failed to save currency for {name}: {ex}");
        }
    }

    /// <summary>
    /// Adds to a character's balance whether or not they are currently in the round.
    /// </summary>
    public async void CreditCharacter(Guid playerId, string characterName, CurrencyType type, int amount)
    {
        if (amount <= 0)
            return;

        var userId = playerId.ToString();
        var wallets = AllEntityQuery<PersistentCurrencyComponent>();
        while (wallets.MoveNext(out var uid, out var wallet))
        {
            if (wallet.UserId != userId || wallet.CharacterName != characterName)
                continue;

            if (!wallet.Loaded)
            {
                // Only a load already in flight: one that starts later reads the row after the write below.
                if (_loading.Contains(uid))
                {
                    if (!_loadingCredits.TryGetValue(uid, out var pending))
                        _loadingCredits[uid] = pending = new();

                    pending.Add((type, amount));
                }

                continue;
            }

            SetBalance(wallet, type, GetBalance(wallet, type) + amount);
            Dirty(uid, wallet);
            SaveCurrency(wallet);
            return;
        }

        try
        {
            await RunOrdered(playerId, characterName, async () =>
            {
                var row = await _db.GetCharacterCurrencyAsync(playerId, characterName);
                await _db.UpsertCharacterCurrencyAsync(playerId, characterName,
                    (row?.Bottlecaps ?? 0) + (type == CurrencyType.Bottlecaps ? amount : 0),
                    (row?.NcrDollars ?? 0) + (type == CurrencyType.NCRDollars ? amount : 0),
                    row?.Silver ?? 0,
                    row?.Gold ?? 0,
                    (row?.LegionDenarii ?? 0) + (type == CurrencyType.LegionDenarii ? amount : 0),
                    (row?.PrewarMoney ?? 0) + (type == CurrencyType.PrewarMoney ? amount : 0));
            });
        }
        catch (Exception ex)
        {
            _log.Error($"Failed to credit {amount} {type} to {characterName}: {ex}");
        }
    }

    private Task RunOrdered(Guid playerId, string characterName, Func<Task> operation)
    {
        var key = (playerId, characterName);
        var previous = _dbQueue.GetValueOrDefault(key, Task.CompletedTask);
        return _dbQueue[key] = Run();

        // Run itself does not need the main thread, so a save queued behind another still starts during shutdown.
        async Task Run()
        {
            await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            await operation().ConfigureAwait(false);
        }
    }

    // ── One-time JSON → database migration ─────────────────────────────────────

    private async void MigrateJsonToDatabase()
    {
        var userDataPath = _resourceManager.UserData.RootDir ?? ".";
        var jsonPath = Path.Combine(userDataPath, "currency_data.json");

        if (!File.Exists(jsonPath))
            return;

        try
        {
            var json = File.ReadAllText(jsonPath);
            var data = JsonSerializer.Deserialize<Dictionary<string, LegacyCurrencyData>>(json);

            if (data == null || data.Count == 0)
            {
                File.Move(jsonPath, jsonPath + ".migrated", true);
                return;
            }

            _log.Info($"Migrating {data.Count} currency records from JSON to database...");

            foreach (var (_, record) in data)
            {
                if (string.IsNullOrEmpty(record.UserId) || !Guid.TryParse(record.UserId, out var pid))
                    continue;

                // Never replace a newer database row with the legacy balance.
                if (await _db.GetCharacterCurrencyAsync(pid, record.CharacterName) != null)
                    continue;

                await _db.UpsertCharacterCurrencyAsync(pid, record.CharacterName, record.Bottlecaps, 0, 0, 0, 0, 0); // #Cythisiax - multi-currency migration (legacy records only have caps)
            }

            File.Move(jsonPath, jsonPath + ".migrated", true);
            _log.Info("Currency JSON migration complete.");
        }
        catch (Exception ex)
        {
            _log.Error($"Failed to migrate currency_data.json to database: {ex}");
        }
    }
}

/// <summary>
/// Legacy JSON data model for one-time migration from currency_data.json.
/// </summary>
internal sealed class LegacyCurrencyData
{
    public string UserId { get; set; } = string.Empty;
    public string CharacterName { get; set; } = string.Empty;
    public int Bottlecaps { get; set; }
}
