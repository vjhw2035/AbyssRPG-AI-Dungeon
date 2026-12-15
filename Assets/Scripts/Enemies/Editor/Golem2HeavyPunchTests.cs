using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Golem2 강펀치 (_ai_work/design_golem2_heavy_punch.md 6절)
// EditMode라 코루틴은 손으로 돌리고, 모션은 Tick(초)을 직접 부른다.
public class Golem2HeavyPunchTests
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private const string Golem2Path = "Assets/Prefabs/Enemies/Golems/Golem2.prefab";
    private const string TelegraphPng = "Assets/Art/AbyssDungeon/Effects/Golem2_HeavyPunch_Telegraph_160x160.png";
    private static readonly Vector3Int Boss = new(8, 8, 0);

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
        for (int x = 0; x < 17; x++)
            for (int y = 0; y < 17; y++)
                floor.SetTile(new Vector3Int(x, y, 0), tile);

        player = Track(new GameObject("TestPlayer")).AddComponent<PlayerController>();
        player.Initialize(grid, null, walls, floor);
        playerStats = player.gameObject.AddComponent<UnitStats>();
        Invoke(playerStats, "Awake");
        player.PlaceAtCell(new Vector3Int(16, 16, 0));
    }

    [TearDown]
    public void TearDown()
    {
        EnemyController.AllEnemies.Clear();
        foreach (Object obj in created)
            if (obj != null) Object.DestroyImmediate(obj);
        created.Clear();
        // 월드에 따로 생기는 FX·◎ 표시 (EditMode에서는 OnDestroy가 불리지 않는다)
        foreach (SpriteRenderer fx in Resources.FindObjectsOfTypeAll<SpriteRenderer>()
                     .Where(r => r != null && (r.name == "BossSkillFx" || r.name == "BossSkillMark") && r.gameObject.scene.IsValid()).ToArray())
            Object.DestroyImmediate(fx.gameObject);
        Random.state = randomState;
    }

    // ── 도우미 ─────────────────────────────────────────────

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

    private static GameObject Golem2 => AssetDatabase.LoadAssetAtPath<GameObject>(Golem2Path);

    // Golem2 프리팹의 강펀치·돌진 설정을 복사한 적. withRage면 분노 설정도
    private EnemyController CreateBoss(Vector3Int cell, bool withRage = false)
    {
        GameObject go = Track(new GameObject("TestBoss"));
        UnitStats stats = go.AddComponent<UnitStats>();
        Invoke(stats, "Awake");
        EditorUtility.CopySerialized(Golem2.GetComponent<HeavyPunchSettings>(), go.AddComponent<HeavyPunchSettings>());
        EditorUtility.CopySerialized(Golem2.GetComponent<ChargeSettings>(), go.AddComponent<ChargeSettings>());
        if (withRage)
            EditorUtility.CopySerialized(Golem2.GetComponent<BossRageSettings>(), go.AddComponent<BossRageSettings>());

        EnemyController enemy = go.AddComponent<EnemyController>();
        enemy.Initialize(grid, walls, floor, player);
        SetField(enemy, "unitStats", stats);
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

    private static CombatCandidates Collect(ICombatOption rule, EnemyController enemy)
    {
        CombatCandidates candidates = new CombatCandidates();
        rule.AddCandidates(new EnemyContext(enemy, true), candidates);
        return candidates;
    }

    private static CombatCandidate Step(EnemyController enemy, string expectedLabel)
    {
        HeavyPunchRule rule = new HeavyPunchRule();
        CombatCandidates candidates = Collect(rule, enemy);
        Assert.AreEqual(1, candidates.Count, expectedLabel);
        Assert.AreEqual(expectedLabel, candidates[0].Label);
        rule.OnChosen(new EnemyContext(enemy, true), candidates[0]);
        return candidates[0];
    }

    private static IEnumerator Call(object target, string method, params object[] args) =>
        (IEnumerator)target.GetType().GetMethods(Private)
            .Single(info => info.Name == method && info.GetParameters().Length == args.Length)
            .Invoke(target, args);

    private static void Run(IEnumerator routine)
    {
        Stack<IEnumerator> stack = new();
        stack.Push(routine);
        int steps = 0;
        while (stack.Count > 0)
        {
            IEnumerator top = stack.Peek();
            if (!top.MoveNext()) { stack.Pop(); continue; }
            if (top.Current is IEnumerator nested) { stack.Push(nested); continue; }
            Assert.Less(++steps, 500, "did not finish");
        }
    }

    private List<Vector3Int> Cells(EnemyController enemy, Vector3Int facing, bool leftFist)
    {
        var cells = new List<Vector3Int>();
        HeavyPunchRule.AddCells(enemy, facing, leftFist, cells);
        return cells;
    }

    // ── 1. 범위 ────────────────────────────────────────────

    [Test]
    public void Pattern_Is20Cells_MatchesTelegraphPng()
    {
        Assert.AreEqual(20, HeavyPunchRule.Pattern.Distinct().Count());
        CollectionAssert.Contains(HeavyPunchRule.Pattern, HeavyPunchRule.Target);
        Assert.AreEqual(new Vector2Int(1, 2), HeavyPunchRule.Target, "2 ahead, 1 toward the fist");
        CollectionAssert.DoesNotContain(HeavyPunchRule.Pattern, Vector2Int.zero, "boss cell is not hit");

        // 예고 PNG 0번 프레임(160x160 = 5x5칸): 열 = 옆 -1..3, 위 행 = 앞 4
        Texture2D png = Track(new Texture2D(2, 2));
        Assert.IsTrue(png.LoadImage(File.ReadAllBytes(TelegraphPng)));
        for (int row = 0; row < 5; row++)
        {
            for (int col = 0; col < 5; col++)
            {
                int forward = 4 - row;
                Color32 pixel = png.GetPixel(col * 32 + 16, png.height - (row * 32 + 16) - 1);
                bool drawn = pixel.a > 0;
                bool inPattern = HeavyPunchRule.Pattern.Contains(new Vector2Int(col - 1, forward));
                Assert.AreEqual(inPattern, drawn, $"cell side {col - 1}, forward {forward}");
            }
        }
    }

    [Test]
    public void Pattern_RotatesAndMirrors()
    {
        EnemyController boss = CreateBoss(Boss);
        Assert.AreEqual(Boss + new Vector3Int(1, 2, 0), HeavyPunchRule.TargetCell(Boss, Vector3Int.up, false));
        Assert.AreEqual(Boss + new Vector3Int(-1, 2, 0), HeavyPunchRule.TargetCell(Boss, Vector3Int.up, true));
        Assert.AreEqual(Boss + new Vector3Int(2, -1, 0), HeavyPunchRule.TargetCell(Boss, Vector3Int.right, false));
        Assert.AreEqual(Boss + new Vector3Int(-1, -2, 0), HeavyPunchRule.TargetCell(Boss, Vector3Int.down, false));
        Assert.AreEqual(Boss + new Vector3Int(-2, 1, 0), HeavyPunchRule.TargetCell(Boss, Vector3Int.left, false));

        var targets = new HashSet<Vector3Int>();
        foreach (Vector3Int facing in new[] { Vector3Int.up, Vector3Int.right, Vector3Int.down, Vector3Int.left })
        {
            foreach (bool left in new[] { false, true })
            {
                List<Vector3Int> cells = Cells(boss, facing, left);
                Assert.AreEqual(20, cells.Count, $"{facing} {left}");
                CollectionAssert.DoesNotContain(cells, Boss);
                CollectionAssert.Contains(cells, HeavyPunchRule.TargetCell(Boss, facing, left));
                targets.Add(HeavyPunchRule.TargetCell(Boss, facing, left));
            }
        }
        Assert.AreEqual(8, targets.Count);
    }

    [Test]
    public void Pattern_SkipsWalls()
    {
        EnemyController boss = CreateBoss(Boss);
        Vector3Int wall = Boss + new Vector3Int(0, 3, 0);
        walls.SetTile(wall, tile);
        List<Vector3Int> cells = Cells(boss, Vector3Int.up, false);
        Assert.AreEqual(19, cells.Count);
        CollectionAssert.DoesNotContain(cells, wall);
    }

    // ── 2. 쓰는 조건 ──────────────────────────────────────

    [Test]
    public void WindUp_OnlyWhenPlayerInsideSomePattern()
    {
        EnemyController boss = CreateBoss(Boss);
        HeavyPunchRule rule = new HeavyPunchRule();

        player.PlaceAtCell(Boss + new Vector3Int(1, 2, 0));
        CombatCandidates candidates = Collect(rule, boss);
        Assert.AreEqual(1, candidates.Count);
        Assert.AreEqual("HeavyPunchWindUp", candidates[0].Label);
        Assert.AreEqual(Golem2.GetComponent<HeavyPunchSettings>().Chance, candidates[0].Score, 0.0001f);
        Assert.AreEqual(player.CurrentCell, candidates[0].Action.TargetCell, "player on a ◎ → that ◎");

        player.PlaceAtCell(Boss + new Vector3Int(0, 5, 0));
        Assert.AreEqual(0, Collect(rule, boss).Count, "5 ahead is outside every pattern");

        // 보정 2: 20칸 안이어도 어느 ◎의 주변 3×3에도 들지 않으면 쓰지 않는다
        player.PlaceAtCell(Boss + new Vector3Int(3, 3, 0));
        CollectionAssert.Contains(Cells(boss, Vector3Int.up, false), player.CurrentCell, "inside the 20 cells");
        Assert.AreEqual(0, Collect(rule, boss).Count, "but not within 1 of any ◎");

        // 보스 인접 8칸은 항상 후보 (그 ◎의 3×3 안)
        foreach (Vector3Int offset in EnemyController.CardinalDirectionArray.Concat(new[]
                 { new Vector3Int(1, 1, 0), new Vector3Int(-1, 1, 0), new Vector3Int(1, -1, 0), new Vector3Int(-1, -1, 0) }))
        {
            player.PlaceAtCell(Boss + offset);
            CombatCandidates near = Collect(rule, boss);
            Assert.AreEqual(1, near.Count, $"adjacent {offset}");
            Assert.LessOrEqual(EnemyController.GridDistance(player.CurrentCell, near[0].Action.TargetCell), 1, $"adjacent {offset}");
        }

        player.PlaceAtCell(Boss + new Vector3Int(1, 2, 0));
        boss.Memory.HeavyPunchCooldownRemaining = 1;
        Assert.AreEqual(0, Collect(rule, boss).Count, "cooldown");
    }

    [Test]
    public void WindUp_RageRaisesScore()
    {
        EnemyController boss = CreateBoss(Boss, withRage: true);
        UnitStats stats = boss.GetComponent<UnitStats>();
        stats.ApplyCalculatedDamage(stats.MaxHealth - Mathf.FloorToInt(stats.MaxHealth * 0.5f));
        player.PlaceAtCell(Boss + new Vector3Int(1, 2, 0));

        CombatCandidates candidates = Collect(new HeavyPunchRule(), boss);
        float expected = Golem2.GetComponent<HeavyPunchSettings>().Chance * Golem2.GetComponent<BossRageSettings>().ChanceMultiplier;
        Assert.AreEqual(expected, candidates[0].Score, 0.0001f);
    }

    // ── 3. 3턴 흐름·예고 표시 ──────────────────────────────

    [Test]
    public void Flow_HiddenThenRevealedThenPunch()
    {
        EnemyController boss = CreateBoss(Boss);
        Vector3Int playerCell = Boss + new Vector3Int(2, 3, 0);
        player.PlaceAtCell(playerCell);
        EnemyMemory memory = boss.Memory;

        Step(boss, "HeavyPunchWindUp");
        Assert.AreEqual(EnemyWindUp.HeavyPunch, memory.PendingWindUp);
        Assert.AreEqual(20, memory.TelegraphCells.Count);
        Assert.IsTrue(memory.TelegraphHidden, "turn 1: red cells hidden");
        Assert.IsFalse(EnemyTelegraph.IsTelegraphedByAnyEnemy(playerCell), "auto-move ignores hidden cells");
        Assert.AreEqual(Golem2.GetComponent<HeavyPunchSettings>().CooldownTurns + 1, memory.HeavyPunchCooldownRemaining);
        Assert.AreEqual(0, Collect(new ChargeRule(), boss).Count, "no other skill while punching");

        int version = memory.TelegraphVersion;
        CombatCandidate charge = Step(boss, "HeavyPunchCharge");
        Assert.AreEqual(EnemyActionType.WindUp, charge.Action.Type, "charging turn does nothing else");
        Assert.AreEqual(10f, charge.Score);
        Assert.IsFalse(memory.TelegraphHidden, "turn 2: red cells shown");
        Assert.Greater(memory.TelegraphVersion, version, "view redraws");
        Assert.IsTrue(EnemyTelegraph.IsTelegraphedByAnyEnemy(playerCell));

        CombatCandidate punch = Step(boss, "HeavyPunch");
        Assert.AreEqual(EnemyActionType.HeavyPunch, punch.Action.Type);
        Assert.AreEqual(1, punch.Action.HitCount, "player inside the 20 cells");
        Assert.AreEqual(Golem2.GetComponent<HeavyPunchSettings>().DamageScale, punch.Action.DamageScale, 0.0001f);
        Assert.AreEqual(EnemyWindUp.None, memory.PendingWindUp, "cleared after the punch");
        Assert.IsFalse(memory.TelegraphHidden);
    }

    [Test]
    public void Flow_PlayerLeft_MissesAndOtherTelegraphsUnchanged()
    {
        EnemyController boss = CreateBoss(Boss);
        player.PlaceAtCell(Boss + new Vector3Int(1, 2, 0));
        Step(boss, "HeavyPunchWindUp");
        Step(boss, "HeavyPunchCharge");
        player.PlaceAtCell(Boss + new Vector3Int(-5, -5, 0));
        Assert.AreEqual(0, Step(boss, "HeavyPunch").Action.HitCount);

        // 다른 예고는 숨김 단계가 없다
        EnemyMemory other = new EnemyMemory();
        EnemyTelegraph.Begin(other, EnemyWindUp.GroundRift);
        Assert.IsFalse(other.TelegraphHidden);
    }

    [Test]
    public void Clear_OnDeathOrCombatEnd_ResetsHidden()
    {
        EnemyController boss = CreateBoss(Boss);
        player.PlaceAtCell(Boss + new Vector3Int(1, 2, 0));
        Step(boss, "HeavyPunchWindUp");
        EnemyTelegraph.Clear(boss.Memory);
        Assert.AreEqual(EnemyWindUp.None, boss.Memory.PendingWindUp);
        Assert.IsFalse(boss.Memory.TelegraphHidden);
        Assert.AreEqual(0, boss.Memory.TelegraphCells.Count);
    }

    // ── 4. 실행 ────────────────────────────────────────────

    [Test]
    public void Execute_HitsPlayerOnly_NotOtherEnemies()
    {
        EnemyController boss = CreateBoss(Boss);
        EnemyController other = CreateBystander(Boss + new Vector3Int(0, 1, 0));
        int otherHealth = other.GetComponent<UnitStats>().CurrentHealth;
        player.PlaceAtCell(Boss + new Vector3Int(1, 2, 0));
        int before = playerStats.CurrentHealth;

        Run(Call(boss, "HeavyPunch", player.CurrentCell, 1, 2.5f));
        Assert.Less(playerStats.CurrentHealth, before);
        Assert.AreEqual(otherHealth, other.GetComponent<UnitStats>().CurrentHealth);

        int afterHit = playerStats.CurrentHealth;
        Run(Call(boss, "HeavyPunch", player.CurrentCell, 0, 2.5f));
        Assert.AreEqual(afterHit, playerStats.CurrentHealth, "miss");
    }

    // ── 5. 모션 ────────────────────────────────────────────

    private BossSkillMotion CreateMotion(Vector3Int cell, out EnemyController enemy, out SpriteRenderer body, out Animator animator)
    {
        GameObject root = Track(new GameObject("TestMotionBoss"));
        enemy = root.AddComponent<EnemyController>();
        enemy.Initialize(grid, walls, floor, player);
        enemy.PlaceAtCell(cell);
        UnitFacing facing = root.AddComponent<UnitFacing>();
        GameObject visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform);
        body = visual.AddComponent<SpriteRenderer>();
        animator = visual.AddComponent<Animator>();
        SetField(facing, "visual", body);

        Texture2D texture = Track(new Texture2D(4, 4));
        Sprite[] Sheet(string prefix, int count) => Enumerable.Range(0, count)
            .Select(i => { Sprite s = Track(Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.one * 0.5f)); s.name = $"{prefix}{i}"; return s; })
            .ToArray();

        BossSkillMotion motion = root.AddComponent<BossSkillMotion>();
        SetField(motion, "enemy", enemy);
        SetField(motion, "body", body);
        SetField(motion, "animator", animator);
        SetField(motion, "facing", facing);
        SetField(motion, "punchFrames", Sheet("P", 8));
        SetField(motion, "handFrames", Sheet("H", 8));
        SetField(motion, "impactFrames", Sheet("I", 6));
        SetField(motion, "targetMark", Sheet("M", 1)[0]);
        SetField(motion, "frameTime", 0.1f);
        return motion;
    }

    [Test]
    public void Motion_ChargeStagesHold_ThenHitSpawnsImpact()
    {
        BossSkillMotion motion = CreateMotion(Boss, out EnemyController enemy, out SpriteRenderer body, out Animator animator);
        enemy.Memory.PendingWindUp = EnemyWindUp.HeavyPunch;
        Vector3Int target = Boss + new Vector3Int(1, 2, 0);

        motion.BeginHeavyPunchCharge(0, target);
        Assert.AreEqual(0, motion.CurrentFrame);
        Assert.AreEqual("H0", motion.HandSprite.name, "hand fx overlays the same frame");
        Assert.IsTrue(motion.IsMarkShown, "turn 1 shows ◎");
        Assert.IsTrue(body.flipX, "◎ right of the boss: flip the left-fist art");
        Assert.IsFalse(animator.enabled);
        motion.Tick(0.1f);
        motion.Tick(3f);
        Assert.AreEqual(1, motion.CurrentFrame, "holds 1 until the next own turn");

        motion.BeginHeavyPunchCharge(1, target);
        motion.Tick(0.1f);
        motion.Tick(3f);
        Assert.AreEqual(3, motion.CurrentFrame);
        Assert.AreEqual("H3", motion.HandSprite.name);

        enemy.Memory.PendingWindUp = EnemyWindUp.None;
        float delay = motion.BeginHeavyPunchHit(target);
        Assert.AreEqual(0.3f, delay, 0.0001f, "frame 5 + impact frame 2");
        Assert.AreEqual(4, motion.CurrentFrame);
        Assert.AreEqual(0, motion.EffectCount);
        motion.Tick(0.1f);
        Assert.AreEqual(5, motion.CurrentFrame);
        Assert.AreEqual(1, motion.EffectCount, "impact fx at ◎");
        Assert.IsFalse(motion.IsMarkShown);
        motion.Tick(0.1f);
        motion.Tick(0.1f);
        Assert.AreEqual(5, motion.CurrentFrame, "fist stays out until impact frame 2");
        motion.Tick(0.1f);
        Assert.AreEqual(6, motion.CurrentFrame);
        motion.Tick(0.1f);
        Assert.AreEqual(7, motion.CurrentFrame);
        motion.Tick(0.1f);
        Assert.IsFalse(motion.IsPlaying);
        Assert.IsTrue(animator.enabled, "back to idle");
        Assert.IsNull(motion.HandSprite);
    }

    [Test]
    public void Motion_CancelledWindUp_ReturnsToIdle()
    {
        BossSkillMotion motion = CreateMotion(Boss, out EnemyController enemy, out SpriteRenderer body, out Animator animator);
        enemy.Memory.PendingWindUp = EnemyWindUp.HeavyPunch;
        motion.BeginHeavyPunchCharge(0, Boss + new Vector3Int(-1, 2, 0));
        Assert.IsFalse(body.flipX, "◎ left of the boss: art as drawn");

        enemy.Memory.PendingWindUp = EnemyWindUp.None;
        motion.Tick(0.01f);
        Assert.IsFalse(motion.IsPlaying);
        Assert.IsTrue(animator.enabled);
        Assert.IsFalse(motion.IsMarkShown);
    }

    // 보정 1: 원본 구도(아래를 봄, 오른주먹) 기준으로 90° 단위 회전, 반대 주먹이면 충격파 좌우 반전. 주먹 FX는 앵커가 축
    [Test]
    public void Motion_EightDirections_RotateFromOriginalAndPivotOnFist()
    {
        BossSkillMotion motion = CreateMotion(Boss, out _, out SpriteRenderer body, out _);
        var expected = new (Vector3Int facing, float angle)[]
        {
            (Vector3Int.down, 0f), (Vector3Int.up, 180f), (Vector3Int.right, 90f), (Vector3Int.left, -90f)
        };
        foreach ((Vector3Int facing, float angle) in expected)
        {
            foreach (bool leftFist in new[] { false, true })
            {
                Vector3Int target = HeavyPunchRule.TargetCell(Boss, facing, leftFist);
                motion.BeginHeavyPunchHit(target);
                string label = $"{facing} left {leftFist}";
                Assert.AreEqual(angle, motion.PunchAngle, label);
                Assert.AreEqual(leftFist, motion.PunchImpactFlip, label);
                Assert.AreEqual(target.x > Boss.x, body.flipX, label + ": body flips toward ◎");
                // 기둥 위쪽(로컬 +y)을 돌리면 ◎에서 보스 쪽(정면의 반대)을 향한다
                Vector3 up = Quaternion.Euler(0f, 0f, angle) * Vector3.up;
                Assert.AreEqual(-facing.x, Mathf.RoundToInt(up.x), label);
                Assert.AreEqual(-facing.y, Mathf.RoundToInt(up.y), label);
                motion.Stop();
            }
        }
    }

    [Test]
    public void Motion_HandPivotsOnFistAnchor()
    {
        BossSkillMotion motion = CreateMotion(Boss, out _, out SpriteRenderer body, out _);
        Texture2D texture = Track(new Texture2D(48, 48));
        Sprite[] frames = Enumerable.Range(0, 8)
            .Select(i => Track(Sprite.Create(texture, new Rect(0, 0, 48, 48), new Vector2(0.5f, 1f / 48f), 24)))
            .ToArray();
        SetField(motion, "punchFrames", frames);
        SetField(motion, "handFrames", frames);

        // 아래를 보고 오른주먹(원본 구도): ◎가 왼쪽 → 뒤집지 않음, 실행 4번 앵커 (9, 35)
        motion.BeginHeavyPunchHit(HeavyPunchRule.TargetCell(Boss, Vector3Int.down, false));
        Vector3 expected = body.transform.position + new Vector3((9 + 0.5f - 24f) / 24f, (48 - 35 - 0.5f - 1f) / 24f, 0f);
        Assert.AreEqual(expected.x, motion.HandPivotPosition.x, 0.001f);
        Assert.AreEqual(expected.y, motion.HandPivotPosition.y, 0.001f);

        // ◎가 오른쪽이면 앵커도 좌우 반전
        motion.BeginHeavyPunchHit(HeavyPunchRule.TargetCell(Boss, Vector3Int.down, true));
        Assert.AreEqual(body.transform.position.x - (expected.x - body.transform.position.x), motion.HandPivotPosition.x, 0.001f);
        motion.Stop();
    }

    // ── 6. 프리팹 ──────────────────────────────────────────

    [Test]
    public void Golem2Prefab_HeavyPunchWired()
    {
        HeavyPunchSettings settings = Golem2.GetComponent<HeavyPunchSettings>();
        Assert.IsNotNull(settings);
        Assert.AreEqual(0.4f, settings.Chance, 0.0001f);
        Assert.AreEqual(2.5f, settings.DamageScale, 0.0001f);
        Assert.AreEqual(5, settings.CooldownTurns);

        SerializedObject so = new SerializedObject(Golem2.GetComponent<BossSkillMotion>());
        string[] bodyNames = { "Charge1_A", "Charge1_B", "Charge2_A", "Charge2_B", "Release", "Hit", "FollowThrough", "Recover" };
        AssertFrames(so, "punchFrames", "Assets/Art/AbyssDungeon/Units/Golems/Golem2_HeavyPunch_48x48.png", bodyNames);
        AssertFrames(so, "handFrames", "Assets/Art/AbyssDungeon/Effects/Golem2_HeavyPunch_HandFX_48x48.png", bodyNames);
        AssertFrames(so, "impactFrames", "Assets/Art/AbyssDungeon/Effects/Golem2_HeavyPunch_ImpactFX_160x160.png",
            new[] { "Contact", "Ring_A", "Ring_B", "Ring_C", "Fragments", "Fade" });
        Sprite mark = (Sprite)so.FindProperty("targetMark").objectReferenceValue;
        Assert.IsNotNull(mark);
        Assert.AreEqual(32f, mark.pixelsPerUnit);
        Assert.AreEqual(2, so.FindProperty("impactHitFrame").intValue);
    }

    private static void AssertFrames(SerializedObject so, string field, string path, string[] names)
    {
        SerializedProperty list = so.FindProperty(field);
        Assert.AreEqual(names.Length, list.arraySize, field);
        for (int i = 0; i < names.Length; i++)
        {
            Object frame = list.GetArrayElementAtIndex(i).objectReferenceValue;
            Assert.AreEqual("Golem2_HeavyPunch_" + names[i], frame.name, field);
            Assert.AreEqual(path, AssetDatabase.GetAssetPath(frame), field);
        }
    }
}
