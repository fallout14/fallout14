// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared._f14.Crafting;
using Content.Shared.Lathe;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Robust.Shared.Prototypes;

namespace Content.Server._f14.Crafting;

/// <summary>
/// Lets lathe recipes require items (crucifix, herbs, chems) on top of materials.
/// Checks and consumes them from the workbench's storage when the recipe is queued.
/// </summary>
public sealed class LatheItemIngredientSystem : EntitySystem
{
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly SharedLatheSystem _lathe = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedStackSystem _stack = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LatheComponent, LatheQueueAttemptEvent>(OnQueueAttempt);
    }

    private void OnQueueAttempt(Entity<LatheComponent> ent, ref LatheQueueAttemptEvent args)
    {
        if (args.Cancelled || !_proto.TryIndex<LatheItemIngredientsPrototype>(args.Recipe.ID, out var ingredients))
            return;

        if (!TryComp<StorageComponent>(ent, out var storage))
        {
            args.Cancelled = true;
            return;
        }

        var stored = storage.Container.ContainedEntities.ToList();
        var missing = new List<string>();
        foreach (var (proto, needed) in ingredients.Items)
        {
            var have = stored.Where(e => MetaData(e).EntityPrototype?.ID == proto.Id).Sum(Count);
            if (have < needed && _proto.TryIndex(proto, out var entProto))
                missing.Add($"{entProto.Name} x{needed - have}");
        }

        if (missing.Count > 0)
        {
            args.Cancelled = true;
            if (args.Actor is { } actor)
                _popup.PopupEntity(Loc.GetString("lathe-item-ingredients-missing", ("items", string.Join(", ", missing))), ent, actor);
            return;
        }

        // Only take the items once the materials are known to be there too.
        if (!_lathe.CanProduce(ent, args.Recipe, 1, ent.Comp.MaterialUseMultiplier, ent.Comp))
            return;

        foreach (var (proto, needed) in ingredients.Items)
        {
            var left = needed;
            foreach (var item in stored.Where(e => MetaData(e).EntityPrototype?.ID == proto.Id))
            {
                if (left <= 0)
                    break;

                if (TryComp<StackComponent>(item, out var stack))
                {
                    var take = Math.Min(left, stack.Count);
                    _stack.Use(item, take, stack);
                    left -= take;
                }
                else
                {
                    QueueDel(item);
                    left--;
                }
            }
        }
    }

    private int Count(EntityUid item)
    {
        return TryComp<StackComponent>(item, out var stack) ? stack.Count : 1;
    }
}
