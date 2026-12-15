using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Golem1 등가시 발사 · Golem4 돌칼날 박기 연출 (_ai_work/design_golem1_golem4_fx.md 5절). 판정은 그대로, 연출·시각만 본다.
public class Golem14FxTests
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private const string Golem1Path = "Assets/Prefabs/Enemies/Golems/Golem1.prefab";
    private const string Golem4Path = "Assets/Prefabs/Enemies/Golems/Golem4.prefab";
    private const string Gob5Path = "Assets/Prefabs/Enemies/Goblins/Gob5.prefab";
    private static readonly Vector3Int Me = new(8, 8, 0);

    private readonly List<Object> created = new();
    private Random.State randomState;
    private Grid grid;
    private Tilemap floor;
    private Tilemap walls;
    private PlayerController player;

    [SetUp]
    public void SetUp()
    {
        randomState = Random.state;
        EnemyController.AllEnemies.Clear();
        DungeonCellRules.Rebuild(null, null);
        GameObject gridObject = Track(new GameObject("TestGrid"));
        grid = gridObject.AddComponent<Grid>();
        floor = CreateTilemap("Floor", gridObject.transform);
        walls = CreateTilemap("Walls", gridObject.transform);
        Tile tile = Track(ScriptableObject.CreateInstance<Tile>());
        for (int x = 0; x < 17; x++)
            for (int y = 0; y < 17; y++)
                floor.SetTile(new Vector3Int(x, y, 0), tile);
        player = Track(new GameObject("TestPlayer")).AddComponent<PlayerController>();
        player.Initialize(grid, null, walls, floor);
        Invoke(player.gameObject.AddComponent<UnitStats>(), "Awake");
        player.PlaceAtCell(Me + new Vector3Int(4, 0, 0));
    }

    [TearDown]
    public void TearDown()
    {
        EnemyController.AllEnemies.Clear();
        foreach (Object obj in created)
            if (obj != null) Object.DestroyImmediate(obj);
        created.Clear();
        foreach (SpriteRenderer fx in Resources.FindObjectsOfTypeAll<SpriteRenderer>()
                     .Where(r => r != null && r.name == "BossSkillFx" && r.gameObject.scene.IsValid()).ToArray())
            Object.DestroyImmediate(fx.gameObject);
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

    private static GameObject Load(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);

    // 프리팹의 기술 설정(+ 있으면 BossSkillMotion)을 복사한 적. Visual은 프리팹처럼 배율 1
    private EnemyController CreateFrom<TSettings>(string path, out BossSkillMotion motion, out Animator animator) where TSettings : Component
    {
        GameObject go = Track(new GameObject("TestGolem"));
        Invoke(go.AddComponent<UnitStats>(), "Awake");
        EditorUtility.CopySerialized(Load(path).GetComponent<TSettings>(), go.AddComponent<TSettings>());
        EnemyController enemy = go.AddComponent<EnemyController>();
        enemy.Initialize(grid, walls, floor, player);
        enemy.PlaceAtCell(Me);
        enemy.SetAlertState(EnemyAlertState.Hostile);
        EnemyController.AllEnemies.Add(enemy);

        GameObject visual = new GameObject("Visual");
        visual.transform.SetParent(go.transform, false);
        SpriteRenderer body = visual.AddComponent<SpriteRenderer>();
        animator = visual.AddComponent<Animator>();
        motion = null;
        BossSkillMotion source = Load(path).GetComponent<BossSkillMotion>();
        if (source != null)
        {
            motion = go.AddComponent<BossSkillMotion>();
            EditorUtility.CopySerialized(source, motion);
            SetField(motion, "enemy", enemy);
            SetField(motion, "body", body);
            SetField(motion, "animator", animator);
            SetField(motion, "facing", null);
        }
        return enemy;
    }

    private static CombatCandidate Candidate(EnemyAction action, ICombatOption owner) => new(action, 1f, false, owner, "test");

    // ── 1. 프리팹·에셋 ─────────────────────────────────────

    [Test]
    public void Prefabs_OnlyGolem1SpikeAndGolem4Blade()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            foreach (BossSkillMotion motion in Load(path).GetComponentsInChildren<BossSkillMotion>(true))
            {
                Assert.AreEqual(path == Golem1Path, motion.SpikeReady, path);
                Assert.AreEqual(path == Golem4Path, motion.BladeReady, path);
            }
        }
        Assert.IsNull(Load(Gob5Path).GetComponent<BossSkillMotion>(), "Gob5 fireball keeps its old look");

        SerializedObject spike = new SerializedObject(Load(Golem1Path).GetComponent<BossSkillMotion>());
        AssertFrames(spike, "spikeFrames", "Golem1_SpikeShot_48x48", 8);
        AssertFrames(spike, "spikeProjectileFrames", "Golem1_SpikeShot_Projectile_32x32", 4);
        AssertFrames(spike, "spikeImpactFrames", "Golem1_SpikeShot_Impact_96x96", 6);
        Assert.AreEqual(new Vector2(22, 9), spike.FindProperty("spikeAnchor").vector2Value);
        SerializedObject blade = new SerializedObject(Load(Golem4Path).GetComponent<BossSkillMotion>());
        AssertFrames(blade, "bladeFrames", "Golem4_GroundBlade_48x48", 8);
        AssertFrames(blade, "bladeRiseFrames", "Golem4_GroundBlade_Rise_32x48", 24);
    }

    private static void AssertFrames(SerializedObject so, string field, string sheet, int count)
    {
        SerializedProperty list = so.FindProperty(field);
        Assert.AreEqual(count, list.arraySize, field);
        for (int i = 0; i < count; i++)
            Assert.AreEqual($"{sheet}_{i}", list.GetArrayElementAtIndex(i).objectReferenceValue.name, field);
    }

    [Test]
    public void Sheets_ImportSettings()
    {
        AssertSheet("Units/Golems/Golem1_SpikeShot_48x48.png", 48, 48, 8, new Vector2(0.5f, 5f / 48f));
        AssertSheet("Units/Golems/Golem4_GroundBlade_48x48.png", 48, 48, 8, new Vector2(0.5f, 5f / 48f));
        AssertSheet("Effects/Golem1_SpikeShot_Projectile_32x32.png", 32, 32, 4, new Vector2(0.5f, 0.5f));
        AssertSheet("Effects/Golem1_SpikeShot_Impact_96x96.png", 96, 96, 6, new Vector2(0.5f, 0.5f));
        AssertSheet("Effects/Golem4_GroundBlade_Rise_32x48.png", 32, 48, 24, new Vector2(0.5f, 1f / 3f));
    }

    private static void AssertSheet(string relative, int width, int height, int count, Vector2 pivot)
    {
        string path = "Assets/Art/AbyssDungeon/" + relative;
        TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
        Assert.IsNotNull(importer, path);
        Assert.AreEqual(SpriteImportMode.Multiple, importer.spriteImportMode, path);
        Assert.AreEqual(FilterMode.Point, importer.filterMode, path);
        Assert.AreEqual(TextureImporterCompression.Uncompressed, importer.textureCompression, path);
        Assert.IsFalse(importer.mipmapEnabled, path);
        Assert.AreEqual(32f, importer.spritePixelsPerUnit, path);
        Sprite[] sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().OrderBy(s => s.rect.x).ToArray();
        Assert.AreEqual(count, sprites.Length, path);
        for (int i = 0; i < count; i++)
        {
            Assert.AreEqual(new Rect(i * width, 0, width, height), sprites[i].rect, path);
            Assert.AreEqual(pivot.x * width, sprites[i].pivot.x, 0.01f, path);
            Assert.AreEqual(pivot.y * height, sprites[i].pivot.y, 0.01f, path);
        }
    }

    // ── 2. Golem1 등가시 ──────────────────────────────────

    [Test]
    public void Spike_WindUpHolds_LaunchFromBackAnchor_LandsThenRegrows()
    {
        EnemyController golem = CreateFrom<EnemyFireballSettings>(Golem1Path, out BossSkillMotion motion, out Animator animator);
        golem.Memory.PendingWindUp = EnemyWindUp.Fireball;
        motion.BeginSpikeWindUp(Me + new Vector3Int(-4, 0, 0));
        motion.Tick(0.1f);
        motion.Tick(3f);
        Assert.AreEqual(1, motion.CurrentFrame, "holds 1 until the shot");
        Assert.IsFalse(animator.enabled);

        // 왼쪽으로 쏘면 그림 그대로, 앵커 (22, 9)
        Vector3 target = grid.GetCellCenterWorld(Me + new Vector3Int(-4, 0, 0));
        golem.Memory.PendingWindUp = EnemyWindUp.None;
        float flight = motion.LaunchSpike(target);
        Assert.Greater(flight, 0f);
        Assert.AreEqual(2, motion.CurrentFrame, "shot frame");
        Assert.AreEqual(1, motion.EffectCount, "spike in the air");
        Sprite frame2 = AssetDatabase.LoadAllAssetsAtPath("Assets/Art/AbyssDungeon/Units/Golems/Golem1_SpikeShot_48x48.png")
            .OfType<Sprite>().First(s => s.name.EndsWith("_2"));
        Vector3 expected = golem.transform.position +
                           new Vector3((22 + 0.5f - frame2.pivot.x) / 32f, (48 - 9 - 0.5f - frame2.pivot.y) / 32f, 0f);
        Vector3 start = SpikePosition();
        Assert.AreEqual(expected.x, start.x, 0.001f, "starts at the back anchor");
        Assert.AreEqual(expected.y, start.y, 0.001f);

        motion.Tick(0.1f);
        Assert.AreEqual(3, motion.CurrentFrame, "holds 3 while flying");
        for (int i = 0; i < 300 && motion.CurrentFrame != 4; i++)
            motion.Tick(0.01f);
        Assert.AreEqual(4, motion.CurrentFrame, "regrow starts on landing");
        Assert.AreEqual(1, motion.EffectCount, "impact at the 3x3 center");
        Vector3 impact = SpikePosition();
        Assert.AreEqual(target.x, impact.x, 0.001f);
        Assert.AreEqual(target.y, impact.y, 0.001f);
        for (int i = 0; i < 4; i++) motion.Tick(0.1f);
        Assert.IsFalse(motion.IsPlaying);
        Assert.IsTrue(animator.enabled);
    }

    private static Vector3 SpikePosition() =>
        Resources.FindObjectsOfTypeAll<SpriteRenderer>().First(r => r != null && r.name == "BossSkillFx" && r.gameObject.scene.IsValid()).transform.position;

    [Test]
    public void Spike_RightSide_MirrorsAnchor()
    {
        EnemyController golem = CreateFrom<EnemyFireballSettings>(Golem1Path, out BossSkillMotion motion, out _);
        motion.LaunchSpike(grid.GetCellCenterWorld(Me + new Vector3Int(4, 0, 0)));
        Vector3 start = SpikePosition();
        Sprite frame2 = AssetDatabase.LoadAllAssetsAtPath("Assets/Art/AbyssDungeon/Units/Golems/Golem1_SpikeShot_48x48.png")
            .OfType<Sprite>().First(s => s.name.EndsWith("_2"));
        Assert.AreEqual(golem.transform.position.x - (22 + 0.5f - frame2.pivot.x) / 32f, start.x, 0.001f, "mirrored anchor");
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Spike_Rule_HitAndWhiffBothFly_DamageWaitsForLanding(bool hit)
    {
        EnemyController golem = CreateFrom<EnemyFireballSettings>(Golem1Path, out BossSkillMotion motion, out _);
        var rule = new FireballRule();
        rule.OnChosen(new EnemyContext(golem, true), Candidate(EnemyAction.WindUp(player.CurrentCell), rule));
        Vector3Int center = golem.Memory.TelegraphCells[0];

        if (!hit)
            UnityEngine.TestTools.LogAssert.Expect(LogType.Log, "TestGolem whiffs");
        rule.OnChosen(new EnemyContext(golem, true),
            Candidate(hit ? EnemyAction.SpellHit(1.3f) : EnemyAction.Wait(), rule));
        Assert.AreEqual(2, motion.CurrentFrame, "the spike flies on hit and whiff");
        Assert.AreEqual(1, motion.EffectCount);
        Vector3 landing = grid.GetCellCenterWorld(center);
        landing.z = 0f;   // 테스트 그리드는 칸 중심 z가 0.5. 연출은 z 0 평면에서 난다
        float flight = Mathf.Max(0.2f, Vector3.Distance(SpikePosition(), landing) / 7f);
        Assert.AreEqual(hit ? flight : 0f, golem.SpellHitLeadTime, 0.001f, "damage after landing");
    }

    // C안: Golem1은 예고할 때의 플레이어 칸이 3×3 가운데 (벽·시전자 칸은 뺌). 가시 목표·착탄도 그 칸
    [Test]
    public void Spike_CenterOnPlayerCell()
    {
        EnemyController golem = CreateFrom<EnemyFireballSettings>(Golem1Path, out _, out _);
        Assert.IsTrue(golem.GetComponent<EnemyFireballSettings>().CenterOnPlayer);
        var rule = new FireballRule();
        Vector3Int playerCell = Me + new Vector3Int(3, 1, 0);
        rule.OnChosen(new EnemyContext(golem, true), Candidate(EnemyAction.WindUp(playerCell), rule));
        Assert.AreEqual(playerCell, golem.Memory.TelegraphCells[0], "center = player cell (target and impact)");
        Assert.AreEqual(9, golem.Memory.TelegraphCells.Count);

        // 가까우면 시전자 칸은 빠진다
        EnemyTelegraph.Clear(golem.Memory);
        Vector3Int near = Me + new Vector3Int(1, 0, 0);
        rule.OnChosen(new EnemyContext(golem, true), Candidate(EnemyAction.WindUp(near), rule));
        Assert.AreEqual(near, golem.Memory.TelegraphCells[0]);
        CollectionAssert.DoesNotContain(golem.Memory.TelegraphCells, Me, "never the caster cell");
        Assert.AreEqual(8, golem.Memory.TelegraphCells.Count);

        Assert.IsFalse(Track(new GameObject("Defaults")).AddComponent<EnemyFireballSettings>().CenterOnPlayer, "default: old placement");
    }

    [Test]
    public void Gob5Fireball_Unchanged()
    {
        EnemyController gob5 = CreateFrom<EnemyFireballSettings>(Gob5Path, out BossSkillMotion motion, out _);
        Assert.IsNull(motion);
        Assert.IsFalse(gob5.SkillMotionDrawsSpell(out _));
        var rule = new FireballRule();
        rule.OnChosen(new EnemyContext(gob5, true), Candidate(EnemyAction.WindUp(player.CurrentCell), rule));
        rule.OnChosen(new EnemyContext(gob5, true), Candidate(EnemyAction.SpellHit(1.3f), rule));
        Assert.AreEqual(0f, gob5.SpellHitLeadTime, "old missile path, no extra lead");
    }

    // ── 3. Golem4 돌칼날 ──────────────────────────────────

    [Test]
    public void Blade_AxisToBundle()
    {
        Assert.AreEqual(0, BossSkillMotion.BladeBundle(Vector3Int.right));
        Assert.AreEqual(0, BossSkillMotion.BladeBundle(Vector3Int.left));
        Assert.AreEqual(6, BossSkillMotion.BladeBundle(Vector3Int.up));
        Assert.AreEqual(6, BossSkillMotion.BladeBundle(Vector3Int.down));
        Assert.AreEqual(12, BossSkillMotion.BladeBundle(new Vector3Int(1, 1, 0)));
        Assert.AreEqual(12, BossSkillMotion.BladeBundle(new Vector3Int(-1, -1, 0)));
        Assert.AreEqual(18, BossSkillMotion.BladeBundle(new Vector3Int(-1, 1, 0)));
        Assert.AreEqual(18, BossSkillMotion.BladeBundle(new Vector3Int(1, -1, 0)));
    }

    [Test]
    public void Blade_WindUp_FirstStrike_Hold_LastPullsOut()
    {
        EnemyController golem = CreateFrom<GroundRiftSettings>(Golem4Path, out BossSkillMotion motion, out Animator animator);
        golem.Memory.PendingWindUp = EnemyWindUp.GroundRift;
        motion.BeginBladeWindUp(Vector3Int.right);
        motion.Tick(0.1f);
        motion.Tick(0.1f);
        motion.Tick(3f);
        Assert.AreEqual(2, motion.CurrentFrame, "holds 2 during the telegraph");

        var two = new List<Vector3> { Vector3.zero, Vector3.one };
        float peak = motion.PlayBladeCracks(two, Vector3Int.right, true, false);
        Assert.AreEqual(0.3f, peak, 0.0001f, "4 starts the blades, damage on bundle frame 2");
        Assert.AreEqual(3, motion.CurrentFrame);
        Assert.AreEqual(2, motion.EffectCount, "two cells per turn");
        motion.Tick(0.1f);
        Assert.AreEqual(4, motion.CurrentFrame);
        motion.Tick(0.1f);
        motion.Tick(0.1f);
        motion.Tick(3f);
        Assert.AreEqual(5, motion.CurrentFrame, "blade stays in the ground");

        Assert.AreEqual(0.2f, motion.PlayBladeCracks(two, Vector3Int.right, false, false), 0.0001f, "later turns start at once");
        Assert.AreEqual(5, motion.CurrentFrame);
        motion.PlayBladeCracks(two, Vector3Int.right, false, true);
        golem.Memory.PendingWindUp = EnemyWindUp.None;
        for (int i = 0; i < 6; i++) motion.Tick(0.1f);
        Assert.AreEqual(6, motion.CurrentFrame, "pull out after the last blades");
        motion.Tick(0.1f);
        Assert.AreEqual(7, motion.CurrentFrame);
        motion.Tick(0.1f);
        Assert.IsFalse(motion.IsPlaying);
        Assert.IsTrue(animator.enabled);
    }

    // 세 줄 (Golem4만): 가운데 + 수직으로 2칸 떨어진 양옆, 같은 길이, 줄 사이는 안전 칸
    [TestCase(1, 0)]
    [TestCase(0, 1)]
    [TestCase(1, 1)]
    [TestCase(-1, 1)]
    public void ThreeLines_LayoutGapAndProgress(int dx, int dy)
    {
        Vector3Int direction = new(dx, dy, 0);
        EnemyController golem = CreateFrom<GroundRiftSettings>(Golem4Path, out _, out _);
        GroundRiftSettings settings = golem.GetComponent<GroundRiftSettings>();
        Assert.IsTrue(settings.SideLines);
        Assert.AreEqual(2, settings.SideLineGap);
        var rule = new GroundRiftRule();
        rule.OnChosen(new EnemyContext(golem, true), Candidate(EnemyAction.WindUp(Me + direction), rule));
        List<Vector3Int> cells = golem.Memory.TelegraphCells.ToList();

        Vector3Int side = new Vector3Int(-dy, dx, 0) * 2;
        var expected = new HashSet<Vector3Int>();
        for (int step = 1; step <= 6; step++)
            foreach (Vector3Int offset in new[] { Vector3Int.zero, side, -side })
                expected.Add(Me + offset + direction * step);
        CollectionAssert.AreEquivalent(expected, cells, "three lines of 6");
        // 줄 사이(수직 1칸) 칸은 피해 칸이 아니다
        for (int step = 1; step <= 6; step++)
        {
            CollectionAssert.DoesNotContain(cells, Me + side / 2 + direction * step, "gap is safe");
            CollectionAssert.DoesNotContain(cells, Me - side / 2 + direction * step, "gap is safe");
        }
        Assert.AreEqual(3 + 5 + 1, golem.Memory.GroundRiftCooldownRemaining, "still 3 crack turns");

        // 첫 진행: 세 줄 모두 1·2번째 칸
        Assert.AreEqual(6, GroundRiftRule.CellsThisTurn(golem.Memory, settings));
        Assert.IsTrue(GroundRiftRule.CracksThisTurn(golem.Memory, settings, Me + side + direction * 2));
        Assert.IsFalse(GroundRiftRule.CracksThisTurn(golem.Memory, settings, Me + side + direction * 3));
    }

    [Test]
    public void ThreeLines_WallCutsOnlyThatLine_DefaultIsOneLine()
    {
        EnemyController golem = CreateFrom<GroundRiftSettings>(Golem4Path, out _, out _);
        Tile tile = Track(ScriptableObject.CreateInstance<Tile>());
        walls.SetTile(Me + new Vector3Int(3, 2, 0), tile);   // 위쪽 줄 3번째 칸
        var rule = new GroundRiftRule();
        rule.OnChosen(new EnemyContext(golem, true), Candidate(EnemyAction.WindUp(Me + Vector3Int.right), rule));
        List<Vector3Int> cells = golem.Memory.TelegraphCells.ToList();
        Assert.AreEqual(6 + 2 + 6, cells.Count, "upper line stops before the wall, others go on");
        CollectionAssert.DoesNotContain(cells, Me + new Vector3Int(4, 2, 0));
        CollectionAssert.Contains(cells, Me + new Vector3Int(6, -2, 0));

        GroundRiftSettings single = Track(new GameObject("Defaults")).AddComponent<GroundRiftSettings>();
        Assert.IsFalse(single.SideLines, "default: one line (other monsters unchanged)");
    }

    [Test]
    public void Blade_Rule_HitWaitsForPeak_OldCrackNotUsed()
    {
        EnemyController golem = CreateFrom<GroundRiftSettings>(Golem4Path, out BossSkillMotion motion, out _);
        var rule = new GroundRiftRule();
        rule.OnChosen(new EnemyContext(golem, true), Candidate(EnemyAction.WindUp(Me + Vector3Int.right), rule));
        Assert.AreEqual(EnemyWindUp.GroundRift, golem.Memory.PendingWindUp);
        int before = golem.Memory.TelegraphCells.Count;

        rule.OnChosen(new EnemyContext(golem, true), Candidate(EnemyAction.SpellHit(1.5f), rule));
        Assert.AreEqual(0.3f, golem.SpellHitLeadTime, 0.0001f);
        Assert.AreEqual(6, motion.EffectCount, "blades on the first two cells of all three lines");
        Assert.AreEqual(before - 6, golem.Memory.TelegraphCells.Count, "each line still cracks two cells per turn");
    }
}
