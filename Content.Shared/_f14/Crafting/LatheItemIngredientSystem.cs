using System.Linq;
using Content.Shared.Research.Prototypes;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Robust.Shared.Prototypes;

namespace Content.Shared._f14.Crafting;

/// <summary>
/// Lathe recipes can need items (crucifix, herbs, chems) on top of materials, listed in the recipe's <c>items</c> field.
/// The items must be in the workbench's storage. CanProduce checks them, so the recipe only shows as craftable
/// when they are there, and they are taken from the storage when the recipe is queued.
/// </summary>
public sealed class LatheItemIngredientSystem : EntitySystem
{
    [Dependency] private readonly SharedStackSystem _stack = default!;

    /// <summary>
    /// True if the workbench storage holds the recipe's items <paramref name="amount"/> times over.
    /// Fills <paramref name="missing"/> with how many of each item are short.
    /// </summary>
    public bool HasItems(EntityUid lathe, LatheRecipePrototype recipe, int amount = 1, Dictionary<EntProtoId, int>? missing = null)
    {
        if (recipe.Items.Count == 0)
            return true;

        TryComp<StorageComponent>(lathe, out var storage);

        var enough = true;
        foreach (var (proto, needed) in recipe.Items)
        {
            var shortBy = needed * amount - (storage == null ? 0 : Count(storage, proto));
            if (shortBy <= 0)
                continue;

            enough = false;
            if (missing != null)
                missing[proto] = shortBy;
        }

        return enough;
    }

    /// <summary>Takes one craft's worth of the recipe's items out of the workbench storage.</summary>
    public void TakeItems(EntityUid lathe, LatheRecipePrototype recipe)
    {
        if (recipe.Items.Count == 0 || !TryComp<StorageComponent>(lathe, out var storage))
            return;

        foreach (var (proto, needed) in recipe.Items)
        {
            var left = needed;
            foreach (var item in storage.Container.ContainedEntities.ToArray())
            {
                if (left <= 0)
                    break;

                if (MetaData(item).EntityPrototype?.ID != proto.Id)
                    continue;

                if (TryComp<StackComponent>(item, out var stack))
                {
                    var take = Math.Min(left, stack.Count);
                    _stack.Use(item, take, stack);
                    left -= take;
                }
                else
                {
                    // Deleted now, not queued, so queueing several copies in one go can't count it twice.
                    Del(item);
                    left--;
                }
            }
        }
    }

    private int Count(StorageComponent storage, EntProtoId proto)
    {
        var count = 0;
        foreach (var item in storage.Container.ContainedEntities)
        {
            if (MetaData(item).EntityPrototype?.ID != proto.Id)
                continue;

            count += TryComp<StackComponent>(item, out var stack) ? stack.Count : 1;
        }

        return count;
    }
}
