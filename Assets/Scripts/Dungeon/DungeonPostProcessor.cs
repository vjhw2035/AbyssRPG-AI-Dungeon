using System.Collections.Generic;
using UnityEngine;

// General geometry post-processing. Preset interiors are preserved exactly.
// This replacement is based on the GitHub main version as of 2026-10-30;
// compare with your current Unity file before replacing.
public static class DungeonPostProcessor
{
    public static void Apply(DungeonMap map, PostProcessSettings settings, System.Random rng)
    {
        if (settings.widenNarrowPassages) WidenNarrowPassages(map);
        if (settings.removeDeadEnds) RemoveDeadEnds(map);
        KeepLargestRegion(map);
        PlacePillars(map, settings, rng);
    }

    private static bool InsidePreset(DungeonMap map, Vector2Int cell)
    {
        foreach (RoomPresetPlacement p in map.PresetRooms)
            if (p.Room.Bounds.Contains(cell)) return true;
        return false;
    }

    public static void WidenNarrowPassages(DungeonMap map)
    {
        List<Vector2Int> toCarve = new();
        foreach (Vector2Int cell in map.CellsOf(CellType.Floor))
        {
            bool blockedLeftRight = !map.IsFloor(cell + Vector2Int.left) && !map.IsFloor(cell + Vector2Int.right);
            bool blockedUpDown = !map.IsFloor(cell + Vector2Int.up) && !map.IsFloor(cell + Vector2Int.down);
            if (blockedLeftRight) toCarve.Add(cell + Vector2Int.right);
            if (blockedUpDown) toCarve.Add(cell + Vector2Int.up);
        }
        foreach (Vector2Int cell in toCarve)
            if (map.IsInterior(cell) && !InsidePreset(map, cell)) map[cell] = CellType.Floor;
    }

    public static void RemoveDeadEnds(DungeonMap map)
    {
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (Vector2Int cell in map.CellsOf(CellType.Floor))
            {
                if (InsidePreset(map, cell)) continue;
                if (map.CountNeighbors(cell, CellType.Floor, DungeonMap.Directions4) != 1)
                    continue;
                map[cell] = CellType.Empty;
                changed = true;
            }
        }
    }

    public static void KeepLargestRegion(DungeonMap map)
    {
        bool[,] visited = new bool[map.Width, map.Height];
        List<Vector2Int> largest = new();

        foreach (Vector2Int start in map.CellsOf(CellType.Floor))
        {
            if (visited[start.x, start.y]) continue;

            int[,] distances = map.GetDistances(start);
            List<Vector2Int> region = new();
            for (int y = 0; y < map.Height; y++)
            {
                for (int x = 0; x < map.Width; x++)
                {
                    if (distances[x, y] < 0) continue;
                    visited[x, y] = true;
                    region.Add(new Vector2Int(x, y));
                }
            }
            if (region.Count > largest.Count) largest = region;
        }

        HashSet<Vector2Int> keep = new(largest);
        foreach (Vector2Int cell in map.CellsOf(CellType.Floor))
        {
            // Non-walkable Props are intentionally excluded from flood fill, but their
            // authored cells must remain Floor under the visual Prop tiles.
            if (!keep.Contains(cell) && !InsidePreset(map, cell))
                map[cell] = CellType.Empty;
        }
        map.Rooms.RemoveAll(room => !HasFloor(map, room.Bounds));
    }

    private const int PillarWidth = 2;
    private const int PillarAttemptsPerPillar = 10;

    public static void PlacePillars(DungeonMap map, PostProcessSettings settings, System.Random rng)
    {
        foreach (DungeonRoom room in map.Rooms)
        {
            bool isPreset = false;
            foreach (RoomPresetPlacement placement in map.PresetRooms)
            {
                if (placement.Room == room) { isPreset = true; break; }
            }
            if (isPreset) continue;
            if (rng.NextDouble() < settings.pillarRoomChance)
                PlaceRoomPillars(map, room.Bounds, settings, rng);
        }
    }

    private static void PlaceRoomPillars(DungeonMap map, RectInt room,
        PostProcessSettings settings, System.Random rng)
    {
        int target = Mathf.Max(1, Mathf.RoundToInt(room.width * room.height * settings.pillarDensity));
        int placed = 0;
        for (int attempt = 0; attempt < target * PillarAttemptsPerPillar && placed < target; attempt++)
        {
            Vector2Int size = PickPillarSize(settings, rng);
            int maxX = room.xMax - 1 - size.x;
            int maxY = room.yMax - 1 - size.y;
            if (maxX < room.xMin + 1 || maxY < room.yMin + 1) continue;
            Vector2Int origin = new(rng.Next(room.xMin + 1, maxX + 1),
                                    rng.Next(room.yMin + 1, maxY + 1));
            if (TryPlacePillar(map, origin, size)) placed++;
        }
    }

    private static Vector2Int PickPillarSize(PostProcessSettings settings, System.Random rng)
    {
        int width = rng.NextDouble() < settings.singlePillarChance ? 1 : PillarWidth;
        return new Vector2Int(width, rng.Next(2, settings.maxPillarHeight + 1));
    }

    private static bool TryPlacePillar(DungeonMap map, Vector2Int origin, Vector2Int size)
    {
        RectInt withRing = new(origin.x - 1, origin.y - 1, size.x + 2, size.y + 2);
        foreach (Vector2Int cell in withRing.allPositionsWithin)
            if (!map.IsFloor(cell)) return false;
        map.Fill(new RectInt(origin, size), CellType.Pillar);
        return true;
    }

    private static bool HasFloor(DungeonMap map, RectInt rect)
    {
        foreach (Vector2Int cell in rect.allPositionsWithin)
            if (map.IsFloor(cell)) return true;
        return false;
    }
}
