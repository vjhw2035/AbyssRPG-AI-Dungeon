using System.Collections.Generic;
using UnityEngine;

// 격자 경로 생성기: 시작 방·보스 방을 격자 모서리에 먼저 정하고, 난이도별 개수의 일반 방으로 그 사이를 잇는다.
// - 맵을 cellSize 크기의 칸으로 나누고 한 칸에 방 하나 → 방끼리 겹치지 않는다
// - 시작 칸 → 보스 칸까지 정확히 (일반 방 수 + 1) 걸음인 경로를 무작위로 찾는다 → 경로 모양이 상황에 맞게 정해진다
// - 잘못된 길: 일반 방에서 갈라져 빈 칸으로 이어지다 막다른 곳에서 끝나는 갈래.
// - 연결되는 변 쪽으로 방을 칸 경계 바로 앞까지 늘리고 모든 방이 칸 중앙 띠를 덮게 한다.
// - 경로·갈래에서 이웃한 방끼리만 잇기 때문에 보스까지 지름길이 생기지 않는다
[CreateAssetMenu(menuName = "Dungeon/Generators/Grid Path", fileName = "GridPathGenerator")]
public class GridPathGenerator : DungeonGenerator
{
    [System.Serializable]
    public class DifficultyPreset
    {
        public DungeonDifficulty difficulty;
        [Tooltip("일반 방 수 (시작·보스 제외). 시작 방과 보스 방 사이에 거쳐야 하는 방 수")]
        [Min(1)] public int mainRooms;
        [Tooltip("격자 한 변의 칸 수. 맵 크기 = gridSize × cellSize")]
        [Min(2)] public int gridSize;

        [Tooltip("잘못된 길 수 (범위 안에서 무작위). 잘못된 길의 방은 총 방 수(일반 + 시작 + 보스)와 별도로 더해진다")]
        [Min(0)] public int minBranches;
        [Min(0)] public int maxBranches;
        [Tooltip("잘못된 길 하나의 방 수 (범위 안에서 무작위)")]
        [Min(1)] public int minBranchLength = 1;
        [Min(1)] public int maxBranchLength = 1;

        [Header("Loops")]
        [Min(0)] public int minLoops;
        [Min(0)] public int maxLoops;
    }

    private class Layout
    {
        public List<Vector2Int> Path;
        public readonly List<List<Vector2Int>> Branches = new();
        public readonly List<(Vector2Int a, Vector2Int b)> Edges = new();
        public bool Complete = true;
    }

    private const int SearchBudget = 200000;
    private const int LayoutAttempts = 100;
    private const int MinCorridor = 2;
    private const int MaxCorridor = 3;

    [Header("Difficulty")]
    [SerializeField]
    private DifficultyPreset[] presets =
    {
        new() { difficulty = DungeonDifficulty.Easy, mainRooms = 3, gridSize = 4,
                minBranches = 1, maxBranches = 1, minBranchLength = 1, maxBranchLength = 2 },
        new() { difficulty = DungeonDifficulty.Medium, mainRooms = 6, gridSize = 5,
                minBranches = 1, maxBranches = 2, minBranchLength = 2, maxBranchLength = 2 },
        new() { difficulty = DungeonDifficulty.Hard, mainRooms = 9, gridSize = 6,
                minBranches = 2, maxBranches = 2, minBranchLength = 2, maxBranchLength = 3 }
    };

    [Header("Layout")]
    [Tooltip("격자 한 칸의 크기(타일). 방은 칸 경계에서 1칸 이상 띄워 칸 안에 들어간다")]
    [SerializeField, Min(10)] private int cellSize = 14;
    [SerializeField, Range(1, 3)] private int corridorWidth = 1;

    [Header("Room Presets")]
    [SerializeField] private bool useRoomPresets = false;
    [SerializeField] private RoomPresetLibrary roomLibrary;
    [Tooltip("Stop generation if a room is missing or invalid for the required doors.")]
    [SerializeField] private bool requireRoomPresets;

    public int CellSize => cellSize;

    // 성능 측정용 통계 (읽기만, 생성 동작에는 영향 없음): 마지막 Generate에서 레이아웃을 몇 번 뽑았는지, 완성했는지
    public int LastLayoutAttempts { get; private set; }
    public bool LastLayoutComplete { get; private set; }

    public DifficultyPreset GetPreset(DungeonDifficulty difficulty)
    {
        foreach (DifficultyPreset preset in presets)
        {
            if (preset.difficulty == difficulty)
                return preset;
        }

        Debug.LogWarning($"{name}: no preset for {difficulty}. Using the first preset.");
        return presets[0];
    }

    protected override Vector2Int GetMapSize(DungeonDifficulty difficulty)
    {
        int size = GetPreset(difficulty).gridSize * cellSize;
        return new Vector2Int(size, size);
    }

    protected override void Build(DungeonMap map, System.Random rng, DungeonDifficulty difficulty)
    {
        DifficultyPreset preset = GetPreset(difficulty);
        Layout layout = null;
        LastLayoutAttempts = 0;

        // 잘못된 길을 다 못 놓는 경로 모양이면 경로부터 다시 뽑는다
        for (int attempt = 0; attempt < LayoutAttempts; attempt++)
        {
            LastLayoutAttempts = attempt + 1;
            Layout candidate = PlanLayout(preset, rng);

            if (candidate == null)
                continue;

            layout = candidate;

            if (layout.Complete)
                break;
        }

        LastLayoutComplete = layout != null && layout.Complete;

        if (layout == null)
        {
            Debug.LogWarning($"{name}: no main path for {preset.mainRooms} rooms in a {preset.gridSize}x{preset.gridSize} grid.");
            return;
        }

        if (!layout.Complete)
            Debug.LogWarning($"{name}: could not place every wrong path for {difficulty}. Placed {layout.Branches.Count}.");

        BuildRooms(map, layout, rng);
    }

    // ── 1. 칸 단위 배치 계획 ──────────────────────────────────────

    private Layout PlanLayout(DifficultyPreset preset, System.Random rng)
    {
        List<Vector2Int> path = FindMainPath(
            preset.gridSize,
            preset.mainRooms + 1,
            rng
        );

        if (path == null)
            return null;

        Layout layout = new Layout();
        layout.Path = path;

        HashSet<Vector2Int> occupied = new HashSet<Vector2Int>(path);
        HashSet<Vector2Int> usedMainRoots = new HashSet<Vector2Int>();

        Vector2Int boss = path[path.Count - 1];

        // 보스 방 주변에는 추가 방을 배치하지 않는다.
        foreach (Vector2Int direction in DungeonMap.Directions4)
            occupied.Add(boss + direction);

        // 메인 경로 연결
        for (int i = 0; i < path.Count - 1; i++)
            layout.Edges.Add((path[i], path[i + 1]));

        int branchCount = rng.Next(
            preset.minBranches,
            Mathf.Max(preset.minBranches, preset.maxBranches) + 1
        );

        int requiredMainBranches = Mathf.Min(
            preset.difficulty == DungeonDifficulty.Hard ? 2 : 1,
            Mathf.Max(0, branchCount - 1)
        );

        for (int i = 0; i < branchCount; i++)
        {
            int length = rng.Next(
                preset.minBranchLength,
                Mathf.Max(preset.minBranchLength, preset.maxBranchLength) + 1
            );

            List<Vector2Int> roots = new List<Vector2Int>();

            if (i == 0)
            {
                // 첫 번째 갈래는 시작 방에서 생성한다.
                roots.Add(path[0]);
            }
            else if (i <= requiredMainBranches)
            {
                // 서로 다른 메인 경로 방에서 필수 갈래를 만든다.
                for (int j = 1; j < path.Count - 1; j++)
                {
                    Vector2Int room = path[j];

                    if (!usedMainRoots.Contains(room))
                        roots.Add(room);
                }

                Shuffle(roots, rng);
            }
            else
            {
                List<Vector2Int> mainRoots = new List<Vector2Int>();
                List<Vector2Int> branchRoots = new List<Vector2Int>();

                // 메인 경로에서도 추가 갈래 생성 가능
                for (int j = 1; j < path.Count - 1; j++)
                    mainRoots.Add(path[j]);

                // 기존 갈래에서도 추가 갈래 생성 가능
                foreach (List<Vector2Int> existingBranch in layout.Branches)
                    branchRoots.AddRange(existingBranch);

                Shuffle(mainRoots, rng);
                Shuffle(branchRoots, rng);

                if (rng.Next(2) == 0)
                {
                    roots.AddRange(branchRoots);
                    roots.AddRange(mainRoots);
                }
                else
                {
                    roots.AddRange(mainRoots);
                    roots.AddRange(branchRoots);
                }
            }

            List<Vector2Int> branch = GrowBranch(
                roots,
                occupied,
                length,
                preset.gridSize,
                rng
            );

            if (branch == null)
            {
                // 필수 갈래가 없으면 전체 배치를 다시 시도한다.
                if (i <= requiredMainBranches)
                    return null;

                layout.Complete = false;
                continue;
            }

            // 필수 갈래가 연결된 메인 방을 기록한다.
            if (i > 0 && i <= requiredMainBranches)
                usedMainRoots.Add(branch[0]);

            for (int j = 0; j < branch.Count - 1; j++)
                layout.Edges.Add((branch[j], branch[j + 1]));

            branch.RemoveAt(0);

            occupied.UnionWith(branch);
            layout.Branches.Add(branch);
        }

        AddLoops(layout, preset, rng);
        return layout;
    }

    // 시작 칸은 무작위 모서리, 보스 칸은 다른 모서리(필요하면 한 칸 안쪽 칸들)
    private List<Vector2Int> FindMainPath(int gridSize, int steps, System.Random rng)
    {
        int last = gridSize - 1;
        List<Vector2Int> corners = new() { new(0, 0), new(last, 0), new(0, last), new(last, last) };
        Shuffle(corners, rng);

        foreach (Vector2Int start in corners)
        {
            foreach (Vector2Int boss in BossCandidates(start, corners, gridSize, rng))
            {
                int distance = Manhattan(start, boss);

                if (distance > steps || (steps - distance) % 2 != 0)
                    continue;

                List<Vector2Int> path = new() { start };
                HashSet<Vector2Int> visited = new() { start };
                int budget = SearchBudget;

                if (Search(start, boss, steps, gridSize, path, visited, rng, ref budget))
                    return path;
            }
        }

        return null;
    }

    private static List<Vector2Int> BossCandidates(Vector2Int start, List<Vector2Int> corners, int gridSize, System.Random rng)
    {
        List<Vector2Int> otherCorners = corners.FindAll(corner => corner != start);
        List<Vector2Int> inward = new();

        foreach (Vector2Int corner in otherCorners)
        {
            Vector2Int towardCenterX = new(corner.x == 0 ? 1 : gridSize - 2, corner.y);
            Vector2Int towardCenterY = new(corner.x, corner.y == 0 ? 1 : gridSize - 2);

            if (towardCenterX != start) inward.Add(towardCenterX);
            if (towardCenterY != start) inward.Add(towardCenterY);
        }

        Shuffle(otherCorners, rng);
        Shuffle(inward, rng);
        otherCorners.AddRange(inward);
        return otherCorners;
    }

    private static bool Search(
        Vector2Int current,
        Vector2Int boss,
        int stepsLeft,
        int gridSize,
        List<Vector2Int> path,
        HashSet<Vector2Int> visited,
        System.Random rng,
        ref int budget)
    {
        if (--budget < 0)
            return false;

        int distance = Manhattan(current, boss);

        if (distance > stepsLeft || (stepsLeft - distance) % 2 != 0)
            return false;

        if (stepsLeft == 0)
            return current == boss;

        foreach (Vector2Int next in ShuffledNeighbors(current, gridSize, rng))
        {
            if (visited.Contains(next) || (next == boss && stepsLeft != 1))
                continue;

            visited.Add(next);
            path.Add(next);

            if (Search(next, boss, stepsLeft - 1, gridSize, path, visited, rng, ref budget))
                return true;

            visited.Remove(next);
            path.RemoveAt(path.Count - 1);
        }

        return false;
    }

    private static List<Vector2Int> GrowBranch(
        List<Vector2Int> roots,
        HashSet<Vector2Int> occupied,
        int length,
        int gridSize,
        System.Random rng)
    {
        foreach (Vector2Int root in roots)
        {
            List<Vector2Int> branch = new List<Vector2Int>();
            branch.Add(root);

            int budget = SearchBudget;

            if (Extend(
                root,
                length,
                gridSize,
                occupied,
                branch,
                rng,
                ref budget))
            {
                return branch;
            }
        }

        return null;
    }

    private static void AddLoops(
        Layout layout,
        DifficultyPreset preset,
        System.Random rng)
    {
        HashSet<Vector2Int> allRooms =
            new HashSet<Vector2Int>(layout.Path);

        List<Vector2Int> branchRooms = new List<Vector2Int>();

        foreach (List<Vector2Int> branch in layout.Branches)
        {
            allRooms.UnionWith(branch);
            branchRooms.AddRange(branch);
        }

        Vector2Int start = layout.Path[0];
        Vector2Int boss = layout.Path[layout.Path.Count - 1];
        Vector2Int beforeBoss = layout.Path[layout.Path.Count - 2];

        List<(Vector2Int a, Vector2Int b)> candidates =
            new List<(Vector2Int a, Vector2Int b)>();

        foreach (Vector2Int room in branchRooms)
        {
            foreach (Vector2Int direction in DungeonMap.Directions4)
            {
                Vector2Int next = room + direction;

                if (!allRooms.Contains(next))
                    continue;

                // 시작 방과 보스 방의 연결 구조는 유지한다.
                if (next == start || next == boss || next == beforeBoss)
                    continue;

                if (HasEdge(layout.Edges, room, next))
                    continue;

                candidates.Add((room, next));
            }
        }

        Shuffle(candidates, rng);

        int target = rng.Next(
            preset.minLoops,
            Mathf.Max(preset.minLoops, preset.maxLoops) + 1
        );

        int created = 0;

        foreach ((Vector2Int a, Vector2Int b) in candidates)
        {
            if (created >= target)
                break;

            if (HasEdge(layout.Edges, a, b))
                continue;

            // 너무 작은 순환 경로는 만들지 않는다.
            if (GraphDistance(layout.Edges, a, b) < 3)
                continue;

            layout.Edges.Add((a, b));
            created++;
        }
    }

    private static bool HasEdge(
        List<(Vector2Int a, Vector2Int b)> edges,
        Vector2Int a,
        Vector2Int b)
    {
        foreach ((Vector2Int x, Vector2Int y) in edges)
        {
            if ((x == a && y == b) || (x == b && y == a))
                return true;
        }

        return false;
    }

    private static int GraphDistance(
        List<(Vector2Int a, Vector2Int b)> edges,
        Vector2Int start,
        Vector2Int target)
    {
        Queue<Vector2Int> queue = new Queue<Vector2Int>();
        Dictionary<Vector2Int, int> distances = new Dictionary<Vector2Int, int>();

        queue.Enqueue(start);
        distances[start] = 0;

        while (queue.Count > 0)
        {
            Vector2Int current = queue.Dequeue();

            if (current == target)
                return distances[current];

            foreach ((Vector2Int a, Vector2Int b) in edges)
            {
                Vector2Int next;

                if (a == current)
                    next = b;
                else if (b == current)
                    next = a;
                else
                    continue;

                if (distances.ContainsKey(next))
                    continue;

                distances[next] = distances[current] + 1;
                queue.Enqueue(next);
            }
        }

        return -1;
    }

    private static bool Extend(
        Vector2Int current,
        int remaining,
        int gridSize,
        HashSet<Vector2Int> occupied,
        List<Vector2Int> branch,
        System.Random rng,
        ref int budget)
    {
        if (--budget < 0)
            return false;

        if (remaining == 0)
            return true;

        foreach (Vector2Int next in ShuffledNeighbors(current, gridSize, rng))
        {
            if (occupied.Contains(next) || branch.Contains(next))
                continue;

            branch.Add(next);

            if (Extend(next, remaining - 1, gridSize, occupied, branch, rng, ref budget))
                return true;

            branch.RemoveAt(branch.Count - 1);
        }

        return false;
    }

    // ── 2. Build room geometry and corridors ─────────────────────────

    private void BuildRooms(DungeonMap map, Layout layout, System.Random rng)
    {
        // Preserve the existing margin planning for procedural-only rooms.
        Dictionary<(Vector2Int cell, Vector2Int side), int> margins = new();
        foreach ((Vector2Int a, Vector2Int b) in layout.Edges)
        {
            int corridor = rng.Next(MinCorridor, MaxCorridor + 1);
            int marginA = corridor == MinCorridor ? 1 : rng.Next(1, corridor);
            margins[(a, b - a)] = marginA;
            margins[(b, a - b)] = corridor - marginA;
        }

        Dictionary<Vector2Int, DungeonRoom> rooms = new();

        for (int i = 0; i < layout.Path.Count; i++)
        {
            Vector2Int cell = layout.Path[i];
            RoomType type = i == 0 ? RoomType.Start :
                i == layout.Path.Count - 1 ? RoomType.Boss : RoomType.Normal;

            DungeonRoom room = CreateRoomWithPreset(map, cell, type, layout, margins, rng);
            room.PathIndex = i;
            rooms[cell] = room;
        }

        for (int id = 0; id < layout.Branches.Count; id++)
        {
            foreach (Vector2Int cell in layout.Branches[id])
            {
                DungeonRoom room = CreateRoomWithPreset(map, cell, RoomType.Branch, layout, margins, rng);
                room.BranchId = id;
                rooms[cell] = room;
            }
        }

        foreach ((Vector2Int a, Vector2Int b) in layout.Edges)
        {
            // The old corridor algorithm is retained unchanged when neither
            // endpoint uses a hand-painted preset.
            if (!IsPresetRoom(map, rooms[a]) && !IsPresetRoom(map, rooms[b]))
            {
                DungeonCorridors.Carve(
                    map,
                    DungeonCorridors.Plan(rooms[a], rooms[b], corridorWidth, rng),
                    corridorWidth);
            }
            else
            {
                CarvePresetCorridor(map, a, b, rooms[a], rooms[b]);
            }
        }
    }

    private RoomPreset SelectRoomPreset(Vector2Int cell, RoomType roomType,
        Layout layout, System.Random rng)
    {
        if (!useRoomPresets || roomLibrary == null)
            return null;

        bool up = false;
        bool down = false;
        bool left = false;
        bool right = false;

        foreach ((Vector2Int a, Vector2Int b) in layout.Edges)
        {
            Vector2Int direction;
            if (a == cell) direction = b - a;
            else if (b == cell) direction = a - b;
            else continue;

            if (direction == Vector2Int.up) up = true;
            else if (direction == Vector2Int.down) down = true;
            else if (direction == Vector2Int.left) left = true;
            else if (direction == Vector2Int.right) right = true;
        }

        // One tile of free margin on every side for external corridors/walls.
        int maxRoomSize = cellSize - 2;
        return roomLibrary.GetRandomRoom(roomType, up, down, left, right,
            maxRoomSize, rng);
    }

    private DungeonRoom CreateRoomWithPreset(
        DungeonMap map,
        Vector2Int cell,
        RoomType type,
        Layout layout,
        Dictionary<(Vector2Int cell, Vector2Int side), int> margins,
        System.Random rng)
    {
        RoomPreset preset = SelectRoomPreset(cell, type, layout, rng);
        if (preset == null || preset.data == null || preset.floor == null ||
            preset.walls == null)
        {
            if (requireRoomPresets)
                throw new System.InvalidOperationException(
                    $"{name}: no valid {type} preset for grid slot {cell} (maximum size {cellSize - 2}). Check its doors, library and props.");
            return CreateRoom(map, cell, type, margins, rng);
        }

        Vector2Int size = preset.data.roomSize;
        int cellX = cell.x * cellSize;
        int cellY = cell.y * cellSize;

        // Fixed bounds: never extend or resize the painted prefab room.
        int minX = cellX + (cellSize - size.x) / 2;
        int minY = cellY + (cellSize - size.y) / 2;
        RectInt bounds = new RectInt(minX, minY, size.x, size.y);
        DungeonRoom room = new DungeonRoom(bounds) { Type = type };

        Vector3Int sourceOrigin = preset.SourceOrigin;
        Vector3Int offset = new Vector3Int(
            minX - sourceOrigin.x, minY - sourceOrigin.y, 0);

        // The logic map has exactly the walkable and blocked cells authored in
        // the prefab. Obstacles become Pillar (blocked by movement/pathfinding).
        for (int y = 0; y < size.y; y++)
        {
            for (int x = 0; x < size.x; x++)
            {
                Vector3Int source = sourceOrigin + new Vector3Int(x, y, 0);
                Vector2Int target = new Vector2Int(minX + x, minY + y);

                if (preset.walls.HasTile(source))
                    map[target] = CellType.Pillar;
                else if (preset.floor.HasTile(source))
                    map[target] = CellType.Floor;
                else
                    map[target] = CellType.Empty;
            }
        }

        // Props are rendered on their own layer, but must affect the logical map
        // BEFORE DungeonPopulator chooses any spawn positions.
        HashSet<Vector3Int> movement = new HashSet<Vector3Int>();
        HashSet<Vector3Int> vision = new HashSet<Vector3Int>();
        PropRules.ReadRoom(preset, movement, vision, out _);
        foreach (Vector3Int local in movement)
            map.AddPropBlocking((Vector2Int)(local + offset), true, false);
        foreach (Vector3Int local in vision)
            map.AddPropBlocking((Vector2Int)(local + offset), false, true);

        // OpaqueProps: plain painted Tiles, 1 tile = 1 occupied cell.
        // Record before DungeonPopulator so nothing spawns inside these obstacles.
        if (preset.opaqueProps != null)
        {
            foreach (Vector3Int local in preset.opaqueProps.cellBounds.allPositionsWithin)
            {
                if (preset.opaqueProps.HasTile(local))
                    map.AddPropBlocking((Vector2Int)(local + offset), true, true);
            }
        }

        map.Rooms.Add(room);
        map.PresetRooms.Add(new RoomPresetPlacement(room, preset, offset));
        return room;
    }

    private static bool IsPresetRoom(DungeonMap map, DungeonRoom room)
    {
        foreach (RoomPresetPlacement placement in map.PresetRooms)
            if (placement.Room == room) return true;
        return false;
    }

    private static RoomPresetPlacement FindPlacement(DungeonMap map, DungeonRoom room)
    {
        foreach (RoomPresetPlacement placement in map.PresetRooms)
            if (placement.Room == room) return placement;
        return null;
    }

    private static Vector2Int GetConnectionCell(DungeonMap map,
        DungeonRoom room, Vector2Int side, Vector2Int preferred)
    {
        RoomPresetPlacement placement = FindPlacement(map, room);
        if (placement != null &&
            placement.Preset.TryGetDoorCell(side, out Vector3Int source))
        {
            return (Vector2Int)(source + placement.Offset);
        }

        // Procedural room: attach at its appropriate boundary, near the
        // opposite door (so a mixed preset/procedural connection also works).
        RectInt b = room.Bounds;
        if (side == Vector2Int.left)
            return new Vector2Int(b.xMin, Mathf.Clamp(preferred.y, b.yMin, b.yMax - 1));
        if (side == Vector2Int.right)
            return new Vector2Int(b.xMax - 1, Mathf.Clamp(preferred.y, b.yMin, b.yMax - 1));
        if (side == Vector2Int.down)
            return new Vector2Int(Mathf.Clamp(preferred.x, b.xMin, b.xMax - 1), b.yMin);
        return new Vector2Int(Mathf.Clamp(preferred.x, b.xMin, b.xMax - 1), b.yMax - 1);
    }

    private static void AddStraight(List<Vector2Int> path, Vector2Int from, Vector2Int to)
    {
        Vector2Int delta = to - from;
        if (delta.x != 0 && delta.y != 0)
            throw new System.ArgumentException("Corridor segment must be axis-aligned.");

        Vector2Int step = new Vector2Int(
            System.Math.Sign(delta.x), System.Math.Sign(delta.y));
        Vector2Int current = from;
        while (true)
        {
            if (path.Count == 0 || path[path.Count - 1] != current)
                path.Add(current);
            if (current == to) break;
            current += step;
        }
    }

    // Connect two real doorway cells through the gap between grid slots.
    // Bends are OUTSIDE the preserved prefab rectangle (no stretched floor).
    private void CarvePresetCorridor(DungeonMap map, Vector2Int cellA, Vector2Int cellB,
        DungeonRoom roomA, DungeonRoom roomB)
    {
        Vector2Int direction = cellB - cellA;
        Vector2Int targetHint = roomB.Center;
        Vector2Int sourceHint = roomA.Center;

        // Read the authored socket first, then use it to align the procedural end.
        Vector2Int start = GetConnectionCell(map, roomA, direction, targetHint);
        Vector2Int end = GetConnectionCell(map, roomB, -direction, start);
        if (!IsPresetRoom(map, roomA))
            start = GetConnectionCell(map, roomA, direction, end);

        List<Vector2Int> path = new List<Vector2Int>();
        if (direction.x != 0)
        {
            int bendX = (start.x + end.x) / 2;
            Vector2Int firstBend = new Vector2Int(bendX, start.y);
            Vector2Int secondBend = new Vector2Int(bendX, end.y);
            AddStraight(path, start, firstBend);
            AddStraight(path, firstBend, secondBend);
            AddStraight(path, secondBend, end);
        }
        else
        {
            int bendY = (start.y + end.y) / 2;
            Vector2Int firstBend = new Vector2Int(start.x, bendY);
            Vector2Int secondBend = new Vector2Int(end.x, bendY);
            AddStraight(path, start, firstBend);
            AddStraight(path, firstBend, secondBend);
            AddStraight(path, secondBend, end);
        }

        // Do not carve through a room's painted obstacles, even when width > 1.
        int width = corridorWidth;
        int offset = (width - 1) / 2;
        foreach (Vector2Int center in path)
        {
            for (int dx = 0; dx < width; dx++)
            {
                for (int dy = 0; dy < width; dy++)
                {
                    Vector2Int cell = center + new Vector2Int(dx - offset, dy - offset);
                    if (!map.IsInterior(cell)) continue;

                    bool inPreset = false;
                    foreach (RoomPresetPlacement placement in map.PresetRooms)
                    {
                        if (placement.Room.Bounds.Contains(cell))
                        {
                            inPreset = true;
                            break;
                        }
                    }
                    if (!inPreset)
                        map[cell] = CellType.Floor;
                }
            }
        }
    }

    // Original geometry for normal (non-preset) rooms.
    private DungeonRoom CreateRoom(
        DungeonMap map,
        Vector2Int cell,
        RoomType type,
        Dictionary<(Vector2Int cell, Vector2Int side), int> margins,
        System.Random rng)
    {
        int half = cellSize / 2;

        (int min, int max) size = type switch
        {
            RoomType.Start => (half - 1, half + 1),
            RoomType.Boss => (cellSize - 4, cellSize - 2),
            _ => (half, cellSize - 3)
        };

        (int x, int width) = PlaceAxis(cell.x * cellSize, Margin(margins, cell, Vector2Int.left), Margin(margins, cell, Vector2Int.right), size, rng);
        (int y, int height) = PlaceAxis(cell.y * cellSize, Margin(margins, cell, Vector2Int.down), Margin(margins, cell, Vector2Int.up), size, rng);

        DungeonRoom room = new(new RectInt(x, y, width, height)) { Type = type };

        map.Fill(room.Bounds, CellType.Floor);
        map.Rooms.Add(room);

        return room;
    }

    private static int? Margin(Dictionary<(Vector2Int cell, Vector2Int side), int> margins, Vector2Int cell, Vector2Int side)
    {
        return margins.TryGetValue((cell, side), out int margin) ? margin : null;
    }

    // 한 축의 방 시작 좌표와 길이. 연결된 쪽 끝은 칸 경계에서 정해진 margin만큼 떨어뜨리고,
    // 모든 방이 칸 중앙 띠(복도 폭)를 덮게 해서 이웃 방과 항상 일직선으로 마주 보게 한다.
    private (int start, int length) PlaceAxis(int cellStart, int? lowMargin, int? highMargin, (int min, int max) size, System.Random rng)
    {
        int cellEnd = cellStart + cellSize;
        int coreLow = cellStart + (cellSize - corridorWidth) / 2;
        int coreHigh = coreLow + corridorWidth;
        int length = rng.Next(size.min, size.max + 1);

        if (lowMargin.HasValue && highMargin.HasValue)
            return (cellStart + lowMargin.Value, cellSize - lowMargin.Value - highMargin.Value);

        if (lowMargin.HasValue)
        {
            int start = cellStart + lowMargin.Value;
            int end = Mathf.Clamp(start + length, coreHigh, cellEnd - 1);
            return (start, end - start);
        }

        if (highMargin.HasValue)
        {
            int end = cellEnd - highMargin.Value;
            int start = Mathf.Clamp(end - length, cellStart + 1, coreLow);
            return (start, end - start);
        }

        length = Mathf.Clamp(length, corridorWidth, cellSize - 2);
        int minStart = Mathf.Max(cellStart + 1, coreHigh - length);
        int maxStart = Mathf.Min(cellEnd - 1 - length, coreLow);
        return (rng.Next(minStart, maxStart + 1), length);
    }

    // ── 공용 ──────────────────────────────────────────────────

    private static List<Vector2Int> ShuffledNeighbors(Vector2Int cell, int gridSize, System.Random rng)
    {
        List<Vector2Int> neighbors = new();

        foreach (Vector2Int direction in DungeonMap.Directions4)
        {
            Vector2Int next = cell + direction;

            if (next.x >= 0 && next.y >= 0 && next.x < gridSize && next.y < gridSize)
                neighbors.Add(next);
        }

        Shuffle(neighbors, rng);
        return neighbors;
    }

    private static int Manhattan(Vector2Int a, Vector2Int b)
    {
        return Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y);
    }

    private static void Shuffle<T>(List<T> list, System.Random rng)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
