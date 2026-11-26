using UnityEngine;
using UnityEngine.Tilemaps;

// 맵 크기의 1차원 배열로 만든 칸 거리장. 배열은 한 번 만들어 재사용하고(스탬프 방식이라 비우지 않음), 할당이 없다.
//   walkable: DungeonCellRules.IsWalkable 결과를 맵마다 한 번 캐시한다
//            (floor/walls 인스턴스, floor.cellBounds, DungeonCellRules.Version이 바뀌면 다시 만든다)
//   BuildFrom: 적을 무시하는 BFS (목표에서 시작, stopAt에 닿으면 멈출 수 있음)
//   BuildWithin: 반경 제한 BFS (소음·알림 범위)
//   BuildDetour: 적을 피하는 BFS (자기 칸에서 시작, 최단 첫 칸 후보를 비트로 모음)
//   HasFreeDescent: 거리장을 따라 1씩 줄어드는 길에 다른 적이 없는지 (메모)
public sealed class GridDistanceField
{
    private static readonly Vector3Int[] Directions =
    {
        Vector3Int.up, Vector3Int.down, Vector3Int.left, Vector3Int.right
    };

    // 쓰고 있는 바닥·벽 Tilemap에 타일이 바뀌면 오른다 (게임 중 문·출구, 테스트의 벽 추가 등)
    private static readonly System.Collections.Generic.List<Tilemap> WatchedTilemaps = new();
    private static int tileVersion;

    static GridDistanceField()
    {
        Tilemap.tilemapTileChanged += OnTilemapChanged;
    }

    private static void OnTilemapChanged(Tilemap tilemap, Tilemap.SyncTile[] tiles)
    {
        for (int i = 0; i < WatchedTilemaps.Count; i++)
        {
            if (ReferenceEquals(WatchedTilemaps[i], tilemap))
            {
                tileVersion++;
                return;
            }
        }
    }

    private static void Watch(Tilemap tilemap)
    {
        WatchedTilemaps.RemoveAll(watched => watched == null);
        if (!WatchedTilemaps.Contains(tilemap))
            WatchedTilemaps.Add(tilemap);
    }

    private Tilemap floor;
    private Tilemap walls;
    private BoundsInt bounds;
    private int rulesVersion = int.MinValue;
    private int seenTileVersion = int.MinValue;
    private int minX;
    private int minY;
    private int width;
    private int height;

    private bool[] walkable = new bool[0];
    private int[] distance = new int[0];
    private int[] stamp = new int[0];
    private int[] queue = new int[0];
    private byte[] firstStepMask = new byte[0];
    private int[] descentStamp = new int[0];
    private bool[] descentGood = new bool[0];
    private int currentStamp;
    private int currentDescent;

    // walkable 캐시를 다시 만들 때마다 오른다 (공유 거리장이 다시 계산할지 판단)
    public int Generation { get; private set; }

    // 이번 맵에 맞춘다. floor나 walls가 없으면 false.
    public bool Prepare(Tilemap newFloor, Tilemap newWalls)
    {
        if (newFloor == null || newWalls == null)
            return false;

        BoundsInt newBounds = newFloor.cellBounds;
        if (ReferenceEquals(newFloor, floor) && ReferenceEquals(newWalls, walls) &&
            rulesVersion == DungeonCellRules.Version && newBounds == bounds && seenTileVersion == tileVersion)
            return true;

        if (!ReferenceEquals(newFloor, floor) || !ReferenceEquals(newWalls, walls))
        {
            Watch(newFloor);
            Watch(newWalls);
        }

        floor = newFloor;
        walls = newWalls;
        bounds = newBounds;
        rulesVersion = DungeonCellRules.Version;
        seenTileVersion = tileVersion;

        // 바닥 범위 바깥 한 칸까지 담는다 (범위 밖은 걸을 수 없는 칸)
        minX = newBounds.xMin - 1;
        minY = newBounds.yMin - 1;
        width = newBounds.size.x + 2;
        height = newBounds.size.y + 2;
        int size = width * height;

        if (walkable.Length < size)
        {
            walkable = new bool[size];
            distance = new int[size];
            stamp = new int[size];
            queue = new int[size];
            firstStepMask = new byte[size];
            descentStamp = new int[size];
            descentGood = new bool[size];
            currentStamp = 0;
            currentDescent = 0;
        }

        for (int i = 0; i < size; i++)
            walkable[i] = DungeonCellRules.IsWalkable(CellOf(i), floor, walls);

        Generation++;
        return true;
    }

    public int IndexOf(Vector3Int cell)
    {
        int x = cell.x - minX;
        int y = cell.y - minY;

        if (cell.z != 0 || x < 0 || y < 0 || x >= width || y >= height)
            return -1;

        return y * width + x;
    }

    private Vector3Int CellOf(int index)
    {
        return new Vector3Int(minX + index % width, minY + index / width, 0);
    }

    public bool IsWalkable(Vector3Int cell)
    {
        int index = IndexOf(cell);
        return index >= 0 && walkable[index];
    }

    // 이번 BFS에서 닿지 않은 칸이면 -1
    public int Distance(Vector3Int cell)
    {
        int index = IndexOf(cell);
        return index >= 0 && stamp[index] == currentStamp ? distance[index] : -1;
    }

    // 적을 무시하는 BFS. 목표 칸은 걸을 수 없어도 시작점이 된다(기존 구현과 같음).
    // stopAtCell이 있으면 그 칸에 거리가 정해지는 순간 멈춘다(그 칸보다 가까운 칸은 모두 정해져 있다).
    public void BuildFrom(Vector3Int target, bool useStop, Vector3Int stopAtCell)
    {
        PerfCounters.Count(PerfCounter.FieldBuild);
        NextStamp();

        int start = IndexOf(target);
        if (start < 0)
            return;

        int stop = useStop ? IndexOf(stopAtCell) : -1;
        int head = 0;
        int tail = 0;
        Mark(start, 0);
        queue[tail++] = start;

        while (head < tail && (stop < 0 || stamp[stop] != currentStamp))
        {
            int index = queue[head++];
            Vector3Int cell = CellOf(index);
            int next = distance[index] + 1;

            for (int k = 0; k < Directions.Length; k++)
            {
                int neighbor = IndexOf(cell + Directions[k]);
                if (neighbor < 0 || stamp[neighbor] == currentStamp || !walkable[neighbor])
                    continue;

                Mark(neighbor, next);
                queue[tail++] = neighbor;
            }
        }
    }

    // origin에서 radius칸 안에 걸어서 닿는 칸 (origin은 걸을 수 없어도 포함)
    public void BuildWithin(Vector3Int origin, int radius)
    {
        NextStamp();

        int start = IndexOf(origin);
        if (start < 0)
            return;

        int head = 0;
        int tail = 0;
        Mark(start, 0);
        queue[tail++] = start;

        while (head < tail)
        {
            int index = queue[head++];
            if (distance[index] >= radius)
                continue;

            Vector3Int cell = CellOf(index);
            for (int k = 0; k < Directions.Length; k++)
            {
                int neighbor = IndexOf(cell + Directions[k]);
                if (neighbor < 0 || stamp[neighbor] == currentStamp || !walkable[neighbor])
                    continue;

                Mark(neighbor, distance[index] + 1);
                queue[tail++] = neighbor;
            }
        }
    }

    // 적을 피하는 BFS: self 칸에서 시작해 target까지 maxDepth칸 안에서 찾는다.
    // 다른 적이 선 칸은 막힘, target 칸은 적이 있어도 통과 (GridPathfinder.FindPath와 같은 규칙).
    // 찾으면 최단 길이와, 최단 경로의 첫 칸이 될 수 있는 방향들(비트 0~3 = 상하좌우)을 돌려준다.
    public bool BuildDetour(EnemyController self, Vector3Int target, int maxDepth, out int length, out int firstMask)
    {
        NextStamp();
        length = -1;
        firstMask = 0;

        int start = IndexOf(self.CurrentCell);
        int goal = IndexOf(target);
        if (start < 0 || goal < 0)
            return false;

        int head = 0;
        int tail = 0;
        Mark(start, 0);
        firstStepMask[start] = 0;
        queue[tail++] = start;

        while (head < tail)
        {
            int index = queue[head++];
            int depth = distance[index];

            if (index == goal)
            {
                length = depth;
                firstMask = firstStepMask[index];
                return true;
            }

            if (depth >= maxDepth)
                continue;

            Vector3Int cell = CellOf(index);
            for (int k = 0; k < Directions.Length; k++)
            {
                Vector3Int nextCell = cell + Directions[k];
                int neighbor = IndexOf(nextCell);
                if (neighbor < 0 || !walkable[neighbor])
                    continue;

                byte mask = depth == 0 ? (byte)(1 << k) : firstStepMask[index];

                if (stamp[neighbor] == currentStamp)
                {
                    // 같은 거리로 또 닿으면 첫 칸 후보를 합친다 (부모 층이 다 끝난 뒤에 꺼내므로 빠짐없이 모인다)
                    if (distance[neighbor] == depth + 1)
                        firstStepMask[neighbor] |= mask;
                    continue;
                }

                if (nextCell != target && IsBlockedByOther(nextCell, self))
                    continue;

                Mark(neighbor, depth + 1);
                firstStepMask[neighbor] = mask;
                queue[tail++] = neighbor;
            }
        }

        return false;
    }

    // ── 막히지 않은 내리막 확인 ──────────────────────────────

    // 한 번의 TryGetStep 동안만 메모를 쓴다 (적 위치가 바뀌면 결과가 달라지므로)
    public void BeginDescentQuery()
    {
        currentDescent++;
    }

    // cell에서 거리장을 따라 1씩 줄어드는 칸만 밟아 target까지 다른 적 없이 갈 수 있는지.
    // 이런 길이 있으면, 적을 피하는 최단 경로 길이가 적 무시 거리와 같다.
    public bool HasFreeDescent(Vector3Int cell, EnemyController self, Vector3Int target)
    {
        int index = IndexOf(cell);
        return index >= 0 && stamp[index] == currentStamp && Descend(index, self, target);
    }

    private bool Descend(int index, EnemyController self, Vector3Int target)
    {
        int here = distance[index];
        if (here == 0)
            return true;

        if (descentStamp[index] == currentDescent)
            return descentGood[index];

        descentStamp[index] = currentDescent;
        descentGood[index] = false;

        Vector3Int cell = CellOf(index);
        for (int k = 0; k < Directions.Length; k++)
        {
            Vector3Int nextCell = cell + Directions[k];
            int neighbor = IndexOf(nextCell);
            if (neighbor < 0 || stamp[neighbor] != currentStamp || distance[neighbor] != here - 1)
                continue;

            if (nextCell != target && IsBlockedByOther(nextCell, self))
                continue;

            if (Descend(neighbor, self, target))
            {
                descentGood[index] = true;
                return true;
            }
        }

        return false;
    }

    public static bool IsBlockedByOther(Vector3Int cell, EnemyController self)
    {
        EnemyController occupant = EnemyController.GetEnemyAtCell(cell);
        return occupant != null && occupant != self;
    }

    private void NextStamp()
    {
        currentStamp++;
    }

    private void Mark(int index, int value)
    {
        stamp[index] = currentStamp;
        distance[index] = value;
    }
}
