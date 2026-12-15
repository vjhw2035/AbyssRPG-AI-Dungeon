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

// Golem2 돌진 폭 3칸 + 정지 이유 + 돌진 모션 (_ai_work/design_golem2_charge_wide.md 5절)
// EditMode라 코루틴(ChargeTo)은 손으로 돌리고, 모션은 Tick(초)을 직접 부른다.
public class Golem2ChargeWideTests
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private const string Golem2Path = "Assets/Prefabs/Enemies/Golems/Golem2.prefab";
    private const string Gob4Path = "Assets/Prefabs/Enemies/Goblins/Gob4.prefab";
    private static readonly Vector3Int Start = new(2, 4, 0);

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
        for (int x = 0; x < 16; x++)
            for (int y = 0; y < 9; y++)
                floor.SetTile(new Vector3Int(x, y, 0), tile);

        player = Track(new GameObject("TestPlayer")).AddComponent<PlayerController>();
        player.Initialize(grid, null, walls, floor);
        playerStats = player.gameObject.AddComponent<UnitStats>();
        Invoke(playerStats, "Awake");
        player.PlaceAtCell(new Vector3Int(14, 8, 0));
    }

    [TearDown]
    public void TearDown()
    {
        EnemyController.AllEnemies.Clear();
        foreach (Object obj in created)
            if (obj != null) Object.DestroyImmediate(obj);
        created.Clear();
        // BossSkillFx는 월드에 따로 생기고 EditMode에서는 OnDestroy가 불리지 않아 직접 지운다
        foreach (SpriteRenderer fx in Resources.FindObjectsOfTypeAll<SpriteRenderer>()
                     .Where(r => r != null && r.name == "BossSkillFx" && r.gameObject.scene.IsValid()).ToArray())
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

    private static ChargeSettings PrefabCharge(string path) =>
        AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<ChargeSettings>();

    // 프리팹(Golem2 또는 Gob4)의 돌진 설정을 복사한 적. 이펙트·기절은 끈다
    private EnemyController CreateCharger(Vector3Int cell, string settingsFrom = Golem2Path)
    {
        GameObject go = Track(new GameObject("TestCharger"));
        UnitStats stats = go.AddComponent<UnitStats>();
        Invoke(stats, "Awake");
        ChargeSettings settings = go.AddComponent<ChargeSettings>();
        EditorUtility.CopySerialized(PrefabCharge(settingsFrom), settings);
        SetField(settings, "windUpChance", 1f);
        SetField(settings, "aimAnyAngle", false);   // 일직선 폭 돌진 검사 (어느 각도는 Golem2ChargeAimTests)
        SetField(settings, "stunTurns", 0);
        SetField(settings, "hitEffect", null);
        SetField(settings, "staggerEffect", null);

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
        UnitStats stats = go.AddComponent<UnitStats>();
        Invoke(stats, "Awake");
        EnemyController enemy = go.AddComponent<EnemyController>();
        enemy.Initialize(grid, walls, floor, player);
        enemy.PlaceAtCell(cell);
        EnemyController.AllEnemies.Add(enemy);
        return enemy;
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

    private static CombatCandidates Collect(EnemyController enemy)
    {
        CombatCandidates candidates = new CombatCandidates();
        new ChargeRule().AddCandidates(new EnemyContext(enemy, true), candidates);
        return candidates;
    }

    // 예고 다음 턴처럼: 돌진 후보를 고르고(OnChosen) 실행한다
    private void ChargeRight(EnemyController enemy)
    {
        enemy.Memory.PendingWindUp = EnemyWindUp.Charge;
        enemy.Memory.WindUpDirection = Vector3Int.right;
        CombatCandidates candidates = Collect(enemy);
        Assert.AreEqual(1, candidates.Count, "charge turn has only the charge");
        CombatCandidate chosen = candidates[0];
        new ChargeRule().OnChosen(new EnemyContext(enemy, true), chosen);
        Run(Call(enemy, "ChargeTo", chosen.Action.TargetCell, chosen.Action.HitCount, chosen.Action.DamageScale));
    }

    private List<Vector3Int> Telegraph(EnemyController enemy, int maxCells, int sideCells)
    {
        enemy.Memory.TelegraphCells.Clear();
        ChargeRule.AddChargeLine(enemy, Vector3Int.right, maxCells, sideCells);
        return enemy.Memory.TelegraphCells.ToList();
    }

    // ── 1. 폭 1(기본) = 지금 동작 ───────────────────────────

    [Test]
    public void Width1_Defaults_AndOnlyGolem2IsWide()
    {
        ChargeSettings defaults = Track(new GameObject("Defaults")).AddComponent<ChargeSettings>();
        Assert.AreEqual(0, defaults.SideCells);
        Assert.AreEqual(0, defaults.WallStaggerTurns);

        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            foreach (ChargeSettings settings in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<ChargeSettings>(true))
            {
                bool boss = path == Golem2Path;
                Assert.AreEqual(boss ? 1 : 0, settings.SideCells, path);
                Assert.AreEqual(boss ? 1 : 0, settings.WallStaggerTurns, path);
            }
        }
    }

    [Test]
    public void Width1_TelegraphTraceAndCandidates_Unchanged()
    {
        EnemyController gob4 = CreateCharger(Start, Gob4Path);
        Walk(gob4.CurrentCell + new Vector3Int(3, 0, 0));

        List<Vector3Int> cells = Telegraph(gob4, 4, 0);
        CollectionAssert.AreEqual(Enumerable.Range(1, 4).Select(i => Start + new Vector3Int(i, 0, 0)), cells);

        Vector3Int oldStop = ChargeRule.TraceCharge(gob4, Vector3Int.right, 6, out bool oldHit);
        Vector3Int newStop = ChargeRule.TraceCharge(gob4, Vector3Int.right, 6, 0, out bool newHit);
        Assert.AreEqual(oldStop, newStop);
        Assert.AreEqual(oldHit, newHit);
        Assert.AreEqual(Start + new Vector3Int(2, 0, 0), newStop, "stops in front of the player");
        Assert.IsTrue(newHit);

        player.PlaceAtCell(Start + new Vector3Int(3, 1, 0));
        Assert.AreEqual(0, Collect(gob4).Count, "width 1: off-line player is not a target");
    }

    [Test]
    public void Width1_WallStop_NoWallStagger()
    {
        EnemyController gob4 = CreateCharger(Start, Gob4Path);
        walls.SetTile(Start + new Vector3Int(3, 0, 0), tile);

        ChargeRight(gob4);
        Assert.AreEqual(Start + new Vector3Int(2, 0, 0), gob4.CurrentCell);
        Assert.AreEqual(ChargeStopReason.Wall, gob4.LastChargeStop);
        Assert.AreEqual(PrefabCharge(Gob4Path).StaggerTurns, gob4.Memory.StaggerTurnsRemaining, "only the old miss stagger");
    }

    private void Walk(Vector3Int playerCell) => player.PlaceAtCell(playerCell);

    // ── 2. 폭 3: 예고 칸·쓰는 조건 ─────────────────────────

    [Test]
    public void Wide_TelegraphIsThreeLines_SkipsWalls()
    {
        EnemyController boss = CreateCharger(Start);
        Vector3Int wall = Start + new Vector3Int(2, 1, 0);
        walls.SetTile(wall, tile);

        List<Vector3Int> cells = Telegraph(boss, 4, 1);
        Assert.AreEqual(4 * 3 - 1, cells.Count);
        CollectionAssert.DoesNotContain(cells, wall);
        for (int i = 1; i <= 4; i++)
        {
            CollectionAssert.Contains(cells, Start + new Vector3Int(i, 0, 0));
            CollectionAssert.Contains(cells, Start + new Vector3Int(i, -1, 0));
        }
        Assert.AreEqual(cells.Count, cells.Distinct().Count(), "no duplicates");

        // OnChosen이 쓰는 예고 칸 = 같은 함수, 폭 3
        player.PlaceAtCell(Start + new Vector3Int(4, 1, 0));
        CombatCandidates candidates = Collect(boss);
        Assert.AreEqual(1, candidates.Count);
        new ChargeRule().OnChosen(new EnemyContext(boss, true), candidates[0]);
        int maxCells = PrefabCharge(Golem2Path).MaxChargeCells;
        Assert.AreEqual(maxCells * 3 - 1, boss.Memory.TelegraphCells.Count, "wind-up telegraph uses the same 3 lines");
        CollectionAssert.Contains(boss.Memory.TelegraphCells, player.CurrentCell, "side-line player cell is shown");
    }

    [Test]
    public void Wide_SideLinePlayer_IsCandidate()
    {
        EnemyController boss = CreateCharger(Start);

        player.PlaceAtCell(Start + new Vector3Int(4, 1, 0));
        Assert.AreEqual(1, Collect(boss).Count, "side line, distance 4");
        Assert.AreEqual(Start + Vector3Int.right, Collect(boss)[0].Action.TargetCell, "runs along the center line");

        player.PlaceAtCell(Start + new Vector3Int(4, 2, 0));
        Assert.AreEqual(0, Collect(boss).Count, "two cells off: outside the width");

        player.PlaceAtCell(Start + new Vector3Int(1, 1, 0));
        Assert.AreEqual(0, Collect(boss).Count, "distance 1 < min 2");

        player.PlaceAtCell(Start + new Vector3Int(4, 1, 0));
        CreateBystander(Start + new Vector3Int(2, 0, 0));
        Assert.AreEqual(0, Collect(boss).Count, "center line must be clear");
    }

    // ── 3. 폭 3: 실행 ──────────────────────────────────────

    [Test]
    public void Wide_SidePlayer_HitOnceInPassing_BossKeepsRunning()
    {
        EnemyController boss = CreateCharger(Start);
        EnemyController other = CreateBystander(Start + new Vector3Int(3, -1, 0));
        UnitStats otherStats = other.GetComponent<UnitStats>();
        int otherHealth = otherStats.CurrentHealth;
        player.PlaceAtCell(Start + new Vector3Int(4, 1, 0));
        int before = playerStats.CurrentHealth;

        ChargeRight(boss);

        int maxCells = PrefabCharge(Golem2Path).MaxChargeCells;
        Assert.AreEqual(Start + new Vector3Int(maxCells, 0, 0), boss.CurrentCell, "did not stop at the player");
        Assert.AreEqual(ChargeStopReason.MaxCells, boss.LastChargeStop);
        int power = Mathf.Max(1, Mathf.RoundToInt(boss.GetComponent<UnitStats>().Attack * PrefabCharge(Golem2Path).DamageScale));
        Assert.Less(playerStats.CurrentHealth, before, "hit in passing");
        Assert.LessOrEqual(before - playerStats.CurrentHealth, power, "only once");
        Assert.AreEqual(otherHealth, otherStats.CurrentHealth, "other enemies are not hit");
        Assert.AreEqual(0, boss.Memory.StaggerTurnsRemaining, "hit, not wall: no stagger");
    }

    [Test]
    public void Wide_CenterPlayer_StopsInFrontAndHits()
    {
        EnemyController boss = CreateCharger(Start);
        player.PlaceAtCell(Start + new Vector3Int(4, 0, 0));
        int before = playerStats.CurrentHealth;

        ChargeRight(boss);

        Assert.AreEqual(Start + new Vector3Int(3, 0, 0), boss.CurrentCell);
        Assert.AreEqual(ChargeStopReason.Blocked, boss.LastChargeStop);
        Assert.Less(playerStats.CurrentHealth, before);
        Assert.AreEqual(0, boss.Memory.StaggerTurnsRemaining);
    }

    // ── 4. 정지 이유와 벽 충돌 허덕임 ───────────────────────

    [Test]
    public void StopReason_FrontWall_StaggersOneTurn()
    {
        EnemyController boss = CreateCharger(Start);
        Vector3Int wall = Start + new Vector3Int(4, 0, 0);
        walls.SetTile(wall, tile);

        ChargeRight(boss);

        Assert.AreEqual(Start + new Vector3Int(3, 0, 0), boss.CurrentCell);
        Assert.AreEqual(ChargeStopReason.Wall, boss.LastChargeStop);
        Assert.AreEqual(wall, boss.LastChargeFrontCell);
        Assert.AreEqual(1, boss.Memory.StaggerTurnsRemaining, "one counterattack turn");
    }

    [Test]
    public void StopReason_SideWallGraze_IsNotWall()
    {
        EnemyController boss = CreateCharger(Start);
        walls.SetTile(Start + new Vector3Int(3, 1, 0), tile);
        walls.SetTile(Start + new Vector3Int(4, -1, 0), tile);

        ChargeRight(boss);

        Assert.AreEqual(ChargeStopReason.MaxCells, boss.LastChargeStop);
        Assert.AreEqual(0, boss.Memory.StaggerTurnsRemaining);
    }

    [Test]
    public void StopReason_OtherEnemyOrNoFloor_IsBlocked()
    {
        EnemyController boss = CreateCharger(Start);
        CreateBystander(Start + new Vector3Int(3, 0, 0));
        ChargeRight(boss);
        Assert.AreEqual(ChargeStopReason.Blocked, boss.LastChargeStop, "another enemy in front");
        Assert.AreEqual(0, boss.Memory.StaggerTurnsRemaining);

        EnemyController.AllEnemies.Clear();
        EnemyController edge = CreateCharger(new Vector3Int(12, 4, 0));
        ChargeRight(edge);
        Assert.AreEqual(new Vector3Int(15, 4, 0), edge.CurrentCell);
        Assert.AreEqual(ChargeStopReason.Blocked, edge.LastChargeStop, "no floor, no wall tile");
        Assert.AreEqual(0, edge.Memory.StaggerTurnsRemaining);
    }

    // ── 5. 모션 컴포넌트 ──────────────────────────────────

    private BossSkillMotion CreateMotion(out EnemyController enemy, out SpriteRenderer body, out Animator animator)
    {
        GameObject root = Track(new GameObject("TestMotionBoss"));
        enemy = root.AddComponent<EnemyController>();
        UnitFacing facing = root.AddComponent<UnitFacing>();
        GameObject visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform);
        body = visual.AddComponent<SpriteRenderer>();
        animator = visual.AddComponent<Animator>();
        SetField(facing, "visual", body);

        Texture2D texture = Track(new Texture2D(4, 4));
        Sprite[] Sheet(int count) => Enumerable.Range(0, count)
            .Select(i => { Sprite s = Track(Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.one * 0.5f)); s.name = $"F{i}"; return s; })
            .ToArray();

        BossSkillMotion motion = root.AddComponent<BossSkillMotion>();
        SetField(motion, "enemy", enemy);
        SetField(motion, "body", body);
        SetField(motion, "animator", animator);
        SetField(motion, "facing", facing);
        SetField(motion, "chargeFrames", Sheet(10));
        SetField(motion, "trailFrames", Sheet(3));
        SetField(motion, "brakeFrames", Sheet(3));
        SetField(motion, "wallFrames", Sheet(4));
        SetField(motion, "frameTime", 0.1f);
        SetField(motion, "runFrameTime", 0.05f);
        return motion;
    }

    [Test]
    public void Motion_WindUpHoldsThenCancelReturnsToIdle()
    {
        BossSkillMotion motion = CreateMotion(out EnemyController enemy, out SpriteRenderer body, out Animator animator);
        enemy.Memory.PendingWindUp = EnemyWindUp.Charge;

        motion.BeginChargeWindUp(Vector3Int.left);
        Assert.AreEqual(0, motion.CurrentFrame);
        Assert.IsFalse(animator.enabled, "animator paused while drawing frames");
        Assert.IsFalse(body.flipX, "art runs left: no flip");
        motion.Tick(0.1f);
        Assert.AreEqual(1, motion.CurrentFrame);
        motion.Tick(5f);
        Assert.AreEqual(1, motion.CurrentFrame, "holds 1 until the charge");

        enemy.Memory.PendingWindUp = EnemyWindUp.None;
        motion.Tick(0.01f);
        Assert.IsFalse(motion.IsPlaying);
        Assert.IsTrue(animator.enabled, "back to idle");
    }

    [Test]
    public void Motion_RunThenBrake_FrameOrderAndFx()
    {
        BossSkillMotion motion = CreateMotion(out _, out SpriteRenderer body, out Animator animator);

        motion.BeginChargeRun(Vector3Int.right);
        Assert.IsTrue(body.flipX, "running right: flip");
        Assert.AreEqual(1, motion.EffectCount, "trail fx");
        var frames = new List<int> { motion.CurrentFrame };
        for (int i = 0; i < 4; i++) { motion.Tick(0.05f); frames.Add(motion.CurrentFrame); }
        CollectionAssert.AreEqual(new[] { 2, 3, 4, 2, 3 }, frames);

        motion.EndChargeRun(ChargeStopReason.MaxCells, Vector3Int.right);
        Assert.AreEqual(5, motion.CurrentFrame);
        Assert.AreEqual(1, motion.EffectCount, "trail removed, brake fx added");
        motion.Tick(0.1f);
        Assert.AreEqual(6, motion.CurrentFrame);
        motion.Tick(0.1f);
        Assert.AreEqual(9, motion.CurrentFrame);
        motion.Tick(0.1f);
        Assert.IsFalse(motion.IsPlaying);
        Assert.IsTrue(animator.enabled);
        motion.Tick(1f);
        Assert.AreEqual(0, motion.EffectCount, "one-shot fx removed");
    }

    [Test]
    public void Motion_Wall_HoldsDuringStaggerThenRecovers()
    {
        BossSkillMotion motion = CreateMotion(out EnemyController enemy, out _, out Animator animator);
        motion.BeginChargeRun(Vector3Int.left);
        enemy.Memory.StaggerTurnsRemaining = 1;

        motion.EndChargeRun(ChargeStopReason.Wall, Vector3Int.left);
        Assert.AreEqual(7, motion.CurrentFrame);
        Assert.AreEqual(1, motion.EffectCount, "wall fx");
        motion.Tick(0.1f);
        Assert.AreEqual(8, motion.CurrentFrame);
        motion.Tick(0.1f);
        motion.Tick(3f);
        Assert.AreEqual(8, motion.CurrentFrame, "holds 8 while staggered");
        Assert.IsFalse(animator.enabled);

        enemy.Memory.StaggerTurnsRemaining = 0;
        motion.Tick(0.01f);
        Assert.AreEqual(9, motion.CurrentFrame);
        motion.Tick(0.1f);
        Assert.IsFalse(motion.IsPlaying);
        Assert.IsTrue(animator.enabled);
    }

    // ── 6. 프리팹·에셋 ────────────────────────────────────

    [Test]
    public void Golem2Prefab_WideChargeAndMotionWired()
    {
        GameObject golem2 = AssetDatabase.LoadAssetAtPath<GameObject>(Golem2Path);
        ChargeSettings charge = golem2.GetComponent<ChargeSettings>();
        Assert.AreEqual(1, charge.SideCells);
        Assert.AreEqual(1, charge.WallStaggerTurns);
        Assert.AreEqual(0, charge.StaggerTurns, "Core value kept");

        BossSkillMotion motion = golem2.GetComponent<BossSkillMotion>();
        Assert.IsNotNull(motion);
        SerializedObject so = new SerializedObject(motion);
        Transform visual = golem2.transform.Find("Visual");
        Assert.AreEqual(golem2.GetComponent<EnemyController>(), so.FindProperty("enemy").objectReferenceValue);
        Assert.AreEqual(visual.GetComponent<SpriteRenderer>(), so.FindProperty("body").objectReferenceValue);
        Assert.AreEqual(visual.GetComponent<Animator>(), so.FindProperty("animator").objectReferenceValue);
        Assert.AreEqual(golem2.GetComponent<UnitFacing>(), so.FindProperty("facing").objectReferenceValue);

        AssertFrames(so, "chargeFrames", "Golem2_Charge_48x48", 10);
        AssertFrames(so, "trailFrames", "Golem2_Charge_TrailFX_96x64", 3);
        AssertFrames(so, "brakeFrames", "Golem2_Charge_BrakeFX_96x64", 3);
        AssertFrames(so, "wallFrames", "Golem2_Charge_WallFX_96x96", 4);
    }

    private static void AssertFrames(SerializedObject so, string field, string sheet, int count)
    {
        SerializedProperty list = so.FindProperty(field);
        Assert.AreEqual(count, list.arraySize, field);
        for (int i = 0; i < count; i++)
            Assert.AreEqual($"{sheet}_{i}", list.GetArrayElementAtIndex(i).objectReferenceValue.name, field);
    }

    [Test]
    public void ChargeSheets_ImportSettings()
    {
        AssertSheet("Units/Golems/Golem2_Charge_48x48.png", 48, 48, 10, 24, new Vector2(0.5f, 0.020833334f));
        AssertSheet("Effects/Golem2_Charge_TrailFX_96x64.png", 96, 64, 3, 32, new Vector2(0.5f, 0.34375f));
        AssertSheet("Effects/Golem2_Charge_BrakeFX_96x64.png", 96, 64, 3, 32, new Vector2(0.5f, 0.34375f));
        AssertSheet("Effects/Golem2_Charge_WallFX_96x96.png", 96, 96, 4, 32, new Vector2(0.5f, 0.5f));
        Assert.IsNull(AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/AbyssDungeon/Effects/Golem2_Charge_Telegraph_32x32.png"),
            "telegraph tiles are not imported (red cells stay)");
    }

    private static void AssertSheet(string relative, int width, int height, int count, float ppu, Vector2 pivot)
    {
        string path = "Assets/Art/AbyssDungeon/" + relative;
        TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
        Assert.IsNotNull(importer, path);
        Assert.AreEqual(SpriteImportMode.Multiple, importer.spriteImportMode, path);
        Assert.AreEqual(FilterMode.Point, importer.filterMode, path);
        Assert.AreEqual(TextureImporterCompression.Uncompressed, importer.textureCompression, path);
        Assert.IsFalse(importer.mipmapEnabled, path);
        Assert.AreEqual(ppu, importer.spritePixelsPerUnit, path);
        TextureImporterSettings settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        Assert.AreEqual(SpriteMeshType.FullRect, settings.spriteMeshType, path);

        Sprite[] sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().OrderBy(s => s.rect.x).ToArray();
        Assert.AreEqual(count, sprites.Length, path);
        for (int i = 0; i < count; i++)
        {
            Assert.AreEqual(new Rect(i * width, 0, width, height), sprites[i].rect, path);
            Assert.AreEqual(pivot.x * width, sprites[i].pivot.x, 0.01f, path);
            Assert.AreEqual(pivot.y * height, sprites[i].pivot.y, 0.01f, path);
        }
    }
}
