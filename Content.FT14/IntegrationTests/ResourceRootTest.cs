using Content.Shared.Mining;
using Robust.Shared.ContentPack;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._FT14;

/// <summary>
/// Guards the second resource root: files under Content.FT14/Resources must load on both sides
/// exactly as if they were under Resources/.
/// </summary>
[TestFixture]
public sealed class ResourceRootTest
{
    // One file of each kind that lives only in the fork resource root.
    private static readonly ResPath Texture = new("/Textures/_Misfits/Actions/mutations.rsi/meta.json");
    private static readonly ProtoId<OrePrototype> Prototype = "WildKokoa";
    private const string LocaleKey = "accent-british-prefix-1";

    [Test]
    public async Task ForkResourceRootIsMounted()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var client = pair.Client;

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(server.ResolveDependency<IResourceManager>().ContentFileExists(Texture),
                    "server cannot see a texture from the fork resource root");
                Assert.That(server.ResolveDependency<IPrototypeManager>().HasIndex(Prototype),
                    "server did not load a prototype from the fork resource root");
                Assert.That(server.ResolveDependency<ILocalizationManager>().HasString(LocaleKey),
                    "server did not load a locale file from the fork resource root");
            });
        });

        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(client.ResolveDependency<IResourceManager>().ContentFileExists(Texture),
                    "client cannot see a texture from the fork resource root");
                Assert.That(client.ResolveDependency<IPrototypeManager>().HasIndex(Prototype),
                    "client did not load a prototype from the fork resource root");
                Assert.That(client.ResolveDependency<ILocalizationManager>().HasString(LocaleKey),
                    "client did not load a locale file from the fork resource root");
            });
        });

        await pair.CleanReturnAsync();
    }
}
