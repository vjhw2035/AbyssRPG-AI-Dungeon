using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Tilemaps;
using Object = UnityEngine.Object;

// 성능 측정·동일성 비교에 쓰는 고정 전투 시나리오 (에디터 테스트 전용).
//   맵: GridPathGenerator(seed, Medium)를 임시 Grid/Floor/Walls에 칠한다 (바닥·벽만)
//   적: 맨 GameObject + UnitStats + EnemyController. 근접 50%, 원거리 20%, 무리(5마리, 포위) 30%
//   플레이어: 시작 칸에서 6칸 떨어진 칸까지 왕복하며 라운드마다 1칸씩 옮긴다
//   1라운드 = 모든 적의 TakeHiddenTurn()
public sealed class PerfScenario : IDisposable
{
    public const int MinEnemyDistance = 4;

    public Grid Grid { get; private set; }
    public Tilemap Floor { get; private set; }
    public Tilemap Walls { get; private set; }
    public PlayerController Player { get; private set; }
    public readonly List<EnemyController> Enemies = new();

    private readonly List<Object> created = new();
    private readonly List<Vector3Int> playerLoop = new();
    private int loopIndex;

    public static PerfScenario Create(int mapSeed, int enemyCount)
    {
        PerfScenario scenario = new PerfScenario();
        scenario.Build(mapSeed, enemyCount);
        return scenario;
    }

    private void Build(int mapSeed, int enemyCount)
    {
        DungeonCellRules.Rebuild(null, null);
        EnemyController.AllEnemies.Clear();

        GridPathGenerator generator = ScriptableObject.CreateInstance<GridPathGenerator>();
        created.Add(generator);
        DungeonMap map = generator.Generate(mapSeed, DungeonDifficulty.Medium);

        GameObject gridObject = Track(new GameObject("PerfGrid"));
        Grid = gridObject.AddComponent<Grid>();
        Floor = CreateTilemap("Floor", gridObject.transform);
        Walls = CreateTilemap("Walls", gridObject.transform);
        Tile tile = ScriptableObject.CreateInstance<Tile>();
        created.Add(tile);

        for (int x = 0; x < map.Width; x++)
        {
            for (int y = 0; y < map.Height; y++)
            {
                CellType type = map[x, y];
                if (type == CellType.Floor)
                    Floor.SetTile(new Vector3Int(x, y, 0), tile);
                else if (type == CellType.Wall || type == CellType.Pillar)
                    Walls.SetTile(new Vector3Int(x, y, 0), tile);
            }
        }

        Vector3Int start = new Vector3Int(map.StartPosition.x, map.StartPosition.y, 0);
        Dictionary<Vector3Int, int> distances = Bfs(start, out List<Vector3Int> order);

        GameObject playerObject = Track(new GameObject("PerfPlayer"));
        UnitStats playerStats = playerObject.AddComponent<UnitStats>();
        Awake(playerStats);
        Player = playerObject.AddComponent<PlayerController>();
        Player.Initialize(Grid, null, Walls, Floor);
        Player.PlaceAtCell(start);
        BuildPlayerLoop(start, distances, order);

        // 시작 칸에서 4칸 이상 떨어진 칸을 BFS 순서대로 고르고, 고르게 퍼지도록 일정 간격으로 뽑는다
        List<Vector3Int> candidates = new();
        foreach (Vector3Int cell in order)
        {
            if (distances[cell] >= MinEnemyDistance)
                candidates.Add(cell);
        }

        int stride = Mathf.Max(1, candidates.Count / Mathf.Max(1, enemyCount));
        EnemyPack pack = null;

        for (int i = 0; i < enemyCount && i * stride < candidates.Count; i++)
        {
            Vector3Int cell = candidates[i * stride];
            int kind = i % 10;   // 0~4 근접, 5~6 원거리, 7~9 무리
            EnemyController enemy = CreateEnemy(cell, kind >= 5 && kind <= 6);

            if (kind >= 7)
            {
                if (pack == null || pack.Members.Count >= 5)
                    pack = new EnemyPack();
                enemy.JoinPack(pack, cell);
            }

            Enemies.Add(enemy);
        }
    }

    private EnemyController CreateEnemy(Vector3Int cell, bool ranged)
    {
        GameObject go = Track(new GameObject("PerfEnemy"));
        UnitStats stats = go.AddComponent<UnitStats>();
        Awake(stats);
        EnemyController enemy = go.AddComponent<EnemyController>();
        enemy.Initialize(Grid, Walls, Floor, Player);
        enemy.PlaceAtCell(cell);

        if (ranged)
            enemy.ConfigureCombatStyle(EnemyCombatStyle.Ranged);

        enemy.SetAlertState(EnemyAlertState.Hostile);
        enemy.Memory.AlertShared = true;
        enemy.Memory.HasLastKnownPlayerCell = true;
        enemy.Memory.LastKnownPlayerCell = Player.CurrentCell;
        EnemyController.AllEnemies.Add(enemy);
        return enemy;
    }

    // 1라운드: 모든 적이 숨은 턴을 한 번씩 진행한다
    public void RunEnemyRound()
    {
        foreach (EnemyController enemy in Enemies)
            enemy.TakeHiddenTurn();
    }

    // 라운드 사이에 플레이어를 순환 경로의 다음 칸으로 옮긴다 (적이 서 있으면 그 라운드는 멈춘다)
    public void AdvancePlayer()
    {
        if (playerLoop.Count == 0)
            return;

        Vector3Int next = playerLoop[(loopIndex + 1) % playerLoop.Count];
        if (EnemyController.GetEnemyAtCell(next) != null)
            return;

        loopIndex = (loopIndex + 1) % playerLoop.Count;
        Player.PlaceAtCell(next);
    }

    private void BuildPlayerLoop(Vector3Int start, Dictionary<Vector3Int, int> distances, List<Vector3Int> order)
    {
        Vector3Int far = start;
        foreach (Vector3Int cell in order)
        {
            if (distances[cell] == 6)
            {
                far = cell;
                break;
            }
        }

        // far에서 start로 거리가 줄어드는 칸을 따라 거꾸로 경로를 만든다
        List<Vector3Int> forward = new() { far };
        Vector3Int current = far;
        while (current != start)
        {
            foreach (Vector3Int direction in EnemyController.CardinalDirections)
            {
                Vector3Int next = current + direction;
                if (distances.TryGetValue(next, out int distance) && distance == distances[current] - 1)
                {
                    current = next;
                    forward.Add(current);
                    break;
                }
            }
        }

        forward.Reverse();   // start → far
        playerLoop.AddRange(forward);
        for (int i = forward.Count - 2; i > 0; i--)
            playerLoop.Add(forward[i]);   // far → start (양 끝 제외)
    }

    private Dictionary<Vector3Int, int> Bfs(Vector3Int start, out List<Vector3Int> order)
    {
        Dictionary<Vector3Int, int> distances = new() { [start] = 0 };
        order = new List<Vector3Int> { start };
        Queue<Vector3Int> queue = new();
        queue.Enqueue(start);

        while (queue.Count > 0)
        {
            Vector3Int cell = queue.Dequeue();
            foreach (Vector3Int direction in EnemyController.CardinalDirections)
            {
                Vector3Int next = cell + direction;
                if (distances.ContainsKey(next) || !DungeonCellRules.IsWalkable(next, Floor, Walls))
                    continue;

                distances[next] = distances[cell] + 1;
                order.Add(next);
                queue.Enqueue(next);
            }
        }

        return distances;
    }

    private Tilemap CreateTilemap(string name, Transform parent)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent);
        return go.AddComponent<Tilemap>();
    }

    private GameObject Track(GameObject go)
    {
        created.Add(go);
        return go;
    }

    // EditMode에서는 Awake가 불리지 않으므로 직접 불러 HP를 채운다
    public static void Awake(UnitStats stats)
    {
        typeof(UnitStats).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(stats, null);
    }

    public void Dispose()
    {
        EnemyController.AllEnemies.Clear();

        foreach (Object obj in created)
        {
            if (obj != null)
                Object.DestroyImmediate(obj);
        }

        created.Clear();

        // 적이 다시 발견하며 만든 EnemyDirector도 지운다
        EnemyDirector director = Object.FindAnyObjectByType<EnemyDirector>();
        if (director != null)
            Object.DestroyImmediate(director.gameObject);

        DungeonCellRules.Rebuild(null, null);
    }
}
