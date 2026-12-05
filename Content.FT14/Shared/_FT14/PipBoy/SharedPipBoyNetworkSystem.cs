// #Misfits Add - Shared PipBoy Network System base.
using Content.Shared.Examine;

namespace Content.Shared._Misfits.PipBoy;

public abstract class SharedPipBoyNetworkSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PipBoyNetworkComponent, ExaminedEvent>(OnExamined);
    }

    private void OnExamined(Entity<PipBoyNetworkComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        if (ent.Comp.IsLocked)
            args.PushMarkup(Loc.GetString("pipboy-hub-examine-locked"));
    }
}
