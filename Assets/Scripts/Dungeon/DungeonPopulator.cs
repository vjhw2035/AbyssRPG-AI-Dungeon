using System.Collections.Generic;
using UnityEngine;

// 완성된 지형 위에 방 역할, 시작 위치, 적 스폰 위치를 정한다.
// 모든 위치는 Floor 칸에서만 고른다 → 벽·기둥 위에는 절대 스폰되지 않는다.
public static class DungeonPopulator
{
    public static void Populate(DungeonMap map, PopulationSettings settings, System.Random rng)
    {
        map.SpawnPoints.Clear();

        // 시작 방과 보스 방을 나누려면 방이 2개 이상 필요하다 (맵이 너무 작거나 Min Leaf Size가 너무 큰 경우)
        if (map.Rooms.Count < 2)
        {
            Debug.LogWarning($"Dungeon has {map.Rooms.Count} room(s). At least 2 rooms are needed for population.");
            return;
        }

        PopulateRooms(map, settings, rng);
    }

    // 생성기가 시작/보스 방을 정해 두었으면 그대로 쓰고,
    // 아니면 랜덤 방에서 시작 → 실제 이동 거리로 가장 먼 방을 보스 방으로 정한다.
    private static void PopulateRooms(DungeonMap map, PopulationSettings settings, System.Random rng)
    {
        DungeonRoom startRoom = map.Rooms.Find(room => room.Type == RoomType.Start)
            ?? map.Rooms[rng.Next(map.Rooms.Count)];
        startRoom.Type = RoomType.Start;
        map.StartPosition = NearestFloor(map, startRoom.Center, startRoom.Bounds);

        int[,] distances = map.GetDistances(map.StartPosition);

        DungeonRoom bossRoom = map.Rooms.Find(room => room.Type == RoomType.Boss)
            ?? FarthestRoom(map, startRoom, distances);
        bossRoom.Type = RoomType.Boss;

        HashSet<Vector2Int> occupied = new() { map.StartPosition };

        Vector2Int bossCell = NearestFloor(map, bossRoom.Center, bossRoom.Bounds, occupied);
        AddSpawn(map, occupied, bossCell, SpawnType.Boss);

        foreach (DungeonRoom room in map.Rooms)
        {
            if (room.Type != RoomType.Normal && room.Type != RoomType.Branch)
                continue;

            int min = Mathf.Min(settings.minEnemiesPerRoom, settings.maxEnemiesPerRoom);
            int count = rng.Next(min, settings.maxEnemiesPerRoom + 1);

            List<Vector2Int> candidates = new();

            foreach (Vector2Int cell in room.Bounds.allPositionsWithin)
                candidates.Add(cell);

            PlaceEnemies(map, candidates, distances, settings.safeRadius, count, occupied, rng);
        }
    }

    private static DungeonRoom FarthestRoom(DungeonMap map, DungeonRoom startRoom, int[,] distances)
    {
        DungeonRoom farthest = null;
        int farthestDistance = -1;

        foreach (DungeonRoom room in map.Rooms)
        {
            if (room == startRoom)
                continue;

            Vector2Int center = NearestFloor(map, room.Center, room.Bounds);
            int distance = distances[center.x, center.y];

            if (distance > farthestDistance)
            {
                farthestDistance = distance;
                farthest = room;
            }
        }

        return farthest;
    }

    // 후보를 섞은 뒤 조건(바닥, 시작점과 충분히 멂, 다른 스폰과 붙지 않음)을 만족하는 칸만 count개 고른다.
    private static void PlaceEnemies(
        DungeonMap map,
        List<Vector2Int> candidates,
        int[,] distances,
        int safeRadius,
        int count,
        HashSet<Vector2Int> occupied,
        System.Random rng)
    {
        Shuffle(candidates, rng);

        int placed = 0;

        foreach (Vector2Int cell in candidates)
        {
            if (placed >= count)
                break;

            if (!map.IsFloor(cell) || distances[cell.x, cell.y] < safeRadius)
                continue;

            if (occupied.Contains(cell) || IsNextToOccupied(cell, occupied))
                continue;

            AddSpawn(map, occupied, cell, SpawnType.Enemy);
            placed++;
        }
    }

    private static void AddSpawn(DungeonMap map, HashSet<Vector2Int> occupied, Vector2Int cell, SpawnType type)
    {
        if (!map.IsFloor(cell) || occupied.Contains(cell))
            return;

        map.SpawnPoints.Add(new SpawnPoint(cell, type));
        occupied.Add(cell);
    }

    private static bool IsNextToOccupied(Vector2Int cell, HashSet<Vector2Int> occupied)
    {
        foreach (Vector2Int direction in DungeonMap.Directions8)
        {
            if (occupied.Contains(cell + direction))
                return true;
        }

        return false;
    }

    // area 안에서 target에 가장 가까운 바닥 칸. (방 중앙이 기둥일 수 있어서 필요)
    private static Vector2Int NearestFloor(
        DungeonMap map,
        Vector2Int target,
        RectInt area,
        HashSet<Vector2Int> exclude = null)
    {
        Vector2Int best = target;
        int bestDistance = int.MaxValue;

        foreach (Vector2Int cell in area.allPositionsWithin)
        {
            if (!map.IsFloor(cell) || (exclude != null && exclude.Contains(cell)))
                continue;

            int distance = (cell - target).sqrMagnitude;

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = cell;
            }
        }

        return best;
    }

    private static void Shuffle(List<Vector2Int> list, System.Random rng)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
