using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// 3층 골렘 1차: Golem5 레이저, Golem2 보스 돌진·낙석, 프리팹·그림·애니 (_ai_work/design_golem.md 4절)
// 41x41 바닥 가운데(20,20)에 시전자를 두고 확률을 1로 고정해서 판단을 검사한다.
public class GolemTests
{
    public const string Golem2Path = "Assets/Prefabs/Enemies/Golems/Golem2.prefab";
    public const string Golem3Path = "Assets/Prefabs/Enemies/Golems/Golem3.prefab";
    private const string Golem5Path = "Assets/Prefabs/Enemies/Golems/Golem5.prefab";
    private const string Gob4Path = "Assets/Prefabs/Enemies/Goblins/Gob4.prefab";
    private const string SoundPath = "Assets/GameData/Sounds/Golem.asset";
    private const string TelegraphMaterialGuid = "62ed243280bda2441a3187f18061bca7";
    private const int Size = 41;
    private static readonly Vector3Int Center = new(20, 20, 0);

    private readonly List<Object> created = new();
    private Random.State randomState;
    private Grid grid;
    private Tilemap floor;
    private Tilemap walls;
    private Tile tile;
    private PlayerController player;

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
        tile = ScriptableObject.CreateInstance<Tile>();
        created.Add(tile);
        for (int x = 0; x < Size; x++)
            for (int y = 0; y < Size; y++)
                floor.SetTile(new Vector3Int(x, y, 0), tile);

        player = Track(new GameObject("TestPlayer")).AddComponent<PlayerController>();
        player.Initialize(grid, null, walls, floor);
    }

    [TearDown]
    public void TearDown()
    {
        EnemyController.AllEnemies.Clear();
        foreach (Object obj in created)
        {
            if (obj != null)
                Object.DestroyImmediate(obj);
        }

        created.Clear();
        Random.state = randomState;
    }

    // ── 준비 도우미 ─────────────────────────────────────────

    private GameObject Track(GameObject go)
    {
        created.Add(go);
        return go;
    }

    private static Tilemap CreateTilemap(string name, Transform parent)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent);
        return go.AddComponent<Tilemap>();
    }

    private EnemyController CreateEnemy(Vector3Int cell, Vector3Int playerCell)
    {
        GameObject go = Track(new GameObject("TestGolem"));
        Awake(go.AddComponent<UnitStats>());   // HP가 0이면 죽은 적으로 본다
        EnemyController enemy = go.AddComponent<EnemyController>();
        enemy.Initialize(grid, walls, floor, player);
        enemy.PlaceAtCell(cell);
        enemy.SetAlertState(EnemyAlertState.Hostile);
        EnemyController.AllEnemies.Add(enemy);   // EditMode에서는 OnEnable이 불리지 않아 칸 색인에 직접 넣는다
        player.PlaceAtCell(playerCell);
        return enemy;
    }

    private EnemyController CreateLaser(Vector3Int playerCell)
    {
        EnemyController enemy = CreateEnemy(Center, playerCell);
        Set(enemy.gameObject.AddComponent<GolemLaserSettings>(), "chance", 1f);
        return enemy;
    }

    private EnemyController CreateRockfall(Vector3Int playerCell)
    {
        EnemyController enemy = CreateEnemy(Center, playerCell);
        Set(enemy.gameObject.AddComponent<RockfallSettings>(), "chance", 1f);
        return enemy;
    }

    private static void Set(Object target, string field, float value)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty property = so.FindProperty(field);
        if (property.propertyType == SerializedPropertyType.Integer)
            property.intValue = (int)value;
        else
            property.floatValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static CombatCandidates Collect(ICombatOption rule, EnemyController enemy)
    {
        CombatCandidates candidates = new CombatCandidates();
        rule.AddCandidates(new EnemyContext(enemy, true), candidates);
        return candidates;
    }

    private static string[] Labels(CombatCandidates candidates)
    {
        string[] labels = new string[candidates.Count];
        for (int i = 0; i < candidates.Count; i++)
            labels[i] = candidates[i].Label;
        return labels;
    }

    private static bool Decide(IEnemyRule rule, EnemyController enemy, out EnemyAction action)
    {
        return rule.TryDecide(new EnemyContext(enemy, true), out action);
    }

    // EditMode에서는 Awake가 불리지 않으므로 직접 불러 HP를 채운다 (EnemyRuleTests.SetHealth와 같은 방법)
    private static UnitStats Awake(UnitStats stats)
    {
        typeof(UnitStats).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(stats, null);
        return stats;
    }

    private static int Chebyshev(Vector3Int a, Vector3Int b) => Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));

    // ══ 1. 규칙 번호 ═══════════════════════════════════════

    [Test]
    public void RuleIds_AppendedAtEnd()
    {
        Assert.AreEqual(12, (int)EnemyRuleId.Charge);
        Assert.AreEqual(20, (int)EnemyRuleId.Lightning);
        Assert.AreEqual(28, (int)EnemyRuleId.Inferno);
        Assert.AreEqual(29, (int)EnemyRuleId.GolemLaser);
        Assert.AreEqual(30, (int)EnemyRuleId.Rockfall);
        Assert.AreEqual(31, (int)EnemyRuleId.GroundRift, "golem 2nd: GroundRift = 31");
        Assert.AreEqual(32, (int)EnemyRuleId.HeavyPunch, "golem boss: HeavyPunch = 32");
        Assert.AreEqual(32, Enum.GetValues(typeof(EnemyRuleId)).Cast<int>().Max(), "new ids are last");

        Assert.AreEqual((int)EnemyWindUp.Inferno + 1, (int)EnemyWindUp.GolemLaser);
        Assert.AreEqual((int)EnemyWindUp.Inferno + 2, (int)EnemyWindUp.Rockfall);
        Assert.AreEqual(17, (int)EnemyWindUp.Rockfall);
        Assert.AreEqual(18, (int)EnemyWindUp.GroundRift);

        // 모든 번호가 규칙 인스턴스를 가진다
        EnemyRuleSet all = ScriptableObject.CreateInstance<EnemyRuleSet>();
        created.Add(all);
        SerializedObject so = new SerializedObject(all);
        SerializedProperty rules = so.FindProperty("rules");
        rules.arraySize = 3;
        rules.GetArrayElementAtIndex(0).intValue = (int)EnemyRuleId.GolemLaser;
        rules.GetArrayElementAtIndex(1).intValue = (int)EnemyRuleId.Rockfall;
        rules.GetArrayElementAtIndex(2).intValue = (int)EnemyRuleId.GroundRift;
        so.ApplyModifiedPropertiesWithoutUndo();
        Assert.DoesNotThrow(() => EnemyRules.CreateBrain(all, EnemyCombatStyle.Melee));
    }

    // ══ 2~5. Golem5 레이저 ═════════════════════════════════

    // 2. 선 칸 = GridVision 시야선과 같은 칸: 거리 6 안 모든 방향에서 플레이어 칸에 닿고,
    //    플레이어 앞 선 칸에 벽을 하나 놓으면 시야선과 레이저가 함께 끊긴다
    [Test]
    public void Laser_LineMatchesLineOfSight()
    {
        EnemyController golem = CreateEnemy(Center, Center);
        List<Vector3Int> line = new List<Vector3Int>();
        int checkedWalls = 0;

        for (int dx = -6; dx <= 6; dx++)
        {
            for (int dy = -6; dy <= 6; dy++)
            {
                if (dx == 0 && dy == 0)
                    continue;

                Vector3Int target = Center + new Vector3Int(dx, dy, 0);
                line.Clear();
                Assert.IsTrue(GolemLaserRule.TraceLine(golem, target, 20, line), $"reaches {dx},{dy}");
                int targetIndex = line.IndexOf(target);
                Assert.GreaterOrEqual(targetIndex, 0, $"target on line {dx},{dy}");
                Assert.AreEqual(Chebyshev(Center, target) - 1, targetIndex, "one cell per step");
                Assert.AreEqual(20, line.Count, "continues past the player to the cap");

                for (int i = 0; i < targetIndex; i++)
                {
                    walls.SetTile(line[i], tile);
                    Assert.IsFalse(GridVision.HasLineOfSight(Center, target, walls), $"LOS cut by {line[i]}");
                    Assert.IsFalse(GolemLaserRule.TraceLine(golem, target, 20, null), $"laser cut by {line[i]}");
                    walls.SetTile(line[i], null);
                    checkedWalls++;
                }
            }
        }

        Assert.Greater(checkedWalls, 300);
    }

    // 3. 예고 조건: 비스듬해도 후보(0.5), 너무 멂·벽에 막힘·쿨타임·다른 예고 → 없음, 사이 적 → 있음
    [Test]
    public void Laser_WindUpConditions()
    {
        EnemyController golem = CreateEnemy(Center, Center + new Vector3Int(5, 2, 0));
        GolemLaserSettings settings = golem.gameObject.AddComponent<GolemLaserSettings>();
        GolemLaserRule rule = new GolemLaserRule();

        CombatCandidates candidates = Collect(rule, golem);
        CollectionAssert.AreEqual(new[] { "GolemLaserWindUp" }, Labels(candidates));
        Assert.AreEqual(0.5f, candidates[0].Score, 0.0001f);

        player.PlaceAtCell(Center + new Vector3Int(20, 3, 0));
        Assert.AreEqual(1, Collect(rule, golem).Count, "distance 20");
        Set(settings, "maxLineCells", 19);
        Assert.AreEqual(0, Collect(rule, golem).Count, "beyond the line length");
        Set(settings, "maxLineCells", 20);

        player.PlaceAtCell(Center + new Vector3Int(4, 0, 0));
        walls.SetTile(Center + new Vector3Int(2, 0, 0), tile);
        Assert.AreEqual(0, Collect(rule, golem).Count, "wall between");
        walls.SetTile(Center + new Vector3Int(2, 0, 0), null);

        CreateEnemy(Center + new Vector3Int(2, 0, 0), player.CurrentCell);
        Assert.AreEqual(1, Collect(rule, golem).Count, "enemy between does not block");

        golem.Memory.GolemLaserCooldownRemaining = 1;
        Assert.AreEqual(0, Collect(rule, golem).Count, "cooldown");
        golem.Memory.GolemLaserCooldownRemaining = 0;

        EnemyTelegraph.Begin(golem.Memory, EnemyWindUp.Charge);
        Assert.AreEqual(0, Collect(rule, golem).Count, "other wind-up");
        EnemyTelegraph.Clear(golem.Memory);

        golem.SetAlertState(EnemyAlertState.Unaware);
        Assert.AreEqual(0, Collect(rule, golem).Count, "not hostile");
    }

    // 4. 예고 칸: 플레이어를 지나 벽 앞까지, 적 칸 포함, 쿨타임 3 + 1
    [Test]
    public void Laser_TelegraphLine()
    {
        Vector3Int playerCell = Center + new Vector3Int(3, 1, 0);
        EnemyController golem = CreateLaser(playerCell);
        Vector3Int ally = Center + new Vector3Int(2, 1, 0);
        CreateEnemy(ally, playerCell);
        GolemLaserRule rule = new GolemLaserRule();

        Assert.IsTrue(Decide(rule, golem, out EnemyAction windUp));
        Assert.AreEqual(EnemyActionType.WindUp, windUp.Type);
        Assert.AreEqual(EnemyWindUp.GolemLaser, golem.Memory.PendingWindUp);
        Assert.AreEqual(4, golem.Memory.GolemLaserCooldownRemaining);
        List<Vector3Int> cells = golem.Memory.TelegraphCells;
        Assert.AreEqual(20, cells.Count, "cap 20 on open floor");
        Assert.IsTrue(cells.Contains(playerCell));
        Assert.IsTrue(cells.Contains(ally), "passes allies");
        Assert.IsTrue(cells.IndexOf(playerCell) < cells.Count - 1, "continues past the player");

        // 플레이어 뒤 벽 앞에서 멈춘다
        List<Vector3Int> open = new List<Vector3Int>(cells);
        EnemyTelegraph.Clear(golem.Memory);
        golem.Memory.GolemLaserCooldownRemaining = 0;
        walls.SetTile(open[5], tile);
        Assert.IsTrue(Decide(rule, golem, out _));
        CollectionAssert.AreEqual(open.Take(5).ToList(), golem.Memory.TelegraphCells, "stops before wall");
    }

    // 5. 다음 턴: 선 안 → SpellHit(2.0), 선 밖으로 비킴 → 헛침
    [Test]
    public void Laser_ExecutesOrWhiffs()
    {
        Vector3Int playerCell = Center + new Vector3Int(4, 2, 0);
        EnemyController golem = CreateLaser(playerCell);
        GolemLaserRule rule = new GolemLaserRule();

        Assert.IsTrue(Decide(rule, golem, out _), "wind up");
        Assert.IsTrue(Decide(rule, golem, out EnemyAction hit));
        Assert.AreEqual(EnemyActionType.SpellHit, hit.Type);
        Assert.AreEqual(2f, hit.DamageScale, 0.0001f);
        Assert.AreEqual(EnemyWindUp.None, golem.Memory.PendingWindUp);
        Assert.AreEqual(0, golem.Memory.TelegraphCells.Count);

        golem.Memory.GolemLaserCooldownRemaining = 0;
        Assert.IsTrue(Decide(rule, golem, out _), "wind up again");
        Vector3Int off = EnemyController.CardinalDirectionArray.Select(d => playerCell + d)
            .First(c => !EnemyTelegraph.Contains(golem.Memory, c));
        player.PlaceAtCell(off);
        LogAssert.Expect(LogType.Log, "TestGolem laser misses");
        Assert.IsTrue(Decide(rule, golem, out EnemyAction whiff));
        Assert.AreEqual(EnemyActionType.Wait, whiff.Type);
    }

    // ══ 6~10. Golem2 낙석 ══════════════════════════════════

    // 6. 예고 조건: 거리 3 → 후보(0.5), 4 → 없음, 시야 막힘·쿨타임 → 없음
    [Test]
    public void Rockfall_WindUpConditions()
    {
        EnemyController golem = CreateEnemy(Center, Center + new Vector3Int(3, 2, 0));
        golem.gameObject.AddComponent<RockfallSettings>();
        RockfallRule rule = new RockfallRule();

        CombatCandidates candidates = Collect(rule, golem);
        CollectionAssert.AreEqual(new[] { "RockfallWindUp" }, Labels(candidates));
        Assert.AreEqual(0.5f, candidates[0].Score, 0.0001f);

        player.PlaceAtCell(Center + new Vector3Int(4, 0, 0));
        Assert.AreEqual(0, Collect(rule, golem).Count, "distance 4");

        player.PlaceAtCell(Center + new Vector3Int(3, 0, 0));
        walls.SetTile(Center + new Vector3Int(1, 0, 0), tile);
        Assert.AreEqual(0, Collect(rule, golem).Count, "no line of sight");
        walls.SetTile(Center + new Vector3Int(1, 0, 0), null);

        golem.Memory.RockfallCooldownRemaining = 1;
        Assert.AreEqual(0, Collect(rule, golem).Count, "cooldown");
    }

    // 7. 돌진 뒤 잠금: 돌진 쿨타임 4로 예고한 턴 T(남은 5)부터 T+3(남은 2)까지 잠그고 T+4(남은 1)부터 푼다
    [Test]
    public void Rockfall_LockedAfterChargeWindUp()
    {
        EnemyController golem = CreateEnemy(Center, Center + new Vector3Int(2, 0, 0));
        RockfallSettings settings = golem.gameObject.AddComponent<RockfallSettings>();
        RockfallRule rule = new RockfallRule();

        golem.Memory.ChargeCooldownRemaining = 5;
        Assert.IsFalse(RockfallRule.IsLockedByCharge(golem, settings), "no ChargeSettings → no lock");

        ChargeSettings charge = golem.gameObject.AddComponent<ChargeSettings>();
        Set(charge, "cooldownTurns", 4);
        int[] remaining = { 5, 4, 3, 2, 1, 0 };
        bool[] locked = { true, true, true, true, false, false };
        for (int i = 0; i < remaining.Length; i++)
        {
            golem.Memory.ChargeCooldownRemaining = remaining[i];
            Assert.AreEqual(locked[i], RockfallRule.IsLockedByCharge(golem, settings), $"T+{i}");
            Assert.AreEqual(locked[i] ? 0 : 1, Collect(rule, golem).Count, $"candidates T+{i}");
        }
    }

    // 설계 7-3. 낙석 이펙트 칸: 카메라 화면 안 + 안개로 보이는 칸(F8 전체 보기면 모두)만, 상한을 넘으면 고르게 상한만큼
    [Test]
    public void Rockfall_ImpactCells_OnScreenVisibleAndCapped()
    {
        var telegraph = new List<Vector3Int>();
        for (int x = 0; x < Size; x++)
            for (int y = 0; y < Size; y++)
                telegraph.Add(new Vector3Int(x, y, 0));
        var result = new List<Vector3Int>();

        RockfallRule.PickImpactCells(telegraph, grid, null, null, 10000, result);
        Assert.AreEqual(telegraph.Count, result.Count, "no camera, no fog → all cells");

        Camera view = Track(new GameObject("TestCamera")).AddComponent<Camera>();
        view.orthographic = true;
        view.orthographicSize = 3f;
        view.aspect = 1f;
        view.transform.position = new Vector3(20.5f, 20.5f, -10f);
        RockfallRule.PickImpactCells(telegraph, grid, view, null, 10000, result);
        Assert.AreEqual(49, result.Count, "7x7 cells on screen");
        Assert.IsTrue(result.All(c => Mathf.Abs(c.x - 20) <= 3 && Mathf.Abs(c.y - 20) <= 3));

        RockfallRule.PickImpactCells(telegraph, grid, view, null, 10, result);
        Assert.AreEqual(10, result.Count, "cap");
        Assert.AreEqual(10, result.Distinct().Count(), "no duplicates");
        Assert.IsTrue(result.All(c => Mathf.Abs(c.x - 20) <= 3 && Mathf.Abs(c.y - 20) <= 3));
        Assert.Greater(result.Max(c => c.y) - result.Min(c => c.y), 3, "spread over the screen, not one corner");

        RockfallRule.PickImpactCells(telegraph, grid, view, null, 0, result);
        Assert.AreEqual(0, result.Count, "cap 0 → none");

        FogOfWar fog = Track(new GameObject("TestFog")).AddComponent<FogOfWar>();
        RockfallRule.PickImpactCells(telegraph, grid, view, fog, 10000, result);
        Assert.AreEqual(0, result.Count, "fog on, nothing visible yet");
        fog.ToggleDebugRevealAll();
        RockfallRule.PickImpactCells(telegraph, grid, view, fog, 10000, result);
        Assert.AreEqual(49, result.Count, "F8 reveal all → all on-screen cells");
    }

    // 8. 예고 칸: 반경 10 안 걸을 수 있는 칸(자기 칸 제외)만, 중복 없음, 칸 수 = 반올림(후보 × 0.7)에서 안전 칸 때문에 최대 1 적음,
    //    플레이어가 갈 수 있는 칸(제자리 + 상하좌우 빈 바닥) 중 최소 한 곳은 항상 비어 있다 (난수 300번)
    [Test]
    public void Rockfall_AreaAlwaysLeavesSafeCell()
    {
        Vector3Int playerCell = Center + new Vector3Int(2, 1, 0);
        EnemyController golem = CreateEnemy(Center, playerCell);
        RockfallSettings settings = golem.gameObject.AddComponent<RockfallSettings>();
        Vector3Int blockedByAlly = playerCell + Vector3Int.right;
        CreateEnemy(blockedByAlly, playerCell);
        walls.SetTile(playerCell + Vector3Int.up, tile);
        walls.SetTile(Center + new Vector3Int(-5, -5, 0), tile);

        int area = 0;
        for (int dx = -10; dx <= 10; dx++)
            for (int dy = -10; dy <= 10; dy++)
                if ((dx != 0 || dy != 0) && !walls.HasTile(Center + new Vector3Int(dx, dy, 0)))
                    area++;
        Assert.AreEqual(21 * 21 - 1 - 2, area);
        int expected = Mathf.Min(Mathf.FloorToInt(area * 0.7f + 0.5f), area - 1);

        Vector3Int[] reachable = { playerCell, playerCell + Vector3Int.down, playerCell + Vector3Int.left };
        HashSet<Vector3Int> safeSeen = new HashSet<Vector3Int>();
        for (int seed = 0; seed < 300; seed++)
        {
            Random.InitState(seed);
            EnemyTelegraph.Begin(golem.Memory, EnemyWindUp.Rockfall);
            Vector3Int safe = RockfallRule.MarkArea(golem, settings, playerCell, false);
            List<Vector3Int> cells = golem.Memory.TelegraphCells;

            Assert.AreEqual(expected, cells.Count, $"count seed {seed}");
            Assert.AreEqual(cells.Count, new HashSet<Vector3Int>(cells).Count, "no duplicates");
            foreach (Vector3Int cell in cells)
            {
                Assert.LessOrEqual(Chebyshev(Center, cell), 10);
                Assert.AreNotEqual(Center, cell);
                Assert.IsFalse(walls.HasTile(cell));
            }

            CollectionAssert.Contains(reachable, safe, "safe cell is reachable (not the wall, not the ally)");
            Assert.IsFalse(EnemyTelegraph.Contains(golem.Memory, safe), $"safe cell kept clear seed {seed}");
            safeSeen.Add(safe);
        }

        Assert.AreEqual(3, safeSeen.Count, "every reachable cell can be the safe one");
    }

    // 9. 기절 중에 예고하면 제자리가 안전하다 (규칙 경로, 난수 50번)
    [Test]
    public void Rockfall_StunnedPlayerOwnCellIsSafe()
    {
        Vector3Int playerCell = Center + new Vector3Int(1, 1, 0);
        EnemyController golem = CreateRockfall(playerCell);
        UnitStats playerStats = player.gameObject.AddComponent<UnitStats>();
        Awake(playerStats);
        StunnedStatus.Apply(playerStats, 1);
        Assert.AreEqual(1, player.GetComponent<StunnedStatus>().TurnsLeft);
        RockfallRule rule = new RockfallRule();

        for (int seed = 0; seed < 50; seed++)
        {
            Random.InitState(seed);
            EnemyTelegraph.Clear(golem.Memory);
            golem.Memory.RockfallCooldownRemaining = 0;
            Assert.IsTrue(Decide(rule, golem, out EnemyAction windUp));
            Assert.AreEqual(EnemyActionType.WindUp, windUp.Type);
            Assert.IsFalse(EnemyTelegraph.Contains(golem.Memory, playerCell), $"seed {seed}");
        }
    }

    // 10. 다음 턴: 예고 칸 안 → SpellHit(1.6), 안전 칸 → 헛침. 피해는 플레이어만 받는다
    [Test]
    public void Rockfall_ExecutesOnlyOnPlayer()
    {
        Vector3Int playerCell = Center + new Vector3Int(2, 0, 0);
        EnemyController golem = CreateRockfall(playerCell);
        UnitStats golemStats = golem.GetComponent<UnitStats>();
        Awake(golemStats);
        Set(golemStats, "attack", 10);
        RockfallRule rule = new RockfallRule();

        Assert.IsTrue(Decide(rule, golem, out _), "wind up");
        Assert.AreEqual(6, golem.Memory.RockfallCooldownRemaining);
        List<Vector3Int> marked = golem.Memory.TelegraphCells.Where(c => Chebyshev(c, Center) > 1).Take(2).ToList();

        // 다른 골렘이 예고 칸 하나에 서 있고, 플레이어는 다른 예고 칸으로 옮긴다
        EnemyController other = CreateEnemy(marked[0], playerCell);
        UnitStats otherStats = other.GetComponent<UnitStats>();
        Awake(otherStats);
        int otherHealth = otherStats.CurrentHealth;

        player.PlaceAtCell(marked[1]);
        UnitStats playerStats = player.gameObject.AddComponent<UnitStats>();
        Awake(playerStats);
        int playerHealth = playerStats.CurrentHealth;

        Assert.IsTrue(Decide(rule, golem, out EnemyAction hit));
        Assert.AreEqual(EnemyActionType.SpellHit, hit.Type);
        Assert.AreEqual(1.6f, hit.DamageScale, 0.0001f);
        Assert.Greater(golem.ExecuteSpellHit(hit.DamageScale), 0);
        Assert.Less(playerStats.CurrentHealth, playerHealth);
        Assert.AreEqual(otherHealth, otherStats.CurrentHealth, "other golems are not hit");

        // 안전 칸으로 비키면 헛친다
        golem.Memory.RockfallCooldownRemaining = 0;
        player.PlaceAtCell(playerCell);
        Assert.IsTrue(Decide(rule, golem, out _), "wind up again");
        Vector3Int safe = new[] { playerCell }.Concat(EnemyController.CardinalDirectionArray.Select(d => playerCell + d))
            .First(c => !EnemyTelegraph.Contains(golem.Memory, c) && EnemyController.GetEnemyAtCell(c) == null && c != Center);
        player.PlaceAtCell(safe);
        LogAssert.Expect(LogType.Log, "TestGolem rockfall misses");
        Assert.IsTrue(Decide(rule, golem, out EnemyAction miss));
        Assert.AreEqual(EnemyActionType.Wait, miss.Type);
    }

    // 11. 수백 칸 예고도 메시 하나로 그린다 (칸 × 4 정점, 같은 Version이면 다시 만들지 않음)
    [Test]
    public void Rockfall_TelegraphViewDrawsOneMesh()
    {
        EnemyController golem = CreateRockfall(Center + new Vector3Int(2, 0, 0));
        golem.gameObject.AddComponent<SpriteRenderer>();
        EnemyTelegraphView view = golem.gameObject.AddComponent<EnemyTelegraphView>();
        SerializedObject so = new SerializedObject(view);
        so.FindProperty("enemy").objectReferenceValue = golem;
        so.ApplyModifiedPropertiesWithoutUndo();

        Assert.IsTrue(Decide(new RockfallRule(), golem, out _));
        int cells = golem.Memory.TelegraphCells.Count;
        Assert.Greater(cells, 250);

        view.Refresh();
        created.Add(view.Visual.gameObject);
        created.Add(view.Mesh);
        Assert.AreEqual(cells * 4, view.Mesh.vertexCount);
        Assert.AreEqual(1, view.RebuildCount);
        view.Refresh();
        Assert.AreEqual(1, view.RebuildCount, "same version must not rebuild");
    }

    // ══ 12~14. 프리팹·그림·애니·소리 ═══════════════════════

    // 12. 그림 5장: 48x48 격자 8칸, PPU 32, Point, 압축 없음, 기준점 (0.5, 5/48), 이름 GolemN_0~7
    [Test]
    public void Sprites_SlicedLikeOtherRaces()
    {
        for (int n = 1; n <= 5; n++)
        {
            string path = $"Assets/Art/AbyssDungeon/Units/Golems/Golem{n}.png";
            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
            Assert.AreEqual(32f, importer.spritePixelsPerUnit, path);
            Assert.AreEqual(FilterMode.Point, importer.filterMode, path);
            Assert.AreEqual(TextureImporterCompression.Uncompressed, importer.textureCompression, path);

            Sprite[] sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().OrderBy(s => s.rect.x).ToArray();
            Assert.AreEqual(8, sprites.Length, path);
            for (int i = 0; i < 8; i++)
            {
                Assert.AreEqual($"Golem{n}_{i}", sprites[i].name);
                Assert.AreEqual(new Rect(i * 48, 0, 48, 48), sprites[i].rect);
                Assert.AreEqual(new Vector2(24f, 5f), sprites[i].pivot, sprites[i].name);
            }
        }
    }

    // 13. 프리팹 세 개: 독립 복사(Variant 아님), 능력치·경험치·소리·RuleSet·높이, 사망 연출 없음, 스킬 설정
    [Test]
    public void Prefabs_Configured()
    {
        GameObject golem2 = AssetDatabase.LoadAssetAtPath<GameObject>(Golem2Path);
        GameObject golem3 = AssetDatabase.LoadAssetAtPath<GameObject>(Golem3Path);
        GameObject golem5 = AssetDatabase.LoadAssetAtPath<GameObject>(Golem5Path);
        CreatureSounds sounds = AssetDatabase.LoadAssetAtPath<CreatureSounds>(SoundPath);

        AssertCommon(golem2, 2, 195, 19, 6, 1000, 1.25f, 2.6f, sounds);   // 능력치·경험치: Core cs:377 재조정
        // 보스 그림은 약 2.5칸 (48px / PPU 24 × 1.25, 사용자 결정으로 3칸에서 줄임)
        Transform bossVisual = golem2.transform.Find("Visual");
        Assert.AreEqual(2.5f, bossVisual.GetComponent<SpriteRenderer>().sprite.bounds.size.y * bossVisual.localScale.y, 0.0001f);
        // 능력치: Core cs:377 재조정 (전 Golem3 40/14/5, Golem5 26/13/3)
        AssertCommon(golem3, 3, 60, 15, 6, 230, 1f, 1.234375f, sounds);
        AssertCommon(golem5, 5, 40, 14, 3, 220, 1f, 1.296875f, sounds);

        Assert.AreEqual(SfxId.GolemAttack, sounds.meleeAttack);
        Assert.AreEqual(SfxId.StaffCast, sounds.rangedAttack);
        Assert.AreEqual(SfxId.HitStone, sounds.hit);
        Assert.AreEqual(SfxId.GolemAlert, sounds.alert);
        Assert.AreEqual(SfxId.GolemDeath, sounds.death);

        // Core cs:377: Golem3에 돌진(기절 1턴)과 SkeletonSwordChargeRuleSet이 생겼다
        Assert.AreEqual("SkeletonSwordChargeRuleSet", RuleSetOf(golem3).name);
        Assert.IsNotNull(golem3.GetComponent<EnemyTelegraphView>());
        Assert.AreEqual(1, golem3.GetComponent<ChargeSettings>().StunTurns);
        CollectionAssert.AreEqual(new[]
        {
            EnemyRuleId.Search, EnemyRuleId.Investigate, EnemyRuleId.Patrol, EnemyRuleId.HoldWhenHidden,
            EnemyRuleId.GolemLaser, EnemyRuleId.KeepDistance, EnemyRuleId.MeleeAttack, EnemyRuleId.Chase
        }, RuleSetOf(golem5).Rules);
        CollectionAssert.AreEqual(new[]
        {
            EnemyRuleId.Search, EnemyRuleId.Investigate, EnemyRuleId.Patrol, EnemyRuleId.HoldWhenHidden,
            EnemyRuleId.Charge, EnemyRuleId.Rockfall, EnemyRuleId.HeavyPunch, EnemyRuleId.MeleeAttack, EnemyRuleId.Chase
        }, RuleSetOf(golem2).Rules);

        GolemLaserSettings laser = golem5.GetComponent<GolemLaserSettings>();
        Assert.AreEqual(0.5f, laser.Chance, 0.0001f);
        Assert.AreEqual(1.5f, laser.DamageScale, 0.0001f);   // Core cs:377 (전 2)
        Assert.AreEqual(3, laser.CooldownTurns);
        Assert.AreEqual(20, laser.MaxLineCells);
        Assert.IsNotNull(laser.CastEffect);
        Assert.IsNotNull(laser.ImpactEffect);
        SerializedObject keep = new SerializedObject(golem5.GetComponent<KeepDistanceSettings>());
        Assert.AreEqual(2, keep.FindProperty("retreatWithin").intValue);
        Assert.AreEqual(3, keep.FindProperty("holdMin").intValue);
        Assert.AreEqual(5, keep.FindProperty("holdMax").intValue);

        ChargeSettings charge = golem2.GetComponent<ChargeSettings>();
        ChargeSettings gob4 = AssetDatabase.LoadAssetAtPath<GameObject>(Gob4Path).GetComponent<ChargeSettings>();
        Assert.AreEqual(0.5f, charge.WindUpChance, 0.0001f);
        Assert.AreEqual(2, charge.MinTriggerDistance);
        Assert.AreEqual(7, charge.MaxTriggerDistance);
        Assert.AreEqual(8, charge.MaxChargeCells);
        Assert.AreEqual(1.3f, charge.DamageScale, 0.0001f);
        Assert.AreEqual(4, charge.CooldownTurns);
        Assert.AreEqual(1, charge.StunTurns);
        Assert.AreEqual(gob4.StunIcon, charge.StunIcon);
        Assert.AreEqual(gob4.HitEffect, charge.HitEffect);
        Assert.AreEqual(0, charge.StaggerTurns);   // Core cs:377: 보스 돌진의 경직을 없앴다 (전 1, Gob4 경직 효과)
        Assert.IsNull(charge.StaggerEffect);

        RockfallSettings rockfall = golem2.GetComponent<RockfallSettings>();
        Assert.AreEqual(3, rockfall.UseDistance);
        Assert.AreEqual(10, rockfall.Radius);
        Assert.AreEqual(0.5f, rockfall.Coverage, 0.0001f);   // Core cs:377 (전 0.7)
        Assert.AreEqual(0.5f, rockfall.Chance, 0.0001f);
        Assert.AreEqual(1.3f, rockfall.DamageScale, 0.0001f);   // Core cs:377 (전 1.6)
        Assert.AreEqual(5, rockfall.CooldownTurns);
        Assert.AreEqual(2, rockfall.LockAfterChargeTurns);   // Core cs:377 (전 3)
        // 설계 7-3·7-4: 화면 안 예고 칸 전부(상한 60), 칸마다 0~0.4초 늦춤, 첫 돌에 흔들기 0.12·0.3초
        Assert.AreEqual(60, rockfall.MaxImpactEffects);
        Assert.AreEqual(0.4f, rockfall.MaxImpactDelay, 0.0001f);
        Assert.AreEqual(0.12f, rockfall.ShakeDistance, 0.0001f);
        Assert.AreEqual(0.3f, rockfall.ShakeDuration, 0.0001f);
        Assert.IsNotNull(rockfall.CastEffect);
        Assert.IsNotNull(rockfall.ImpactEffect);

        foreach (GameObject caster in new[] { golem2, golem5 })
        {
            SerializedObject view = new SerializedObject(caster.GetComponent<EnemyTelegraphView>());
            Assert.AreEqual(caster.GetComponent<EnemyController>(), view.FindProperty("enemy").objectReferenceValue);
            Object material = view.FindProperty("material").objectReferenceValue;
            Assert.AreEqual(TelegraphMaterialGuid, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(material)));
            Assert.IsNotNull(new SerializedObject(caster.GetComponent<UnitAttackEffects>()).FindProperty("staffOverheadPrefab").objectReferenceValue,
                "spell turns must not fall back to the sword overhead");
        }
    }

    // 13-2. 프리팹 세 개의 Animator: 컨트롤러 경로, Idle 클립(10fps, 반복, 8칸)
    // Golem2(보스)는 GolemBoss2 그림과 Golem2Boss 컨트롤러를 쓴다 (_ai_work/design_golem_boss_art.md)
    [Test]
    public void Prefabs_Animation()
    {
        AssertAnimation(AssetDatabase.LoadAssetAtPath<GameObject>(Golem3Path), 3);
        AssertAnimation(AssetDatabase.LoadAssetAtPath<GameObject>(Golem5Path), 5);
        AssertAnimation(AssetDatabase.LoadAssetAtPath<GameObject>(Golem2Path), 2);
    }

    private static EnemyRuleSet RuleSetOf(GameObject prefab) =>
        new SerializedObject(prefab.GetComponent<EnemyController>()).FindProperty("ruleSet").objectReferenceValue as EnemyRuleSet;

    private static void AssertCommon(GameObject prefab, int n, int hp, int attack, int defense, int experience, float scale,
        float barHeight, CreatureSounds sounds)
    {
        string name = $"Golem{n}";
        Assert.IsNotNull(prefab, name);
        Assert.AreEqual(name, prefab.name);
        Assert.AreEqual(PrefabAssetType.Regular, PrefabUtility.GetPrefabAssetType(prefab), "independent copy, not a variant");
        Assert.IsNull(prefab.GetComponent<UnitDeathMotion>(), "no death sheet: disappears at once");

        Transform visual = prefab.transform.Find("Visual");
        Assert.AreEqual(Vector3.one * scale, visual.localScale);
        Assert.AreEqual($"{SheetName(n)}_0", visual.GetComponent<SpriteRenderer>().sprite.name);

        SerializedObject stats = new SerializedObject(prefab.GetComponent<UnitStats>());
        Assert.AreEqual(hp, stats.FindProperty("maxHealth").intValue, name);
        Assert.AreEqual(attack, stats.FindProperty("attack").intValue, name);
        Assert.AreEqual(defense, stats.FindProperty("defense").intValue, name);
        Assert.AreEqual(experience, new SerializedObject(prefab.GetComponent<EnemyExperienceReward>()).FindProperty("experience").intValue);
        Assert.AreEqual(sounds, new SerializedObject(prefab.GetComponent<UnitSounds>()).FindProperty("sounds").objectReferenceValue);
        Assert.AreEqual(barHeight, new SerializedObject(prefab.GetComponent<UnitHealthBar>()).FindProperty("height").floatValue, 0.0001f);
        Assert.AreEqual(barHeight + 0.25f, new SerializedObject(prefab.GetComponent<UnitDamageText>()).FindProperty("height").floatValue, 0.0001f);
        Assert.AreEqual(barHeight + 0.25f, new SerializedObject(prefab.GetComponent<EnemyAlertIcon>()).FindProperty("height").floatValue, 0.0001f);
        Assert.IsFalse(new SerializedObject(prefab.GetComponent<EnemyController>()).FindProperty("logCombatScores").boolValue);
    }

    private static void AssertAnimation(GameObject prefab, int n)
    {
        string name = $"Golem{n}";
        Assert.IsNotNull(prefab, name);
        Transform visual = prefab.transform.Find("Visual");
        AnimatorController controller = visual.GetComponent<Animator>().runtimeAnimatorController as AnimatorController;
        string controllerName = n == 2 ? "Golem2Boss" : $"{name}_0";
        Assert.AreEqual($"Assets/Animations/Enemies/Golems/{name}/{controllerName}.controller", AssetDatabase.GetAssetPath(controller));
        AnimationClip clip = (AnimationClip)controller.layers[0].stateMachine.defaultState.motion;
        Assert.AreEqual(n == 2 ? "Golem2BossIdle" : $"{name}Idle", clip.name);
        Assert.AreEqual(10f, clip.frameRate);
        Assert.IsTrue(AnimationUtility.GetAnimationClipSettings(clip).loopTime);
        ObjectReferenceKeyframe[] keys = AnimationUtility.GetObjectReferenceCurve(clip,
            EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"));
        Assert.AreEqual(8, keys.Length);
        for (int i = 0; i < 8; i++)
        {
            Assert.AreEqual(i * 0.1f, keys[i].time, 0.0001f);
            Assert.AreEqual($"{SheetName(n)}_{i}", keys[i].value.name);
        }
    }

    // 보스 Golem2만 GolemBoss2 시트(PPU 24, 약 2.5칸)를 쓴다
    private static string SheetName(int n) => n == 2 ? "GolemBoss2" : $"Golem{n}";

    // 14. 보스 돌진 기절: 보스 프리팹의 돌진 설정으로 맞으면 1턴 기절하고, 그 뒤 2턴은 낙석을 쓰지 않는다 (Core cs:377: 전 3턴)
    [Test]
    public void Golem2_ChargeStunsThenLocksRockfall()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Golem2Path);
        GameObject boss = Track((GameObject)Object.Instantiate(prefab));
        boss.name = "TestBoss";
        EnemyController enemy = boss.GetComponent<EnemyController>();
        enemy.Initialize(grid, walls, floor, player);
        enemy.PlaceAtCell(Center);
        enemy.SetAlertState(EnemyAlertState.Hostile);
        player.PlaceAtCell(Center + new Vector3Int(5, 0, 0));
        Set(boss.GetComponent<ChargeSettings>(), "windUpChance", 1f);
        Set(boss.GetComponent<RockfallSettings>(), "chance", 1f);

        ChargeRule charge = new ChargeRule();
        RockfallRule rockfall = new RockfallRule();
        Assert.IsTrue(Decide(charge, enemy, out EnemyAction windUp), "distance 5 straight → charge wind-up");
        Assert.AreEqual(EnemyActionType.WindUp, windUp.Type);
        Assert.AreEqual(5, enemy.Memory.ChargeCooldownRemaining);

        UnitStats playerStats = player.gameObject.AddComponent<UnitStats>();
        Awake(playerStats);
        PlayerStunHandler.Apply(playerStats, boss.GetComponent<ChargeSettings>());
        Assert.AreEqual(1, player.GetComponent<StunnedStatus>().TurnsLeft, "one stunned turn");

        EnemyTelegraph.Clear(enemy.Memory);
        player.PlaceAtCell(Center + new Vector3Int(2, 0, 0));
        for (int turn = 1; turn <= 4; turn++)
        {
            enemy.Memory.ChargeCooldownRemaining--;   // BeginTurn과 같게
            int count = Collect(rockfall, enemy).Count;
            Assert.AreEqual(turn <= 2 ? 0 : 1, count, $"T+{turn}");
        }
    }

    // ══ 15. 할당 (Explicit) ════════════════════════════════
    //   EnemyRuleTests 13번과 같은 방법: ProfilerRecorder "GC Allocated In Frame" 중앙값, 빈 프레임과 비교.
    //   테스트 초반에는 에디터 잡음이 오래 걸리는 프레임에 더 섞여(같은 일이 처음 2.7 MB, 끝에서 0 B) 경우마다 최대 3번 재고 가장 작은 값을 쓴다.
    //   실제 할당은 매번 같은 양이 잡히므로 숨겨지지 않는다: 같은 테스트의 양성 대조(32 B 배열)가 반드시 넘어야 한다.

    private const int MeasuredFrames = 12;

    [UnityTest, Explicit("할당 측정: 이름을 지정해서 실행"), Category("Perf")]
    public IEnumerator Alloc_GolemDecisions()
    {
        EnemyController laser = CreateEnemy(Center, Center + new Vector3Int(4, 2, 0));
        Set(laser.gameObject.AddComponent<GolemLaserSettings>(), "chance", 1f);   // 매번 예고(선 긋기) 길을 잰다
        laser.gameObject.AddComponent<KeepDistanceSettings>();
        CombatChoiceRule laserChoice = new CombatChoiceRule(new ICombatOption[]
            { new GolemLaserRule(), new KeepDistanceRule(), new MeleeAttackRule() });

        EnemyController boss = CreateEnemy(Center + new Vector3Int(0, -6, 0), player.CurrentCell);
        boss.gameObject.AddComponent<ChargeSettings>();
        Set(boss.gameObject.AddComponent<RockfallSettings>(), "chance", 1f);
        CombatChoiceRule bossChoice = new CombatChoiceRule(new ICombatOption[]
            { new ChargeRule(), new RockfallRule(), new MeleeAttackRule() });
        Vector3Int bossNear = Center + new Vector3Int(2, 0, 0);

        List<string> over = new List<string>();

        // 레이저: 예고(선 긋기) 또는 거리 유지를 매번 고른다. 결정 4,000번
        yield return Measure("Golem5 레이저 예고·거리 유지", 4000, over, () =>
        {
            EnemyTelegraph.Clear(laser.Memory);
            laser.Memory.GolemLaserCooldownRemaining = 0;
            laserChoice.TryDecide(new EnemyContext(laser, true), out _);
        });

        // 낙석: 예고(반경 10 칸 고르기) 또는 근접. 낙석 판정이 무거워 결정 500번
        boss.PlaceAtCell(bossNear);
        yield return Measure("Golem2 낙석 예고(돌진 잠금 판정 포함)", 500, over, () =>
        {
            EnemyTelegraph.Clear(boss.Memory);
            boss.Memory.RockfallCooldownRemaining = 0;
            boss.Memory.ChargeCooldownRemaining = 2;
            bossChoice.TryDecide(new EnemyContext(boss, true), out _);
            boss.Memory.ChargeCooldownRemaining = 0;
            bossChoice.TryDecide(new EnemyContext(boss, true), out _);
        });

        // 골렘 2차: Golem4 지면 가르기 한 번 전체(예고 + 갈라짐 3턴)와 Golem1 바위 던지기 예고. 결정 4,000번
        EnemyController rift = CreateEnemy(player.CurrentCell + new Vector3Int(0, -4, 0), player.CurrentCell);
        Set(rift.gameObject.AddComponent<GroundRiftSettings>(), "chance", 1f);
        CombatChoiceRule riftChoice = new CombatChoiceRule(new ICombatOption[] { new GroundRiftRule(), new MeleeAttackRule() });
        yield return Measure("Golem4 지면 가르기 예고·갈라짐", 4000, over, () =>
        {
            if (rift.Memory.PendingWindUp == EnemyWindUp.None)
                rift.Memory.GroundRiftCooldownRemaining = 0;
            riftChoice.TryDecide(new EnemyContext(rift, true), out _);
        });

        EnemyController rock = CreateEnemy(player.CurrentCell + new Vector3Int(-3, 3, 0), player.CurrentCell);
        Set(rock.gameObject.AddComponent<EnemyFireballSettings>(), "chance", 1f);
        CombatChoiceRule rockChoice = new CombatChoiceRule(new ICombatOption[] { new FireballRule(), new MeleeAttackRule() });
        yield return Measure("Golem1 바위 던지기 예고", 4000, over, () =>
        {
            EnemyTelegraph.Clear(rock.Memory);
            rock.Memory.FireballCooldownRemaining = 0;
            rockChoice.TryDecide(new EnemyContext(rock, true), out _);
        });

        // 양성 대조: 결정마다 32 B 배열 하나(실제 64 B)를 만들면 3번 중 가장 작은 값도 허용치를 넘어야 한다
        object[] sink = new object[4000];
        int next = 0;
        List<string> control = new List<string>();
        yield return Measure("양성 대조 byte[32]", 4000, control, () => sink[next++ % sink.Length] = new byte[32]);
        GC.KeepAlive(sink);

        CollectionAssert.IsEmpty(over);
        Assert.AreEqual(1, control.Count, "the measurement must catch deliberate allocations");
    }

    // 결정 하나에 4 B 미만 (EnemyRuleTests와 같은 허용치 비율)
    private static IEnumerator Measure(string scenario, int decisions, List<string> over, Action decide)
    {
        void Work()
        {
            for (int i = 0; i < decisions; i++)
                decide();
        }

        Work();   // 첫 호출(캐시 채우기, 목록 용량 늘리기, JIT)은 측정 밖에서

        double smallest = double.MaxValue;
        for (int attempt = 1; attempt <= 3 && smallest > decisions * 4.0; attempt++)
        {
            FrameResult result = new FrameResult();
            yield return MeasureOnce(Work, result);
            smallest = Math.Min(smallest, result.Extra);
            Debug.Log($"ALLOC_RESULT {scenario} ({attempt}번째): 결정 {decisions}번, 빈 프레임 중앙값 {result.Empty:0} B, " +
                      $"측정 프레임 중앙값 {result.Work:0} B, 차이 {result.Extra:0} B");
        }

        if (smallest > decisions * 4.0)
            over.Add($"{scenario}: {smallest:0} B");
    }

    private sealed class FrameResult
    {
        public double Empty;
        public double Work;
        public double Extra => Work - Empty;
    }

    private static IEnumerator MeasureOnce(Action work, FrameResult result)
    {
        using ProfilerRecorder bytes = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
        using ProfilerRecorder count = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocation In Frame Count");
        yield return PerfBenchmarks.WaitForQuietEditor(count, new PerfBenchmarks.QuietWait());

        long[] emptyBytes = new long[MeasuredFrames];
        long[] workBytes = new long[MeasuredFrames];
        for (int i = 0; i < MeasuredFrames; i++)
        {
            yield return null;
            emptyBytes[i] = bytes.LastValue;
            work();
            yield return null;
            workBytes[i] = bytes.LastValue;
        }

        result.Empty = Median(emptyBytes);
        result.Work = Median(workBytes);
    }

    private static double Median(long[] values)
    {
        Array.Sort(values);
        int middle = values.Length / 2;
        return values.Length % 2 == 1 ? values[middle] : (values[middle - 1] + values[middle]) / 2.0;
    }
}
