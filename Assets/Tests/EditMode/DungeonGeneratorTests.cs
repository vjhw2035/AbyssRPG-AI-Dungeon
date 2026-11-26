using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

// 모든 생성기가 지켜야 할 공통 조건. 새 알고리즘을 만들면 Generators()에 한 줄 추가한다.
public class DungeonGeneratorTests
{
    private static readonly int[] Seeds = { 0, 1, 42, 12345, -987 };

    private static IEnumerable<DungeonGenerator> Generators()
    {
        yield return ScriptableObject.CreateInstance<BspGenerator>();
        yield return WithPillarsEverywhere(ScriptableObject.CreateInstance<BspGenerator>());
        yield return ScriptableObject.CreateInstance<GridPathGenerator>();
        yield return WithPillarsEverywhere(ScriptableObject.CreateInstance<GridPathGenerator>());
        yield return WithBranches(0, 0);
    }

    // 기둥 확률·밀도를 최대로 올린 생성기. 기둥이 연결성·스폰을 망가뜨리지 않는지 확인용.
    private static DungeonGenerator WithPillarsEverywhere(DungeonGenerator generator)
    {
        SerializedObject serialized = new(generator);
        serialized.FindProperty("postProcess.pillarRoomChance").floatValue = 1f;
        serialized.FindProperty("postProcess.pillarDensity").floatValue = 0.1f;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        generator.name = $"{generator.GetType().Name} (pillars)";
        return generator;
    }

    // 모든 난이도의 잘못된 길 수를 바꾼 Grid Path 생성기. (0, 0)이면 잘못된 길 없이 메인 경로만 만든다.
    private static GridPathGenerator WithBranches(int minBranches, int maxBranches)
    {
        GridPathGenerator generator = ScriptableObject.CreateInstance<GridPathGenerator>();
        SerializedObject serialized = new(generator);
        SerializedProperty presets = serialized.FindProperty("presets");

        for (int i = 0; i < presets.arraySize; i++)
        {
            presets.GetArrayElementAtIndex(i).FindPropertyRelative("minBranches").intValue = minBranches;
            presets.GetArrayElementAtIndex(i).FindPropertyRelative("maxBranches").intValue = maxBranches;
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
        generator.name = $"GridPathGenerator (branches {minBranches}~{maxBranches})";
        return generator;
    }

    [Test]
    public void SameSeed_ProducesIdenticalMap(
        [ValueSource(nameof(Generators))] DungeonGenerator generator,
        [ValueSource(nameof(Seeds))] int seed)
    {
        DungeonMap a = generator.Generate(seed);
        DungeonMap b = generator.Generate(seed);

        for (int y = 0; y < a.Height; y++)
        {
            for (int x = 0; x < a.Width; x++)
                Assert.AreEqual(a[x, y], b[x, y], $"Mismatch at ({x}, {y})");
        }

        Assert.AreEqual(a.SpawnPoints, b.SpawnPoints);
    }

    [Test]
    public void Border_HasNoFloor(
        [ValueSource(nameof(Generators))] DungeonGenerator generator,
        [ValueSource(nameof(Seeds))] int seed)
    {
        DungeonMap map = generator.Generate(seed);

        foreach (Vector2Int cell in map.CellsOf(CellType.Floor))
            Assert.IsTrue(map.IsInterior(cell), $"Floor on border at {cell}");
    }

    [Test]
    public void AllFloor_IsReachableFromStart(
        [ValueSource(nameof(Generators))] DungeonGenerator generator,
        [ValueSource(nameof(Seeds))] int seed)
    {
        DungeonMap map = generator.Generate(seed);

        Assert.AreEqual(CellType.Floor, map[map.StartPosition]);
        Assert.AreEqual(map.CellsOf(CellType.Floor).Count, CountReachable(map, map.StartPosition));
    }

    [Test]
    public void SpawnPoints_AreOnFloorOnly(
        [ValueSource(nameof(Generators))] DungeonGenerator generator,
        [ValueSource(nameof(Seeds))] int seed)
    {
        DungeonMap map = generator.Generate(seed);
        HashSet<Vector2Int> used = new() { map.StartPosition };

        Assert.IsNotEmpty(map.SpawnPoints);

        foreach (SpawnPoint spawn in map.SpawnPoints)
        {
            Assert.AreEqual(CellType.Floor, map[spawn.Cell], $"{spawn.Type} spawn on {map[spawn.Cell]} at {spawn.Cell}");
            Assert.IsTrue(used.Add(spawn.Cell), $"Spawn overlaps at {spawn.Cell}");
        }
    }

    // 기둥은 바닥 또는 같은 기둥 블록에만 둘러싸여야 한다 (벽에 붙거나 길을 막지 않음)
    [Test]
    public void Pillars_AreSurroundedByFloor(
        [ValueSource(nameof(Generators))] DungeonGenerator generator,
        [ValueSource(nameof(Seeds))] int seed)
    {
        DungeonMap map = generator.Generate(seed);

        foreach (Vector2Int pillar in map.CellsOf(CellType.Pillar))
        {
            foreach (Vector2Int direction in DungeonMap.Directions8)
            {
                CellType neighbor = map[pillar + direction];
                Assert.IsTrue(neighbor == CellType.Floor || neighbor == CellType.Pillar,
                    $"Pillar at {pillar} touches {neighbor}");
            }
        }
    }

    // 바닥과 맞닿은 벽·기둥은 반드시 테두리나 앞면이 그려져야 한다 (빈 칸처럼 보이면 안 됨)
    [Test]
    public void WallsTouchingFloor_AreNotBlank(
        [ValueSource(nameof(Generators))] DungeonGenerator generator,
        [ValueSource(nameof(Seeds))] int seed)
    {
        DungeonMap map = generator.Generate(seed);

        foreach (CellType type in new[] { CellType.Wall, CellType.Pillar })
        {
            foreach (Vector2Int cell in map.CellsOf(type))
            {
                bool touchesFloor = map.CountNeighbors(cell, CellType.Floor, DungeonMap.Directions4) > 0;

                if (touchesFloor)
                    Assert.AreNotEqual(WallShape.Blank, WallAutoTiler.GetShape(map, cell), $"{type} at {cell}");
            }
        }
    }

    [Test]
    public void Bsp_CorridorsAreShort([ValueSource(nameof(Seeds))] int seed)
    {
        const int maxCorridorCells = 30;
        DungeonMap map = ScriptableObject.CreateInstance<BspGenerator>().Generate(seed);

        Assert.LessOrEqual(LongestCorridor(map), maxCorridorCells);
    }

    [Test]
    public void ForcedPillars_ArePlaced([ValueSource(nameof(Seeds))] int seed)
    {
        DungeonGenerator generator = WithPillarsEverywhere(ScriptableObject.CreateInstance<BspGenerator>());
        DungeonMap map = generator.Generate(seed);

        Assert.IsNotEmpty(map.CellsOf(CellType.Pillar));
    }

    [Test]
    public void AssignsOneStartAndOneBossRoom(
        [ValueSource(nameof(Generators))] DungeonGenerator generator,
        [ValueSource(nameof(Seeds))] int seed)
    {
        DungeonMap map = generator.Generate(seed);

        Assert.GreaterOrEqual(map.Rooms.Count, 2);
        Assert.AreEqual(1, map.Rooms.FindAll(room => room.Type == RoomType.Start).Count);
        Assert.AreEqual(1, map.Rooms.FindAll(room => room.Type == RoomType.Boss).Count);

        DungeonRoom bossRoom = map.Rooms.Find(room => room.Type == RoomType.Boss);
        List<SpawnPoint> bosses = map.SpawnPoints.FindAll(spawn => spawn.Type == SpawnType.Boss);

        Assert.AreEqual(1, bosses.Count);
        Assert.IsTrue(bossRoom.Bounds.Contains(bosses[0].Cell), "Boss must be inside boss room");
    }

    [Test]
    public void GridPath_AllDifficulties_AreValid(
        [Values] DungeonDifficulty difficulty,
        [ValueSource(nameof(Seeds))] int seed)
    {
        DungeonMap map = ScriptableObject.CreateInstance<GridPathGenerator>().Generate(seed, difficulty);

        Assert.AreEqual(CellType.Floor, map[map.StartPosition]);
        Assert.AreEqual(map.CellsOf(CellType.Floor).Count, CountReachable(map, map.StartPosition));

        foreach (Vector2Int cell in map.CellsOf(CellType.Floor))
            Assert.IsTrue(map.IsInterior(cell), $"Floor on border at {cell}");

        foreach (SpawnPoint spawn in map.SpawnPoints)
            Assert.AreEqual(CellType.Floor, map[spawn.Cell], $"{spawn.Type} spawn on {map[spawn.Cell]}");
    }

    // 요구사항: 일반 방 3/6/9개 + 시작 방 + 보스 방 = 총 5/8/11개 (잘못된 길의 방은 별도로 더해짐)
    [TestCase(DungeonDifficulty.Easy, 3, 5)]
    [TestCase(DungeonDifficulty.Medium, 6, 8)]
    [TestCase(DungeonDifficulty.Hard, 9, 11)]
    public void GridPath_DefaultRoomCounts_MatchRequirement(DungeonDifficulty difficulty, int normalRooms, int totalRooms)
    {
        foreach (int seed in Seeds)
        {
            DungeonMap map = ScriptableObject.CreateInstance<GridPathGenerator>().Generate(seed, difficulty);

            Assert.AreEqual(normalRooms, map.Rooms.FindAll(room => room.Type == RoomType.Normal).Count, $"normal rooms (seed {seed})");
            Assert.AreEqual(totalRooms, map.Rooms.FindAll(room => room.Type != RoomType.Branch).Count, $"main path rooms (seed {seed})");
        }
    }

    [Test]
    public void GridPath_RoomCountsMatchDifficulty(
        [Values] DungeonDifficulty difficulty,
        [ValueSource(nameof(Seeds))] int seed)
    {
        GridPathGenerator generator = ScriptableObject.CreateInstance<GridPathGenerator>();
        GridPathGenerator.DifficultyPreset preset = generator.GetPreset(difficulty);
        DungeonMap map = generator.Generate(seed, difficulty);

        Assert.AreEqual(1, map.Rooms.FindAll(room => room.Type == RoomType.Start).Count, "start rooms");
        Assert.AreEqual(1, map.Rooms.FindAll(room => room.Type == RoomType.Boss).Count, "boss rooms");
        Assert.AreEqual(preset.mainRooms, map.Rooms.FindAll(room => room.Type == RoomType.Normal).Count, "main rooms");
        List<DungeonRoom> branchRooms = map.Rooms.FindAll(room => room.Type == RoomType.Branch);
        List<int> branchIds = branchRooms.ConvertAll(room => room.BranchId).Distinct().ToList();

        Assert.That(branchIds.Count, Is.InRange(preset.minBranches, preset.maxBranches), "wrong path count");

        foreach (int id in branchIds)
        {
            int length = branchRooms.Count(room => room.BranchId == id);
            Assert.That(length, Is.InRange(preset.minBranchLength, preset.maxBranchLength), $"wrong path {id} length");
        }

        Assert.AreEqual(preset.mainRooms + 2 + branchRooms.Count, map.Rooms.Count, "total rooms");
    }

    // 보스 방에 가려면 마지막 메인 방을 지나야 한다.
    [Test]
    public void GridPath_BossRequiresLastMainRoom(
        [Values] DungeonDifficulty difficulty,
        [ValueSource(nameof(Seeds))] int seed)
    {
        GridPathGenerator generator =
            ScriptableObject.CreateInstance<GridPathGenerator>();

        DungeonMap map = generator.Generate(seed, difficulty);

        int lastIndex = generator.GetPreset(difficulty).mainRooms;

        DungeonRoom lastMainRoom = map.Rooms.Find(
            room => room.Type == RoomType.Normal &&
                    room.PathIndex == lastIndex
        );

        DungeonRoom bossRoom = map.Rooms.Find(
            room => room.Type == RoomType.Boss
        );

        Assert.IsNotNull(lastMainRoom);
        Assert.IsNotNull(bossRoom);

        SpawnPoint bossSpawn = map.SpawnPoints.Find(
            spawn => spawn.Type == SpawnType.Boss
        );

        Assert.IsTrue(bossRoom.Bounds.Contains(bossSpawn.Cell));

        Assert.IsFalse(
            IsReachable(
                map,
                map.StartPosition,
                bossSpawn.Cell,
                lastMainRoom.Bounds
            ),
            $"Boss can be reached without the last main room. Seed: {seed}"
        );
    }

    // 시작 방은 최소 2개의 출구를 가져야 한다.
    [Test]
    public void GridPath_StartHasAtLeastTwoExits(
    [Values] DungeonDifficulty difficulty,
    [ValueSource(nameof(Seeds))] int seed)
    {
        GridPathGenerator generator =
            ScriptableObject.CreateInstance<GridPathGenerator>();

        DungeonMap map = generator.Generate(seed, difficulty);

        DungeonRoom start = map.Rooms.Find(
            room => room.Type == RoomType.Start
        );

        Assert.IsNotNull(start);

        HashSet<Vector2Int> exitDirections =
            new HashSet<Vector2Int>();

        foreach (Vector2Int cell in start.Bounds.allPositionsWithin)
        {
            if (!map.IsFloor(cell))
            {
                continue;
            }

            foreach (Vector2Int direction in DungeonMap.Directions4)
            {
                Vector2Int next = cell + direction;

                if (!start.Bounds.Contains(next) && map.IsFloor(next))
                {
                    exitDirections.Add(direction);
                }
            }
        }

        Assert.GreaterOrEqual(
            exitDirections.Count,
            2,
            $"Start room has only {exitDirections.Count} exits. Seed: {seed}"
        );

        // 첫 번째 갈래는 시작 방에서 직접 연결되어야 한다.
        DungeonRoom firstBranch = map.Rooms.Find(
            room => room.Type == RoomType.Branch && room.BranchId == 0
        );

        Assert.IsNotNull(firstBranch);

        Vector2Int startCell = new Vector2Int(
            start.Center.x / generator.CellSize,
            start.Center.y / generator.CellSize
        );

        Vector2Int branchCell = new Vector2Int(
            firstBranch.Center.x / generator.CellSize,
            firstBranch.Center.y / generator.CellSize
        );

        int distance = Mathf.Abs(startCell.x - branchCell.x)
                     + Mathf.Abs(startCell.y - branchCell.y);

        Assert.AreEqual(
            1,
            distance,
            $"First branch is not next to Start. Seed: {seed}"
        );
    }


    // 보스 방 주변에는 갈래 방이 생성되면 안 된다.
    [Test]
    public void GridPath_BranchesStayAwayFromBoss(
        [Values] DungeonDifficulty difficulty,
        [ValueSource(nameof(Seeds))] int seed)
    {
        GridPathGenerator generator =
            ScriptableObject.CreateInstance<GridPathGenerator>();

        DungeonMap map = generator.Generate(seed, difficulty);

        DungeonRoom boss = map.Rooms.Find(
            room => room.Type == RoomType.Boss
        );

        Assert.IsNotNull(boss);

        Vector2Int bossCell = new Vector2Int(
            boss.Center.x / generator.CellSize,
            boss.Center.y / generator.CellSize
        );

        foreach (DungeonRoom room in map.Rooms)
        {
            if (room.Type != RoomType.Branch)
            {
                continue;
            }

            Vector2Int branchCell = new Vector2Int(
                room.Center.x / generator.CellSize,
                room.Center.y / generator.CellSize
            );

            int distance = Mathf.Abs(bossCell.x - branchCell.x)
                         + Mathf.Abs(bossCell.y - branchCell.y);

            Assert.Greater(
                distance,
                1,
                $"Branch {room.BranchId} is too close to Boss. Seed: {seed}"
            );
        }
    }

    // 요구사항: 복도 길이 3칸 이하
    [Test]
    public void GridPath_CorridorsAreAtMostThreeTiles(
        [Values] DungeonDifficulty difficulty,
        [ValueSource(nameof(Seeds))] int seed)
    {
        DungeonMap map = ScriptableObject.CreateInstance<GridPathGenerator>().Generate(seed, difficulty);

        Assert.LessOrEqual(LongestCorridor(map), 3);
    }

    private static Vector2Int AnyFloor(DungeonMap map, RectInt rect)
    {
        foreach (Vector2Int cell in rect.allPositionsWithin)
        {
            if (map.IsFloor(cell))
                return cell;
        }

        return rect.min;
    }

    private static bool IsReachable(DungeonMap map, Vector2Int start, Vector2Int target, RectInt blocked)
    {
        return IsReachable(map, start, target, new List<RectInt> { blocked });
    }

    // blocked 사각형들을 지나지 않고 start에서 target까지 4방향 바닥으로 갈 수 있는지
    private static bool IsReachable(DungeonMap map, Vector2Int start, Vector2Int target, List<RectInt> blocked)
    {
        HashSet<Vector2Int> visited = new() { start };
        Queue<Vector2Int> queue = new();
        queue.Enqueue(start);

        while (queue.Count > 0)
        {
            Vector2Int current = queue.Dequeue();

            if (current == target)
                return true;

            foreach (Vector2Int direction in DungeonMap.Directions4)
            {
                Vector2Int next = current + direction;

                if (map.IsFloor(next) && !blocked.Exists(rect => rect.Contains(next)) && visited.Add(next))
                    queue.Enqueue(next);
            }
        }

        return false;
    }

    // 방 밖 바닥(복도)이 이어진 덩어리 중 가장 큰 것의 칸 수
    private static int LongestCorridor(DungeonMap map)
    {
        HashSet<Vector2Int> corridor = new();

        foreach (Vector2Int cell in map.CellsOf(CellType.Floor))
        {
            if (!map.Rooms.Exists(room => room.Bounds.Contains(cell)))
                corridor.Add(cell);
        }

        HashSet<Vector2Int> seen = new();
        int longest = 0;

        foreach (Vector2Int start in corridor)
        {
            if (!seen.Add(start))
                continue;

            int size = 0;
            Queue<Vector2Int> queue = new();
            queue.Enqueue(start);

            while (queue.Count > 0)
            {
                Vector2Int current = queue.Dequeue();
                size++;

                foreach (Vector2Int direction in DungeonMap.Directions4)
                {
                    Vector2Int next = current + direction;

                    if (corridor.Contains(next) && seen.Add(next))
                        queue.Enqueue(next);
                }
            }

            longest = Mathf.Max(longest, size);
        }

        return longest;
    }

    // 게임 이동 규칙(GridPathfinder)과 동일하게 4방향 기준으로 연결성을 검사한다.
    private static int CountReachable(DungeonMap map, Vector2Int start)
    {
        Vector2Int[] directions = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };
        HashSet<Vector2Int> visited = new() { start };
        Queue<Vector2Int> queue = new();
        queue.Enqueue(start);

        while (queue.Count > 0)
        {
            Vector2Int current = queue.Dequeue();

            foreach (Vector2Int direction in directions)
            {
                Vector2Int neighbor = current + direction;

                if (map.InBounds(neighbor) && map[neighbor] == CellType.Floor && visited.Add(neighbor))
                    queue.Enqueue(neighbor);
            }
        }

        return visited.Count;
    }
}
