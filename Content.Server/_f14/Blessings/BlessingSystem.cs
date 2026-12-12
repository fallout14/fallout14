// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Chat.Systems;
using Content.Shared._f14.Blessings;
using Content.Shared._Misfits.Special;
using Content.Shared._Misfits.Warcry;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Speech;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._f14.Blessings;

/// <summary>
/// New Canaanite Covenant Blessings: priests learn them from books, then pray aloud like a warcry.
/// When the prayer finishes, the chosen person, or for area blessings everyone alive within range
/// (priest excluded), is blessed.
/// One active blessing per person.
/// </summary>
public sealed class BlessingSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly SharedActionsSystem _actions = default!;
    [Dependency] private readonly AlertsSystem _alerts = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly MobThresholdSystem _thresholds = default!;
    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedSpecialSystem _special = default!;

    private static readonly MobState[] ThresholdStates = { MobState.SoftCritical, MobState.Critical, MobState.Dead };
    private static readonly TimeSpan HealInterval = TimeSpan.FromSeconds(1);

    /// <summary>How long the area circle shows once the prayer lands.</summary>
    private static readonly TimeSpan CircleTime = TimeSpan.FromSeconds(2);

    private readonly HashSet<Entity<MobStateComponent>> _targets = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BlessingBookComponent, UseInHandEvent>(OnBookUse);
        SubscribeLocalEvent<BlessingCasterComponent, BlessingActionEvent>(OnAreaAction);
        SubscribeLocalEvent<BlessingCasterComponent, BlessingTargetActionEvent>(OnTargetAction);
        SubscribeLocalEvent<BlessingCasterComponent, BlessingDoAfterEvent>(OnDoAfter);
        SubscribeLocalEvent<ActiveBlessingComponent, ComponentShutdown>(OnActiveShutdown);
    }

    #region Learning

    private void OnBookUse(Entity<BlessingBookComponent> book, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        var user = args.User;
        args.Handled = true;

        if (!TryComp<BlessingCasterComponent>(user, out var caster))
        {
            _popup.PopupEntity(Loc.GetString("blessing-book-not-clergy"), book, user);
            return;
        }

        if (!_proto.TryIndex(book.Comp.Blessing, out var blessing))
            return;

        if (caster.Known.Contains(blessing.ID))
        {
            _popup.PopupEntity(Loc.GetString("blessing-book-already-known"), book, user);
            return;
        }

        if (caster.Known.Count >= caster.MaxBlessings)
        {
            _popup.PopupEntity(Loc.GetString("blessing-book-limit", ("max", caster.MaxBlessings)), book, user);
            return;
        }

        var action = _actions.AddAction(user, blessing.Action);
        if (action == null)
            return;

        caster.Known.Add(blessing.ID);
        caster.Actions[blessing.ID] = action.Value;

        _popup.PopupEntity(Loc.GetString("blessing-book-learned", ("blessing", Loc.GetString(blessing.Name))), user, user, PopupType.Large);
        QueueDel(book);
    }

    #endregion

    #region Casting

    private void OnAreaAction(Entity<BlessingCasterComponent> ent, ref BlessingActionEvent args)
    {
        if (args.Handled || !_proto.TryIndex(args.Blessing, out var blessing))
            return;

        if (!StartPrayer(ent, blessing, args.Action.Owner, null))
            return;

        // Like a warcry: handling the event starts the cooldown on press, so it can't be spammed.
        args.Handled = true;
    }

    private void OnTargetAction(Entity<BlessingCasterComponent> ent, ref BlessingTargetActionEvent args)
    {
        if (args.Handled || !_proto.TryIndex(args.Blessing, out var blessing))
            return;

        var target = args.Target;
        if (target == ent.Owner || !CanReceive(target))
        {
            _popup.PopupEntity(Loc.GetString("blessing-target-invalid", ("target", Identity.Entity(target, EntityManager))), ent, ent);
            return;
        }

        if (!StartPrayer(ent, blessing, args.Action.Owner, target))
            return;

        args.Handled = true;
    }

    private bool StartPrayer(EntityUid priest, BlessingPrototype blessing, EntityUid action, EntityUid? target)
    {
        var ev = new BlessingDoAfterEvent(blessing.ID, GetNetEntity(action));
        var doAfter = new DoAfterArgs(EntityManager, priest, blessing.CastTime, ev, priest, target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            DistanceThreshold = target == null ? null : 1.5f,
        };

        if (!_doAfter.TryStartDoAfter(doAfter))
            return false;

        // The chant is uttered when the cast bar finishes (see OnDoAfter).
        _popup.PopupCoordinates(
            Loc.GetString("blessing-popup-nearby", ("user", priest)),
            Transform(priest).Coordinates,
            PopupType.Medium);

        return true;
    }

    private void OnDoAfter(Entity<BlessingCasterComponent> ent, ref BlessingDoAfterEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;

        if (!_proto.TryIndex<BlessingPrototype>(args.Blessing, out var blessing))
            return;

        var priest = ent.Owner;

        if (args.Cancelled)
        {
            // Interrupted prayer: nothing happens and the cooldown is given back.
            _actions.ClearCooldown(GetEntity(args.Action));
            _popup.PopupEntity(Loc.GetString("blessing-interrupted"), priest, priest, PopupType.SmallCaution);
            return;
        }

        _chat.TrySendInGameICMessage(
            priest,
            Loc.GetString(blessing.Chant),
            InGameICChatType.Speak,
            false,
            ignoreActionBlocker: true,
            speechVerbOverride: _proto.Index<SpeechVerbPrototype>(blessing.SpeechVerb));

        var duration = _special.GetCharismaWarcryDuration(priest, blessing.Duration);

        if (args.Target != null)
        {
            if (args.Target is { } target && CanReceive(target))
                Apply(target, priest, blessing, duration);
            else
                _popup.PopupEntity(Loc.GetString("blessing-nobody-blessed"), priest, priest, PopupType.SmallCaution);
            return;
        }

        var range = _special.GetCharismaWarcryRange(priest, blessing.Range);
        ShowCircle(priest, range, blessing.OverlayColor, _timing.CurTime + CircleTime);

        _targets.Clear();
        _lookup.GetEntitiesInRange(Transform(priest).Coordinates, range, _targets);

        var blessed = 0;
        foreach (var mob in _targets)
        {
            if (mob.Owner == priest || !CanReceive(mob.Owner))
                continue;

            Apply(mob.Owner, priest, blessing, duration);
            blessed++;
        }

        if (blessed == 0)
            _popup.PopupEntity(Loc.GetString("blessing-nobody-blessed"), priest, priest, PopupType.SmallCaution);
    }

    private void ShowCircle(EntityUid priest, float radius, Color color, TimeSpan expires)
    {
        // Reuses the warcry overlay: the client draws a circle for every ActiveWarcryComponent
        // and WarcrySystem removes it once it expires.
        var active = EnsureComp<ActiveWarcryComponent>(priest);
        active.Radius = radius;
        active.Color = color;
        if (expires > active.ExpiresAt)
            active.ExpiresAt = expires;
        Dirty(priest, active);
    }

    /// <summary>Alive, a mob, and not already blessed.</summary>
    private bool CanReceive(EntityUid target)
    {
        return HasComp<MobStateComponent>(target)
               && !_mobState.IsDead(target)
               && !HasComp<ActiveBlessingComponent>(target);
    }

    #endregion

    #region Effects

    private void Apply(EntityUid target, EntityUid priest, BlessingPrototype blessing, TimeSpan duration)
    {
        var now = _timing.CurTime;
        var active = AddComp<ActiveBlessingComponent>(target);
        active.Blessing = blessing.ID;
        active.EndTime = now + duration;
        active.NextHeal = now + HealInterval;

        if (blessing.SpecialStat is { } stat && blessing.SpecialModifier != 0)
            _special.TryModifyTemporary(target, stat, blessing.SpecialModifier, duration, $"blessing:{blessing.ID}");

        if (blessing.CritThresholdBonus > 0f && TryComp<MobThresholdsComponent>(target, out var thresholds))
        {
            var crit = _thresholds.GetThresholdForState(target, MobState.Critical, thresholds);
            var bonus = crit * blessing.CritThresholdBonus;
            ShiftThresholds(target, thresholds, bonus);
            active.AppliedThresholdBonus = bonus;
        }

        _alerts.ShowAlert(target, blessing.Alert, cooldown: (now, active.EndTime));
        _popup.PopupEntity(
            Loc.GetString("blessing-received", ("user", priest), ("blessing", Loc.GetString(blessing.Name))),
            target, target, PopupType.Medium);
    }

    private void ShiftThresholds(EntityUid target, MobThresholdsComponent thresholds, FixedPoint2 amount)
    {
        // Every health state moves by the same amount so their order never changes.
        foreach (var state in ThresholdStates)
        {
            var threshold = _thresholds.GetThresholdForState(target, state, thresholds);
            if (threshold == FixedPoint2.Zero)
                continue;

            _thresholds.SetMobStateThreshold(target, FixedPoint2.Max(1, threshold + amount), state, thresholds);
        }
    }

    private void OnActiveShutdown(Entity<ActiveBlessingComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        if (ent.Comp.AppliedThresholdBonus > FixedPoint2.Zero && TryComp<MobThresholdsComponent>(ent, out var thresholds))
            ShiftThresholds(ent, thresholds, -ent.Comp.AppliedThresholdBonus);

        if (_proto.TryIndex(ent.Comp.Blessing, out var blessing))
            _alerts.ClearAlert(ent, blessing.Alert);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<ActiveBlessingComponent>();
        while (query.MoveNext(out var uid, out var active))
        {
            if (now >= active.EndTime)
            {
                RemCompDeferred<ActiveBlessingComponent>(uid);
                continue;
            }

            if (now < active.NextHeal)
                continue;

            active.NextHeal += HealInterval;

            if (!_proto.TryIndex(active.Blessing, out var blessing) || blessing.HealPerSecond.Count == 0)
                continue;

            var heal = new DamageSpecifier();
            foreach (var (type, amount) in blessing.HealPerSecond)
                heal.DamageDict[type] = -amount;

            _damageable.TryChangeDamage(uid, heal, ignoreResistances: true, interruptsDoAfters: false);
        }
    }

    #endregion
}
