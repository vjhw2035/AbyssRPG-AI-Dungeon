using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Tilemaps;
using Object = UnityEngine.Object;

// 몬스터 이동 몰아서 재생 + 전투 중 자동 이동 (_ai_work/design_simul_move.md 3절)
// 코루틴은 EnemyTurnDeathTests와 같은 손 실행기로 돌린다(중첩 IEnumerator를 따라 들어간다).
public class SimulMoveTests
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    private readonly List<Object> created = new();
    private Grid grid;
    private Tilemap floor;
    private Tilemap walls;
    private Tile tile;
    private PlayerController player;

    [SetUp]
    public void SetUp()
    {
        EnemyController.DeferMoves = false;
        EnemyController.FlushDeferredMoves();
        DungeonCellRules.Rebuild(null, null);
        GameObject gridObject = Track(new GameObject("TestGrid"));
        grid = gridObject.AddComponent<Grid>();
        grid.cellSize = new Vector3(1f, 1f, 0f);   // 게임 Grid와 같이 z 0 (칸 중심 z가 Tilemap 중심과 같게)
        floor = CreateTilemap("Floor", gridObject.transform);
        walls = CreateTilemap("Walls", gridObject.transform);
        tile = ScriptableObject.CreateInstance<Tile>();
        created.Add(tile);
        for (int x = 0; x < 9; x++)
            for (int y = 0; y < 7; y++)
                floor.SetTile(new Vector3Int(x, y, 0), tile);

        player = Track(new GameObject("TestPlayer")).AddComponent<PlayerController>();
        player.Initialize(grid, null, walls, floor);
        Fill(player.gameObject.AddComponent<UnitStats>());
    }

    [TearDown]
    public void TearDown()
    {
        EnemyController.DeferMoves = false;
        EnemyController.FlushDeferredMoves();
        EnemyController.AllEnemies.Clear();
        foreach (Object obj in created)
            if (obj != null) Object.DestroyImmediate(obj);
        created.Clear();
    }

    // ── 준비 ──────────────────────────────────────────────

    private T Track<T>(T obj) where T : Object { created.Add(obj); return obj; }

    private static Tilemap CreateTilemap(string name, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        return go.AddComponent<Tilemap>();
    }

    private static void Fill(UnitStats stats) => typeof(UnitStats).GetMethod("Awake", Private).Invoke(stats, null);

    private EnemyController CreateEnemy(Vector3Int cell)
    {
        GameObject go = Track(new GameObject("TestEnemy"));
        Fill(go.AddComponent<UnitStats>());
        EnemyController enemy = go.AddComponent<EnemyController>();
        enemy.Initialize(grid, walls, floor, player);
        typeof(EnemyController).GetField("unitStats", Private).SetValue(enemy, go.GetComponent<UnitStats>());
        enemy.PlaceAtCell(cell);
        enemy.SetAlertState(EnemyAlertState.Hostile);
        EnemyController.AllEnemies.Add(enemy);
        return enemy;
    }

    // y=3 한 줄만 걸을 수 있는 복도 (위아래 줄은 벽)
    private void MakeCorridor()
    {
        for (int x = 0; x < 9; x++)
        {
            walls.SetTile(new Vector3Int(x, 2, 0), tile);
            walls.SetTile(new Vector3Int(x, 4, 0), tile);
        }
    }

    private Vector3 Center(Vector3Int cell) => grid.GetCellCenterWorld(cell);

    private static int Run(IEnumerator routine, int maxSteps = 200)
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(routine);
        int steps = 0;
        while (stack.Count > 0)
        {
            IEnumerator top = stack.Peek();
            if (!top.MoveNext()) { stack.Pop(); continue; }
            if (top.Current is IEnumerator nested) { stack.Push(nested); continue; }
            steps++;
            if (steps > maxSteps) Assert.Fail($"did not finish within {maxSteps} steps");
        }
        return steps;
    }

    // ── 1. 미룬 이동 ──────────────────────────────────────

    [Test]
    public void DeferredMove_CellNow_PictureAfterPlay()
    {
        player.PlaceAtCell(new Vector3Int(7, 3, 0));
        EnemyController enemy = CreateEnemy(new Vector3Int(1, 3, 0));
        Vector3 start = enemy.transform.position;

        EnemyController.DeferMoves = true;
        Run(enemy.TakeTurn());
        EnemyController.DeferMoves = false;

        Assert.AreEqual(new Vector3Int(2, 3, 0), enemy.CurrentCell, "cell is decided immediately");
        Assert.AreEqual(start, enemy.transform.position, "picture waits");
        Assert.IsTrue(EnemyController.HasDeferredMove(enemy));

        Run(EnemyController.PlayDeferredMoves(0.15f));
        Assert.AreEqual(Center(enemy.CurrentCell), enemy.transform.position, "picture arrives");
        Assert.IsFalse(EnemyController.HasDeferredMove(enemy));
    }

    [Test]
    public void DeferMovesOff_MovesAsBefore()
    {
        player.PlaceAtCell(new Vector3Int(7, 3, 0));
        EnemyController enemy = CreateEnemy(new Vector3Int(1, 3, 0));

        Run(enemy.TakeTurn());

        Assert.AreEqual(new Vector3Int(2, 3, 0), enemy.CurrentCell);
        Assert.IsFalse(EnemyController.HasDeferredMove(enemy), "nothing is deferred by default");
    }

    // 복도에서 뒤의 적은 앞의 적이 비운 칸으로 들어간다 (바뀐 칸을 보고 판단, 점유 충돌 없음). 미루지 않을 때와 결과가 같다
    [Test]
    public void NextEnemy_DecidesOnMovedCell()
    {
        MakeCorridor();
        player.PlaceAtCell(new Vector3Int(7, 3, 0));

        foreach (bool defer in new[] { false, true })
        {
            EnemyController front = CreateEnemy(new Vector3Int(2, 3, 0));
            EnemyController back = CreateEnemy(new Vector3Int(1, 3, 0));
            Vector3 backStart = back.transform.position;

            EnemyController.DeferMoves = defer;
            Run(front.TakeTurn());
            Run(back.TakeTurn());
            EnemyController.DeferMoves = false;

            Assert.AreEqual(new Vector3Int(3, 3, 0), front.CurrentCell, $"defer={defer}: front steps");
            Assert.AreEqual(new Vector3Int(2, 3, 0), back.CurrentCell, $"defer={defer}: back takes the freed cell");
            Assert.AreSame(back, EnemyController.GetEnemyAtCell(back.CurrentCell));
            Assert.AreSame(front, EnemyController.GetEnemyAtCell(front.CurrentCell));
            if (defer)
                Assert.AreEqual(backStart, back.transform.position, "pictures still wait");

            Run(EnemyController.PlayDeferredMoves(0.15f));
            Assert.AreEqual(Center(back.CurrentCell), back.transform.position);
            Assert.AreEqual(Center(front.CurrentCell), front.transform.position);

            EnemyController.AllEnemies.Clear();
            Object.DestroyImmediate(front.gameObject);
            Object.DestroyImmediate(back.gameObject);
        }
    }

    [Test, Repeat(3)]
    public void DestroyedWhileDeferred_PlayStillFinishes()
    {
        player.PlaceAtCell(new Vector3Int(5, 3, 0));
        EnemyController dies = CreateEnemy(new Vector3Int(1, 3, 0));
        EnemyController lives = CreateEnemy(new Vector3Int(1, 1, 0));

        EnemyController.DeferMoves = true;
        Run(dies.TakeTurn());
        Run(lives.TakeTurn());
        EnemyController.DeferMoves = false;
        Assert.IsTrue(EnemyController.HasDeferredMove(dies) && EnemyController.HasDeferredMove(lives),
            $"diag dies={EnemyController.HasDeferredMove(dies)}@{dies.CurrentCell} lives={EnemyController.HasDeferredMove(lives)}@{lives.CurrentCell}");

        Object.DestroyImmediate(dies.gameObject);   // 함정 사망 → Destroy 와 같은 결과
        Assert.DoesNotThrow(() => Run(EnemyController.PlayDeferredMoves(0.15f)));
        Assert.AreEqual(Center(lives.CurrentCell), lives.transform.position);
        Assert.IsFalse(EnemyController.HasDeferredMove(lives));
    }

    // 밀쳐내기 전에 미룬 그림을 붙인다: 밀린 칸은 칸 위치 기준(지금과 같음), 나중 재생이 그림을 되돌리지 않는다
    [Test]
    public void PushAway_FinishesDeferredMoveFirst()
    {
        player.PlaceAtCell(new Vector3Int(7, 3, 0));
        EnemyController enemy = CreateEnemy(new Vector3Int(2, 3, 0));

        EnemyController.DeferMoves = true;
        Run(enemy.TakeTurn());
        Assert.AreEqual(new Vector3Int(3, 3, 0), enemy.CurrentCell);

        Run(enemy.PushAway(new Vector3Int(4, 3, 0)));
        EnemyController.DeferMoves = false;

        Assert.AreEqual(new Vector3Int(2, 3, 0), enemy.CurrentCell, "pushed one cell from its logical cell");
        Assert.IsFalse(EnemyController.HasDeferredMove(enemy));
        Run(EnemyController.PlayDeferredMoves(0.15f));
        Assert.AreEqual(Center(new Vector3Int(2, 3, 0)), enemy.transform.position, "stays at the pushed cell");
    }

    [Test]
    public void PlaceAtCell_FinishesDeferredMoveFirst()
    {
        player.PlaceAtCell(new Vector3Int(7, 3, 0));
        EnemyController enemy = CreateEnemy(new Vector3Int(2, 3, 0));

        EnemyController.DeferMoves = true;
        Run(enemy.TakeTurn());
        enemy.PlaceAtCell(new Vector3Int(5, 5, 0));
        EnemyController.DeferMoves = false;

        Run(EnemyController.PlayDeferredMoves(0.15f));
        Assert.AreEqual(Center(new Vector3Int(5, 5, 0)), enemy.transform.position);
    }

    // ── 2. 함정: 칸만 바뀐 동안은 밟지 않은 것, 그림이 도착하면 밟은 것 ────────────
    // 가시 함정·독가스는 "칸 위치 + 그림이 칸 중심 0.2칸 이내(sqrMagnitude 0.04)"일 때만 적을 잡는다(AbyssSpikeTrapGrid).
    // 편집 모드에서는 적의 OnEnable이 불리지 않아(isActiveAndEnabled = false) 함정 함수를 직접 돌릴 수 없으므로,
    // 함정 코드에 그 조건이 그대로 있는지 확인하고, 몰아서 이동 전후 그림 위치가 그 조건을 넘는지 본다.
    [Test, Repeat(3)]
    public void Traps_SeeEnemyOnlyAfterPictureArrives()
    {
        string trapSource = System.IO.File.ReadAllText("Assets/Scripts/Gameplay/AbyssSpikeTrapGrid.cs");
        StringAssert.Contains("if ((enemy.transform.position - center).sqrMagnitude < 0.04f)", trapSource, "spike trap rule");
        StringAssert.Contains("if ((enemy.transform.position - center).sqrMagnitude > 0.04f) continue;", trapSource, "poison gas rule");

        player.PlaceAtCell(new Vector3Int(5, 3, 0));
        EnemyController enemy = CreateEnemy(new Vector3Int(1, 3, 0));
        bool OnCell() => (enemy.transform.position - floor.GetCellCenterWorld(enemy.CurrentCell)).sqrMagnitude < 0.04f;

        EnemyController.DeferMoves = true;
        Run(enemy.TakeTurn());
        EnemyController.DeferMoves = false;
        Assert.AreNotEqual(new Vector3Int(1, 3, 0), enemy.CurrentCell);

        string diag = $"deferred={EnemyController.HasDeferredMove(enemy)} cell={enemy.CurrentCell} pos={enemy.transform.position}";
        Assert.IsFalse(OnCell(), "not on the new cell while only the cell changed (trap does not fire) " + diag);
        Run(EnemyController.PlayDeferredMoves(0.15f));
        Assert.IsTrue(OnCell(), $"on the cell once the picture arrives (trap fires) {diag} after={enemy.transform.position} center={floor.GetCellCenterWorld(enemy.CurrentCell)}");
    }

    // ── 3. 전투 중 자동 이동 ──────────────────────────────

    private TurnManager CreateTurnManager(bool combat)
    {
        TurnManager manager = Track(new GameObject("TestTurns")).AddComponent<TurnManager>();
        typeof(TurnManager).GetMethod("Awake", Private).Invoke(manager, null);
        if (combat)
            manager.EnterCombat();
        return manager;
    }

    private object Field(string name) => typeof(PlayerController).GetField(name, Private).GetValue(player);
    private void SetField(string name, object value) => typeof(PlayerController).GetField(name, Private).SetValue(player, value);
    private object Invoke(string name, params object[] args) => typeof(PlayerController).GetMethod(name, Private).Invoke(player, args);

    // 경로를 걷는 중인 상태(첫 칸은 이미 걸음)를 만든다
    private void StartCombatPath(params Vector3Int[] cells)
    {
        SetField("currentPath", new Queue<Vector3Int>(cells));
        SetField("isFollowingMousePath", true);
        SetField("isCombatAutoMove", true);
        SetField("combatAutoSteps", 1);
        Invoke("CollectVisibleEnemies", Field("combatSeenEnemies"));
    }

    // 마우스로 칸을 클릭한 것처럼 SetMousePath를 부른다
    private void ClickCell(Mouse mouse, Camera view, Vector3Int cell)
    {
        Vector3 screen = view.WorldToScreenPoint(Center(cell));
        InputSystem.QueueStateEvent(mouse, new MouseState { position = new Vector2(screen.x, screen.y) });
        UpdateInput();
        Invoke("SetMousePath");
    }

    private static void UpdateInput()
    {
        typeof(InputSystem).GetMethod("Update", BindingFlags.Static | BindingFlags.NonPublic, null, new[] { typeof(InputUpdateType) }, null)
            .Invoke(null, new object[] { Application.isPlaying ? InputUpdateType.Dynamic : InputUpdateType.Editor });
    }

    private Camera CreateCamera()
    {
        Camera view = Track(new GameObject("TestCamera")).AddComponent<Camera>();
        view.gameObject.AddComponent<CameraFollow>();
        view.orthographic = true;
        view.orthographicSize = 5f;
        view.transform.position = new Vector3(4.5f, 3.5f, -10f);
        return view;
    }

    [Test]
    public void CombatClick_StoresWholePath_ExplorationUnchanged()
    {
        Mouse mouse = InputSystem.AddDevice<Mouse>();
        try
        {
            Camera view = CreateCamera();
            player.Initialize(grid, view, walls, floor);
            player.PlaceAtCell(new Vector3Int(1, 1, 0));

            TurnManager manager = CreateTurnManager(combat: true);
            ClickCell(mouse, view, new Vector3Int(5, 1, 0));
            Assert.AreEqual(4, new List<Vector3Int>(player.QueuedPath).Count,
                $"combat keeps the whole path (was one cell). mouse={mouse.position.ReadValue()} want={view.WorldToScreenPoint(Center(new Vector3Int(5, 1, 0)))} cell={Invoke("GetMouseCell")}");
            Assert.IsTrue((bool)Field("isCombatAutoMove"));
            Assert.AreEqual(0, (int)Field("combatAutoSteps"), "first cell leaves immediately (no stop check)");

            player.CancelAutoMovement();
            manager.ExitCombat();
            ClickCell(mouse, view, new Vector3Int(5, 1, 0));
            Assert.AreEqual(4, new List<Vector3Int>(player.QueuedPath).Count, "exploration path as before");
            Assert.IsFalse((bool)Field("isCombatAutoMove"));
        }
        finally
        {
            InputSystem.RemoveDevice(mouse);
        }
    }

    [Test]
    public void CombatAutoMove_StopsOnDamage()
    {
        CreateTurnManager(combat: true);
        player.PlaceAtCell(new Vector3Int(1, 1, 0));
        Invoke("Start");
        StartCombatPath(new Vector3Int(2, 1, 0), new Vector3Int(3, 1, 0));

        player.GetComponent<UnitStats>().ApplyCalculatedDamage(1);

        Assert.IsFalse(player.HasQueuedMovement, "damage stops the combat auto move");
    }

    [Test]
    public void CombatAutoMove_StopsBeforeTelegraphedCell()
    {
        CreateTurnManager(combat: true);
        player.PlaceAtCell(new Vector3Int(1, 1, 0));
        EnemyController enemy = CreateEnemy(new Vector3Int(1, 5, 0));
        Vector3Int next = new Vector3Int(2, 1, 0);
        StartCombatPath(next, new Vector3Int(3, 1, 0));

        Assert.IsFalse((bool)Invoke("ShouldStopCombatAutoMove", next), "control: no telegraph, same enemies → keep going");

        EnemyTelegraph.Begin(enemy.Memory, EnemyWindUp.Thrust);
        enemy.Memory.TelegraphCells.Add(next);
        Invoke("FollowCurrentPath");

        Assert.IsFalse(player.HasQueuedMovement, "stops before stepping on a telegraphed cell");
        Assert.AreEqual(new Vector3Int(1, 1, 0), player.CurrentCell, "did not step");
    }

    // A안: 직전 칸에서 안 보이던 적이 보이면 멈춘다 (새로 보임, 사라졌다 다시 보임)
    [Test]
    public void CombatAutoMove_StopsWhenEnemyNewlyOrAgainVisible()
    {
        CreateTurnManager(combat: true);
        player.PlaceAtCell(new Vector3Int(0, 0, 0));
        EnemyController seen = CreateEnemy(new Vector3Int(2, 2, 0));
        EnemyController hidden = CreateEnemy(new Vector3Int(8, 6, 0));   // 거리 8+6 → 시야 6칸 밖
        Vector3Int next = new Vector3Int(1, 0, 0);
        StartCombatPath(next, new Vector3Int(2, 0, 0));
        Assert.IsTrue(seen.IsVisibleToPlayer(null) && !hidden.IsVisibleToPlayer(null), "setup: one seen, one hidden");

        Assert.IsFalse((bool)Invoke("ShouldStopCombatAutoMove", next), "control: the same enemies are seen");

        hidden.PlaceAtCell(new Vector3Int(3, 3, 0));
        Invoke("FollowCurrentPath");
        Assert.IsFalse(player.HasQueuedMovement, "a newly seen enemy stops the move");

        StartCombatPath(next, new Vector3Int(2, 0, 0));
        seen.PlaceAtCell(new Vector3Int(8, 6, 0));
        Assert.IsFalse((bool)Invoke("ShouldStopCombatAutoMove", next), "an enemy going out of sight does not stop");
        seen.PlaceAtCell(new Vector3Int(2, 2, 0));
        Assert.IsTrue((bool)Invoke("ShouldStopCombatAutoMove", next), "seen again after hiding → stop");
    }

    // 전투 중 자동 이동 도중 클릭·Esc·Space는 멈추기만 한다(TryStopCombatAutoMoveByInput → Update가 바로 끝나 경로를 바꾸지 않음).
    // 편집 모드에서는 "이번 프레임에 눌림"을 만들 수 없어 입력 읽기는 플레이로 확인하고, 여기서는 멈출 수 있는 조건만 본다.
    [Test]
    public void CombatAutoMove_InputStopOnlyInCombatWhileMoving()
    {
        TurnManager manager = CreateTurnManager(combat: true);
        player.PlaceAtCell(new Vector3Int(1, 1, 0));
        Vector3Int[] path = { new Vector3Int(2, 1, 0), new Vector3Int(3, 1, 0) };

        Assert.IsFalse((bool)Invoke("CanStopCombatAutoMove"), "not moving: a click is a normal click");
        StartCombatPath(path);
        Assert.IsTrue((bool)Invoke("CanStopCombatAutoMove"), "combat auto move: click/Esc/Space only stop");
        Assert.IsFalse((bool)Invoke("TryStopCombatAutoMoveByInput"), "no input → keeps going");
        Assert.IsTrue(player.HasQueuedMovement);

        manager.ExitCombat();
        Assert.IsFalse((bool)Invoke("CanStopCombatAutoMove"), "exploration keeps its own click/Esc handling");
    }

    // ── 4. TurnManager 루프: 공격 먼저, 걷기는 루프 뒤 한꺼번에 ─────────────

    [Test]
    public void TurnLoop_DefersVisibleMovesAndPlaysThemAfter()
    {
        TurnManager manager = CreateTurnManager(combat: true);
        typeof(TurnManager).GetField("turnPlayer", Private).SetValue(manager, player);
        player.PlaceAtCell(new Vector3Int(7, 3, 0));
        EnemyController enemy = CreateEnemy(new Vector3Int(1, 3, 0));
        Vector3 start = enemy.transform.position;

        bool sawDeferred = false;
        IEnumerator round = (IEnumerator)typeof(TurnManager).GetMethod("ProcessEnemyTurn", Private).Invoke(manager, null);
        var stack = new Stack<IEnumerator>();
        stack.Push(round);
        int guard = 0;
        while (stack.Count > 0 && guard++ < 200)
        {
            IEnumerator top = stack.Peek();
            if (!top.MoveNext()) { stack.Pop(); continue; }
            // PlayDeferredMoves에 들어가기 직전: 칸은 옮겼고 그림은 그대로
            if (top.Current is IEnumerator nested)
            {
                if (EnemyController.HasDeferredMove(enemy) && enemy.transform.position == start && !EnemyController.DeferMoves)
                    sawDeferred = true;
                stack.Push(nested);
            }
        }

        Assert.IsTrue(sawDeferred, "the move was deferred until after the enemy loop");
        Assert.IsFalse(EnemyController.DeferMoves, "flag is cleared after the loop");
        Assert.AreEqual(new Vector3Int(2, 3, 0), enemy.CurrentCell);
        Assert.AreEqual(Center(enemy.CurrentCell), enemy.transform.position, "picture arrived after the loop");
        Assert.IsTrue(manager.CanPlayerAct);
    }
}
