// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Research.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._f14.Crafting;

/// <summary>
/// Items (not materials) a lathe recipe also needs. The ID must match the latheRecipe ID.
/// The items are taken from the workbench's storage when the recipe is queued.
/// </summary>
[Prototype("latheItemIngredients")]
public sealed partial class LatheItemIngredientsPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public Dictionary<EntProtoId, int> Items = new();
}
