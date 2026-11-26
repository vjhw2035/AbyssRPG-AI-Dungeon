using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Profiling;
using UnityEngine.Tilemaps;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using CellState = DungeonMinimap.CellState;
using CellKind = DungeonMinimap.CellKind;

// 던전 미니맵 EditMode 테스트 (_ai_work/design_minimap.md 7절 1~8)
// 12x12 맵: 바닥 1~10, 테두리 벽. 안개 타일은 모든 칸에 깔고 알파로 상태를 만든다.
public class DungeonMinimapTests
{
    private const string PrefabPath = "Assets/Prefabs/Minimap/DungeonMinimap.prefab";
    private const int Size = 12;

    private readonly List<Object> created = new();
    private Grid grid;
    private Tilemap floor;
    private Tilemap walls;
    private Tilemap fog;
    private Tile tile;
    private PlayerController player;
    private DungeonBuilder builder;
    private DungeonMinimap minimap;

    [SetUp]
    public void SetUp()
    {
        DungeonCellRules.Rebuild(null, null);
        GameObject gridObject = Track(new GameObject("TestGrid"));
        grid = gridObject.AddComponent<Grid>();
        floor = CreateTilemap("Floor", gridObject.transform);
        walls = CreateTilemap("Walls", gridObject.transform);
        fog = CreateTilemap("Fog", gridObject.transform);

        tile = ScriptableObject.CreateInstance<Tile>();
        tile.flags = TileFlags.None;
        created.Add(tile);

        for (int x = 0; x < Size; x++)
            for (int y = 0; y < Size; y++)
            {
                var cell = new Vector3Int(x, y, 0);
                bool edge = x == 0 || y == 0 || x == Size - 1 || y == Size - 1;
                (edge ? walls : floor).SetTile(cell, tile);
                fog.SetTile(cell, tile);
                fog.SetTileFlags(cell, TileFlags.None);
                fog.SetColor(cell, Color.black);
            }

        player = Track(new GameObject("TestPlayer")).AddComponent<PlayerController>();
        player.Initialize(grid, null, walls, floor);
        player.PlaceAtCell(new Vector3Int(3, 3, 0));

        builder = Track(new GameObject("TestBuilder")).AddComponent<DungeonBuilder>();
        SetObject(builder, "floor", floor);
        SetObject(builder, "walls", walls);

        // 안개 있는 던전 구성: 켜져 있는 FogOfWar(편집 모드라 Start·Update는 돌지 않음, 안개는 테스트가 직접 칠함)
        fogOfWar = Track(new GameObject("TestFogOfWar")).AddComponent<FogOfWar>();
        minimap = Track(new GameObject("TestMinimap")).AddComponent<DungeonMinimap>();
        SetObject(minimap, "fogOfWar", fogOfWar);
        SetObject(minimap, "fogTilemap", fog);
        SetObject(minimap, "floor", floor);
        SetObject(minimap, "walls", walls);
        SetObject(minimap, "dungeonBuilder", builder);
    }

    private FogOfWar fogOfWar;

    [TearDown]
    public void TearDown()
    {
        EnemyController.AllEnemies.Clear();
        for (int i = created.Count - 1; i >= 0; i--)
            if (created[i] != null) Object.DestroyImmediate(created[i]);
        created.Clear();
    }

    // ── 도우미 ─────────────────────────────────────────────

    private GameObject Track(GameObject go) { created.Add(go); return go; }

    private Tilemap CreateTilemap(string name, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        return go.AddComponent<Tilemap>();
    }

    private static void SetObject(Object target, string field, Object value)
    {
        var so = new SerializedObject(target);
        so.FindProperty(field).objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private void SetFog(Vector3Int cell, float alpha) => fog.SetColor(cell, new Color(0f, 0f, 0f, alpha));

    // FogOfWar처럼: 플레이어 주변 반경 r은 보임(0), 그 밖에서 이미 본 칸은 가봄(0.65)
    private void SeeAround(Vector3Int center, int radius)
    {
        for (int x = 0; x < Size; x++)
            for (int y = 0; y < Size; y++)
            {
                var cell = new Vector3Int(x, y, 0);
                float a = fog.GetColor(cell).a;
                if (Mathf.Abs(x - center.x) <= radius && Mathf.Abs(y - center.y) <= radius) SetFog(cell, 0f);
                else if (a < 0.99f) SetFog(cell, 0.65f);
            }
    }

    private Color32 PixelAt(Vector3Int cell)
    {
        Vector2Int p = DungeonMinimap.CellToPixel(cell, Vector3Int.zero, 3);
        return minimap.Texture.GetPixel(p.x + 1, p.y + 1);
    }

    private static void AssertColor(Color32 expected, Color32 actual, string message)
    {
        Assert.AreEqual(expected, actual, message);
    }

    private EnemyController CreateEnemy(Vector3Int cell, bool alive, bool revealed)
    {
        GameObject go = Track(new GameObject("TestEnemy"));
        UnitStats stats = go.AddComponent<UnitStats>();
        if (alive) typeof(UnitStats).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(stats, null);
        EnemyController enemy = go.AddComponent<EnemyController>();
        enemy.Initialize(grid, walls, floor, player);
        enemy.PlaceAtCell(cell);
        if (!revealed)
        {
            SpriteRenderer sprite = go.AddComponent<SpriteRenderer>();
            sprite.enabled = false;
            typeof(EnemyController).GetField("spriteRenderers", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(enemy, new[] { sprite });
        }
        EnemyController.AllEnemies.Add(enemy);
        return enemy;
    }

    private void TickAfterVision()
    {
        SeeAround(player.CurrentCell, 3);
        MarkFogChanged();
        minimap.Tick();
    }

    // FogOfWar가 안개를 바꾸면 항상 VisibilityRevision을 올린다. 테스트가 안개를 직접 칠한 뒤에도 똑같이 올린다
    private void MarkFogChanged() => FogChangedAction()();

    private Action FogChangedAction() => (Action)Delegate.CreateDelegate(typeof(Action), fogOfWar,
        typeof(FogOfWar).GetMethod("MarkVisibilityChanged", BindingFlags.NonPublic | BindingFlags.Instance));

    private void SetVisionRange(int range)
    {
        var so = new SerializedObject(fogOfWar);
        so.FindProperty("visionRange").intValue = range;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // ── 1. 알파 → 상태 ────────────────────────────────────

    [Test]
    public void StateFromFog_Thresholds()
    {
        Assert.AreEqual(CellState.Hidden, DungeonMinimap.StateFromFog(true, 1f, false), "1 → hidden");
        Assert.AreEqual(CellState.Hidden, DungeonMinimap.StateFromFog(true, 0.995f, false), "≥ .99 → hidden");
        Assert.AreEqual(CellState.Explored, DungeonMinimap.StateFromFog(true, 0.65f, false), ".65 → explored");
        Assert.AreEqual(CellState.Explored, DungeonMinimap.StateFromFog(true, 0.02f, false));
        Assert.AreEqual(CellState.Visible, DungeonMinimap.StateFromFog(true, 0f, false), "0 → visible");
        Assert.AreEqual(CellState.Visible, DungeonMinimap.StateFromFog(true, 0.01f, false), "≤ .01 → visible");
        Assert.AreEqual(CellState.Hidden, DungeonMinimap.StateFromFog(false, 0f, false), "no tile → hidden");
        Assert.AreEqual(CellState.Explored, DungeonMinimap.StateFromFog(true, 1f, true), "F8: at least explored");
        Assert.AreEqual(CellState.Visible, DungeonMinimap.StateFromFog(true, 0f, true), "F8 keeps visible");
        Assert.AreEqual(CellState.Hidden, DungeonMinimap.StateFromFog(false, 1f, true), "F8 but no tile → hidden");
    }

    // ── 2. 색 ─────────────────────────────────────────────

    [Test]
    public void CellColor_KindsAndBrightness()
    {
        Color32 floorVisible = new(150, 150, 140, 255);
        Color32 wallVisible = new(60, 62, 72, 255);
        Color32 bossVisible = new(150, 60, 55, 255);
        AssertColor(floorVisible, minimap.CellColor(CellState.Visible, CellKind.Floor), "floor visible");
        AssertColor(wallVisible, minimap.CellColor(CellState.Visible, CellKind.Wall), "wall visible");
        AssertColor(bossVisible, minimap.CellColor(CellState.Visible, CellKind.BossFloor), "boss visible");
        AssertColor(DungeonMinimap.Darken(floorVisible, 0.55f), minimap.CellColor(CellState.Explored, CellKind.Floor), "floor explored");
        AssertColor(DungeonMinimap.Darken(wallVisible, 0.55f), minimap.CellColor(CellState.Explored, CellKind.Wall), "wall explored");
        AssertColor(DungeonMinimap.Darken(bossVisible, 0.55f), minimap.CellColor(CellState.Explored, CellKind.BossFloor), "boss explored");
        AssertColor(new Color32(55, 33, 30, 255), DungeonMinimap.Darken(new Color32(100, 60, 55, 255), 0.55f), "x .55");
        AssertColor(new Color32(0, 0, 0, 0), minimap.CellColor(CellState.Hidden, CellKind.Floor), "hidden → clear");
        AssertColor(new Color32(0, 0, 0, 0), minimap.CellColor(CellState.Visible, CellKind.None), "outside → clear");
    }

    // ── 3·4. 다시 읽을 범위, 칸 → 픽셀 ─────────────────────

    [Test]
    public void ScanRange_AndCellToPixel()
    {
        RectInt rect = DungeonMinimap.ScanRect(new Vector3Int(5, 6, 0), 8);
        Assert.AreEqual(new RectInt(-3, -2, 17, 17), rect);
        Assert.IsFalse(DungeonMinimap.NeedsFullScan(new Vector3Int(5, 6, 0), new Vector3Int(6, 6, 0), 8), "one step");
        Assert.IsFalse(DungeonMinimap.NeedsFullScan(new Vector3Int(5, 6, 0), new Vector3Int(12, 13, 0), 8), "7 cells");
        Assert.IsTrue(DungeonMinimap.NeedsFullScan(new Vector3Int(5, 6, 0), new Vector3Int(13, 6, 0), 8), "8 cells → full");
        Assert.IsTrue(DungeonMinimap.NeedsFullScan(new Vector3Int(5, 6, 0), new Vector3Int(5, -30, 0), 8), "teleport → full");

        Assert.AreEqual(new Vector2Int(21, 24), DungeonMinimap.CellToPixel(new Vector3Int(5, 7, 0), new Vector3Int(-2, -1, 0), 3));
        Assert.AreEqual(Vector2Int.zero, DungeonMinimap.CellToPixel(new Vector3Int(-2, -1, 0), new Vector3Int(-2, -1, 0), 3));
    }

    // 3. 실제 동작: 반경 밖에서 바뀐 안개는 읽지 않고, 가까이 가면 읽는다. 큰 이동은 전체를 읽는다
    [Test]
    public void Tick_ReadsOnlyAroundPreviousAndNewCell()
    {
        var so = new SerializedObject(minimap);
        so.FindProperty("scanRadius").intValue = 2;
        so.ApplyModifiedPropertiesWithoutUndo();
        SetVisionRange(2);   // 읽는 반경은 실제 시야보다 작아지지 않는다

        TickAfterVision();
        Assert.IsTrue(minimap.IsReady);
        Assert.AreEqual(Size * 3, minimap.Texture.width);
        Assert.AreEqual(CellState.Visible, minimap.StateAt(new Vector3Int(3, 3, 0)));
        Assert.AreEqual(CellState.Hidden, minimap.StateAt(new Vector3Int(9, 9, 0)));

        SetFog(new Vector3Int(9, 9, 0), 0.65f);   // 멀리서 바뀐 칸
        player.PlaceAtCell(new Vector3Int(4, 3, 0));
        MarkFogChanged();
        minimap.Tick();
        Assert.AreEqual(CellState.Hidden, minimap.StateAt(new Vector3Int(9, 9, 0)), "outside both scan squares");

        player.PlaceAtCell(new Vector3Int(8, 8, 0));   // 2칸 이상 이동 → 전체
        MarkFogChanged();
        minimap.Tick();
        Assert.AreEqual(CellState.Explored, minimap.StateAt(new Vector3Int(9, 9, 0)), "full rescan");
    }

    // 1·5. 화면: 가본 칸은 어둡게, 보이는 칸은 밝게, 안 가본 칸은 투명. 플레이어가 위
    [Test]
    public void Draw_TerrainStatesAndPlayer()
    {
        TickAfterVision();
        player.PlaceAtCell(new Vector3Int(7, 3, 0));
        TickAfterVision();

        AssertColor(new Color32(255, 230, 80, 255), PixelAt(new Vector3Int(7, 3, 0)), "player on top");
        AssertColor(new Color32(150, 150, 140, 255), PixelAt(new Vector3Int(8, 3, 0)), "visible floor");
        AssertColor(DungeonMinimap.Darken(new Color32(150, 150, 140, 255), 0.55f), PixelAt(new Vector3Int(2, 3, 0)), "explored floor");
        AssertColor(new Color32(0, 0, 0, 0), PixelAt(new Vector3Int(3, 9, 0)), "never seen");
        AssertColor(DungeonMinimap.Darken(new Color32(60, 62, 72, 255), 0.55f), PixelAt(new Vector3Int(3, 0, 0)), "explored wall");
    }

    // 5. 표시물: 보이는 적만, 포털은 가본 칸만
    [Test]
    public void Draw_VisibleEnemiesAndExploredPortals()
    {
        Color32 enemyColor = new(230, 60, 60, 255);
        Color32 portalColor = new(90, 200, 255, 255);
        CreateEnemy(new Vector3Int(4, 4, 0), alive: true, revealed: true);
        CreateEnemy(new Vector3Int(5, 3, 0), alive: true, revealed: false);
        CreateEnemy(new Vector3Int(2, 2, 0), alive: false, revealed: true);
        CreateEnemy(new Vector3Int(9, 9, 0), alive: true, revealed: true);   // 안 가본 칸이어도 보이는 적은 그린다

        GameObject seen = Track(new GameObject("PortalSeen"));
        seen.AddComponent<ScenePortal>();
        seen.transform.position = floor.GetCellCenterWorld(new Vector3Int(1, 3, 0));
        GameObject hidden = Track(new GameObject("PortalHidden"));
        hidden.AddComponent<ScenePortal>();
        hidden.transform.position = floor.GetCellCenterWorld(new Vector3Int(10, 10, 0));

        TickAfterVision();
        AssertColor(enemyColor, PixelAt(new Vector3Int(4, 4, 0)), "revealed enemy");
        AssertColor(enemyColor, PixelAt(new Vector3Int(9, 9, 0)), "revealed enemy even on unexplored cell");
        Assert.AreNotEqual(enemyColor, PixelAt(new Vector3Int(5, 3, 0)), "enemy in fog not drawn");
        Assert.AreNotEqual(enemyColor, PixelAt(new Vector3Int(2, 2, 0)), "dead enemy not drawn");
        AssertColor(portalColor, PixelAt(new Vector3Int(1, 3, 0)), "portal on explored cell");
        AssertColor(new Color32(0, 0, 0, 0), PixelAt(new Vector3Int(10, 10, 0)), "portal on unexplored cell hidden");
    }

    // 5. 보스 방: 한 칸이라도 본 뒤에 그 방의 가본 바닥만 보스 색, 안 가본 칸은 숨김
    [Test]
    public void Draw_BossRoomAfterAnyCellSeen()
    {
        var map = new DungeonMap(Size, Size, 0);
        var boss = new DungeonRoom(new RectInt(6, 1, 5, 5)) { Type = RoomType.Boss };
        map.Rooms.Add(boss);
        typeof(DungeonBuilder).GetProperty("CurrentMap").SetValue(builder, map);
        Color32 bossFloor = new(150, 60, 55, 255);

        player.PlaceAtCell(new Vector3Int(2, 8, 0));
        TickAfterVision();
        Assert.AreNotEqual(bossFloor, PixelAt(new Vector3Int(7, 2, 0)), "boss room not seen yet");

        SetFog(new Vector3Int(7, 2, 0), 0.65f);   // 방의 한 칸을 봤다 (멀리, 큰 이동으로 전체 읽기)
        player.PlaceAtCell(new Vector3Int(2, 2, 0));
        player.PlaceAtCell(new Vector3Int(8, 8, 0));
        MarkFogChanged();
        minimap.Tick();
        player.PlaceAtCell(new Vector3Int(1, 9, 0));
        MarkFogChanged();
        minimap.Tick();   // 8칸 이상 차이 → 전체 읽기
        AssertColor(DungeonMinimap.Darken(bossFloor, 0.55f), PixelAt(new Vector3Int(7, 2, 0)), "seen boss floor");
        AssertColor(new Color32(0, 0, 0, 0), PixelAt(new Vector3Int(9, 4, 0)), "unseen boss cell stays hidden");
        Assert.AreEqual(CellState.Hidden, minimap.StateAt(new Vector3Int(9, 4, 0)));
    }

    // 1. F8: 켜면 안개 타일 있는 칸은 모두 최소 가봄, 끄면 원래대로
    [Test]
    public void RevealAll_ShowsEverythingAndRestores()
    {
        TickAfterVision();
        Assert.AreEqual(CellState.Hidden, minimap.StateAt(new Vector3Int(10, 10, 0)));

        var so = new SerializedObject(fogOfWar);
        so.FindProperty("debugRevealAll").boolValue = true;
        so.ApplyModifiedPropertiesWithoutUndo();
        minimap.Tick();
        Assert.AreEqual(CellState.Explored, minimap.StateAt(new Vector3Int(10, 10, 0)), "F8 on");
        Assert.AreEqual(CellState.Visible, minimap.StateAt(new Vector3Int(3, 3, 0)), "visible stays visible");

        so.FindProperty("debugRevealAll").boolValue = false;
        so.ApplyModifiedPropertiesWithoutUndo();
        minimap.Tick();
        Assert.AreEqual(CellState.Hidden, minimap.StateAt(new Vector3Int(10, 10, 0)), "F8 off");
    }

    // 6. 바뀐 것이 없으면 다시 그리지 않고, 보이는 적이 움직이거나 숨으면 다시 그린다
    [Test]
    public void Redraw_OnlyWhenSomethingChanged()
    {
        EnemyController enemy = CreateEnemy(new Vector3Int(4, 4, 0), alive: true, revealed: true);
        CreateEnemy(new Vector3Int(6, 6, 0), alive: true, revealed: false);
        TickAfterVision();
        int count = minimap.RedrawCount;

        minimap.Tick();
        minimap.Tick();
        Assert.AreEqual(count, minimap.RedrawCount, "nothing changed");

        int hash = DungeonMinimap.VisibleEnemyHash(EnemyController.AllEnemies);
        EnemyController.AllEnemies[1].PlaceAtCell(new Vector3Int(6, 7, 0));   // 안 보이는 적이 움직여도
        Assert.AreEqual(hash, DungeonMinimap.VisibleEnemyHash(EnemyController.AllEnemies));
        minimap.Tick();
        Assert.AreEqual(count, minimap.RedrawCount, "hidden enemy moved → no redraw");

        enemy.PlaceAtCell(new Vector3Int(4, 5, 0));
        minimap.Tick();
        Assert.AreEqual(count + 1, minimap.RedrawCount, "visible enemy moved → redraw");

        SpriteRenderer sprite = enemy.gameObject.AddComponent<SpriteRenderer>();
        sprite.enabled = false;
        typeof(EnemyController).GetField("spriteRenderers", BindingFlags.NonPublic | BindingFlags.Instance)
            .SetValue(enemy, new[] { sprite });
        minimap.Tick();
        Assert.AreEqual(count + 2, minimap.RedrawCount, "enemy hidden by fog → redraw");
    }

    // 큰 지도 전환: 작은 것과 큰 것 중 하나만 켜진다
    [Test]
    public void SetLarge_SwapsRoots()
    {
        GameObject small = Track(new GameObject("Small"));
        GameObject large = Track(new GameObject("Large"));
        SetObject(minimap, "smallRoot", small);
        SetObject(minimap, "largeRoot", large);
        minimap.SetLarge(true);
        Assert.IsTrue(large.activeSelf);
        Assert.IsFalse(small.activeSelf);
        minimap.SetLarge(false);
        Assert.IsFalse(large.activeSelf);
        Assert.IsTrue(small.activeSelf);
    }

    // 큰 지도만 HUD 앞, 창·게임 오버와 대화·상점은 큰 지도 위
    [Test]
    public void LargeMap_DrawsAboveHudBelowWindows()
    {
        Assert.AreEqual(10, DungeonMinimap.SortingOrderFor(false, false, 10), "small");
        Assert.AreEqual(DungeonMinimap.LargeSortingOrder, DungeonMinimap.SortingOrderFor(true, false, 10), "large");
        Assert.AreEqual(10, DungeonMinimap.SortingOrderFor(true, true, 10), "large under an open window");

        int hud = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/AbyssHUD.prefab").GetComponent<Canvas>().sortingOrder;
        int shop = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/QuestShopUI.prefab").GetComponent<Canvas>().sortingOrder;
        Assert.Greater(DungeonMinimap.LargeSortingOrder, hud, "above HUD");
        Assert.Less(DungeonMinimap.LargeSortingOrder, shop, "below dialogue and shop");
    }

    // ── 7. 프리팹 ──────────────────────────────────────────

    [Test]
    public void Prefab_Structure()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        Assert.IsNotNull(prefab);
        Canvas canvas = prefab.GetComponent<Canvas>();
        Assert.AreEqual(RenderMode.ScreenSpaceOverlay, canvas.renderMode);
        Assert.AreEqual(10, canvas.sortingOrder);
        CanvasScaler scaler = prefab.GetComponent<CanvasScaler>();
        Assert.AreEqual(CanvasScaler.ScaleMode.ScaleWithScreenSize, scaler.uiScaleMode);
        Assert.AreEqual(new Vector2(1600, 900), scaler.referenceResolution);
        Assert.AreEqual(0f, scaler.matchWidthOrHeight);
        Assert.IsNull(prefab.GetComponent<GraphicRaycaster>(), "no raycaster: the map never takes clicks");

        foreach (Graphic graphic in prefab.GetComponentsInChildren<Graphic>(true))
            Assert.IsFalse(graphic.raycastTarget, graphic.name + " raycastTarget");

        var so = new SerializedObject(prefab.GetComponent<DungeonMinimap>());
        var small = (GameObject)so.FindProperty("smallRoot").objectReferenceValue;
        var large = (GameObject)so.FindProperty("largeRoot").objectReferenceValue;
        Assert.IsTrue(small.activeSelf, "small shown");
        Assert.IsFalse(large.activeSelf, "large hidden by default");
        var smallRect = (RectTransform)small.transform;
        Assert.AreEqual(new Vector2(1, 1), smallRect.anchorMin);
        Assert.AreEqual(new Vector2(-16, -16), smallRect.anchoredPosition);
        Assert.AreEqual(new Vector2(200, 200), smallRect.sizeDelta);
        Assert.AreEqual(new Vector2(720, 720), ((RectTransform)large.transform).sizeDelta);
        Assert.AreEqual(0.45f, small.GetComponent<Image>().color.a, 0.001f);
        Assert.AreEqual(0.7f, large.GetComponent<Image>().color.a, 0.001f);
        var smallImage = (RawImage)so.FindProperty("smallImage").objectReferenceValue;
        var largeImage = (RawImage)so.FindProperty("largeImage").objectReferenceValue;
        Assert.AreEqual(AspectRatioFitter.AspectMode.FitInParent, smallImage.GetComponent<AspectRatioFitter>().aspectMode);
        Assert.AreEqual(AspectRatioFitter.AspectMode.FitInParent, largeImage.GetComponent<AspectRatioFitter>().aspectMode);

        Assert.AreEqual(3, so.FindProperty("pixelsPerCell").intValue);
        Assert.AreEqual(8, so.FindProperty("scanRadius").intValue);
        Assert.AreEqual(0.55f, so.FindProperty("exploredBrightness").floatValue, 0.0001f);
        Assert.AreEqual((int)Key.M, so.FindProperty("toggleKey").intValue);
        Assert.IsNull(so.FindProperty("fogOfWar").objectReferenceValue, "scene references are set per scene");
        Assert.IsNull(so.FindProperty("floor").objectReferenceValue, "floor is set per scene");
        Assert.AreEqual(new Color32(90, 220, 120, 255), (Color32)so.FindProperty("questNpcColor").colorValue);
        Assert.AreEqual(new Color32(255, 150, 50, 255), (Color32)so.FindProperty("shopNpcColor").colorValue);
    }

    // ── 8. 씬 ──────────────────────────────────────────────

    [Test]
    public void Scenes_HaveOneLinkedInstanceInMappedScenes()
    {
        string guid = AssetDatabase.AssetPathToGUID(PrefabPath);
        string source = "m_SourcePrefab: {fileID: 100100000, guid: " + guid;
        var expected = new Dictionary<string, string[]>
        {
            ["SlimeForest"] = new[] { "floor", "walls", "fogOfWar", "fogTilemap" },
            ["DungeonTest"] = new[] { "floor", "walls", "fogOfWar", "fogTilemap", "dungeonBuilder" },
            ["DungeonFloor01_Goblins"] = new[] { "floor", "walls", "fogOfWar", "fogTilemap", "dungeonBuilder" },
            ["DungeonFloor04_Desert"] = new[] { "floor", "walls", "fogOfWar", "fogTilemap", "dungeonBuilder" },
            ["DungeonFloor03_Golems"] = new[] { "floor", "walls", "fogOfWar", "fogTilemap", "dungeonBuilder" },
            ["Town"] = new[] { "floor", "walls" }
        };
        foreach (string scene in Directory.GetFiles("Assets/Scenes", "*.unity"))
        {
            string name = Path.GetFileNameWithoutExtension(scene);
            string text = File.ReadAllText(scene);
            if (!expected.TryGetValue(name, out string[] fields))
            {
                Assert.IsFalse(text.Contains(guid), name + " has no minimap");
                continue;
            }
            Assert.AreEqual(1, Regex.Matches(text, Regex.Escape(source)).Count, name + ": one instance");
            foreach (string field in fields)
                Assert.IsTrue(Regex.IsMatch(text, $@"propertyPath: {field}\s+value: \s*\n\s+objectReference: {{fileID: [1-9]\d*}}"),
                    $"{name}: {field} linked");
        }
    }

    // ── 9-5. Town·NPC (설계 변경 1) ─────────────────────────

    // 10. 안개 없음 모드(FogOfWar 없음·꺼짐) → 바닥·벽 전부 보임. 안개가 켜지면 전체 다시 읽기
    [Test]
    public void NoFog_ShowsWholeMapThenRereadsWhenFogTurnsOn()
    {
        Color32 floorVisible = new(150, 150, 140, 255);
        fogOfWar.enabled = false;
        minimap.Tick();   // 안개 없음: 플레이어 칸 안개 타일과 상관없이 준비된다
        Assert.IsTrue(minimap.IsReady);
        AssertColor(floorVisible, PixelAt(new Vector3Int(10, 10, 0)), "far floor visible");
        AssertColor(new Color32(60, 62, 72, 255), PixelAt(new Vector3Int(11, 11, 0)), "far wall visible");
        Assert.AreEqual(CellState.Visible, minimap.StateAt(new Vector3Int(10, 10, 0)));

        int redraws = minimap.RedrawCount;
        player.PlaceAtCell(new Vector3Int(4, 3, 0));
        minimap.Tick();
        Assert.AreEqual(redraws + 1, minimap.RedrawCount, "markers redrawn on move");
        Assert.AreEqual(CellState.Visible, minimap.StateAt(new Vector3Int(10, 10, 0)), "terrain not re-read from fog");

        fogOfWar.enabled = true;   // 안개 있음으로 바뀜 → 전체를 안개 알파로 다시 읽는다 (안개는 아직 전부 1)
        minimap.Tick();
        Assert.AreEqual(CellState.Hidden, minimap.StateAt(new Vector3Int(10, 10, 0)), "fog on → re-read");

        SetObject(minimap, "fogOfWar", null);   // FogOfWar가 없어도 안개 없음 모드
        minimap.Tick();
        Assert.AreEqual(CellState.Visible, minimap.StateAt(new Vector3Int(10, 10, 0)), "no FogOfWar → whole map");
    }

    // 11. NPC: 퀘스트 초록·상인 주황, NPC 칸은 Walls에 blocker가 있어도 바닥, 안개 있는 씬에서는 가본 칸만
    [Test]
    public void Npcs_ColorsFloorCellsAndFogRule()
    {
        Color32 quest = new(90, 220, 120, 255);
        Color32 shop = new(255, 150, 50, 255);
        Vector3Int questCell = new(4, 4, 0), shopCell = new(2, 5, 0), farCell = new(9, 9, 0);
        CreateNpc<QuestGiverNpc>(questCell);
        CreateNpc<ShopkeeperNpc>(shopCell);
        CreateNpc<QuestGiverNpc>(farCell);

        TickAfterVision();   // 안개 있음: (0..6) 범위만 봤다
        AssertColor(quest, PixelAt(questCell), "quest NPC green");
        AssertColor(shop, PixelAt(shopCell), "shopkeeper orange");
        AssertColor(new Color32(0, 0, 0, 0), PixelAt(farCell), "NPC on unexplored cell hidden");

        fogOfWar.enabled = false;   // 안개 없음(Town): 모두 보임
        minimap.Tick();
        AssertColor(quest, PixelAt(farCell), "fogless: all NPCs");

        // NPC 칸은 지형도 바닥이다 (blocker 벽으로 그리지 않음): NPC 점 아래 지형은 terrain에서 확인
        var terrain = (Color32[])typeof(DungeonMinimap).GetField("terrain", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(minimap);
        Vector2Int p = DungeonMinimap.CellToPixel(questCell, Vector3Int.zero, 3);
        AssertColor(new Color32(150, 150, 140, 255), terrain[(p.y + 1) * Size * 3 + p.x + 1], "NPC cell is floor in terrain");
    }

    // NPC처럼 칸 위에 놓고, NpcBase.Start처럼 Walls에 보이지 않는 blocker 타일을 깐다
    private void CreateNpc<T>(Vector3Int cell) where T : NpcBase
    {
        GameObject go = Track(new GameObject(typeof(T).Name));
        go.AddComponent<T>();
        go.transform.position = walls.layoutGrid.GetCellCenterWorld(cell);
        Tile blocker = ScriptableObject.CreateInstance<Tile>();
        created.Add(blocker);
        walls.SetTile(cell, blocker);
    }

    // 12. 적·DungeonBuilder·안개 없는 구성(Town)에서도 오류 없이 그린다
    [Test]
    public void Town_NoEnemiesNoBuilderNoFog()
    {
        SetObject(minimap, "dungeonBuilder", null);
        SetObject(minimap, "fogOfWar", null);
        SetObject(minimap, "fogTilemap", null);
        EnemyController.AllEnemies.Clear();
        minimap.Tick();
        Assert.IsTrue(minimap.IsReady);
        Assert.AreEqual(Size * 3, minimap.Texture.width);
        AssertColor(new Color32(255, 230, 80, 255), PixelAt(player.CurrentCell), "player drawn");
        player.PlaceAtCell(new Vector3Int(5, 5, 0));
        minimap.Tick();
        AssertColor(new Color32(255, 230, 80, 255), PixelAt(new Vector3Int(5, 5, 0)), "player moved");
        AssertColor(new Color32(150, 150, 140, 255), PixelAt(new Vector3Int(3, 3, 0)), "old cell floor again");
    }

    // ── 안개 V2 (_ai_work/design_minimap_fix.md) ─────────────
    // 32x32 빈 바닥에서 진짜 FogOfWar를 돌리고, 미니맵이 모든 칸에서 안개 타일과 같은지 본다

    private const int FogMapSize = 32;

    private void UseRealFog(Vector3Int start, int range)
    {
        walls.ClearAllTiles();
        for (int x = 0; x < FogMapSize; x++)
            for (int y = 0; y < FogMapSize; y++)
                floor.SetTile(new Vector3Int(x, y, 0), tile);

        SetObject(fogOfWar, "floor", floor);
        SetObject(fogOfWar, "walls", walls);
        SetObject(fogOfWar, "fog", fog);
        SetVisionRange(range);
        player.PlaceAtCell(start);
        fogOfWar.BindPlayer(player);

        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(FogOfWar).GetMethod("Start", flags).Invoke(fogOfWar, null);
        var fogTile = (Tile)typeof(FogOfWar).GetField("fogTile", flags).GetValue(fogOfWar);
        created.Add(fogTile.sprite.texture);
        created.Add(fogTile.sprite);
        created.Add(fogTile);

        NextFrame();
        AssertMatchesFog("start");
    }

    private void UpdateFog() =>
        typeof(FogOfWar).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(fogOfWar, null);

    // 한 프레임: FogOfWar.Update 다음에 미니맵 LateUpdate
    private void NextFrame()
    {
        UpdateFog();
        minimap.Tick();
    }

    private void AssertMatchesFog(string message)
    {
        for (int x = 0; x < FogMapSize; x++)
            for (int y = 0; y < FogMapSize; y++)
            {
                var cell = new Vector3Int(x, y, 0);
                CellState expected = DungeonMinimap.StateFromFog(fog.HasTile(cell), fog.GetColor(cell).a, false);
                if (expected != minimap.StateAt(cell))
                    Assert.Fail($"{message}: {cell} fog {expected}, minimap {minimap.StateAt(cell)}");
            }
    }

    // 시야 9 이상이면 바깥 고리(scanRadius 8 밖)도 갱신된다. 플레이어 칸이 안개보다 한 프레임 먼저 바뀌는 순서로 걷는다
    [Test]
    public void FogV2_OuterRingFollowsWalk([Values(8, 9, 10, 11)] int range)
    {
        var cell = new Vector3Int(14, 14, 0);
        UseRealFog(cell, range);
        Vector3Int[] steps = { Vector3Int.right, Vector3Int.up, new(-1, -1, 0), Vector3Int.left, Vector3Int.down, new(1, 1, 0) };
        for (int i = 0; i < 30; i++)
        {
            cell += steps[i / 5];
            player.PlaceAtCell(cell);
            minimap.Tick();   // 이동은 FogOfWar.Update 뒤에 일어났다
            NextFrame();
            AssertMatchesFog($"range {range}, step {i}");
        }
        Assert.AreEqual(CellState.Visible, minimap.StateAt(cell + Vector3Int.right * range), "edge of vision");
    }

    // 안개 계산 뒤 같은 프레임에 또 움직여도 앞 중심의 바깥 고리가 남지 않는다
    [Test]
    public void FogV2_MoveRightAfterFogUpdate()
    {
        var cell = new Vector3Int(10, 14, 0);
        UseRealFog(cell, 10);
        for (int i = 0; i < 8; i++)
        {
            UpdateFog();
            cell += Vector3Int.right;
            player.PlaceAtCell(cell);
            minimap.Tick();
            AssertMatchesFog($"step {i}");
        }
        NextFrame();
        AssertMatchesFog("last step");
    }

    [Test]
    public void FogV2_VisionGrowsWhileStandingStill()
    {
        var center = new Vector3Int(15, 15, 0);
        UseRealFog(center, 6);
        Vector3Int edge = center + Vector3Int.right * 11;
        Assert.AreEqual(CellState.Hidden, minimap.StateAt(edge));

        SetVisionRange(11);
        NextFrame();
        AssertMatchesFog("6 → 11");
        Assert.AreEqual(CellState.Visible, minimap.StateAt(edge));
    }

    [Test]
    public void FogV2_VisionShrinksWhileStandingStill()
    {
        var center = new Vector3Int(15, 15, 0);
        UseRealFog(center, 11);
        Vector3Int edge = center + Vector3Int.right * 11;
        Assert.AreEqual(CellState.Visible, minimap.StateAt(edge));

        SetVisionRange(6);
        NextFrame();
        AssertMatchesFog("11 → 6");
        Assert.AreEqual(CellState.Explored, minimap.StateAt(edge), "no bright ring left");
    }

    // 시야 범위가 그대로여도 RefreshForAction(연막·규칙 변화 등)으로 안개가 바뀌면 다시 읽는다
    [Test]
    public void FogV2_VisionBlockedWhileStandingStill()
    {
        var center = new Vector3Int(15, 15, 0);
        UseRealFog(center, 9);
        Vector3Int behind = center + Vector3Int.right * 5;
        Assert.AreEqual(CellState.Visible, minimap.StateAt(behind));

        walls.SetTile(center + Vector3Int.right * 2, tile);
        fogOfWar.RefreshForAction();
        minimap.Tick();
        AssertMatchesFog("sight blocked");
        Assert.AreEqual(CellState.Explored, minimap.StateAt(behind));
    }

    [Test]
    public void FogV2_NoRedrawWhenNothingChanged()
    {
        UseRealFog(new Vector3Int(15, 15, 0), 9);
        int redraws = minimap.RedrawCount;
        int revision = fogOfWar.VisibilityRevision;

        NextFrame();
        NextFrame();
        Assert.AreEqual(revision, fogOfWar.VisibilityRevision);
        Assert.AreEqual(redraws, minimap.RedrawCount, "same revision");

        fogOfWar.RefreshForAction();
        minimap.Tick();
        Assert.AreNotEqual(revision, fogOfWar.VisibilityRevision);
        Assert.AreEqual(redraws, minimap.RedrawCount, "new revision but no cell changed");
    }

    // 순간이동 판정도 시야 반경을 쓴다: 시야 11이면 9칸 이동은 부분, 12칸 이동은 전체 읽기
    [Test]
    public void FogV2_TeleportUsesVisionRadius()
    {
        UseRealFog(new Vector3Int(4, 15, 0), 11);
        var far = new Vector3Int(30, 30, 0);
        SetFog(far, 0.65f);

        player.PlaceAtCell(new Vector3Int(4, 24, 0));
        NextFrame();
        Assert.AreEqual(CellState.Hidden, minimap.StateAt(far), "9 cells → partial");

        player.PlaceAtCell(new Vector3Int(4, 12, 0));
        NextFrame();
        Assert.AreEqual(CellState.Explored, minimap.StateAt(far), "12 cells → full");
        AssertMatchesFog("after teleport");
    }

    // ── 6. 할당 (Explicit) ─────────────────────────────────

    // "GC Allocated In Frame"은 모든 스레드를 세므로 백그라운드 패키지(AI Assistant 등)의 할당이 작업 시간에 비례해 섞인다.
    // 그래서 횟수는 현재 스레드의 GC.Alloc만 세고, 바이트는 짧은 작업을 여러 번 재서 잡음이 안 섞인 최솟값을 쓴다.

    private const int AllocSamples = 1000;

    [Test, Explicit("할당 측정: 이름을 지정해서 실행"), Category("Perf")]
    public void Alloc_StandingStill()
    {
        CreateEnemy(new Vector3Int(4, 4, 0), alive: true, revealed: true);
        player.gameObject.AddComponent<CharacterAttributes>();   // EffectiveVisionRange가 실제처럼 스탯을 계산하게
        fogOfWar.BindPlayer(player);
        TickAfterVision();
        const int ticks = 20;
        void Work() { for (int i = 0; i < ticks; i++) minimap.Tick(); }
        Work();
        (long bytes, int count) = Measure(Work);
        Debug.Log($"ALLOC_RESULT 미니맵 정지 (Tick {ticks}번씩): {bytes} B/{count}회");
        Assert.AreEqual(0, count);
    }

    [Test, Explicit("할당 측정: 이름을 지정해서 실행"), Category("Perf")]
    public void Alloc_MovingEveryTick()
    {
        CreateEnemy(new Vector3Int(4, 4, 0), alive: true, revealed: true);
        player.gameObject.AddComponent<CharacterAttributes>();
        fogOfWar.BindPlayer(player);
        TickAfterVision();
        Action fogChanged = FogChangedAction();   // 이동마다 안개가 바뀐 것으로 친다 (FogOfWar 자체 할당은 빼고 잰다)
        bool flip = false;
        void Move()
        {
            flip = !flip;
            player.PlaceAtCell(new Vector3Int(flip ? 4 : 3, 3, 0));
            fogChanged();
            minimap.Tick();
        }
        for (int i = 0; i < 10; i++) Move();   // NPC 재검색(3번)이 끝난 뒤부터 잰다
        (long bytes, int count) = Measure(Move);
        Debug.Log($"ALLOC_RESULT 미니맵 이동 1번당: {bytes} B/{count}회");

        void VisionRange() { fogOfWar.EffectiveVisionRange(); }
        (long rangeBytes, int rangeCount) = Measure(VisionRange);
        Debug.Log($"ALLOC_RESULT 그중 EffectiveVisionRange 1번: {rangeBytes} B/{rangeCount}회");
    }

    [Test, Explicit("측정 방법 확인"), Category("Perf")]
    public void Alloc_PositiveControl()
    {
        const int arrays = 20;
        object[] sink = new object[arrays];
        void Work() { for (int i = 0; i < arrays; i++) sink[i] = new byte[32]; }
        (long bytes, int count) = Measure(Work);
        GC.KeepAlive(sink);
        Debug.Log($"ALLOC_RESULT 미니맵 양성 대조 (32 B x {arrays}): {bytes} B/{count}회");
        Assert.AreEqual(arrays, count);
        Assert.GreaterOrEqual(bytes, arrays * 32);
    }

    // 바이트는 AllocSamples번 중 최솟값, 횟수는 현재 스레드 기준 최댓값
    private static (long bytes, int count) Measure(Action work)
    {
        using ProfilerRecorder total = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
        Recorder thread = Recorder.Get("GC.Alloc");
        thread.enabled = false;
        thread.FilterToCurrentThread();
        // 켠 직후 첫 표본에는 측정기 쪽 할당이 가끔 잡힌다(작업과 무관, 양성 대조에서도 난다) → 한 번은 버린다
        thread.enabled = true;
        work();
        thread.enabled = false;

        long minBytes = long.MaxValue;
        int maxCount = 0;
        for (int i = 0; i < AllocSamples; i++)
        {
            long before = total.CurrentValue;
            thread.enabled = true;
            work();
            thread.enabled = false;
            minBytes = Math.Min(minBytes, total.CurrentValue - before);
            maxCount = Math.Max(maxCount, thread.sampleBlockCount);
        }

        thread.CollectFromAllThreads();
        return (minBytes, maxCount);
    }
}
