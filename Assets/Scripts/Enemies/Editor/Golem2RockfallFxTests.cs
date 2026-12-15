using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Golem2 낙석 연출 (_ai_work/design_golem2_rockfall_fx.md 3절). 판정은 그대로, 연출·시각만 본다.
public class Golem2RockfallFxTests
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private const string Golem2Path = "Assets/Prefabs/Enemies/Golems/Golem2.prefab";
    private static readonly Vector3Int Boss = new(10, 10, 0);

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
        for (int x = 0; x < 21; x++)
            for (int y = 0; y < 21; y++)
                floor.SetTile(new Vector3Int(x, y, 0), tile);

        player = Track(new GameObject("TestPlayer")).AddComponent<PlayerController>();
        player.Initialize(grid, null, walls, floor);
        Invoke(player.gameObject.AddComponent<UnitStats>(), "Awake");
        player.PlaceAtCell(Boss + new Vector3Int(2, 0, 0));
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

    private static GameObject Golem2 => AssetDatabase.LoadAssetAtPath<GameObject>(Golem2Path);

    // Golem2 낙석 설정 복사. bossMotion을 켜거나 끈다
    private EnemyController CreateBoss(bool bossMotion, out RockfallSettings settings)
    {
        GameObject go = Track(new GameObject("TestBoss"));
        Invoke(go.AddComponent<UnitStats>(), "Awake");
        settings = go.AddComponent<RockfallSettings>();
        EditorUtility.CopySerialized(Golem2.GetComponent<RockfallSettings>(), settings);
        SetField(settings, "bossMotion", bossMotion);
        EnemyController enemy = go.AddComponent<EnemyController>();
        enemy.Initialize(grid, walls, floor, player);
        enemy.PlaceAtCell(Boss);
        enemy.SetAlertState(EnemyAlertState.Hostile);
        EnemyController.AllEnemies.Add(enemy);
        return enemy;
    }

    private List<float> Delays()
    {
        var list = new List<float>();
        for (int i = 0; i < RockfallRule.ImpactCount; i++)
            list.Add(RockfallRule.ImpactDelayAt(i));
        return list;
    }

    // ── 1. 착지 시각: 꺼짐이면 그대로, 켜짐이면 선행 시간만 더한다 ─────

    [Test]
    public void Delays_OffUnchanged_OnShiftedByLead()
    {
        EnemyController boss = CreateBoss(false, out RockfallSettings off);
        Random.InitState(7);
        RockfallRule.MarkArea(boss, off, player.CurrentCell, false);
        List<Vector3Int> telegraph = boss.Memory.TelegraphCells.ToList();

        Random.InitState(99);
        Assert.IsTrue(RockfallRule.BuildImpacts(boss, off, true));
        List<float> before = Delays();
        Assert.AreEqual(0f, before[0], "off: player impact at once, as before");
        Assert.IsTrue(before.All(d => d >= 0f && d <= off.MaxImpactDelay));
        Assert.AreEqual(0, RockfallRule.ChunkLandingPoints.Count, "off: no chunks");

        SetField(off, "bossMotion", true);
        Random.InitState(99);
        Assert.IsTrue(RockfallRule.BuildImpacts(boss, off, true));
        List<float> after = Delays();
        Assert.AreEqual(before.Count, after.Count);
        for (int i = 0; i < before.Count; i++)
            Assert.AreEqual(before[i] + off.ImpactLead, after[i], 0.0001f, "same spacing, shifted by the lead");

        // 굵은 바위: 예고 칸 위에만, 안전 칸 없음, 착지 시각은 착지 목록 중 하나
        Assert.Greater(RockfallRule.ChunkLandingPoints.Count, 0);
        Assert.LessOrEqual(RockfallRule.ChunkLandingPoints.Count, off.ChunkCount);
        HashSet<Vector3> telegraphPoints = new(telegraph.Select(c => grid.GetCellCenterWorld(c)));
        foreach (Vector3 point in RockfallRule.ChunkLandingPoints)
            Assert.IsTrue(telegraphPoints.Contains(point), "chunk lands on a telegraphed cell");
        foreach (float delay in RockfallRule.ChunkLandingDelays)
            Assert.IsTrue(after.Any(d => Mathf.Abs(d - delay) < 0.0001f));
    }

    // ── 2. 적중·빗나감 둘 다 연출, 피해는 선행 시간 뒤 ─────────

    private BossSkillMotion AddMotion(EnemyController enemy, out Animator animator)
    {
        GameObject visual = new GameObject("Visual");
        visual.transform.SetParent(enemy.transform);
        SpriteRenderer body = visual.AddComponent<SpriteRenderer>();
        animator = visual.AddComponent<Animator>();
        BossSkillMotion motion = enemy.gameObject.AddComponent<BossSkillMotion>();
        EditorUtility.CopySerialized(Golem2.GetComponent<BossSkillMotion>(), motion);
        SetField(motion, "enemy", enemy);
        SetField(motion, "body", body);
        SetField(motion, "animator", animator);
        SetField(motion, "facing", null);
        return motion;
    }

    [TestCase(true)]
    [TestCase(false)]
    public void HitOrMiss_BothPlayStomp_HitDamageWaitsForLead(bool hit)
    {
        EnemyController boss = CreateBoss(true, out RockfallSettings settings);
        BossSkillMotion motion = AddMotion(boss, out Animator animator);
        RockfallRule.MarkArea(boss, settings, player.CurrentCell, false);
        boss.Memory.PendingWindUp = EnemyWindUp.Rockfall;

        EnemyAction action = hit ? EnemyAction.SpellHit(settings.DamageScale) : EnemyAction.Wait();
        if (!hit)
            UnityEngine.TestTools.LogAssert.Expect(LogType.Log, "TestBoss rockfall misses");
        new RockfallRule().OnChosen(new EnemyContext(boss, true), new CombatCandidate(action, 1f, false, new RockfallRule(), "test"));

        Assert.IsTrue(motion.IsPlaying, "stomp plays on hit and miss");
        Assert.AreEqual(1, motion.CurrentFrame, "lifts the foot first");
        Assert.IsFalse(animator.enabled);
        Assert.Greater(motion.EffectCount, 0, "chunks queued");
        Assert.AreEqual(hit ? settings.ImpactLead : 0f, boss.SpellHitLeadTime, 0.0001f, "damage waits for the first landing");
        Assert.AreEqual(EnemyWindUp.None, boss.Memory.PendingWindUp, "telegraph cleared after the list was taken");

        motion.Tick(0.1f);
        Assert.AreEqual(2, motion.CurrentFrame, "slam");
        for (int i = 0; i < 15; i++) motion.Tick(0.1f);
        Assert.IsFalse(motion.IsPlaying);
        Assert.IsTrue(animator.enabled, "back to idle");
        Assert.AreEqual(0, motion.EffectCount, "shower and chunks removed");
    }

    [Test]
    public void WindUp_HoldsStompPose_CancelReturnsToIdle()
    {
        EnemyController boss = CreateBoss(true, out _);
        BossSkillMotion motion = AddMotion(boss, out Animator animator);
        boss.Memory.PendingWindUp = EnemyWindUp.Rockfall;
        motion.BeginRockfallWindUp();
        motion.Tick(2f);
        Assert.AreEqual(0, motion.CurrentFrame);
        boss.Memory.PendingWindUp = EnemyWindUp.None;
        motion.Tick(0.01f);
        Assert.IsFalse(motion.IsPlaying);
        Assert.IsTrue(animator.enabled);
    }

    [Test]
    public void Golem2Prefab_RockfallFxWired_OthersOff()
    {
        RockfallSettings settings = Golem2.GetComponent<RockfallSettings>();
        Assert.IsTrue(settings.BossMotion);
        Assert.AreEqual(0.4f, settings.ImpactLead, 0.0001f);
        Assert.AreEqual(4, settings.ChunkCount);
        Assert.IsFalse(Track(new GameObject("Defaults")).AddComponent<RockfallSettings>().BossMotion, "default off");

        SerializedObject so = new SerializedObject(Golem2.GetComponent<BossSkillMotion>());
        AssertFrames(so, "stompFrames", "Golem2_Rockfall_Stomp_48x48", 5);
        AssertFrames(so, "showerFrames", "Golem2_Rockfall_Shower_128x128", 16);
        AssertFrames(so, "chunkFrames", "Golem2_Rockfall_Chunks_32x48", 4);

        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path == Golem2Path) continue;
            foreach (RockfallSettings other in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<RockfallSettings>(true))
                Assert.IsFalse(other.BossMotion, path);
        }
    }

    private static void AssertFrames(SerializedObject so, string field, string sheet, int count)
    {
        SerializedProperty list = so.FindProperty(field);
        Assert.AreEqual(count, list.arraySize, field);
        for (int i = 0; i < count; i++)
            Assert.AreEqual($"{sheet}_{i}", list.GetArrayElementAtIndex(i).objectReferenceValue.name, field);
    }

    [Test]
    public void RockfallSheets_ImportSettings()
    {
        AssertSheet("Units/Golems/Golem2_Rockfall_Stomp_48x48.png", 48, 48, 5, 24, new Vector2(0.5f, 0.020833334f));
        AssertSheet("Effects/Golem2_Rockfall_Shower_128x128.png", 128, 128, 16, 32, new Vector2(0.5f, 1f));
        AssertSheet("Effects/Golem2_Rockfall_Chunks_32x48.png", 32, 48, 4, 32, new Vector2(0.5f, 0.35416667f));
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
        Sprite[] sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().OrderBy(s => s.rect.x).ToArray();
        Assert.AreEqual(count, sprites.Length, path);
        for (int i = 0; i < count; i++)
        {
            Assert.AreEqual(new Rect(i * width, 0, width, height), sprites[i].rect, path);
            Assert.AreEqual(pivot.y * height, sprites[i].pivot.y, 0.01f, path);
        }
    }
}
