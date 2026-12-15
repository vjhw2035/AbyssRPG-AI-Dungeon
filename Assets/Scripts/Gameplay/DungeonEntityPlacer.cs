using System.Collections.Generic;
using UnityEngine;

// DungeonBuilder generates the map in Awake, this component spawns entities in Start.
public class DungeonEntityPlacer : MonoBehaviour
{
    [SerializeField] private DungeonBuilder dungeonBuilder;
    [SerializeField] private EntitySpawner entitySpawner;

    [Header("Enemies")]
    [Tooltip("이 층에 나올 종족. 선택한 종족만 생성된다 (보스도 이 종족)")]
    [SerializeField] private EnemyFaction faction = EnemyFaction.Skeleton;
    [Tooltip("비워 두지 않으면 방마다 이 중 한 종족을 골라 그 종족만 한 무리로 놓는다 (예: 리자드 방, 드래곤 방)")]
    [SerializeField] private EnemyFaction[] roomFactions = System.Array.Empty<EnemyFaction>();
    [Tooltip("고블린은 방마다 한 무리로 나온다. 무리의 최소 마릿수")]
    [SerializeField, Min(1)] private int minPackSize = 3;
    [Tooltip("무리의 최대 마릿수")]
    [SerializeField, Min(1)] private int maxPackSize = 5;

    [Tooltip("Goblin packs: reserve this many cells between their anchor and the room edge. Zero keeps the original placement.")]
    [SerializeField, Min(0)] private int packEdgeMargin;
    [Tooltip("0이면 무리를 한곳에 뭉쳐 놓는다. 1 이상이면 방 구석구석으로 서로 멀리(최소 이 칸 수) 흩어 놓는다 (4층)")]
    [SerializeField, Min(0)] private int spreadSpacing;

    [Tooltip("끄면 보스 방에 보스를 놓지 않는다 (4층처럼 보스방을 따로 관리하는 층)")]
    [SerializeField] private bool spawnBoss = true;

    [Header("Boss Escort")]
    [Tooltip("고블린 층 보스 주변에 같이 놓는 호위 수 (보스와 한 무리)")]
    [SerializeField, Min(0)] private int bossEscortCount = 4;

    [Header("Floor exit")]
    [Tooltip("Optional inactive scene portal. Opens where the boss died.")]
    [SerializeField] private ScenePortal nextFloorPortal;
    [Tooltip("보스를 쓰러뜨려 포탈이 열릴 때 보여 줄 알림")]
    [SerializeField] private string portalOpenedMessage = "The passage to Floor 2 is open.";

    private bool bossDefeated;
    private Vector3Int bossSpawnCell;
    private EnemyController bossEnemy;

    // 무리로 놓는 층: 고블린 층, 또는 방마다 종족을 고르는 층
    private bool UsesPacks => faction == EnemyFaction.Goblin || roomFactions.Length > 0;

    private void Start()
    {
        if (dungeonBuilder == null || entitySpawner == null)
        {
            Debug.LogError("DungeonEntityPlacer: assign DungeonBuilder and EntitySpawner.");
            return;
        }

        DungeonMap map = dungeonBuilder.CurrentMap;
        if (map == null)
        {
            Debug.LogError("Dungeon is not generated. Enable Generate On Awake on DungeonBuilder.");
            return;
        }

        if (entitySpawner.SpawnPlayer(dungeonBuilder.StartCell) == null)
            return;

        int enemyCount = 0;
        int bossCount = 0;

        foreach (SpawnPoint spawn in map.SpawnPoints)
        {
            Vector3Int cell = (Vector3Int)spawn.Cell;
            if (!IsWalkable(cell))
            {
                Debug.LogWarning($"Spawn skipped at {cell}: not walkable.");
                continue;
            }

            if (EnemyController.GetEnemyAtCell(cell) != null || cell == dungeonBuilder.StartCell)
                continue;

            if (spawn.Type == SpawnType.Boss)
            {
                if (bossCount != 0 || !spawnBoss)
                    continue;

                EnemyController boss = entitySpawner.SpawnBoss(faction, cell);
                if (boss != null)
                {
                    bossCount++;
                    bossSpawnCell = cell;
                    bossEnemy = boss;
                    UnitStats bossStats = boss.GetComponent<UnitStats>();
                    if (bossStats != null)
                        bossStats.Died += OnBossDied;

                    enemyCount += SpawnBossEscort(boss, cell, map);
                }
                continue;
            }

            if (!UsesPacks && entitySpawner.SpawnRandomEnemy(faction, cell) != null)
                enemyCount++;
        }

        if (UsesPacks)
            enemyCount += SpawnPacks(map);

        Debug.Log($"Dungeon entities: {faction} enemies={enemyCount}, boss={bossCount}");
    }

    // 일반 방마다 스폰 지점 하나를 중심으로 무리를 붙여서 배치한다
    private int SpawnPacks(DungeonMap map)
    {
        int count = 0;

        foreach (DungeonRoom room in map.Rooms)
        {
            if (room.Type != RoomType.Normal && room.Type != RoomType.Branch)
                continue;

            for (int i = 0; i < map.SpawnPoints.Count; i++)
            {
                SpawnPoint spawn = map.SpawnPoints[i];
                if (spawn.Type == SpawnType.Enemy && room.Bounds.Contains(spawn.Cell))
                {
                    Vector3Int anchor = (Vector3Int)spawn.Cell;
                    if (packEdgeMargin > 0 && !TryFindOpenAnchor(map, room.Bounds, spawn.Cell, out anchor))
                    {
                        Debug.LogWarning($"No open goblin pack position in {room.Bounds}. Check the prop layout.", this);
                        break;
                    }
                    // Trap placement runs in Update and reserves the 3x3 area around this point.
                    // Publish the final anchor after moving a 3-5 member pack away from a doorway.
                    if ((Vector2Int)anchor != spawn.Cell)
                        map.SpawnPoints[i] = new SpawnPoint((Vector2Int)anchor, SpawnType.Enemy);
                    count += SpawnPack(anchor, room.Bounds, RoomFaction());
                    break;
                }
            }
        }

        return count;
    }

    // Retain the seeded spawn as a preference. A complete 3x3 patch fits the
    // existing 3-5 member pack without putting its first members in a doorway.
    private bool TryFindOpenAnchor(DungeonMap map, RectInt room, Vector2Int preferred, out Vector3Int anchor)
    {
        anchor = default;
        int bestDistance = int.MaxValue;
        foreach (Vector2Int cell in room.allPositionsWithin)
        {
            if (cell.x < room.xMin + packEdgeMargin || cell.x >= room.xMax - packEdgeMargin ||
                cell.y < room.yMin + packEdgeMargin || cell.y >= room.yMax - packEdgeMargin)
                continue;
            int distance = (cell - preferred).sqrMagnitude;
            if (distance >= bestDistance || !map.IsFloor(cell))
                continue;
            bool clear = true;
            // Both authored prop footprints and live wall changes count.
            for (int dy = -1; dy <= 1 && clear; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    Vector2Int candidate = cell + new Vector2Int(dx, dy);
                    Vector3Int tile = (Vector3Int)candidate;
                    if (!map.IsFloor(candidate) || !IsWalkable(tile) ||
                        tile == dungeonBuilder.StartCell || EnemyController.GetEnemyAtCell(tile) != null)
                    {
                        clear = false;
                        break;
                    }
                }
            if (!clear) continue;
            anchor = (Vector3Int)cell;
            bestDistance = distance;
            if (distance == 0) break;
        }
        return bestDistance != int.MaxValue;
    }

    // 방 하나에 나올 종족 (방마다 따로 고른다)
    private EnemyFaction RoomFaction() =>
        roomFactions.Length > 0 ? roomFactions[Random.Range(0, roomFactions.Length)] : faction;

    private int SpawnPack(Vector3Int anchor, RectInt bounds, EnemyFaction packFaction)
    {
        int min = Mathf.Min(minPackSize, maxPackSize);
        int size = Random.Range(min, Mathf.Max(minPackSize, maxPackSize) + 1);
        EnemyPack pack = new();
        int count = 0;
        bool spread = spreadSpacing > 0;
        List<Vector3Int> cells = spread ? PresentationSpreadCells(anchor, bounds, size) : NearestFreeCells(anchor, bounds, size);

        foreach (Vector3Int cell in cells)
        {
            EnemyController enemy = entitySpawner.SpawnRandomEnemy(packFaction, cell);
            if (enemy == null)
                continue;

            // 흩어 놓는 층은 무리로 묶지 않는다 (하나가 발견해도 방 전체가 한꺼번에 몰려오지 않게)
            if (!spread)
                enemy.JoinPack(pack, anchor);
            count++;
        }

        return count;
    }

    // 방 안의 빈 칸 중에서 서로 최대한 멀리(구석 쪽으로), spreadSpacing칸 이상 떨어지게 count개를 고른다
    // Dungeon 3: compact independent monsters. Dungeon 4: two spatial clusters, without pack aggro.
    private List<Vector3Int> PresentationSpreadCells(Vector3Int anchor, RectInt bounds, int count)
    {
        string scene = gameObject.scene.name;
        if (scene != "DungeonFloor03_Golems" && scene != "DungeonFloor04_Desert") return SpreadCells(bounds, count);
        bool desert = scene == "DungeonFloor04_Desert";
        var connected = NearestFreeCells(anchor, bounds, bounds.width * bounds.height);
        var options = new List<Vector3Int>();
        foreach (var cell in connected)
            if (cell.x > bounds.xMin && cell.x < bounds.xMax-1 && cell.y > bounds.yMin && cell.y < bounds.yMax-1 && IsWalkable(cell)) options.Add(cell);
        if (options.Count < count) options = connected;
        var chosen = new List<Vector3Int>();
        if (options.Count == 0) return chosen;
        Vector3Int first = options[0];
        AddLocal(first, desert ? Mathf.Min(2,count) : count, options, chosen);
        if (chosen.Count < count)
        {
            // Keep both groups compact and maximize the closest member-to-member distance.
            List<Vector3Int> bestGroup = null;
            int bestGap = -1;
            foreach (var cell in options)
            {
                if (chosen.Contains(cell)) continue;
                var trial = new List<Vector3Int>(chosen);
                AddLocal(cell, count, options, trial);
                if (trial.Count != count) continue;
                int gap = int.MaxValue;
                for (int a = 0; a < chosen.Count; a++)
                    for (int b = chosen.Count; b < trial.Count; b++)
                        gap = Mathf.Min(gap, EnemyController.GridDistance(chosen[a], trial[b]));
                if (gap > bestGap)
                {
                    bestGap = gap;
                    bestGroup = trial;
                }
            }
            if (bestGroup != null) chosen = bestGroup;
            else AddLocal(first, count, options, chosen);
        }
        return chosen;
    }
    private static void AddLocal(Vector3Int center, int desired, List<Vector3Int> options, List<Vector3Int> chosen)
    {
        while (chosen.Count < desired)
        {
            bool found=false; Vector3Int best=default; float score=float.MaxValue;
            foreach (var cell in options)
            {
                if (chosen.Contains(cell)) continue;
                float value=EnemyController.GridDistance(center,cell)+Random.value*.35f;
                if (value < score) { found=true; best=cell; score=value; }
            }
            if (!found) break;
            chosen.Add(best);
        }
    }
    private List<Vector3Int> SpreadCells(RectInt bounds, int count)
    {
        List<Vector3Int> candidates = new();
        foreach (Vector2Int position in bounds.allPositionsWithin)
        {
            Vector3Int cell = (Vector3Int)position;
            // 방 가장자리(입구 쪽) 한 칸은 비워 둔다
            if (position.x <= bounds.xMin || position.x >= bounds.xMax - 1 ||
                position.y <= bounds.yMin || position.y >= bounds.yMax - 1)
                continue;
            if (IsWalkable(cell) && cell != dungeonBuilder.StartCell && EnemyController.GetEnemyAtCell(cell) == null)
                candidates.Add(cell);
        }
        List<Vector3Int> chosen = new();
        if (candidates.Count == 0)
            return chosen;

        // 첫 마리는 방 구석 쪽(가운데서 먼 칸) 중 하나, 그 다음부터는 이미 놓은 몬스터들과 가장 먼 칸을 고른다.
        // → 방 구석구석으로 멀리 흩어진다. 가장 먼 칸도 spreadSpacing보다 가까우면 더 놓지 않는다
        Vector2 center = bounds.center;
        while (chosen.Count < count)
        {
            Vector3Int best = default;
            float bestScore = -1f;
            foreach (Vector3Int cell in candidates)
            {
                float score = chosen.Count == 0
                    ? ((Vector2)(Vector2Int)cell - center).sqrMagnitude
                    : MinGap(cell, chosen);
                score += Random.value * 0.5f; // 같은 거리끼리는 무작위
                if (score > bestScore)
                {
                    bestScore = score;
                    best = cell;
                }
            }
            if (chosen.Count > 0 && MinGap(best, chosen) < spreadSpacing)
                break;
            chosen.Add(best);
            candidates.Remove(best);
        }
        return chosen;
    }

    // 이미 고른 칸들과의 가장 가까운 거리 (8방향 칸 수)
    private static int MinGap(Vector3Int cell, List<Vector3Int> chosen)
    {
        int gap = int.MaxValue;
        foreach (Vector3Int taken in chosen)
            gap = Mathf.Min(gap, Mathf.Max(Mathf.Abs(cell.x - taken.x), Mathf.Abs(cell.y - taken.y)));
        return gap;
    }

    // 고블린 층 보스를 호위 고블린(Gob1~4 랜덤)과 한 무리로 묶는다. 호위는 보스 방 안에서 보스와 가까운 빈 칸에 놓는다.
    // 해골 층이거나 호위 수가 0이면 아무것도 하지 않는다. 생성한 호위 수를 돌려준다.
    private int SpawnBossEscort(EnemyController boss, Vector3Int cell, DungeonMap map)
    {
        if (!UsesPacks || bossEscortCount <= 0)
            return 0;

        DungeonRoom bossRoom = null;
        foreach (DungeonRoom room in map.Rooms)
        {
            if (room.Bounds.Contains((Vector2Int)cell))
            {
                bossRoom = room;
                break;
            }
        }

        if (bossRoom == null)
        {
            Debug.LogWarning($"Boss escort skipped: no room contains the boss cell {cell}.");
            return 0;
        }

        EnemyPack pack = new();
        boss.JoinPack(pack, cell);
        int count = 0;

        // 보스 칸은 이미 보스가 있어서 빠진다
        foreach (Vector3Int escortCell in NearestFreeCells(cell, bossRoom.Bounds, bossEscortCount))
        {
            EnemyController escort = entitySpawner.SpawnRandomEnemy(faction, escortCell);
            if (escort == null)
                continue;

            escort.JoinPack(pack, cell);
            count++;
        }

        return count;
    }

    // 중심에서 걸어서 가까운 빈 칸들 (방 안에서만)
    private List<Vector3Int> NearestFreeCells(Vector3Int anchor, RectInt bounds, int count)
    {
        List<Vector3Int> cells = new();
        HashSet<Vector3Int> visited = new() { anchor };
        Queue<Vector3Int> queue = new();
        queue.Enqueue(anchor);

        while (queue.Count > 0 && cells.Count < count)
        {
            Vector3Int cell = queue.Dequeue();

            if (cell != dungeonBuilder.StartCell && EnemyController.GetEnemyAtCell(cell) == null)
                cells.Add(cell);

            foreach (Vector3Int direction in EnemyController.CardinalDirections)
            {
                Vector3Int next = cell + direction;

                if (bounds.Contains((Vector2Int)next) && visited.Add(next) &&
                    DungeonCellRules.IsWalkable(next, dungeonBuilder.Floor, dungeonBuilder.Walls))
                {
                    queue.Enqueue(next);
                }
            }
        }

        return cells;
    }

    private bool IsWalkable(Vector3Int cell)
    {
        return DungeonCellRules.IsWalkable(cell, dungeonBuilder.Floor, dungeonBuilder.Walls);
    }

    private void OnBossDied()
    {
        if (bossDefeated)
            return;

        bossDefeated = true;
        if (nextFloorPortal != null)
        {
            // 보스가 쓰러진 칸에 연다 (밀려나거나 돌진했으면 처음 자리와 다르다)
            Vector3Int cell = bossEnemy != null ? bossEnemy.CurrentCell : bossSpawnCell;
            if (!IsWalkable(cell)) cell = bossSpawnCell;
            nextFloorPortal.transform.position = dungeonBuilder.Floor.GetCellCenterWorld(cell);
            nextFloorPortal.gameObject.SetActive(true);
            Abyss.UI.AbyssHUD.Notify(portalOpenedMessage);
            return;
        }
        Debug.Log("VICTORY! Boss defeated!");
        Abyss.UI.AbyssHUD.Notify("VICTORY! Boss defeated!");
    }

    // A simple, reliable victory message for the presentation.
    private void OnGUI()
    {
        if (!bossDefeated || nextFloorPortal != null)
            return;

        Rect rect = new Rect(Screen.width / 2f - 230f, 28f, 460f, 56f);
        GUI.Box(rect, "VICTORY! BOSS DEFEATED!");
    }
}
