using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// 골렘 2차 (_ai_work/design_golem2.md 7절): Golem1 바위 던지기, Golem4 지면 가르기, Golem2 분노·석상 깨어남 이벤트, 프리팹·그림.
// 41x41 바닥 가운데(20,20)에 시전자를 두고 확률을 1로 고정해서 판단을 검사한다 (GolemTests와 같은 준비).
public class Golem2Tests
{
    private const string PrefabDir = "Assets/Prefabs/Enemies/Golems/";
    private const string Gob4Path = "Assets/Prefabs/Enemies/Goblins/Gob4.prefab";
    private const string Gob5Path = "Assets/Prefabs/Enemies/Goblins/Gob5.prefab";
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
            if (obj != null) Object.DestroyImmediate(obj);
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

    private EnemyController CreateEnemy(Vector3Int cell, Vector3Int playerCell, string name = "TestGolem")
    {
        GameObject go = Track(new GameObject(name));
        Awake(go.AddComponent<UnitStats>());
        EnemyController enemy = go.AddComponent<EnemyController>();
        Place(enemy, cell, playerCell);
        return enemy;
    }

    // 프리팹 그대로 복사해서 놓는다 (설정 값을 실제 프리팹에서 읽는다)
    private EnemyController CreateFromPrefab(string path, Vector3Int cell, Vector3Int playerCell)
    {
        GameObject go = Track((GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path)));
        go.name = "TestPrefab";
        Awake(go.GetComponent<UnitStats>());
        EnemyController enemy = go.GetComponent<EnemyController>();
        Place(enemy, cell, playerCell);
        return enemy;
    }

    private void Place(EnemyController enemy, Vector3Int cell, Vector3Int playerCell)
    {
        enemy.Initialize(grid, walls, floor, player);
        enemy.PlaceAtCell(cell);
        enemy.SetAlertState(EnemyAlertState.Hostile);
        EnemyController.AllEnemies.Add(enemy);   // EditMode에서는 OnEnable이 불리지 않아 칸 색인에 직접 넣는다
        player.PlaceAtCell(playerCell);
    }

    private EnemyController CreateRift(Vector3Int playerCell)
    {
        EnemyController enemy = CreateEnemy(Center, playerCell);
        Set(enemy.gameObject.AddComponent<GroundRiftSettings>(), "chance", 1f);
        return enemy;
    }

    private static void Set(Object target, string field, float value)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty property = so.FindProperty(field);
        if (property.propertyType == SerializedPropertyType.Integer) property.intValue = (int)value;
        else property.floatValue = value;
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
        for (int i = 0; i < candidates.Count; i++) labels[i] = candidates[i].Label;
        return labels;
    }

    private static bool Decide(IEnemyRule rule, EnemyController enemy, out EnemyAction action) =>
        rule.TryDecide(new EnemyContext(enemy, true), out action);

    private static UnitStats Awake(UnitStats stats)
    {
        typeof(UnitStats).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(stats, null);
        return stats;
    }

    // HP를 꽉 채운 뒤 ratio 이하로 남긴다. 버림을 써서 최대 HP가 홀수여도(Golem2 195) 50%가 분노 기준을 넘지 않게 한다
    private static void SetHealth(UnitStats stats, float ratio)
    {
        Awake(stats);
        int damage = stats.MaxHealth - Mathf.FloorToInt(stats.MaxHealth * ratio);
        if (damage > 0) stats.ApplyCalculatedDamage(damage);
    }

    private static readonly Vector3Int[] Eight =
    {
        new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(1, 1, 0), new(1, -1, 0), new(-1, 1, 0), new(-1, -1, 0)
    };

    // ══ 1. Golem1 바위 던지기 (FireballRule 재사용) ═════════

    // 거리 1·6이면 예고 없음, 2~5면 예고, 시야선 없으면 없음.
    // 예고 칸 = 플레이어보다 Golem1 쪽 한 칸 앞을 가운데로 한 3x3(벽·Golem1 칸 제외, 2026-11-25 사용자 결정). 뒤로 물러나면 헛침
    [Test]
    public void Golem1_RockThrow()
    {
        EnemyController golem = CreateFromPrefab(PrefabDir + "Golem1.prefab", Center, Center + new Vector3Int(3, 0, 0));
        Set(golem.GetComponent<EnemyFireballSettings>(), "chance", 1f);
        // 기존 방식(플레이어보다 한 칸 앞 가운데) 검사. Golem1 프리팹은 이제 플레이어 칸 가운데(Golem14FxTests)
        SerializedObject fireball = new SerializedObject(golem.GetComponent<EnemyFireballSettings>());
        fireball.FindProperty("centerOnPlayer").boolValue = false;
        fireball.ApplyModifiedPropertiesWithoutUndo();
        FireballRule rule = new FireballRule();

        foreach ((int distance, int expected) in new[] { (1, 0), (2, 1), (3, 1), (5, 1), (6, 0) })
        {
            player.PlaceAtCell(Center + new Vector3Int(distance, distance > 3 ? 1 : 0, 0));
            Assert.AreEqual(expected, Collect(rule, golem).Count, $"distance {distance}");
        }

        player.PlaceAtCell(Center + new Vector3Int(3, 0, 0));
        walls.SetTile(Center + new Vector3Int(1, 0, 0), tile);
        Assert.AreEqual(0, Collect(rule, golem).Count, "no line of sight");
        walls.SetTile(Center + new Vector3Int(1, 0, 0), null);

        // 3x3, 가운데 = (2,0)이 첫 칸, 벽 칸은 빠진다
        Vector3Int playerCell = Center + new Vector3Int(3, 0, 0);
        walls.SetTile(playerCell + Vector3Int.up, tile);
        Assert.IsTrue(Decide(rule, golem, out EnemyAction windUp));
        Assert.AreEqual(EnemyActionType.WindUp, windUp.Type);
        Vector3Int ahead = Center + new Vector3Int(2, 0, 0);
        Assert.AreEqual(ahead, golem.Memory.TelegraphCells[0], "center first (impact point)");
        CollectionAssert.AreEquivalent(Square(ahead).Where(c => c != playerCell + Vector3Int.up).ToList(), golem.Memory.TelegraphCells);
        Assert.AreEqual(4, golem.Memory.FireballCooldownRemaining, "cooldown 3 + 1");

        // 옆으로 한 칸은 아직 안 (위는 벽이라 아래로), 뒤로 한 칸 물러나면 밖 → 헛친다
        Assert.IsTrue(EnemyTelegraph.Contains(golem.Memory, playerCell + Vector3Int.down), "sideways step stays inside");
        player.PlaceAtCell(playerCell + Vector3Int.right);
        LogAssert.Expect(LogType.Log, "TestPrefab whiffs");
        Assert.IsTrue(Decide(rule, golem, out EnemyAction whiff));
        Assert.AreEqual(EnemyActionType.Wait, whiff.Type);

        // 제자리면 맞는다 (공격력 × 1.3)
        golem.Memory.FireballCooldownRemaining = 0;
        player.PlaceAtCell(playerCell);
        Assert.IsTrue(Decide(rule, golem, out _));
        Assert.IsTrue(Decide(rule, golem, out EnemyAction hit));
        Assert.AreEqual(EnemyActionType.SpellHit, hit.Type);
        Assert.AreEqual(1.3f, hit.DamageScale, 0.0001f);

        // 대각: 가운데는 대각으로 한 칸 앞. 거리 2 직선: 3x3에 Golem1 칸이 걸리면 그 칸은 빠진다
        walls.SetTile(playerCell + Vector3Int.up, null);
        foreach ((Vector3Int offset, Vector3Int center, int count) in new[]
                 {
                     (new Vector3Int(3, 3, 0), new Vector3Int(2, 2, 0), 9),
                     (new Vector3Int(-2, 0, 0), new Vector3Int(-1, 0, 0), 8),
                 })
        {
            EnemyTelegraph.Clear(golem.Memory);
            golem.Memory.FireballCooldownRemaining = 0;
            player.PlaceAtCell(Center + offset);
            Assert.IsTrue(Decide(rule, golem, out _));
            Assert.AreEqual(Center + center, golem.Memory.TelegraphCells[0], offset.ToString());
            Assert.AreEqual(count, golem.Memory.TelegraphCells.Count, offset.ToString());
            Assert.IsFalse(golem.Memory.TelegraphCells.Contains(Center), "never the caster cell");
            Assert.IsTrue(golem.Memory.TelegraphCells.Contains(Center + offset), "player cell is inside");
        }
    }

    private static List<Vector3Int> Square(Vector3Int center)
    {
        var cells = new List<Vector3Int>();
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                cells.Add(center + new Vector3Int(dx, dy, 0));
        return cells;
    }

    // ══ 2~7. Golem4 지면 가르기 ════════════════════════════

    // 2. 예고 조건: 8방향 일직선 2~6칸만. 비스듬함·1칸·7칸·시야선 막힘·쿨타임·다른 예고 → 없음
    [Test]
    public void Rift_WindUpConditions()
    {
        EnemyController golem = CreateEnemy(Center, Center + new Vector3Int(4, 0, 0));
        GroundRiftSettings settings = golem.gameObject.AddComponent<GroundRiftSettings>();
        GroundRiftRule rule = new GroundRiftRule();

        CombatCandidates candidates = Collect(rule, golem);
        CollectionAssert.AreEqual(new[] { "GroundRiftWindUp" }, Labels(candidates));
        Assert.AreEqual(0.4f, candidates[0].Score, 0.0001f);

        foreach (Vector3Int direction in Eight)
            for (int distance = 1; distance <= 7; distance++)
            {
                player.PlaceAtCell(Center + direction * distance);
                Assert.AreEqual(distance >= 2 && distance <= 6 ? 1 : 0, Collect(rule, golem).Count, $"{direction} x{distance}");
            }

        foreach (Vector3Int oblique in new[] { new Vector3Int(3, 1, 0), new Vector3Int(-2, 5, 0), new Vector3Int(4, -3, 0) })
        {
            player.PlaceAtCell(Center + oblique);
            Assert.AreEqual(0, Collect(rule, golem).Count, $"oblique {oblique}");
        }

        player.PlaceAtCell(Center + new Vector3Int(4, 4, 0));
        walls.SetTile(Center + new Vector3Int(2, 2, 0), tile);
        Assert.AreEqual(0, Collect(rule, golem).Count, "wall between");
        walls.SetTile(Center + new Vector3Int(2, 2, 0), null);
        Assert.AreEqual(1, Collect(rule, golem).Count);

        golem.Memory.GroundRiftCooldownRemaining = 1;
        Assert.AreEqual(0, Collect(rule, golem).Count, "cooldown");
        golem.Memory.GroundRiftCooldownRemaining = 0;

        EnemyTelegraph.Begin(golem.Memory, EnemyWindUp.Charge);
        Assert.AreEqual(0, Collect(rule, golem).Count, "other wind-up");
        EnemyTelegraph.Clear(golem.Memory);

        golem.SetAlertState(EnemyAlertState.Unaware);
        Assert.AreEqual(0, Collect(rule, golem).Count, "not hostile");
    }

    // 3. 예고 칸: Golem4 다음 칸부터 6칸(플레이어를 지나서도), 벽·막힌 칸 앞에서 끊김, 다른 적 칸은 지나감
    [Test]
    public void Rift_TelegraphLine()
    {
        Vector3Int direction = new Vector3Int(1, -1, 0);
        EnemyController golem = CreateRift(Center + direction * 3);
        EnemyController ally = CreateEnemy(Center + direction * 2, player.CurrentCell, "Ally");
        GroundRiftRule rule = new GroundRiftRule();

        Assert.IsTrue(Decide(rule, golem, out EnemyAction windUp));
        Assert.AreEqual(EnemyActionType.WindUp, windUp.Type);
        Assert.AreEqual(EnemyWindUp.GroundRift, golem.Memory.PendingWindUp);
        CollectionAssert.AreEqual(Enumerable.Range(1, 6).Select(i => Center + direction * i).ToList(), golem.Memory.TelegraphCells);
        Assert.IsTrue(golem.Memory.TelegraphCells.Contains(ally.CurrentCell), "passes allies");
        Assert.AreEqual(3 + 5 + 1, golem.Memory.GroundRiftCooldownRemaining, "3 crack turns + cooldown 5 + 1");

        EnemyTelegraph.Clear(golem.Memory);
        golem.Memory.GroundRiftCooldownRemaining = 0;
        walls.SetTile(Center + direction * 5, tile);
        Assert.IsTrue(Decide(rule, golem, out _));
        Assert.AreEqual(4, golem.Memory.TelegraphCells.Count, "stops before the wall");
    }

    // 4. 번지기: 턴마다 가까운 2칸이 예고에서 지워진다. 그동안 근접 후보가 있어도 지면 가르기만 고른다(제자리).
    //    갈라진 칸에 플레이어가 있으면 SpellHit(1.5) 한 번, 두 번째 갈라짐에 또 있어도 맞지 않는다. 마지막 턴에 예고가 지워진다
    [Test]
    public void Rift_CracksTwoPerTurnAndHitsOnce()
    {
        Vector3Int direction = Vector3Int.up;
        EnemyController golem = CreateRift(Center + direction * 2);
        CombatChoiceRule choice = new CombatChoiceRule(new ICombatOption[] { new GroundRiftRule(), new MeleeAttackRule() });

        Assert.IsTrue(choice.TryDecide(new EnemyContext(golem, true), out EnemyAction windUp));
        Assert.AreEqual(EnemyActionType.WindUp, windUp.Type);
        List<Vector3Int> line = new List<Vector3Int>(golem.Memory.TelegraphCells);
        Assert.AreEqual(6, line.Count);

        // 1턴: 플레이어가 둘째 칸 → 맞음
        Assert.IsTrue(choice.TryDecide(new EnemyContext(golem, true), out EnemyAction first));
        Assert.AreEqual(EnemyActionType.SpellHit, first.Type);
        Assert.AreEqual(1.5f, first.DamageScale, 0.0001f);
        CollectionAssert.AreEqual(line.Skip(2).ToList(), golem.Memory.TelegraphCells);
        Assert.IsTrue(golem.Memory.GroundRiftPlayerHit);

        // 2턴: 플레이어가 셋째 칸(이번에 갈라짐)으로 옮겨도 이미 맞았으니 헛침, Golem4 옆이어도 근접 공격하지 않음
        player.PlaceAtCell(line[2]);
        Assert.IsTrue(choice.TryDecide(new EnemyContext(golem, true), out EnemyAction second));
        Assert.AreEqual(EnemyActionType.Wait, second.Type);
        CollectionAssert.AreEqual(line.Skip(4).ToList(), golem.Memory.TelegraphCells);

        player.PlaceAtCell(Center + Vector3Int.right);
        Assert.IsTrue(choice.TryDecide(new EnemyContext(golem, true), out EnemyAction third));
        Assert.AreEqual(EnemyActionType.Wait, third.Type, "stays put even when the player is adjacent");
        Assert.AreEqual(EnemyWindUp.None, golem.Memory.PendingWindUp);
        Assert.AreEqual(0, golem.Memory.TelegraphCells.Count);
        Assert.AreEqual(6, golem.Memory.GroundRiftStep);
        Assert.AreEqual(Center, golem.CurrentCell);
    }

    // 5. 비키면 0번 맞음, 짧은 줄(3칸)은 2턴에 끝남, 마지막 턴 뒤 쿨타임 = 5 + 1 (예고 때 정한 값이 그때 딱 남는다)
    [Test]
    public void Rift_ShortLineAndCooldown()
    {
        Vector3Int direction = Vector3Int.left;
        EnemyController golem = CreateRift(Center + direction * 3);
        walls.SetTile(Center + direction * 4, tile);
        GroundRiftRule rule = new GroundRiftRule();

        Assert.IsTrue(Decide(rule, golem, out _));
        Assert.AreEqual(3, golem.Memory.TelegraphCells.Count);
        Assert.AreEqual(2 + 5 + 1, golem.Memory.GroundRiftCooldownRemaining);

        player.PlaceAtCell(Center + new Vector3Int(-3, 2, 0));   // 줄 밖
        for (int turn = 1; turn <= 2; turn++)
        {
            golem.Memory.GroundRiftCooldownRemaining--;   // BeginTurn과 같게
            Assert.IsTrue(Decide(rule, golem, out EnemyAction crack));
            Assert.AreEqual(EnemyActionType.Wait, crack.Type, $"turn {turn}");
        }
        Assert.AreEqual(EnemyWindUp.None, golem.Memory.PendingWindUp, "done after two turns");
        Assert.IsFalse(golem.Memory.GroundRiftPlayerHit);
        Assert.AreEqual(5 + 1, golem.Memory.GroundRiftCooldownRemaining, "cooldown counted from the last crack turn");
    }

    // 6. 번지는 도중 죽으면 예고가 지워진다 (기존 사망 처리 EnemyController.OnDied)
    [Test]
    public void Rift_ClearedOnDeath()
    {
        EnemyController golem = CreateRift(Center + new Vector3Int(4, 4, 0));
        GroundRiftRule rule = new GroundRiftRule();
        Assert.IsTrue(Decide(rule, golem, out _));
        Assert.IsTrue(Decide(rule, golem, out _));
        Assert.AreEqual(4, golem.Memory.TelegraphCells.Count);

        typeof(EnemyController).GetMethod("OnDied", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(golem, null);
        Assert.AreEqual(EnemyWindUp.None, golem.Memory.PendingWindUp);
        Assert.AreEqual(0, golem.Memory.TelegraphCells.Count);
    }

    // 7. 실제 피해는 플레이어만: 갈라진 칸에 선 다른 골렘은 맞지 않는다
    [Test]
    public void Rift_DamagesOnlyPlayer()
    {
        EnemyController golem = CreateRift(Center + new Vector3Int(1, 0, 0) * 2);
        Set(golem.GetComponent<UnitStats>(), "attack", 10);
        Awake(golem.GetComponent<UnitStats>());
        EnemyController other = CreateEnemy(Center + Vector3Int.right, player.CurrentCell, "Other");
        UnitStats otherStats = other.GetComponent<UnitStats>();
        int otherHealth = otherStats.CurrentHealth;
        UnitStats playerStats = Awake(player.gameObject.AddComponent<UnitStats>());
        int playerHealth = playerStats.CurrentHealth;

        GroundRiftRule rule = new GroundRiftRule();
        Assert.IsTrue(Decide(rule, golem, out _));
        Assert.IsTrue(Decide(rule, golem, out EnemyAction hit));
        Assert.AreEqual(EnemyActionType.SpellHit, hit.Type);
        Assert.Greater(golem.ExecuteSpellHit(hit.DamageScale), 0);
        Assert.Less(playerStats.CurrentHealth, playerHealth);
        Assert.AreEqual(otherHealth, otherStats.CurrentHealth);
    }

    // ══ 8~9. Golem2 분노·깨어남 ════════════════════════════

    // 8. 분노: HP 51% → 그대로(0.5), 50%·20% → ×1.5 (돌진·낙석). BossRageSettings 없는 Gob4 돌진은 체력이 낮아도 그대로
    [Test]
    public void Golem2_RageRaisesChargeAndRockfall()
    {
        foreach ((float ratio, float expected) in new[] { (0.51f, 0.5f), (0.5f, 0.75f), (0.2f, 0.75f) })
        {
            EnemyController boss = CreateFromPrefab(PrefabDir + "Golem2.prefab", Center, Center + new Vector3Int(5, 0, 0));
            SetHealth(boss.GetComponent<UnitStats>(), ratio);
            Assert.AreEqual(expected, Collect(new ChargeRule(), boss)[0].Score, 0.0001f, $"charge at {ratio}");
            player.PlaceAtCell(Center + new Vector3Int(2, 1, 0));
            Assert.AreEqual(expected, Collect(new RockfallRule(), boss)[0].Score, 0.0001f, $"rockfall at {ratio}");
            EnemyController.AllEnemies.Clear();
            Object.DestroyImmediate(boss.gameObject);
        }

        EnemyController gob4 = CreateFromPrefab(Gob4Path, Center, Center + new Vector3Int(3, 0, 0));
        Assert.IsNull(gob4.GetComponent<BossRageSettings>());
        SetHealth(gob4.GetComponent<UnitStats>(), 0.1f);
        CombatCandidates charge = Collect(new ChargeRule(), gob4);
        Assert.AreEqual(1, charge.Count);
        Assert.AreEqual(0.5f, charge[0].Score, 0.0001f, "Gob4 charge unchanged");
    }

    // 9. 깨어남 이벤트: 50% 아래로 처음 내려갈 때 한 번, 회복 뒤 다시 내려가도 0번, 한 방에 죽으면 0번
    [Test]
    public void Golem2_AwakenEventOnce()
    {
        int fired = 0;
        void Count(EnemyController boss) => fired++;
        GolemAwakenOnRage.Enraged += Count;
        try
        {
            GolemAwakenOnRage awaken = Track(new GameObject("Boss")).AddComponent<GolemAwakenOnRage>();
            awaken.OnHealthChanged(81, 160);
            Assert.AreEqual(0, fired, "51%");
            awaken.OnHealthChanged(80, 160);
            Assert.AreEqual(1, fired, "50%");
            awaken.OnHealthChanged(160, 160);
            awaken.OnHealthChanged(30, 160);
            Assert.AreEqual(1, fired, "only once");

            GolemAwakenOnRage killed = Track(new GameObject("Boss2")).AddComponent<GolemAwakenOnRage>();
            killed.OnHealthChanged(0, 160);
            Assert.AreEqual(1, fired, "killed in one hit from above half");
            Assert.IsFalse(killed.Fired);
        }
        finally { GolemAwakenOnRage.Enraged -= Count; }
    }

    // ══ 10. 프리팹 ═════════════════════════════════════════

    // Golem1·Golem4: Golem3 독립 복사, 능력치·경험치·소리·RuleSet·설정 값·예고 표시, 사망 연출 없음(Idle 애니는 Prefabs_Animation).
    // Golem2: 분노(0.5, 1.5)·깨어남 추가, 기존 돌진·낙석 값 그대로. Gob5 화염구 값 그대로
    [Test]
    public void Prefabs_Configured()
    {
        CreatureSounds sounds = AssetDatabase.LoadAssetAtPath<CreatureSounds>(SoundPath);
        GameObject golem1 = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "Golem1.prefab");
        GameObject golem4 = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "Golem4.prefab");
        GameObject golem2 = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "Golem2.prefab");
        // 능력치: Core cs:377 재조정 (전 Golem1 34/13/4, Golem4 34/15/4)
        AssertGolem(golem1, 1, 48, 14, 4, 225, 1.390625f, sounds, EnemyRuleId.Fireball);
        AssertGolem(golem4, 4, 52, 16, 5, 240, 1.296875f, sounds, EnemyRuleId.GroundRift);

        EnemyFireballSettings rock = golem1.GetComponent<EnemyFireballSettings>();
        Assert.AreEqual(EnemyFireballSettings.AreaShape.SquareAhead, rock.Area);
        Assert.AreEqual(0.35f, rock.Chance, 0.0001f);
        Assert.AreEqual(2, rock.MinRange);
        Assert.AreEqual(5, rock.MaxRange);
        Assert.AreEqual(1.3f, rock.DamageScale, 0.0001f);
        Assert.AreEqual(3, rock.CooldownTurns);
        Assert.IsNotNull(rock.CastEffect);
        Assert.IsNull(rock.MissileEffect, "rock lands at once");
        Assert.AreEqual(golem2.GetComponent<RockfallSettings>().ImpactEffect, rock.ImpactEffect, "same impact as the boss rockfall");
        Assert.IsNull(golem1.GetComponent<GroundRiftSettings>());

        GroundRiftSettings rift = golem4.GetComponent<GroundRiftSettings>();
        Assert.AreEqual(0.4f, rift.Chance, 0.0001f);
        Assert.AreEqual(2, rift.MinRange);
        Assert.AreEqual(6, rift.MaxRange);
        Assert.AreEqual(6, rift.Length);
        Assert.AreEqual(2, rift.CellsPerTurn);
        Assert.AreEqual(1.5f, rift.DamageScale, 0.0001f);
        Assert.AreEqual(5, rift.CooldownTurns);
        Assert.IsNotNull(rift.CastEffect);
        Assert.IsNotNull(rift.CrackEffect);
        Assert.IsNull(golem4.GetComponent<EnemyFireballSettings>());

        BossRageSettings rage = golem2.GetComponent<BossRageSettings>();
        Assert.AreEqual(0.5f, rage.HealthRatio, 0.0001f);
        Assert.AreEqual(1.5f, rage.ChanceMultiplier, 0.0001f);
        Assert.IsNotNull(golem2.GetComponent<GolemAwakenOnRage>());
        Assert.AreEqual(0.5f, golem2.GetComponent<ChargeSettings>().WindUpChance, 0.0001f);
        Assert.AreEqual(0.5f, golem2.GetComponent<RockfallSettings>().Chance, 0.0001f);

        // 돌진과 분노를 함께 가진 프리팹은 Golem2뿐 (다른 몬스터 돌진 점수는 바뀌지 않는다)
        string[] both = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => { GameObject g = AssetDatabase.LoadAssetAtPath<GameObject>(p); return g.GetComponent<ChargeSettings>() != null && g.GetComponent<BossRageSettings>() != null; })
            .ToArray();
        CollectionAssert.AreEqual(new[] { PrefabDir + "Golem2.prefab" }, both);

        EnemyFireballSettings gob5 = AssetDatabase.LoadAssetAtPath<GameObject>(Gob5Path).GetComponent<EnemyFireballSettings>();
        Assert.AreEqual(EnemyFireballSettings.AreaShape.Cross, gob5.Area, "Gob5 fireball keeps the cross");
        Assert.AreEqual(0.35f, gob5.Chance, 0.0001f);   // Core cs:377 (전 0.3)
        Assert.AreEqual(2, gob5.MinRange);
        Assert.AreEqual(5, gob5.MaxRange);
        Assert.AreEqual(1.3f, gob5.DamageScale, 0.0001f);
        Assert.AreEqual(3, gob5.CooldownTurns);
        Assert.IsNotNull(gob5.MissileEffect, "Gob5 still throws a fireball");
    }

    private static void AssertGolem(GameObject prefab, int n, int hp, int attack, int defense, int experience, float barHeight,
        CreatureSounds sounds, EnemyRuleId special)
    {
        string name = $"Golem{n}";
        Assert.IsNotNull(prefab, name);
        Assert.AreEqual(name, prefab.name);
        Assert.AreEqual(PrefabAssetType.Regular, PrefabUtility.GetPrefabAssetType(prefab), "independent copy, not a variant");
        Assert.IsNull(prefab.GetComponent<UnitDeathMotion>(), "no death sheet: disappears at once");

        Transform visual = prefab.transform.Find("Visual");
        Assert.AreEqual(Vector3.one, visual.localScale);
        Assert.AreEqual($"{name}_0", visual.GetComponent<SpriteRenderer>().sprite.name);

        SerializedObject stats = new SerializedObject(prefab.GetComponent<UnitStats>());
        Assert.AreEqual(hp, stats.FindProperty("maxHealth").intValue, name);
        Assert.AreEqual(attack, stats.FindProperty("attack").intValue, name);
        Assert.AreEqual(defense, stats.FindProperty("defense").intValue, name);
        Assert.AreEqual(experience, new SerializedObject(prefab.GetComponent<EnemyExperienceReward>()).FindProperty("experience").intValue);
        Assert.AreEqual(sounds, new SerializedObject(prefab.GetComponent<UnitSounds>()).FindProperty("sounds").objectReferenceValue);
        Assert.AreEqual(barHeight, new SerializedObject(prefab.GetComponent<UnitHealthBar>()).FindProperty("height").floatValue, 0.0001f);
        Assert.AreEqual(barHeight + 0.25f, new SerializedObject(prefab.GetComponent<EnemyAlertIcon>()).FindProperty("height").floatValue, 0.0001f);

        var ruleSet = new SerializedObject(prefab.GetComponent<EnemyController>()).FindProperty("ruleSet").objectReferenceValue as EnemyRuleSet;
        CollectionAssert.AreEqual(new[]
        {
            EnemyRuleId.Search, EnemyRuleId.Investigate, EnemyRuleId.Patrol, EnemyRuleId.HoldWhenHidden,
            special, EnemyRuleId.MeleeAttack, EnemyRuleId.Chase
        }, ruleSet.Rules);
        Assert.AreEqual($"Assets/Data/Enemies/RuleSets/{name}RuleSet.asset", AssetDatabase.GetAssetPath(ruleSet));

        SerializedObject view = new SerializedObject(prefab.GetComponent<EnemyTelegraphView>());
        Assert.AreEqual(prefab.GetComponent<EnemyController>(), view.FindProperty("enemy").objectReferenceValue);
        Object material = view.FindProperty("material").objectReferenceValue;
        Assert.AreEqual(TelegraphMaterialGuid, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(material)));
        Assert.IsNotNull(new SerializedObject(prefab.GetComponent<UnitAttackEffects>()).FindProperty("staffOverheadPrefab").objectReferenceValue);
    }

    // Golem1·Golem4 Animator: 컨트롤러 경로, Idle 클립(10fps, 8칸).
    // Golem1은 컨트롤러가 끊겨 있어(Core cs:345) 맨 뒤에 둔다. Golem4는 그래도 검사된다
    [Test]
    public void Prefabs_Animation()
    {
        AssertAnimation(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "Golem4.prefab"), 4);
        AssertAnimation(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "Golem1.prefab"), 1);
    }

    private static void AssertAnimation(GameObject prefab, int n)
    {
        string name = $"Golem{n}";
        Assert.IsNotNull(prefab, name);
        Transform visual = prefab.transform.Find("Visual");
        var controller = visual.GetComponent<Animator>().runtimeAnimatorController as UnityEditor.Animations.AnimatorController;
        Assert.AreEqual($"Assets/Animations/Enemies/Golems/{name}/{name}_0.controller", AssetDatabase.GetAssetPath(controller));
        AnimationClip clip = (AnimationClip)controller.layers[0].stateMachine.defaultState.motion;
        Assert.AreEqual($"{name}Idle", clip.name);
        Assert.AreEqual(10f, clip.frameRate);
        ObjectReferenceKeyframe[] keys = AnimationUtility.GetObjectReferenceCurve(clip,
            EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"));
        Assert.AreEqual(8, keys.Length);
        for (int i = 0; i < 8; i++) Assert.AreEqual($"{name}_{i}", keys[i].value.name);
    }
}
