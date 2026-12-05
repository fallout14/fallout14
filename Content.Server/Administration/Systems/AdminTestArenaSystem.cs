using System.Linq;
using Robust.Server.GameObjects;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.Administration.Systems;

/// <summary>
/// This handles the administrative test arena maps, and loading them.
/// </summary>
public sealed class AdminTestArenaSystem : EntitySystem
{
    [Dependency] private readonly SharedMapSystem _mapManager = default!;
    [Dependency] private readonly MapLoaderSystem _map = default!;
    [Dependency] private readonly MetaDataSystem _metaDataSystem = default!;

    public const string ArenaMapPath = "/Maps/Test/admin_test_arena.yml";

    public Dictionary<NetUserId, EntityUid> ArenaMap { get; private set; } = new();
    public Dictionary<NetUserId, EntityUid?> ArenaGrid { get; private set; } = new();

    public (EntityUid Map, EntityUid? Grid) AssertArenaLoaded(ICommonSession admin)
    {
        if (ArenaMap.TryGetValue(admin.UserId, out var arenaMap) && !Deleted(arenaMap) && !Terminating(arenaMap))
        {
            if (ArenaGrid.TryGetValue(admin.UserId, out var arenaGrid) && !Deleted(arenaGrid) && !Terminating(arenaGrid.Value))
            {
                return (arenaMap, arenaGrid);
            }
            else
            {
                ArenaGrid[admin.UserId] = null;
                return (arenaMap, null);
            }
        }

        // FT14 Begin: the arena file is a grid, not a map
        if (!_map.TryLoadGrid(new ResPath(ArenaMapPath), out var loadedMap, out var grid, new DeserializationOptions { InitializeMaps = true }))
        {
            // Fallback: create empty map
            ArenaMap[admin.UserId] = _mapManager.CreateMap();
            _metaDataSystem.SetEntityName(ArenaMap[admin.UserId], $"ATAM-{admin.Name}");
            ArenaGrid[admin.UserId] = null;
            return (ArenaMap[admin.UserId], ArenaGrid[admin.UserId]);
        }

        ArenaMap[admin.UserId] = loadedMap.Value;
        _metaDataSystem.SetEntityName(ArenaMap[admin.UserId], $"ATAM-{admin.Name}");
        _metaDataSystem.SetEntityName(grid.Value, $"ATAG-{admin.Name}");
        ArenaGrid[admin.UserId] = grid.Value;
        // FT14 End

        return (ArenaMap[admin.UserId], ArenaGrid[admin.UserId]);
    }
}
