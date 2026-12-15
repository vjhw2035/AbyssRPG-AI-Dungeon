using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Golem2 돌진 어느 각도 조준 (_ai_work/design_golem2_fix1.md 2절)
public class Golem2ChargeAimTests
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private const string Golem2Path = "Assets/Prefabs/Enemies/Golems/Golem2.prefab";
    private static readonly Vector3Int Start = new(4, 6, 0);

    private readonly List<Object> created = new();
    private Random.State randomState;
    private Grid grid;
    private Tilemap floor;
    private Tilemap walls;
    private Tile tile;
    private PlayerController player;
    private UnitStats playerStats;

    [SetUp]
    public void SetUp()
    {
        randomState = Random.state;
        Random.InitState(1234);
        EnemyController.AllEnemies.Clear();
        DungeonCellRules.Rebuild(null, null);
        GameObject gridObject = Track(new GameObject("TestGrid"));
        grid = gridObject.AddComponent<Grid>();
        floor = CreateTilemap("Floor", gridObject.transform);
        walls = CreateTilemap("Walls", gridObject.transform);
        tile = Track(ScriptableObject.CreateInstance<Tile>());
        for (int x = 0; x < 20; x++)
            for (int y = 0; y < 16; y++)
                floor.SetTile(new Vector3Int(x, y, 0), tile);

        player = Track(new GameObject("TestPlayer")).AddComponent<PlayerController>();
        player.Initialize(grid, null, walls, floor);
        playerStats = player.gameObject.AddComponent<UnitStats>();
        Invoke(playerStats, "Awake");
    }

    [TearDown]
    public void TearDown()
    {
        EnemyController.AllEnemies.Clear();
        foreach (Object obj in created)
            if (obj != null) Object.DestroyImmediate(obj);
        created.Clear();
        Random.state = randomState;
    }

    private T Track<T>(T obj) where T : Object { created.Add(obj); return obj; }

    private static Tilemap CreateTilemap(string name, Transform parent)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent);
        return go.AddComponent<Tilemap>();
    }

    private static void SetField(object target, string name, object value) =>
        target.GetType().GetField(name, Private).SetValue(target, value);

    private static void Invoke(object target, string method) =>
        target.GetType().GetMethod(method, Private).Invoke(target, null);

    private EnemyController CreateBoss(Vector3Int cell)
    {
        GameObject go = Track(new GameObject("TestBoss"));
        UnitStats stats = go.AddComponent<UnitStats>();
        Invoke(stats, "Awake");
        ChargeSettings settings = go.AddComponent<ChargeSettings>();
        EditorUtility.CopySerialized(AssetDatabase.LoadAssetAtPath<GameObject>(Golem2Path).GetComponent<ChargeSettings>(), settings);
        SetField(settings, "windUpChance", 1f);
        SetField(settings, "stunTurns", 0);
        SetField(settings, "hitEffect", null);
        EnemyController enemy = go.AddComponent<EnemyController>();
        enemy.Initialize(grid, walls, floor, player);
        SetField(enemy, "unitStats", stats);
        SetField(enemy, "moveDuration", 0f);
        enemy.PlaceAtCell(cell);
        enemy.SetAlertState(EnemyAlertState.Hostile);
        EnemyController.AllEnemies.Add(enemy);
        return enemy;
    }

    private EnemyController CreateBystander(Vector3Int cell)
    {
        GameObject go = Track(new GameObject("TestBystander"));
        Invoke(go.AddComponent<UnitStats>(), "Awake");
        EnemyController enemy = go.AddComponent<EnemyController>();
        enemy.Initialize(grid, walls, floor, player);
        enemy.PlaceAtCell(cell);
        EnemyController.AllEnemies.Add(enemy);
        return enemy;
    }

    private static CombatCandidates Collect(EnemyController enemy)
    {
        var candidates = new CombatCandidates();
        new ChargeRule().AddCandidates(new EnemyContext(enemy, true), candidates);
        return candidates;
    }

    private static IEnumerator Call(object target, string method, params object[] args) =>
        (IEnumerator)target.GetType().GetMethods(Private)
            .Single(info => info.Name == method && info.GetParameters().Length == args.Length)
            .Invoke(target, args);

    // 예고 → 다음 턴 돌진. 지나간 칸을 돌려준다
    private List<Vector3Int> WindUpAndCharge(EnemyController boss, out List<Vector3Int> telegraph)
    {
        CombatCandidates windUp = Collect(boss);
        Assert.AreEqual(1, windUp.Count, "wind-up candidate");
        new ChargeRule().OnChosen(new EnemyContext(boss, true), windUp[0]);
        telegraph = boss.Memory.TelegraphCells.ToList();

        CombatCandidates charge = Collect(boss);
        Assert.AreEqual(1, charge.Count);
        new ChargeRule().OnChosen(new EnemyContext(boss, true), charge[0]);

        var visited = new List<Vector3Int>();
        Stack<IEnumerator> stack = new();
        stack.Push(Call(boss, "ChargeTo", charge[0].Action.TargetCell, charge[0].Action.HitCount, charge[0].Action.DamageScale));
        int guard = 0;
        while (stack.Count > 0)
        {
            IEnumerator top = stack.Peek();
            if (!top.MoveNext()) { stack.Pop(); continue; }
            if (top.Current is IEnumerator nested) { stack.Push(nested); continue; }
            if (visited.Count == 0 || visited[^1] != boss.CurrentCell) visited.Add(boss.CurrentCell);
            Assert.Less(++guard, 500);
        }
        if (visited.Count == 0 || visited[^1] != boss.CurrentCell) visited.Add(boss.CurrentCell);
        visited.Remove(Start);
        return visited;
    }

    // 열린 바닥에서 기대하는 예고 칸: 가운데 선 1~maxCells칸 각각의 주변 8칸(자기 포함), 보스 칸 제외
    private static HashSet<Vector3Int> AroundLine(EnemyController boss, Vector3Int aim, int maxCells)
    {
        var cells = new HashSet<Vector3Int>();
        for (int i = 1; i <= maxCells; i++)
        {
            Vector3Int center = ChargeRule.PathCell(boss.CurrentCell, aim, i);
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    cells.Add(center + new Vector3Int(dx, dy, 0));
        }
        cells.Remove(boss.CurrentCell);
        return cells;
    }

    [Test]
    public void OnlyGolem2AimsAnyAngle()
    {
        Assert.IsFalse(Track(new GameObject("Defaults")).AddComponent<ChargeSettings>().AimAnyAngle);
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            foreach (ChargeSettings settings in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<ChargeSettings>(true))
                Assert.AreEqual(path == Golem2Path, settings.AimAnyAngle, path);
        }
    }

    [Test]
    public void StraightAim_SameAsOldLine()
    {
        EnemyController boss = CreateBoss(Start);
        foreach (Vector3Int direction in new[] { Vector3Int.right, Vector3Int.left, Vector3Int.up, Vector3Int.down })
        {
            for (int step = 1; step <= 8; step++)
                Assert.AreEqual(Start + direction * step, ChargeRule.PathCell(Start, direction * 5, step));

            // 일직선이어도 예고는 가운데 선 칸의 주변 8칸 = 예전 3칸 폭 띠 + 시작 칸 양옆 + 끝 칸 앞 3칸
            boss.Memory.TelegraphCells.Clear();
            ChargeRule.AddChargeLine(boss, direction, 3, 1);
            var line = boss.Memory.TelegraphCells.ToList();
            boss.Memory.TelegraphCells.Clear();
            ChargeRule.AddChargePath(boss, direction * 5, 3, 1);
            CollectionAssert.IsSubsetOf(line, boss.Memory.TelegraphCells, direction.ToString());
            CollectionAssert.AreEquivalent(AroundLine(boss, direction * 5, 3), boss.Memory.TelegraphCells, direction.ToString());
        }
    }

    [Test]
    public void ObliqueAim_LineIsEightConnected_EndsAtPlayer()
    {
        Vector3Int aim = new(4, 2, 0);
        CollectionAssert.AreEqual(new[] { new Vector3Int(1, 1, 0), new Vector3Int(2, 1, 0), new Vector3Int(3, 2, 0), new Vector3Int(4, 2, 0) },
            Enumerable.Range(1, 4).Select(i => ChargeRule.PathCell(Vector3Int.zero, aim, i)));
        Vector3Int previous = Vector3Int.zero;
        for (int i = 1; i <= 8; i++)
        {
            Vector3Int cell = ChargeRule.PathCell(Vector3Int.zero, aim, i);
            Assert.AreEqual(1, EnemyController.GridDistance(previous, cell), "one 8-way step");
            previous = cell;
        }
    }

    [Test]
    public void ObliquePlayer_TelegraphEqualsDamageCells_StopsAndHits()
    {
        EnemyController boss = CreateBoss(Start);
        player.PlaceAtCell(Start + new Vector3Int(5, 2, 0));
        int before = playerStats.CurrentHealth;

        List<Vector3Int> visited = WindUpAndCharge(boss, out List<Vector3Int> telegraph);

        foreach (Vector3Int cell in visited)
            CollectionAssert.Contains(telegraph, cell, "runs only on telegraphed cells");
        CollectionAssert.Contains(telegraph, player.CurrentCell);
        Assert.AreEqual(1, EnemyController.GridDistance(boss.CurrentCell, player.CurrentCell), "stopped in front of the player");
        Assert.Less(playerStats.CurrentHealth, before);
        Assert.AreEqual(ChargeStopReason.Blocked, boss.LastChargeStop);
    }

    [Test]
    public void DiagonalPath_SideCellsAreDiagonalNeighbours_SideHitInPassing()
    {
        EnemyController boss = CreateBoss(Start);
        Vector3Int aim = new(3, 3, 0);
        boss.Memory.TelegraphCells.Clear();
        ChargeRule.AddChargePath(boss, aim, 3, 1);
        // 가운데 선 각 칸의 주변 8칸 전부 (보스 칸 제외) → 빈틈 없는 띠
        CollectionAssert.AreEquivalent(AroundLine(boss, aim, 3), boss.Memory.TelegraphCells);
        CollectionAssert.Contains(boss.Memory.TelegraphCells, Start + new Vector3Int(1, 0, 0), "corner cell of a diagonal step");

        // 옆줄 플레이어: 지나가며 한 번 맞고 보스는 계속 달린다
        boss.Memory.TelegraphCells.Clear();
        player.PlaceAtCell(Start + new Vector3Int(2, 4, 0));
        int before = playerStats.CurrentHealth;
        boss.Memory.PendingWindUp = EnemyWindUp.Charge;
        boss.Memory.ChargeAim = aim;
        boss.Memory.WindUpDirection = new Vector3Int(1, 1, 0);
        CombatCandidates charge = Collect(boss);
        Assert.AreEqual(1, charge[0].Action.HitCount);
        Assert.IsTrue(ChargeRule.IsAround(Start + new Vector3Int(1, 1, 0), Start + new Vector3Int(1, 0, 0), 1), "corner cell of a diagonal step is hit");
        new ChargeRule().OnChosen(new EnemyContext(boss, true), charge[0]);
        Stack<IEnumerator> stack = new();
        stack.Push(Call(boss, "ChargeTo", charge[0].Action.TargetCell, 1, 1f));
        while (stack.Count > 0)
        {
            IEnumerator top = stack.Peek();
            if (!top.MoveNext()) { stack.Pop(); continue; }
            if (top.Current is IEnumerator nested) stack.Push(nested);
        }
        Assert.Less(playerStats.CurrentHealth, before);
        Assert.AreEqual(ChargeRule.PathCell(Start, aim, 4), boss.CurrentCell, "kept running to 1 past the aimed cell");
        Assert.AreEqual(ChargeStopReason.MaxCells, boss.LastChargeStop);
    }

    // 보정 2: 짧게 멈추기 — 예고 때 플레이어 칸의 1칸 뒤까지만. 앞이 벽이어도 급정지(최대 거리)
    [Test]
    public void StopPastTarget_LimitsRunAndTelegraph_WallAheadIsStillMaxCells()
    {
        EnemyController boss = CreateBoss(Start);
        ChargeSettings settings = boss.GetComponent<ChargeSettings>();
        Assert.IsTrue(settings.StopPastTarget, "Golem2 keeps stopping short");
        Assert.AreEqual(4, ChargeRule.PathLength(settings, new Vector3Int(3, 0, 0)));
        Assert.AreEqual(settings.MaxChargeCells, ChargeRule.PathLength(settings, new Vector3Int(9, 0, 0)), "never longer than max");

        walls.SetTile(Start + new Vector3Int(5, 0, 0), tile);
        player.PlaceAtCell(Start + new Vector3Int(3, 0, 0));
        CombatCandidates windUp = Collect(boss);
        new ChargeRule().OnChosen(new EnemyContext(boss, true), windUp[0]);
        List<Vector3Int> telegraph = boss.Memory.TelegraphCells.ToList();
        player.PlaceAtCell(Start + new Vector3Int(0, 6, 0));   // 플레이어가 비킨 뒤 돌진
        CombatCandidates charge = Collect(boss);
        new ChargeRule().OnChosen(new EnemyContext(boss, true), charge[0]);
        var visited = new List<Vector3Int>();
        Stack<IEnumerator> stack = new();
        stack.Push(Call(boss, "ChargeTo", charge[0].Action.TargetCell, charge[0].Action.HitCount, charge[0].Action.DamageScale));
        while (stack.Count > 0)
        {
            IEnumerator top = stack.Peek();
            if (!top.MoveNext()) { stack.Pop(); continue; }
            if (top.Current is IEnumerator nested) { stack.Push(nested); continue; }
            if (visited.Count == 0 || visited[^1] != boss.CurrentCell) visited.Add(boss.CurrentCell);
        }
        if (visited.Count == 0 || visited[^1] != boss.CurrentCell) visited.Add(boss.CurrentCell);
        visited.Remove(Start);
        Assert.AreEqual(Start + new Vector3Int(4, 0, 0), boss.CurrentCell, "1 past the aimed cell");
        Assert.AreEqual(ChargeStopReason.MaxCells, boss.LastChargeStop, "user decision: brake, not wall");
        Assert.AreEqual(0, boss.Memory.StaggerTurnsRemaining);
        Assert.IsTrue(telegraph.All(c => c.x - Start.x <= 5), "telegraph ends with the run (+ one ring)");
        Assert.AreEqual(boss.MovementGrid.GetCellCenterWorld(boss.CurrentCell), boss.transform.position, "picture lands on the stop cell");
        Assert.AreEqual(Start + new Vector3Int(4, 0, 0), visited[^1], "ends on the stop cell");
    }

    [Test]
    public void DiagonalStep_DoesNotCutWallCorners()
    {
        EnemyController boss = CreateBoss(Start);
        // (1,1) 대각 걸음의 옆 칸 (1,0)이 벽
        walls.SetTile(Start + new Vector3Int(1, 0, 0), tile);
        Assert.IsTrue(ChargeRule.CutsCorner(boss, Start, Start + new Vector3Int(1, 1, 0)));
        Assert.IsFalse(ChargeRule.CutsCorner(boss, Start, Start + new Vector3Int(0, 1, 0)), "straight steps never cut corners");

        player.PlaceAtCell(Start + new Vector3Int(4, 4, 0));
        Assert.AreEqual(0, Collect(boss).Count, "aim line through a wall corner is not a target");

        // 이미 예고했다면 그 앞(제자리)에서 멈추고, 정면 칸이 벽이 아니라 벽 충돌이 아니다
        boss.Memory.PendingWindUp = EnemyWindUp.Charge;
        boss.Memory.ChargeAim = new Vector3Int(4, 4, 0);
        Vector3Int stop = ChargeRule.TracePath(boss, boss.Memory.ChargeAim, 8, 1, out _);
        Assert.AreEqual(Start, stop);
    }

    [Test]
    public void AimLine_NeedsSightAndClearCells()
    {
        EnemyController boss = CreateBoss(Start);
        player.PlaceAtCell(Start + new Vector3Int(5, 2, 0));
        Assert.AreEqual(1, Collect(boss).Count);

        CreateBystander(ChargeRule.PathCell(Start, new Vector3Int(5, 2, 0), 2));
        Assert.AreEqual(0, Collect(boss).Count, "another enemy on the line");

        EnemyController.AllEnemies.Clear();
        EnemyController.AllEnemies.Add(boss);
        player.PlaceAtCell(Start + new Vector3Int(1, 1, 0));
        Assert.AreEqual(0, Collect(boss).Count, "distance 1 < min");
    }
}
