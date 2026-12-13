using System.Collections.Generic;
using Content.Shared._Misfits.Interaction;
using Robust.Server.GameStates;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._FT14;

/// <summary>
/// Components compiled from Content.FT14/Shared must still get their generated network state.
/// </summary>
[TestFixture]
public sealed class LinkedComponentStateTest
{
    [Test]
    public async Task AutoNetworkedFieldReplicates()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;

        NetEntity netEntity = default;
        await server.WaitPost(() =>
        {
            var uid = server.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            var comp = server.EntMan.AddComponent<OpenSlotComponent>(uid);
            comp.OpenSlots = new List<string> { "head" };
            server.EntMan.Dirty(uid, comp);
            server.System<PvsOverrideSystem>().AddGlobalOverride(uid);
            netEntity = server.EntMan.GetNetEntity(uid);
        });

        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            var uid = client.EntMan.GetEntity(netEntity);
            Assert.That(client.EntMan.TryGetComponent(uid, out OpenSlotComponent comp), Is.True,
                "the component did not reach the client");
            Assert.That(comp!.OpenSlots, Is.EqualTo(new[] { "head" }));
        });

        await server.WaitPost(() => server.EntMan.DeleteEntity(server.EntMan.GetEntity(netEntity)));
        await pair.CleanReturnAsync();
    }
}
