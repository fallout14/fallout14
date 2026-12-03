using Content.Shared.Research.Prototypes;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._FT14;

/// <summary>
/// Content listed in Content.FT14/Resources/IgnoredPrototypes/ft14.yml must stay out of the game.
/// </summary>
[TestFixture]
public sealed class DisabledPrototypesTest
{
    [Test]
    public async Task EnclaveOrdnanceIsDisabled()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Server.WaitAssertion(() =>
        {
            var resources = pair.Server.ResolveDependency<IResourceManager>();
            var prototypes = pair.Server.ResolveDependency<IPrototypeManager>();
            var recipes = new ResPath("/Prototypes/_Misfits/Recipes/Lathes/blueprint_recipes_enclave_ordnance_t4.yml");
            var blueprint = new ResPath("/Prototypes/_Misfits/Entities/Objects/Blueprints/enclave_ordnance_t4_blueprint.yml");

            Assert.Multiple(() =>
            {
                // Without the files the checks below would pass for the wrong reason.
                Assert.That(resources.ContentFileExists(recipes), Is.True);
                Assert.That(resources.ContentFileExists(blueprint), Is.True);
                Assert.That(prototypes.HasIndex<LatheRecipePrototype>("N14BPEnclaveWeaponLaserRifleAER15"), Is.False);
                Assert.That(prototypes.HasIndex<EntityPrototype>("N14BlueprintEnclaveOrdnanceT4"), Is.False);
            });
        });

        await pair.CleanReturnAsync();
    }
}
