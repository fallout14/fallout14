using System.Threading;
using Content.Server.Atmos.Components;
using Content.Server.GameTicking;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Events;
using Robust.Server.Console;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Server._NF.NuclearMapFix
{
    public sealed class NuclearMapFix : EntitySystem
    {
        [Dependency] private readonly IServerConsoleHost _host = default!;

        private CancellationTokenSource _pending = new(); // FT14: pending refills stop at an entity flush

        public override void Initialize()
        {
            base.Initialize();
            SubscribeLocalEvent<StationPostInitEvent>(OnStartup, after: new []{typeof(ShuttleSystem)});
            EntityManager.BeforeEntityFlush += CancelPending; // FT14
        }

        // FT14 method
        public override void Shutdown()
        {
            base.Shutdown();
            EntityManager.BeforeEntityFlush -= CancelPending;
            _pending.Cancel();
        }

        // FT14 method
        private void CancelPending()
        {
            _pending.Cancel();
            _pending = new CancellationTokenSource();
        }

        private void OnStartup(ref StationPostInitEvent args)
        {
            var station = args.Station.Owner; // FT14
            Timer.Spawn(TimeSpan.FromSeconds(5), () =>
            {
                // FT14: the station that asked for the refill is gone
                if (TerminatingOrDeleted(station))
                    return;

                var query = AllEntityQuery<GridAtmosphereComponent, TransformComponent>();

                while (query.MoveNext(out var dummyatmos, out var comp))
                {
                    var gridUid = comp.GridUid;
                    if (TerminatingOrDeleted(gridUid)) // FT14
                        continue;

                    _host.AppendCommand($"fixgridatmos {gridUid}");
                    Logger.Info($"executed command on {gridUid}");
                }
            }, _pending.Token); // FT14
        }
    }
}