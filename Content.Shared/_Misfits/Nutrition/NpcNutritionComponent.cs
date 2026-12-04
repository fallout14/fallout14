using Robust.Shared.GameObjects;

namespace Content.Shared._Misfits.Nutrition;

/// <summary>
/// Explicit nutrition policy for NPC prototypes. Player species are not opted in.
/// Organic pets override the hostile base policy.
/// </summary>
[RegisterComponent]
public sealed partial class NpcNutritionComponent : Component
{
    [DataField]
    public bool NeedsFood;

    [DataField]
    public bool Tamed;
}
