using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

// 메뉴 AbyssRPG > Build Dungeon Floor 3 (Golems)   (_ai_work/design_golem_map.md 7절)
// 3층 골렘 층: 2층(해골) 방 106개를 복사해 사방 2칸씩 넓히고, 얼음 바닥 + 얼음에 묻힌 골렘 신전 유적으로 꾸민다.
//  - 방 프리팹(GolemFloor/GL3_*), 방 데이터·라이브러리·타일셋·생성기·유적 타일·Props(Data/DungeonFloors/Golems)는
//    다시 실행하면 같은 결과로 덮어쓴다(방 이름으로 정한 난수). 그래서 이 파일들은 손으로 고치지 않는다.
//  - 유적 그림 PNG(Art/AbyssDungeon/Tilesets/GolemRuins)는 임포트 설정·슬라이스만 맞추고 픽셀은 고치지 않는다.
//  - 씬 DungeonFloor03_Golems는 없을 때만 만든다. 이미 있으면 석문 연출 연결(WireGateSequence: WallOverlays 층, 포탈 알림 중계,
//    GolemGateSequence 링크·타일, 석문 계단 포탈 = 4층 사막행), 석상 깨어남 연결(WireStatueAwaken: GolemStatueAwaken 링크·타일·골렘,
//    그림·이펙트는 빈 칸만)과 portalOpenedMessage 빈 값만 다시 맞춘다. 나머지는 건드리지 않는다 (씬은 Inspector로 손보는 곳).
//  - 보스를 쓰러뜨리면 석문이 열리고 석문 앞 계단 칸에 4층(사막) 포탈 하나가 켜진다 (마을 포탈 없음, _ai_work/design_floor_link.md 1-3).
//  - 몬스터: 씬 EntitySpawner의 '드래곤' 칸에 골렘을 넣는다 (Core에 골렘 종족이 없어서). 이 씬 안의 값이라 다른 층과 무관하다.
//  - 2층 원본·DungeonTest·Build Settings·사막·1층 파일은 건드리지 않는다 (실행 전후 해시를 비교해 로그에 남긴다).
//    2층 → 골렘 층 → 사막 연결은 별도 메뉴 AbyssRPG > Link Floors (GolemFloorLink.cs)가 한다.
public static class GolemFloorBuilder
{
    public const string SceneName = "DungeonFloor03_Golems";
    public const string ScenePath = "Assets/Scenes/Dungeons Floor/" + SceneName + ".unity";
    public const string DisplayName = "Floor 3 - Golem Glacier";
    public const string DataFolder = "Assets/Data/DungeonFloors/Golems";
    public const string RoomFolder = "Assets/Prefabs/Dungeon/RoomPrefabs/GolemFloor";
    public const string RoomDataFolder = DataFolder + "/RoomData";
    public const string RuinTileFolder = DataFolder + "/RuinTiles";
    public const string PropFolder = DataFolder + "/Props";
    public const string GeneratorPath = DataFolder + "/GolemFloorGenerator.asset";
    public const string LibraryPath = DataFolder + "/GolemRoomLibrary.asset";
    public const string TileSetPath = DataFolder + "/GolemIceTiles.asset";
    public const string GolemFolder = "Assets/Prefabs/Enemies/Golems";
    public const string RuinArtFolder = "Assets/Art/AbyssDungeon/Tilesets/GolemRuins";
    public const string SheetA = "Assets/Art/AbyssDungeon/Tilesets/Tiles(32x32_Slice).png";
    public const string SheetB = "Assets/Art/AbyssDungeon/Tilesets/Tiles_Desert_Ice.png";
    public const int SheetHalf = 416;   // 시트 A·B 아래 절반(2층 던전 / 얼음)은 같은 자리 1:1
    public const int Grow = 2;          // 사방으로 넓히는 칸 수
    public const int CellSize = 17;     // 생성기 칸 (방 최대 크기 = 17 - 2, 보스 방 가로 15칸)
    public const int BossNorthDoorColumn = 2; // 보스 방 북쪽 입구: 왼쪽 벽에서 2번 칸 (9-2)

    // 2층 원본 (읽기만)
    public const string SourceLibraryPath = "Assets/Data/RoomDefinitions/ShellLibrary.asset";
    public const string SourceGeneratorPath = "Assets/Data/DungeonTest/ShellPack_Generator.asset";
    public const string SourceTileSetPath = "Assets/Data/DungeonTest/DungeonTileSet.asset";
    private const string SourceScene = "Assets/Scenes/Dungeons Floor/DungeonFloor01_Goblins.unity";
    private const string IceTileFolder = "Assets/Tilemaps/Tiles/NewBiomes";
    private const string IcePropFolder = "Assets/Data/PropTiles/Variants/Ice";

    // 실행 전후 내용이 같아야 하는 파일·폴더 (2층 원본·사막·1층·Build Settings)
    public static readonly string[] Protected =
    {
        "Assets/Scenes/Dungeons Floor/DungeonFloor04_Desert.unity", "Assets/Scenes/Dungeons Floor/DungeonTest.unity", SourceScene,
        "Assets/Data/DungeonFloors/Desert", "Assets/Data/DungeonFloors/Goblins", "Assets/Prefabs/Dungeon/RoomPrefabs/DesertFloor",
        "Assets/Prefabs/Dungeon/RoomPrefabs/GoblinFloor", "Assets/Prefabs/Dungeon/RoomPrefabs/SkeletonRoom",
        "Assets/Data/RoomDefinitions", "Assets/Data/DungeonTest", "Assets/Scripts/Editor/DesertFloorBuilder.cs",
        "ProjectSettings/EditorBuildSettings.asset",
    };

    [MenuItem("AbyssRPG/Build Dungeon Floor 3 (Golems)")]
    private static void BuildFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (!EditorUtility.DisplayDialog("Build Dungeon Floor 3 (Golems)",
                "Creates or REPLACES the golem rooms in " + RoomFolder + " and the data in " + DataFolder +
                " (do not edit those by hand).\nThe scene " + ScenePath + " is created only if it does not exist. " +
                "If it exists, only the gate sequence links and the empty portalOpenedMessage are re-applied.",
                "Build", "Cancel"))
            return;
        Debug.Log(Build());
    }

    public static string Build()
    {
        string previous = SceneManager.GetActiveScene().path;
        var log = new System.Text.StringBuilder();
        string before = ProtectedHash();
        Used.Clear();
        TileCache.Clear();
        EnsureFolder(RoomDataFolder);
        EnsureFolder(RoomFolder);
        EnsureFolder(RuinTileFolder);
        EnsureFolder(PropFolder);

        ImportRuinSheets();
        ImportIntactStatueSheet();
        BuildIceMap();
        int unmatched = IceTileSet();
        RoomPresetLibrary library = GolemRooms(log);
        GridPathGenerator generator = LoadOrCopy<GridPathGenerator>(SourceGeneratorPath, GeneratorPath);
        Set(generator, ("roomLibrary", library), ("cellSize", CellSize));
        GateArt art = GateSequenceArt();
        StatueArt statueArt = StatueAwakenArt();
        int removed = RemoveUnused();
        AssetDatabase.SaveAssets();
        log.AppendLine($"tileset: {unmatched} tiles without an ice twin (kept as is)");
        log.AppendLine($"unused golem assets removed: {removed}");

        if (File.Exists(ScenePath))
        {
            WireGateSequence(art);
            WireStatueAwaken(statueArt);
            log.AppendLine("scene: " + ScenePath + " already exists; only the gate sequence and statue awaken links were (re)applied");
        }
        else
        {
            BuildScene();
            WireGateSequence(art);
            WireStatueAwaken(statueArt);
            log.AppendLine("scene: created " + ScenePath + " (Dragon slots = golems: Golem3, Golem3, Golem1, Golem4, Golem5 / boss Golem2)");
        }

        AssetDatabase.SaveAssets();
        if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);

        string after = ProtectedHash();
        if (before == after) log.AppendLine("protected files (floor 2 source, desert, floor 1, build settings): unchanged");
        else Debug.LogError("GolemFloorBuilder: a protected file changed (floor 2 source, desert, floor 1 or build settings).");
        return log.ToString();
    }

    // ================================================================ 유적 그림 (임포트 설정·슬라이스만)

    // DoorTransitions: 옆문 아래·남문 양옆 전환 4칸 (설계 7-1, 열 0 오른쪽 문 아래 / 1 왼쪽 문 아래 / 2 남문 왼쪽 / 3 남문 오른쪽)
    public enum Sheet { Walls, Ruins, Sanctum, Details, Gate, DoorTransitions }
    private static readonly string[] SheetFiles =
        { "GolemWalls_A_Temple_32x32", "GolemRuins_32x32", "GolemSanctum_32x32", "GolemRuins_Details_32x32", "GolemGate_32x32", "GolemDoorTransitions_32x32" };

    public static string SheetPath(Sheet sheet) => RuinArtFolder + "/" + SheetFiles[(int)sheet] + ".png";
    public static string SheetName(Sheet sheet) => SheetFiles[(int)sheet].Replace("_32x32", "");
    public static string CellName(Sheet sheet, int column, int row) => SheetName(sheet) + "_" + column + "_" + row;

    // 얼음 시트와 같은 설정: Sprite Multiple, 32 PPU, Full Rect, Point, 압축 없음, Mip Map 끔. 32x32 칸으로 자르고 빈 칸은 버린다
    private static void ImportRuinSheets()
    {
        var factory = new SpriteDataProviderFactories();
        factory.Init();
        foreach (Sheet sheet in Enum.GetValues(typeof(Sheet)))
        {
            string path = SheetPath(sheet);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new Exception("Missing ruin sheet " + path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = 32;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spriteExtrude = 1;
            importer.SetTextureSettings(settings);

            var pixels = new Texture2D(2, 2);
            pixels.LoadImage(File.ReadAllBytes(path));
            ISpriteEditorDataProvider provider = factory.GetSpriteEditorDataProviderFromObject(importer);
            provider.InitSpriteEditorDataProvider();
            Dictionary<string, SpriteRect> existing = provider.GetSpriteRects().GroupBy(r => r.name).ToDictionary(g => g.Key, g => g.First());
            var rects = new List<SpriteRect>();
            for (int row = 0; row < pixels.height / 32; row++)
                for (int column = 0; column < pixels.width / 32; column++)
                {
                    int y = pixels.height - (row + 1) * 32;
                    if (!HasPixels(pixels, column * 32, y)) continue;
                    string name = CellName(sheet, column, row);
                    SpriteRect rect = existing.TryGetValue(name, out SpriteRect old) ? old : new SpriteRect { name = name, spriteID = GUID.Generate() };
                    rect.rect = new Rect(column * 32, y, 32, 32);
                    rect.alignment = SpriteAlignment.Center;
                    rect.pivot = new Vector2(0.5f, 0.5f);
                    rects.Add(rect);
                }
            UnityEngine.Object.DestroyImmediate(pixels);
            provider.SetSpriteRects(rects.ToArray());
            provider.GetDataProvider<ISpriteNameFileIdDataProvider>()?
                .SetNameFileIdPairs(rects.Select(r => new SpriteNameFileIdPair(r.name, r.spriteID)));
            provider.Apply();
            importer.SaveAndReimport();
        }
    }

    private static bool HasPixels(Texture2D pixels, int x, int y, int width = 32)
    {
        for (int dy = 0; dy < 32; dy++)
            for (int dx = 0; dx < width; dx++)
                if (pixels.GetPixel(x + dx, y + dy).a > 0.01f) return true;
        return false;
    }

    // ---------------------------------------------------------------- 온전한 석상 (골렘 2차 3-2)
    // GolemStatueIntact_48x64.png: 48x32 조각 = 열 0 Golem1 석상, 열 1 Golem3 석상, 열 2 아래 = 빈 받침, 열 2 위 = 깨어날 때 붉은 빛.
    // 행 0 = 위 칸(Overlays), 행 1 = 아래 칸(Props). 칸(32)보다 넓어 좌우 8픽셀씩 넘친다. 기준점은 조각 가운데
    public const string IntactStatueSheetName = "GolemStatueIntact";
    public static string IntactStatuePath => RuinArtFolder + "/" + IntactStatueSheetName + "_48x64.png";
    public static string IntactCellName(int column, int row) => IntactStatueSheetName + "_" + column + "_" + row;

    private static void ImportIntactStatueSheet()
    {
        var factory = new SpriteDataProviderFactories();
        factory.Init();
        var importer = AssetImporter.GetAtPath(IntactStatuePath) as TextureImporter;
        if (importer == null) throw new Exception("Missing intact statue sheet " + IntactStatuePath);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.spritePixelsPerUnit = 32;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect;
        settings.spriteExtrude = 1;
        importer.SetTextureSettings(settings);

        var pixels = new Texture2D(2, 2);
        pixels.LoadImage(File.ReadAllBytes(IntactStatuePath));
        ISpriteEditorDataProvider provider = factory.GetSpriteEditorDataProviderFromObject(importer);
        provider.InitSpriteEditorDataProvider();
        Dictionary<string, SpriteRect> existing = provider.GetSpriteRects().GroupBy(r => r.name).ToDictionary(g => g.Key, g => g.First());
        var rects = new List<SpriteRect>();
        for (int row = 0; row < pixels.height / 32; row++)
            for (int column = 0; column < pixels.width / 48; column++)
            {
                int y = pixels.height - (row + 1) * 32;
                if (!HasPixels(pixels, column * 48, y, 48)) continue;
                string name = IntactCellName(column, row);
                SpriteRect rect = existing.TryGetValue(name, out SpriteRect old) ? old : new SpriteRect { name = name, spriteID = GUID.Generate() };
                rect.rect = new Rect(column * 48, y, 48, 32);
                rect.alignment = SpriteAlignment.Center;
                rect.pivot = new Vector2(0.5f, 0.5f);
                rects.Add(rect);
            }
        UnityEngine.Object.DestroyImmediate(pixels);
        provider.SetSpriteRects(rects.ToArray());
        provider.GetDataProvider<ISpriteNameFileIdDataProvider>()?
            .SetNameFileIdPairs(rects.Select(r => new SpriteNameFileIdPair(r.name, r.spriteID)));
        provider.Apply();
        importer.SaveAndReimport();
    }

    public static Sprite IntactSprite(int column, int row)
    {
        string name = IntactCellName(column, row);
        Sprite sprite = AssetDatabase.LoadAllAssetsAtPath(IntactStatuePath).OfType<Sprite>().FirstOrDefault(s => s.name == name);
        if (sprite == null) throw new Exception("No sprite " + name);
        return sprite;
    }

    // 위 칸 (RuinTiles/GolemStatueIntact_<열>_0)
    public static Tile IntactTop(int column) =>
        MakeTile<Tile>(RuinTileFolder + "/" + IntactCellName(column, 0) + ".asset", IntactSprite(column, 0));

    // 아래 칸 (Props/GolemStatueIntact_<열>_1_Block). 석상과 빈 받침 모두 반파 석상처럼 시야를 막는다
    // (깨어날 때 막힘 목록 DungeonCellRules를 다시 만들지 않아도 되게, 설계 3-2 "막힌 칸 그대로")
    public static PropTile IntactBlock(int column) =>
        MakeTile<PropTile>(PropFolder + "/" + IntactCellName(column, 1) + "_Block.asset", IntactSprite(column, 1), true);

    private static readonly Dictionary<string, UnityEngine.Object> TileCache = new();
    private static readonly HashSet<string> Used = new();

    // 유적 그림 한 칸 = 타일 하나 (RuinTiles/<시트>_<열>_<행>)
    public static Tile Ruin(Sheet sheet, int column, int row) =>
        MakeTile<Tile>(RuinTileFolder + "/" + CellName(sheet, column, row) + ".asset", RuinSprite(sheet, column, row));

    // 막히는 유적 칸 (Props/<시트>_<열>_<행>_Block, 한 칸에 하나). 키 큰 조각은 시야·레이저도 막는다
    public static PropTile RuinBlock(Sheet sheet, int column, int row) =>
        MakeTile<PropTile>(PropFolder + "/" + CellName(sheet, column, row) + "_Block.asset", RuinSprite(sheet, column, row),
            IsTallBlock(sheet, column, row));

    // 온전한 기둥(0)·부러진 기둥(1)·석상 2종(2·3)의 아래 칸 (8-2 A)
    public static bool IsTallBlock(Sheet sheet, int column, int row) => sheet == Sheet.Ruins && row == 1 && column <= 3;

    // 얼음 그림을 막히는 장식으로 (Props/Tiles_Desert_Ice_<번호>_Block)
    private static PropTile IceBlock(Tile ice) =>
        ice == null ? null : MakeTile<PropTile>(PropFolder + "/" + ice.name + "_Block.asset", ice.sprite);

    private static Sprite RuinSprite(Sheet sheet, int column, int row)
    {
        string name = CellName(sheet, column, row);
        Sprite sprite = AssetDatabase.LoadAllAssetsAtPath(SheetPath(sheet)).OfType<Sprite>().FirstOrDefault(s => s.name == name);
        if (sprite == null) throw new Exception("No sprite " + name + " (empty cell?)");
        return sprite;
    }

    private static T MakeTile<T>(string path, Sprite sprite, bool blocksVision = false) where T : Tile
    {
        Used.Add(path);
        if (TileCache.TryGetValue(path, out UnityEngine.Object cached)) return (T)cached;
        T tile = AssetDatabase.LoadAssetAtPath<T>(path);
        if (tile == null)
        {
            tile = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(tile, path);
        }
        tile.sprite = sprite;
        tile.color = Color.white;
        tile.colliderType = Tile.ColliderType.None;
        if (tile is PropTile prop)
        {
            prop.blocksMovement = true;
            prop.blocksVision = blocksVision;
            prop.interaction = PropInteractionKind.None;
            prop.hitsToBreak = 1;
        }
        EditorUtility.SetDirty(tile);
        TileCache[path] = tile;
        return tile;
    }

    // 이번 빌드에서 쓰지 않은 유적 타일·Props·방·방 데이터를 지운다 (예전 1층 기반 GL3_ 방 포함)
    private static int RemoveUnused()
    {
        int removed = 0;
        foreach (string folder in new[] { RuinTileFolder, PropFolder, RoomFolder, RoomDataFolder })
            foreach (string file in Directory.GetFiles(folder))
            {
                string path = file.Replace('\\', '/');
                if (path.EndsWith(".meta") || Used.Contains(path)) continue;
                if (AssetDatabase.DeleteAsset(path)) removed++;
            }
        return removed;
    }

    // ================================================================ 얼음 타일 (시트 A 아래 절반 → 얼음 시트 같은 자리)

    private static readonly Dictionary<string, Tile> IceByPlace = new();
    private static readonly Dictionary<TileBase, Tile> IceCache = new();

    private static void BuildIceMap()
    {
        IceByPlace.Clear();
        IceCache.Clear();
        foreach (string guid in AssetDatabase.FindAssets("t:Tile", new[] { IceTileFolder }))
        {
            Tile tile = AssetDatabase.LoadAssetAtPath<Tile>(AssetDatabase.GUIDToAssetPath(guid));
            if (tile == null || tile.sprite == null || IceIndex(tile.sprite) < 0) continue;
            string key = PixelKey(tile, out int imageY);
            if (imageY >= SheetHalf && !IceByPlace.ContainsKey(key)) IceByPlace[key] = tile;
        }
    }

    // 2층 그림과 같은 자리의 얼음 타일 (없으면 null)
    public static Tile IceSame(TileBase tile)
    {
        if (!(tile is Tile source) || source.sprite == null) return null;
        if (IceCache.TryGetValue(tile, out Tile cached)) return cached;
        string key = PixelKey(source, out int imageY);
        Tile ice = null;
        if (key.StartsWith(SheetA + ":") && imageY >= SheetHalf)
            IceByPlace.TryGetValue(SheetB + key.Substring(SheetA.Length), out ice);
        IceCache[tile] = ice;
        return ice;
    }

    // Tiles_Desert_Ice_번호 → 번호 (다른 그림이면 -1)
    public static int IceIndex(Sprite sprite)
    {
        const string prefix = "Tiles_Desert_Ice_";
        if (sprite == null || !sprite.name.StartsWith(prefix)) return -1;
        return int.TryParse(sprite.name.Substring(prefix.Length), out int index) ? index : -1;
    }

    // 시트 A 그림 번호 (다른 그림이면 -1)
    public static int SheetAIndex(TileBase tile)
    {
        Match match = Regex.Match(tile != null ? tile.name : "", @"^Tiles\(32x32_Slice\)_(\d+)$");
        return match.Success ? int.Parse(match.Groups[1].Value) : -1;
    }

    // 그림의 시트 경로와 위에서부터 잰 픽셀 위치
    public static string PixelKey(Tile tile, out int imageY)
    {
        Texture2D texture = tile.sprite.texture;
        Rect rect = tile.sprite.rect;
        imageY = texture.height - (int)rect.y - (int)rect.height;
        return AssetDatabase.GetAssetPath(texture) + ":" + (int)rect.x + ":" + imageY;
    }

    private static Tile IceTile(int index) =>
        AssetDatabase.LoadAssetAtPath<Tile>(IceTileFolder + "/Tiles_Desert_Ice_" + index + ".asset");

    // 통로용 타일셋: 2층 DungeonTileSet 복사, 같은 자리 얼음으로. 좁은 기둥(시트 밖 그림)은 유적 기둥으로
    private static int IceTileSet()
    {
        DungeonTileSet set = LoadOrCopy<DungeonTileSet>(SourceTileSetPath, TileSetPath);
        var so = new SerializedObject(set);
        SerializedProperty it = so.GetIterator();
        int unmatched = 0;
        while (it.Next(true))
        {
            if (it.propertyType != SerializedPropertyType.ObjectReference || !(it.objectReferenceValue is TileBase tile)) continue;
            TileBase replacement = IceSame(tile) ?? NarrowPillarToRuin(tile);
            if (replacement != null) it.objectReferenceValue = replacement;
            else unmatched++;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        return unmatched;
    }

    private static Tile NarrowPillarToRuin(TileBase tile)
    {
        if (!IsNarrowPillar(tile)) return null;
        return tile.name.EndsWith("Top") ? Ruin(Sheet.Ruins, 0, 0) : Ruin(Sheet.Ruins, 0, 1);
    }

    // ================================================================ 방 복사 + 넓히기

    private static RoomPresetLibrary GolemRooms(System.Text.StringBuilder log)
    {
        var sourceLibrary = AssetDatabase.LoadAssetAtPath<RoomPresetLibrary>(SourceLibraryPath);
        SerializedProperty sourceList = new SerializedObject(sourceLibrary).FindProperty("roomPrefabs");
        RoomPresetLibrary library = LoadOrCopy<RoomPresetLibrary>(SourceLibraryPath, LibraryPath);
        var librarySo = new SerializedObject(library);
        SerializedProperty list = librarySo.FindProperty("roomPrefabs");
        var themes = new Dictionary<string, int>();
        CoverLog.Clear();

        for (int i = 0; i < sourceList.arraySize; i++)
        {
            RoomPreset source = sourceList.GetArrayElementAtIndex(i).objectReferenceValue as RoomPreset;
            if (source == null) continue;
            string name = "GL3_" + source.name;
            string path = RoomFolder + "/" + name + ".prefab";
            Used.Add(path);
            CopyKeepGuid(AssetDatabase.GetAssetPath(source), path);

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                RoomPreset preset = root.GetComponent<RoomPreset>();
                string theme = WidenAndDecorate(preset, source, name);
                themes[theme] = themes.TryGetValue(theme, out int n) ? n + 1 : 1;
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }

            list.GetArrayElementAtIndex(i).objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<RoomPreset>();
        }
        librarySo.ApplyModifiedPropertiesWithoutUndo();
        log.AppendLine($"rooms: {list.arraySize} prefabs, themes: " + string.Join(", ", themes.OrderBy(t => t.Key).Select(t => t.Key + " " + t.Value)));
        log.AppendLine("inner cover average: " + string.Join(", ", CoverLog.GroupBy(c => c.theme).OrderBy(g => g.Key)
            .Select(g => g.Key + " " + g.Average(c => c.cover).ToString("0.0"))));
        var few = CoverLog.Where(c => c.cover < CoverTarget).ToList();
        log.AppendLine($"rooms with fewer than {CoverTarget} inner cover: {few.Count} " + string.Join(", ", few.Select(c => c.room + "(" + c.cover + ")")));
        return library;
    }

    // 방 하나를 꾸미는 동안 쓰는 값 (방 이름으로 정한 난수)
    private sealed class Room
    {
        public RoomPreset preset;
        public RectInt bounds;
        public System.Random random;
        public readonly List<Vector3Int> doors = new();
        public readonly HashSet<Vector3Int> reserved = new();  // 막히는 조각을 두지 않는 칸
        public readonly List<Vector3Int> standing = new();     // 서 있는 조각 (파편 자리 계산용)
    }

    private static string WidenAndDecorate(RoomPreset preset, RoomPreset source, string name)
    {
        RectInt oldBounds = source.SourceBounds;
        var oldDoors = new Dictionary<Vector2Int, Vector3Int>();
        foreach (Vector2Int direction in DungeonMap.Directions4)
            if (source.TryGetDoorCell(direction, out Vector3Int cell)) oldDoors[direction] = cell;

        var oldFloor = Snapshot(preset.floor);
        var oldWalls = Snapshot(preset.walls);
        var oldProps = Snapshot(preset.props);
        foreach (var pair in Snapshot(preset.opaqueProps)) oldProps[pair.Key] = pair.Value; // OpaqueProps는 쓰지 않는다
        var oldWallOverlays = Snapshot(preset.wallOverlays);
        Snapshot(preset.groundDecor);
        Snapshot(preset.overlays);

        // 방 데이터 크기 +4, 문 소켓은 각 변 방향으로 2칸 (= 왼쪽 아래 기준 원래 자리 + 2)
        preset.data = RoomDataCopy(source.data, name);
        foreach (Vector2Int direction in DungeonMap.Directions4)
        {
            Transform marker = preset.GetDoorMarker(direction);
            if (marker != null) marker.localPosition += new Vector3(direction.x, direction.y, 0f) * Grow;
        }

        var room = new Room { preset = preset, bounds = preset.SourceBounds, random = new System.Random(StableHash(name)) };
        var doors = new Dictionary<Vector2Int, Vector3Int>();
        foreach (var pair in oldDoors)
        {
            Vector3Int door = pair.Value + new Vector3Int(pair.Key.x, pair.Key.y, 0) * Grow;
            if (preset.data.roomType == RoomType.Boss)
            {
                Vector3Int moved = BossDoorCell(room.bounds, pair.Key, door);
                preset.GetDoorMarker(pair.Key).localPosition += new Vector3(moved.x - door.x, 0f, 0f);
                door = moved;
            }
            doors[pair.Key] = door;
        }
        BaseLayout(room, oldBounds, oldFloor, oldWalls);
        foreach (var pair in doors)
        {
            OpenDoor(room, pair.Value, pair.Key);
            room.doors.Add(pair.Value);
        }
        ConvertOldDecor(room, oldBounds, oldProps, oldWallOverlays);

        foreach (Vector3Int door in room.doors)
            foreach (Vector2Int position in room.bounds.allPositionsWithin)
                if (Manhattan((Vector3Int)position, door) <= 3) room.reserved.Add((Vector3Int)position);
        ReserveDoorPaths(room);

        string theme;
        RoomType type = preset.data.roomType;
        if (type == RoomType.Boss) theme = DecorateBoss(room);
        else if (type == RoomType.Start) theme = DecorateStart(room);
        else
        {
            theme = DecorateNormal(room);
            CoverLog.Add((name, theme, AddInnerCover(room)));
        }
        CommonGroundDecor(room);
        RingWallFill(room);
        return theme;
    }

    private static Dictionary<Vector3Int, TileBase> Snapshot(Tilemap map)
    {
        var tiles = new Dictionary<Vector3Int, TileBase>();
        if (map == null) return tiles;
        foreach (Vector3Int cell in map.cellBounds.allPositionsWithin)
        {
            TileBase tile = map.GetTile(cell);
            if (tile != null) tiles[cell] = tile;
        }
        map.ClearAllTiles();
        return tiles;
    }

    // 2층 방 데이터 복사본, 크기 +4 (Golems/RoomData/GL3_*_Data)
    private static RoomPresetData RoomDataCopy(RoomPresetData source, string roomName)
    {
        string path = RoomDataFolder + "/" + roomName + "_Data.asset";
        Used.Add(path);
        RoomPresetData data = AssetDatabase.LoadAssetAtPath<RoomPresetData>(path);
        if (data == null)
        {
            data = ScriptableObject.CreateInstance<RoomPresetData>();
            AssetDatabase.CreateAsset(data, path);
        }
        EditorUtility.CopySerialized(source, data);
        data.name = roomName + "_Data";
        data.roomName = roomName;
        data.roomSize = source.roomSize + SizeGrowth(source.roomType);
        if (data.useCustomOrigin) data.customOrigin = source.customOrigin - new Vector2Int(Grow, Grow);
        EditorUtility.SetDirty(data);
        return data;
    }

    // 넓히는 크기: 사방 2칸씩(+4). 보스 방은 가로를 한 칸 더(15칸, 9-1a). 새 열은 오른쪽에 붙는다 (원점 -7 그대로)
    public static Vector2Int SizeGrowth(RoomType type) =>
        new(Grow * 2 + (type == RoomType.Boss ? 1 : 0), Grow * 2);

    // 보스 방 문 칸 (9-1a·9-2): 오른쪽 문은 새 오른쪽 벽, 아래 문은 가운데 세로줄(석문과 같은 줄), 위 문은 왼쪽 벽 + 2칸. 왼쪽 문은 그대로
    public static Vector3Int BossDoorCell(RectInt bounds, Vector2Int direction, Vector3Int door)
    {
        if (direction == Vector2Int.right) door.x = bounds.xMax - 1;
        else if (direction == Vector2Int.down) door.x = Center(bounds).x;
        else if (direction == Vector2Int.up) door.x = bounds.xMin + BossNorthDoorColumn;
        return door;
    }

    // 바닥·벽: 새 둘레는 A 석벽, 늘어난 띠와 원래 둘레 벽은 바닥, 원래 방 안쪽 벽 덩어리는 같은 자리 얼음 벽
    private static void BaseLayout(Room room, RectInt oldBounds,
        Dictionary<Vector3Int, TileBase> oldFloor, Dictionary<Vector3Int, TileBase> oldWalls)
    {
        RoomPreset preset = room.preset;
        RectInt b = room.bounds;
        TileBase mostUsedFloor = oldFloor.Values.GroupBy(t => t).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
        Tile iceFloor = IceSame(mostUsedFloor) ?? IceTile(308);

        // 원래 둘레에 붙은 벽(깎인 모서리 포함)은 넓힌 방에서 바닥이 된다. 둘레와 떨어진 벽 덩어리만 남긴다
        var outer = new HashSet<Vector3Int>();
        var queue = new Queue<Vector3Int>();
        foreach (var pair in oldWalls)
            if (OnRing(oldBounds, pair.Key) && !IsNarrowPillar(pair.Value)) { outer.Add(pair.Key); queue.Enqueue(pair.Key); }
        while (queue.Count > 0)
        {
            Vector3Int cell = queue.Dequeue();
            foreach (Vector2Int d in DungeonMap.Directions4)
            {
                Vector3Int next = cell + (Vector3Int)d;
                if (!outer.Contains(next) && oldBounds.Contains((Vector2Int)next) &&
                    oldWalls.TryGetValue(next, out TileBase wall) && !IsNarrowPillar(wall))
                {
                    outer.Add(next);
                    queue.Enqueue(next);
                }
            }
        }

        var narrow = new HashSet<Vector3Int>();
        foreach (Vector2Int position in b.allPositionsWithin)
        {
            var cell = (Vector3Int)position;
            if (OnRing(b, cell)) continue;
            bool oldInside = oldBounds.Contains(position) && !OnRing(oldBounds, cell) && !outer.Contains(cell) &&
                             !BossCenter(room).Contains(position);
            Tile iceWall = null;
            if (oldInside && oldWalls.TryGetValue(cell, out TileBase wall))
            {
                if (IsNarrowPillar(wall)) narrow.Add(cell);
                else iceWall = IceSame(wall);
            }
            if (iceWall != null)
            {
                preset.walls.SetTile(cell, iceWall);
                if (oldFloor.TryGetValue(cell, out TileBase under)) preset.floor.SetTile(cell, IceSame(under) ?? iceFloor);
            }
            else preset.floor.SetTile(cell, iceFloor);
        }

        WallRing(room);
        RuinFloor(room, iceFloor);

        // 좁은 기둥 세로줄 → 유적 기둥, 아래에서부터 두 칸마다 하나
        foreach (Vector3Int cell in narrow)
        {
            if (narrow.Contains(cell + Vector3Int.down)) continue;
            int length = 0;
            while (narrow.Contains(cell + Vector3Int.up * length)) length++;
            for (int y = 0; y < length; y += 2) PlacePillar(room, cell + Vector3Int.up * y, false);
        }
    }

    private static bool IsNarrowPillar(TileBase tile) => tile != null && tile.name.StartsWith("NarrowPillar");

    private static bool OnRing(RectInt bounds, Vector3Int cell) =>
        cell.x == bounds.xMin || cell.x == bounds.xMax - 1 || cell.y == bounds.yMin || cell.y == bounds.yMax - 1;

    // 북벽 5종 (기본 60%, 나머지 10%씩)
    private static readonly int[] NorthWallWeights = { 60, 10, 10, 10, 10 };

    private static void WallRing(Room room)
    {
        RectInt b = room.bounds;
        Tilemap walls = room.preset.walls;
        for (int x = b.xMin; x < b.xMax; x++)
        {
            walls.SetTile(new Vector3Int(x, b.yMin, 0), Ruin(Sheet.Walls, 5, 2));
            walls.SetTile(new Vector3Int(x, b.yMax - 1, 0), Ruin(Sheet.Walls, 3 + Pick(room.random, NorthWallWeights), 0));
        }
        for (int y = b.yMin; y < b.yMax; y++)
        {
            walls.SetTile(new Vector3Int(b.xMin, y, 0), Ruin(Sheet.Walls, 3, 2));
            walls.SetTile(new Vector3Int(b.xMax - 1, y, 0), Ruin(Sheet.Walls, 4, 2));
        }
        walls.SetTile(new Vector3Int(b.xMin, b.yMax - 1, 0), Ruin(Sheet.Walls, 6, 1));
        walls.SetTile(new Vector3Int(b.xMax - 1, b.yMax - 1, 0), Ruin(Sheet.Walls, 7, 1));
        walls.SetTile(new Vector3Int(b.xMin, b.yMin, 0), Ruin(Sheet.Walls, 6, 2));
        walls.SetTile(new Vector3Int(b.xMax - 1, b.yMin, 0), Ruin(Sheet.Walls, 7, 2));
    }

    // 얼음 바닥에 유적 바닥 30% (같은 유적 그림이 가로로 세 칸 넘게 이어지지 않게)
    private const double RuinFloorChance = 0.3;

    private static void RuinFloor(Room room, Tile iceFloor)
    {
        Tilemap floor = room.preset.floor;
        RectInt b = room.bounds;
        for (int y = b.yMin; y < b.yMax; y++)
            for (int x = b.xMin; x < b.xMax; x++)
            {
                var cell = new Vector3Int(x, y, 0);
                if (floor.GetTile(cell) != iceFloor || room.random.NextDouble() >= RuinFloorChance) continue;
                Tile ruin = Ruin(Sheet.Ruins, 4 + room.random.Next(4), 3);
                bool longRun = true;
                for (int k = 1; k <= 3; k++) longRun &= floor.GetTile(cell + Vector3Int.left * k) == ruin;
                if (!longRun) floor.SetTile(cell, ruin);
            }
    }

    // 복도 벽 타일 (GolemIceTiles): 옆문 위 칸에 쓰는 모서리 (설계 7-1)
    public const int CorridorFaceLeft = 273, CorridorFaceRight = 274;

    // 문 칸은 바닥. 문 옆 둘레 칸은 복도 벽과 이어지게 바꾼다 (설계 7-1 문 옆 칸 규칙)
    //  - 북문 양옆: 석벽↔암벽 전환 (왼쪽 (5,1) 석벽→암벽, 오른쪽 (4,1) 암벽→석벽)
    //  - 옆문 위: 복도 모서리 타일 (오른쪽 문 faceLeft, 왼쪽 문 faceRight), 옆문 아래: 전환 타일
    //  - 남문 양옆: 전환 타일
    private static void OpenDoor(Room room, Vector3Int door, Vector2Int direction)
    {
        Tilemap walls = room.preset.walls;
        walls.SetTile(door, null);
        room.preset.floor.SetTile(door, room.preset.floor.GetTile(door - (Vector3Int)direction));
        if (direction == Vector2Int.up)
        {
            walls.SetTile(door + Vector3Int.left, Ruin(Sheet.Walls, 5, 1));
            walls.SetTile(door + Vector3Int.right, Ruin(Sheet.Walls, 4, 1));
        }
        else if (direction == Vector2Int.right)
        {
            walls.SetTile(door + Vector3Int.up, IceTile(CorridorFaceLeft));
            walls.SetTile(door + Vector3Int.down, Ruin(Sheet.DoorTransitions, 0, 0));
        }
        else if (direction == Vector2Int.left)
        {
            walls.SetTile(door + Vector3Int.up, IceTile(CorridorFaceRight));
            walls.SetTile(door + Vector3Int.down, Ruin(Sheet.DoorTransitions, 1, 0));
        }
        else
        {
            walls.SetTile(door + Vector3Int.left, Ruin(Sheet.DoorTransitions, 2, 0));
            walls.SetTile(door + Vector3Int.right, Ruin(Sheet.DoorTransitions, 3, 0));
        }
    }

    // 둘레 벽 채움 (설계 7-1): 투명한 곳이 많은 둘레 벽(옆·남·모서리) 아래 GroundDecor에 복도·빈 곳과 같은 단색 타일을 깐다.
    // 북벽·북문 옆 전환·석문·문 옆 칸은 불투명이라 깔지 않는다.
    public const int WallFillIceIndex = 329;   // GolemIceTiles wall.blank, (22,20,45) 한 색

    public static bool IsSeeThroughRingWall(TileBase tile)
    {
        if (tile == null) return false;
        foreach ((int column, int row) in SeeThroughWalls)
            if (tile.name == CellName(Sheet.Walls, column, row)) return true;
        return false;
    }

    private static readonly (int column, int row)[] SeeThroughWalls = { (3, 2), (4, 2), (5, 2), (6, 1), (7, 1), (6, 2), (7, 2) };

    private static void RingWallFill(Room room)
    {
        Tile fill = IceTile(WallFillIceIndex);
        if (fill == null) throw new Exception("Missing wall fill tile Tiles_Desert_Ice_" + WallFillIceIndex);
        foreach (Vector2Int position in room.bounds.allPositionsWithin)
        {
            var cell = (Vector3Int)position;
            if (!OnRing(room.bounds, cell) || !IsSeeThroughRingWall(room.preset.walls.GetTile(cell))) continue;
            if (room.preset.groundDecor.HasTile(cell))
                throw new Exception($"{room.preset.name}: ground decor already at ring wall {cell} ({room.preset.groundDecor.GetTile(cell).name})");
            room.preset.groundDecor.SetTile(cell, fill);
        }
    }

    // ================================================================ 2층 장식 바꾸기 (7-4 표)

    private static readonly HashSet<int> CrystalClusters = new() { 331, 332, 333, 345, 346, 347 };
    private static readonly HashSet<int> BigRocks = new() { 348, 349, 350, 357, 358, 359 };
    private static readonly HashSet<int> SmallRocks = new() { 328, 329, 330 };
    private const int Torch = 298, Stairs = 294, IceStairs = 256, IceWater = 178;
    private const double BrokenPillarChance = 0.3;

    private static readonly Dictionary<string, string> ToIceChest = new()
    {
        ["Chest01_PropTile"] = "Ice_Chest_Small_PropTile",
        ["Chest02_PropTile"] = "Ice_Chest_Medium_PropTile",
        ["Chest03_PropTile"] = "Ice_Chest_Large_PropTile",
    };

    private static void ConvertOldDecor(Room room, RectInt oldBounds,
        Dictionary<Vector3Int, TileBase> oldProps, Dictionary<Vector3Int, TileBase> oldWallOverlays)
    {
        RoomPreset preset = room.preset;
        bool start = preset.data.roomType == RoomType.Start;
        var crystals = new HashSet<Vector3Int>();

        foreach (var pair in oldProps)
        {
            Vector3Int cell = pair.Key;
            TileBase tile = pair.Value;
            if (!OpenFloor(room, cell)) continue;
            // 보스 방 가운데 11x10은 낙석·돌진 공간이라 상자 말고는 남기지 않는다
            if (BossCenter(room).Contains((Vector2Int)cell) && !ToIceChest.ContainsKey(tile.name)) continue;
            int index = SheetAIndex(tile);
            TileBase result = null;
            if (CrystalClusters.Contains(index)) crystals.Add(cell);
            else if (BigRocks.Contains(index)) result = RuinBlock(Sheet.Ruins, 2 + room.random.Next(2), 2);
            else if (SmallRocks.Contains(index)) result = IceBlock(IceSame(tile));
            else if (index == Stairs) result = IceBlock(IceTile(IceStairs));
            else if (index == Torch) result = start ? IceBlock(IceSame(tile)) : null;
            else if (tile.name.StartsWith("Water_Purple")) result = IceBlock(IceTile(IceWater));
            else if (ToIceChest.TryGetValue(tile.name, out string chest))
                result = AssetDatabase.LoadAssetAtPath<PropTile>(IcePropFolder + "/" + chest + ".asset");
            // 박스·통·수레·건물 등은 지운다
            if (result == null) continue;
            preset.props.SetTile(cell, result);
            if (index >= 0) room.standing.Add(cell);
        }

        // 수정 무리 하나 = 기둥 하나 (무리의 가장 아래 줄, 가운데에 가까운 칸). 30%는 부러진 기둥 + 옆에 돌무더기
        while (crystals.Count > 0)
        {
            var group = new List<Vector3Int>();
            var queue = new Queue<Vector3Int>();
            Vector3Int first = crystals.First();
            crystals.Remove(first);
            queue.Enqueue(first);
            while (queue.Count > 0)
            {
                Vector3Int cell = queue.Dequeue();
                group.Add(cell);
                foreach (Vector2Int d in DungeonMap.Directions4)
                    if (crystals.Remove(cell + (Vector3Int)d)) queue.Enqueue(cell + (Vector3Int)d);
            }
            float centerX = (float)group.Average(c => c.x);
            int lowest = group.Min(c => c.y);
            Vector3Int baseCell = group.Where(c => c.y == lowest).OrderBy(c => Mathf.Abs(c.x - centerX)).ThenBy(c => c.x).First();
            bool broken = room.random.NextDouble() < BrokenPillarChance;
            PlacePillar(room, baseCell, broken);
            if (!broken) continue;
            foreach (Vector3Int cell in group.Concat(EnemyController.CardinalDirections.Select(d => baseCell + d)))
                if (cell != baseCell && OpenFloor(room, cell) && !preset.overlays.HasTile(cell))
                {
                    preset.props.SetTile(cell, RuinBlock(Sheet.Ruins, 2 + room.random.Next(2), 2));
                    room.standing.Add(cell);
                    break;
                }
        }

        // 횃불은 시작 방만 (같은 자리 얼음 횃불, 벽에 붙은 것은 넓힌 벽으로 같이 옮김). 다른 벽면 장식은 지운다
        if (!start || preset.wallOverlays == null) return;
        foreach (var pair in oldWallOverlays)
        {
            int index = SheetAIndex(pair.Value);
            if (index < Torch || index > Torch + 3) continue;
            Vector3Int cell = pair.Key;
            if (cell.y >= oldBounds.yMax - 2) cell.y += Grow;
            if (cell.x == oldBounds.xMin) cell.x -= Grow;
            else if (cell.x == oldBounds.xMax - 1) cell.x += Grow;
            if (room.bounds.Contains((Vector2Int)cell)) preset.wallOverlays.SetTile(cell, IceSame(pair.Value));
        }
    }

    private static void PlacePillar(Room room, Vector3Int baseCell, bool broken)
    {
        int column = broken ? 1 : 0;
        room.preset.props.SetTile(baseCell, RuinBlock(Sheet.Ruins, column, 1));
        if (room.bounds.Contains((Vector2Int)(baseCell + Vector3Int.up)))
            room.preset.overlays.SetTile(baseCell + Vector3Int.up, Ruin(Sheet.Ruins, column, 0));
        room.standing.Add(baseCell);
    }

    // ================================================================ 비워 둘 칸 (문 3칸, 문 사이 최단 길)

    private static void ReserveDoorPaths(Room room)
    {
        for (int i = 0; i < room.doors.Count; i++)
            for (int j = i + 1; j < room.doors.Count; j++)
                foreach (Vector3Int cell in ShortestPath(room.preset, room.doors[i], room.doors[j]))
                    room.reserved.Add(cell);
    }

    private static List<Vector3Int> ShortestPath(RoomPreset preset, Vector3Int from, Vector3Int to)
    {
        var previous = new Dictionary<Vector3Int, Vector3Int> { [from] = from };
        var queue = new Queue<Vector3Int>();
        queue.Enqueue(from);
        while (queue.Count > 0 && !previous.ContainsKey(to))
        {
            Vector3Int cell = queue.Dequeue();
            foreach (Vector2Int d in DungeonMap.Directions4)
            {
                Vector3Int next = cell + (Vector3Int)d;
                if (previous.ContainsKey(next) || !Walkable(preset, next)) continue;
                previous[next] = cell;
                queue.Enqueue(next);
            }
        }
        var path = new List<Vector3Int>();
        if (!previous.ContainsKey(to)) return path;
        for (Vector3Int cell = to; cell != from; cell = previous[cell]) path.Add(cell);
        path.Add(from);
        return path;
    }

    // ================================================================ 조각 놓기 (길이 끊기면 그 조각만 뺀다)

    private enum Layer { Block, Top, Ground, Wall, WallTop }

    private readonly struct Piece
    {
        public readonly Layer layer;
        public readonly Vector3Int cell;
        public readonly TileBase tile;
        public Piece(Layer layer, Vector3Int cell, TileBase tile) { this.layer = layer; this.cell = cell; this.tile = tile; }
    }

    private static Tilemap MapOf(RoomPreset preset, Layer layer) => layer switch
    {
        Layer.Block => preset.props,
        Layer.Top => preset.overlays,
        Layer.Ground => preset.groundDecor,
        Layer.Wall => preset.walls,
        _ => preset.wallOverlays,
    };

    private static bool TryPlace(Room room, params Piece[] pieces)
    {
        RoomPreset preset = room.preset;
        foreach (Piece piece in pieces)
        {
            if (!room.bounds.Contains((Vector2Int)piece.cell) || MapOf(preset, piece.layer) == null) return false;
            bool free = piece.layer switch
            {
                Layer.Block => OpenFloor(room, piece.cell) && !room.reserved.Contains(piece.cell) &&
                               !preset.overlays.HasTile(piece.cell) && !preset.groundDecor.HasTile(piece.cell),
                Layer.Top => !preset.overlays.HasTile(piece.cell) && !preset.props.HasTile(piece.cell),
                Layer.Ground => OpenFloor(room, piece.cell) && !preset.groundDecor.HasTile(piece.cell),
                Layer.Wall => !preset.props.HasTile(piece.cell),
                _ => true,
            };
            if (!free) return false;
        }

        TileBase[] before = pieces.Select(p => MapOf(preset, p.layer).GetTile(p.cell)).ToArray();
        foreach (Piece piece in pieces) MapOf(preset, piece.layer).SetTile(piece.cell, piece.tile);
        if (RoomPresetValidator.ValidatePreset(preset, out _))
        {
            foreach (Piece piece in pieces)
                if (piece.layer == Layer.Block) room.standing.Add(piece.cell);
            return true;
        }
        for (int i = pieces.Length - 1; i >= 0; i--) MapOf(preset, pieces[i].layer).SetTile(pieces[i].cell, before[i]);
        return false;
    }

    private static Piece[] Pillar(Vector3Int cell, bool broken) => Tall(cell, broken ? 1 : 0);
    private static Piece[] Statue(Vector3Int cell, bool golem1) => Tall(cell, golem1 ? 2 : 3);

    // 보스 방 온전한 석상 (분노 때 골렘이 된다, 골렘 2차 3-2): 아래 칸 Props(막힘), 위 칸 Overlays
    private static Piece[] IntactStatue(Vector3Int cell, bool golem1) => new[]
    {
        new Piece(Layer.Block, cell, IntactBlock(golem1 ? 0 : 1)),
        new Piece(Layer.Top, cell + Vector3Int.up, IntactTop(golem1 ? 0 : 1)),
    };

    // 1x2 조각: 아래 칸 Props(막힘), 위 칸 Overlays
    private static Piece[] Tall(Vector3Int cell, int column) => new[]
    {
        new Piece(Layer.Block, cell, RuinBlock(Sheet.Ruins, column, 1)),
        new Piece(Layer.Top, cell + Vector3Int.up, Ruin(Sheet.Ruins, column, 0)),
    };

    // 2x2 조각: 아래 줄 Props, 위 줄 Overlays (위 칸 그림이 비어 있으면 아래 줄만. 제단은 그림이 한 줄)
    private static Piece[] Wide2x2(Sheet sheet, int column, Vector3Int cell)
    {
        var pieces = new List<Piece>
        {
            new(Layer.Block, cell, RuinBlock(sheet, column, 1)),
            new(Layer.Block, cell + Vector3Int.right, RuinBlock(sheet, column + 1, 1)),
        };
        for (int k = 0; k < 2; k++)
            if (HasSprite(sheet, column + k, 0))
                pieces.Add(new Piece(Layer.Top, cell + Vector3Int.up + Vector3Int.right * k, Ruin(sheet, column + k, 0)));
        return pieces.ToArray();
    }

    private static bool HasSprite(Sheet sheet, int column, int row)
    {
        string name = CellName(sheet, column, row);
        return AssetDatabase.LoadAllAssetsAtPath(SheetPath(sheet)).OfType<Sprite>().Any(s => s.name == name);
    }

    private static Piece[] Fallen(Vector3Int cell) => new[]
    {
        new Piece(Layer.Block, cell, RuinBlock(Sheet.Ruins, 0, 2)),
        new Piece(Layer.Block, cell + Vector3Int.right, RuinBlock(Sheet.Ruins, 1, 2)),
    };

    private static Piece[] Rubble(Room room, Vector3Int cell) =>
        new[] { new Piece(Layer.Block, cell, RuinBlock(Sheet.Ruins, 2 + room.random.Next(2), 2)) };

    private static Piece[] RuneCircle(Vector3Int cell) => new[]
    {
        new Piece(Layer.Ground, cell, Ruin(Sheet.Ruins, 0, 4)),
        new Piece(Layer.Ground, cell + Vector3Int.right, Ruin(Sheet.Ruins, 1, 4)),
        new Piece(Layer.Ground, cell + Vector3Int.up, Ruin(Sheet.Ruins, 0, 3)),
        new Piece(Layer.Ground, cell + Vector3Int.up + Vector3Int.right, Ruin(Sheet.Ruins, 1, 3)),
    };

    private static Piece[] Concat(params Piece[][] parts) => parts.SelectMany(p => p).ToArray();

    // 방 안 무작위 자리에 놓아 본다
    private static void PlaceAnywhere(Room room, Func<Vector3Int, Piece[]> make, int tries = 40)
    {
        RectInt b = room.bounds;
        for (int i = 0; i < tries; i++)
        {
            var cell = new Vector3Int(room.random.Next(b.xMin + 1, b.xMax - 1), room.random.Next(b.yMin + 1, b.yMax - 2), 0);
            if (TryPlace(room, make(cell))) return;
        }
    }

    // 기둥 옆(2칸 안)에 쓰러진 기둥 토막
    private static void FallenNear(Room room, Vector3Int pillar)
    {
        for (int dy = -2; dy <= 2; dy++)
            for (int dx = -3; dx <= 2; dx++)
                if ((dx != 0 || dy != 0) && TryPlace(room, Fallen(pillar + new Vector3Int(dx, dy, 0)))) return;
    }

    private static Vector3Int Center(RectInt b) => new(b.xMin + b.width / 2, b.yMin + b.height / 2, 0);

    // ================================================================ 방 테마 (일반 방)

    private static readonly (string name, int weight)[] Themes =
        { ("colonnade", 25), ("statue plaza", 20), ("sanctum", 15), ("fallen temple", 20), ("rubble", 20) };

    private static string DecorateNormal(Room room)
    {
        string theme = Themes[Pick(room.random, Themes.Select(t => t.weight).ToArray())].name;
        switch (theme)
        {
            case "colonnade": Colonnade(room); break;
            case "statue plaza": StatuePlaza(room); break;
            case "sanctum": Sanctum(room); break;
            case "fallen temple": FallenTemple(room); break;
            default: RubbleOnly(room); break;
        }
        return theme;
    }

    // 열주 회랑: 긴 변 양쪽에 3칸 간격 좌우 대칭 기둥, 1~2개는 부러진 기둥 + 옆에 쓰러진 토막
    private static void Colonnade(Room room)
    {
        RectInt b = room.bounds;
        bool vertical = b.height >= b.width;
        int from = vertical ? b.yMin + 2 : b.xMin + 2;
        int to = vertical ? b.yMax - 3 : b.xMax - 3;
        int count = (to - from) / 3 + 1;
        int start = from + (to - from - 3 * (count - 1)) / 2;

        var placed = new List<Vector3Int>();
        for (int i = 0; i < count; i++)
        {
            int along = start + i * 3;
            Vector3Int a = vertical ? new Vector3Int(b.xMin + 2, along, 0) : new Vector3Int(along, b.yMin + 2, 0);
            Vector3Int c = vertical ? new Vector3Int(b.xMax - 3, along, 0) : new Vector3Int(along, b.yMax - 3, 0);
            if (TryPlace(room, Concat(Pillar(a, false), Pillar(c, false)))) placed.AddRange(new[] { a, c });
        }

        int broken = Math.Min(placed.Count, 1 + room.random.Next(2));
        foreach (Vector3Int pillar in placed.OrderBy(_ => room.random.Next()).Take(broken))
        {
            room.preset.props.SetTile(pillar, RuinBlock(Sheet.Ruins, 1, 1));
            room.preset.overlays.SetTile(pillar + Vector3Int.up, Ruin(Sheet.Ruins, 1, 0));
            FallenNear(room, pillar);
        }
    }

    // 석상 광장: 가운데 룬 원(2x2), 둘레 3칸 거리에 반파 석상 2~3개 (Golem1·Golem3 번갈아)
    private static void StatuePlaza(Room room)
    {
        Vector3Int circle = Center(room.bounds) + new Vector3Int(-1, -1, 0);
        TryPlace(room, RuneCircle(circle));
        var spots = new List<Vector3Int>
        {
            circle + new Vector3Int(-3, 0, 0), circle + new Vector3Int(4, 0, 0),
            circle + new Vector3Int(0, 4, 0), circle + new Vector3Int(1, -4, 0),
        }.OrderBy(_ => room.random.Next()).ToList();
        int want = 2 + room.random.Next(2), placed = 0;
        foreach (Vector3Int spot in spots)
            if (placed < want && TryPlace(room, Statue(spot, placed % 2 == 0))) placed++;
    }

    // 성소: 북쪽 띠에 빈 골렘 거치대 2개(대칭), 가운데 꺼진 제단, 거치대→제단 룬 수로 (막히면 수로만 뺀다)
    private static void Sanctum(Room room)
    {
        RectInt b = room.bounds;
        var left = new Vector3Int(b.xMin + 2, b.yMax - 3, 0);
        var right = new Vector3Int(b.xMax - 4, b.yMax - 3, 0);
        if (!TryPlace(room, Concat(Wide2x2(Sheet.Sanctum, 0, left), Wide2x2(Sheet.Sanctum, 0, right)))) return;
        Vector3Int altar = Center(b) + new Vector3Int(-1, -1, 0);
        if (!TryPlace(room, Wide2x2(Sheet.Sanctum, 2, altar))) return;
        TryPlace(room, Channel(left.x + 1, left.y - 1, altar.y, altar.x - 1, true));
        TryPlace(room, Channel(right.x, right.y - 1, altar.y, altar.x + 2, false));
    }

    // 수로: (x, top)에서 (x, row)까지 내려간 뒤 제단 옆 칸 toX까지 가로로
    private static Piece[] Channel(int x, int top, int row, int toX, bool toRight)
    {
        var pieces = new List<Piece>();
        for (int y = top; y > row; y--) pieces.Add(new Piece(Layer.Ground, new Vector3Int(x, y, 0), Ruin(Sheet.Sanctum, 1, 2)));
        pieces.Add(new Piece(Layer.Ground, new Vector3Int(x, row, 0), Ruin(Sheet.Sanctum, toRight ? 2 : 5, 2)));
        int step = toRight ? 1 : -1;
        for (int cx = x + step; toRight ? cx <= toX : cx >= toX; cx += step)
            pieces.Add(new Piece(Layer.Ground, new Vector3Int(cx, row, 0), Ruin(Sheet.Sanctum, 0, 2)));
        return pieces.ToArray();
    }

    // 무너진 신전: 구석 두 곳에 돌 몰딩 ㄱ자 벽, 안쪽에 돌무더기, 바깥에 부러진 기둥
    private static void FallenTemple(Room room)
    {
        RectInt b = room.bounds;
        var corners = new[]
        {
            (new Vector3Int(b.xMin + 2, b.yMax - 3, 0), 1, -1, 3),  // 왼쪽 위: 오른쪽+아래 모서리
            (new Vector3Int(b.xMax - 3, b.yMax - 3, 0), -1, -1, 4), // 오른쪽 위: 아래+왼쪽
            (new Vector3Int(b.xMin + 2, b.yMin + 2, 0), 1, 1, 2),   // 왼쪽 아래: 위+오른쪽
            (new Vector3Int(b.xMax - 3, b.yMin + 2, 0), -1, 1, 5),  // 오른쪽 아래: 왼쪽+위
        }.OrderBy(_ => room.random.Next()).ToList();

        int built = 0;
        foreach (var (a, sx, sy, corner) in corners)
        {
            if (built == 2) break;
            Piece[] molding =
            {
                new(Layer.Block, a, RuinBlock(Sheet.Details, corner, 0)),
                new(Layer.Block, a + new Vector3Int(sx, 0, 0), RuinBlock(Sheet.Details, 0, 0)),
                new(Layer.Block, a + new Vector3Int(sx * 2, 0, 0), RuinBlock(Sheet.Details, sx > 0 ? 7 : 6, 0)),
                new(Layer.Block, a + new Vector3Int(0, sy, 0), RuinBlock(Sheet.Details, 1, 0)),
                new(Layer.Block, a + new Vector3Int(0, sy * 2, 0), RuinBlock(Sheet.Details, 1, 0)),
            };
            if (!TryPlace(room, molding)) continue;
            built++;
            TryPlace(room, Rubble(room, a + new Vector3Int(sx, sy, 0)));
            TryPlace(room, Pillar(a + new Vector3Int(sx * 3, sy * 3, 0), true));
        }
    }

    // 잔해: 돌무더기 2~3개 + 부러진 기둥 1개
    private static void RubbleOnly(Room room)
    {
        int rubble = 2 + room.random.Next(2);
        for (int i = 0; i < rubble; i++) PlaceAnywhere(room, cell => Rubble(room, cell));
        PlaceAnywhere(room, cell => Pillar(cell, true));
    }

    // ================================================================ 안쪽 엄폐 (8-2 C, 일반 전투 방)

    public const int CoverTarget = 3;
    private const int TallSpacing = 3;
    private static readonly List<(string room, string theme, int cover)> CoverLog = new();

    // 가장자리 2칸 띠(벽 + 바닥 2칸) 안쪽
    public static RectInt InnerArea(RectInt b) => new(b.xMin + 3, b.yMin + 3, b.width - 6, b.height - 6);

    public static bool IsTall(TileBase tile) => tile is PropTile prop && prop.blocksVision;

    private static List<Vector3Int> TallCells(Room room)
    {
        var cells = new List<Vector3Int>();
        foreach (Vector2Int position in room.bounds.allPositionsWithin)
            if (IsTall(room.preset.props.GetTile((Vector3Int)position))) cells.Add((Vector3Int)position);
        return cells;
    }

    // 안쪽 엄폐가 3개보다 적으면 안쪽에 기둥을 더 놓는다(30%는 부러진 기둥). 자리가 없으면 놓지 않는다
    private static int AddInnerCover(Room room)
    {
        RectInt inner = InnerArea(room.bounds);
        List<Vector3Int> tall = TallCells(room);
        int cover = tall.Count(c => inner.Contains((Vector2Int)c));
        var spots = new List<Vector3Int>();
        foreach (Vector2Int position in inner.allPositionsWithin) spots.Add((Vector3Int)position);
        foreach (Vector3Int spot in spots.OrderBy(_ => room.random.Next()).ToList())
        {
            if (cover >= CoverTarget) break;
            if (tall.Any(t => Mathf.Max(Mathf.Abs(t.x - spot.x), Mathf.Abs(t.y - spot.y)) < TallSpacing)) continue;
            if (!TryPlace(room, Pillar(spot, room.random.NextDouble() < BrokenPillarChance))) continue;
            tall.Add(spot);
            cover++;
        }
        return cover;
    }

    // 시작 방: 테마 없이, 가장자리에 기둥 2개만 대칭
    private static string DecorateStart(Room room)
    {
        RectInt b = room.bounds;
        if (!TryPlace(room, Concat(Pillar(new Vector3Int(b.xMin + 2, b.yMax - 3, 0), false), Pillar(new Vector3Int(b.xMax - 3, b.yMax - 3, 0), false))))
            TryPlace(room, Concat(Pillar(new Vector3Int(b.xMin + 2, b.yMin + 2, 0), false), Pillar(new Vector3Int(b.xMax - 3, b.yMin + 2, 0), false)));
        return "start";
    }

    // 보스 방 가운데 11x10 (석문·석상 줄 아래). 보스 방이 아니면 빈 사각형
    private static RectInt BossCenter(Room room) =>
        room.preset.data.roomType != RoomType.Boss ? new RectInt()
            : new RectInt(room.bounds.xMin + 2, room.bounds.yMin + 1, room.bounds.width - 4, room.bounds.height - 4);

    // 룬 원 2x2는 홀수 가로(15칸) 가운데에 칸 단위로 맞지 않아 6~7번 칸에 놓고 그림만 오른쪽으로 반 칸 옮긴다 (처마와 같은 방식, 9-1a)
    public static readonly Matrix4x4 RuneOffset = Matrix4x4.Translate(new Vector3(0.5f, 0f, 0f));

    // 보스 방 (4개 공통, 9-3): 북벽 가운데에 벽 일체형 석문 + 계단 줄 양옆(가운데 ±3) 석상, 가운데 룬 원, 양옆 띠에 기둥 3개씩. 가운데 11x10 비움
    private static string DecorateBoss(Room room)
    {
        RectInt b = room.bounds;
        foreach (Vector2Int position in BossCenter(room).allPositionsWithin)
            room.reserved.Add((Vector3Int)position);

        Vector3Int c = Center(b);
        PlaceGate(room, c.x);
        // 석상은 대체 자리 없이 계단 줄에 꼭 놓는다. 문 주변 예약에서 빼고, 옮겨 온 장식이 있으면 비운다
        foreach ((int dx, bool golem1) in new[] { (-3, true), (3, false) })
        {
            var cell = new Vector3Int(c.x + dx, b.yMax - 2, 0);
            ClearForStatue(room, cell);
            if (!TryPlace(room, IntactStatue(cell, golem1)))
                Debug.LogError($"GolemFloorBuilder: {room.preset.name} statue at {cell} could not be placed");
        }
        Vector3Int rune = c + new Vector3Int(-1, -1, 0);
        if (TryPlace(room, RuneCircle(rune)))
            foreach (Vector3Int cell in new[] { rune, rune + Vector3Int.right, rune + Vector3Int.up, rune + new Vector3Int(1, 1, 0) })
                room.preset.groundDecor.SetTile(new TileChangeData
                {
                    position = cell,
                    tile = room.preset.groundDecor.GetTile(cell),
                    color = Color.white,
                    transform = RuneOffset,
                }, true);

        foreach (int x in new[] { b.xMin + 1, b.xMax - 2 })
        {
            int broken = room.random.Next(3);
            for (int i = 0; i < 3; i++)
                TryPlace(room, Pillar(new Vector3Int(x, b.yMin + 2 + i * 4, 0), i == broken));
        }
        return "boss";
    }

    // 석상 자리 비우기: 예약 해제, 아래 칸(막힘·바닥 장식·벽)과 위 칸(Overlays) 장식 제거. 아래 칸 Overlays가 다른 조각의 윗부분이면 그 조각도 지운다
    private static void ClearForStatue(Room room, Vector3Int cell)
    {
        RoomPreset preset = room.preset;
        room.reserved.Remove(cell);
        if (preset.overlays.HasTile(cell)) preset.props.SetTile(cell + Vector3Int.down, null);
        preset.overlays.SetTile(cell, null);
        preset.overlays.SetTile(cell + Vector3Int.up, null);
        preset.props.SetTile(cell, null);
        preset.walls.SetTile(cell, null);
        preset.groundDecor.SetTile(cell, null);
    }

    // 벽 일체형 석문 3x3 (8-1), 처음에는 닫힌 그림(석문 시트 A, 8-3). 방 밖 칸은 맵에 칠해지지 않으므로 처마(행 0)는 북벽 줄 WallOverlays에 두고 그림만 위로 1칸 옮긴다.
    // 문 몸체(행 1)는 북벽 줄 Walls(원래 북벽 대신), 계단(행 2)은 바닥 첫 줄 GroundDecor(걸을 수 있음)
    public static readonly Matrix4x4 GateEaveOffset = Matrix4x4.Translate(Vector3.up);

    private static void PlaceGate(Room room, int centerX)
    {
        RoomPreset preset = room.preset;
        int wallRow = room.bounds.yMax - 1;
        for (int k = 0; k < 3; k++)
        {
            int x = centerX - 1 + k;
            var eave = new Vector3Int(x, wallRow, 0);
            var stairs = new Vector3Int(x, wallRow - 1, 0);
            preset.wallOverlays.SetTile(new TileChangeData
            {
                position = eave,
                tile = Ruin(Sheet.Gate, k, 0),
                color = Color.white,
                transform = GateEaveOffset,
            }, true);
            preset.walls.SetTile(eave, Ruin(Sheet.Gate, k, 1));
            preset.props.SetTile(stairs, null);
            preset.walls.SetTile(stairs, null);
            preset.groundDecor.SetTile(stairs, Ruin(Sheet.Gate, k, 2));
            room.reserved.Add(stairs);
        }
    }

    // ================================================================ 공통 바닥 장식 (GroundDecor, 한 칸에 하나)

    private const double SnowChance = 0.4, CrackChance = 0.04, DebrisChance = 0.5;

    private static void OldGroundDecor(Room room)
    {
        RectInt b = room.bounds;
        // 파편: 서 있는 조각 옆 칸의 50%
        foreach (Vector3Int piece in room.standing.Distinct().ToList())
            foreach (Vector3Int direction in EnemyController.CardinalDirections)
                if (room.random.NextDouble() < DebrisChance)
                    TrySetGround(room, piece + direction, Ruin(Sheet.Details, room.random.Next(8), 1));

        // 눈: 북벽 바로 밑 칸의 40%
        for (int x = b.xMin + 1; x < b.xMax - 1; x++)
            if (room.random.NextDouble() < SnowChance)
            {
                int kind = room.random.Next(4);
                Tile snow = kind < 2 ? Ruin(Sheet.Ruins, 2 + kind, 3) : Ruin(Sheet.Details, kind - 2, 2);
                TrySetGround(room, new Vector3Int(x, b.yMax - 2, 0), snow);
            }

        // 금: 바닥의 4%
        foreach (Vector2Int position in b.allPositionsWithin)
            if (room.random.NextDouble() < CrackChance)
            {
                int kind = room.random.Next(4);
                Tile crack = kind < 2 ? Ruin(Sheet.Ruins, 2 + kind, 4) : Ruin(Sheet.Details, 2 + kind, 2);
                TrySetGround(room, (Vector3Int)position, crack);
            }
    }

    // 골렘 2차 5-2: 넓은 바닥에 흩뿌리지 않고 벽 밑·구석·조각 주변에 무리 짓는다 (아래 세 규칙은 기존 장식 뒤에 더한다)
    public const double WallSideChance = 0.25, NearPieceCrackChance = 0.2;
    public const int CornerClusterMin = 2, CornerClusterMax = 3, NearPieceRadius = 2;

    private static void CommonGroundDecor(Room room)
    {
        OldGroundDecor(room);
        WallSideAndCornerDecor(room);
        NearPieceCracks(room);
    }

    private static void TrySetGround(Room room, Vector3Int cell, Tile tile)
    {
        if (room.bounds.Contains((Vector2Int)cell) && OpenFloor(room, cell) && !room.preset.groundDecor.HasTile(cell))
            room.preset.groundDecor.SetTile(cell, tile);
    }

    // ================================================================ 칸 판정

    private static bool OpenFloor(Room room, Vector3Int cell) =>
        room.preset.floor.HasTile(cell) && !room.preset.walls.HasTile(cell) && !room.preset.props.HasTile(cell);

    private static Tile SnowOrDebris(Room room)
    {
        if (room.random.NextDouble() < 0.5) return Ruin(Sheet.Details, room.random.Next(8), 1);
        int kind = room.random.Next(4);
        return kind < 2 ? Ruin(Sheet.Ruins, 2 + kind, 3) : Ruin(Sheet.Details, kind - 2, 2);
    }

    private static Tile Crack(Room room)
    {
        int kind = room.random.Next(4);
        return kind < 2 ? Ruin(Sheet.Ruins, 2 + kind, 4) : Ruin(Sheet.Details, 2 + kind, 2);
    }

    // 1. 옆벽·아래벽 바로 안쪽 줄의 25%에 눈 또는 파편 (북벽 밑 눈은 기존 규칙) / 2. 네 구석 2x2 중 2~3칸에 눈·파편 무리
    private static void WallSideAndCornerDecor(Room room)
    {
        RectInt b = room.bounds;
        for (int y = b.yMin + 1; y < b.yMax - 1; y++)
            foreach (int x in new[] { b.xMin + 1, b.xMax - 2 })
                if (room.random.NextDouble() < WallSideChance) TrySetGround(room, new Vector3Int(x, y, 0), SnowOrDebris(room));
        for (int x = b.xMin + 2; x < b.xMax - 2; x++)
            if (room.random.NextDouble() < WallSideChance) TrySetGround(room, new Vector3Int(x, b.yMin + 1, 0), SnowOrDebris(room));

        foreach (var (x, y, sx, sy) in new[] { (b.xMin + 1, b.yMin + 1, 1, 1), (b.xMax - 2, b.yMin + 1, -1, 1),
                     (b.xMin + 1, b.yMax - 2, 1, -1), (b.xMax - 2, b.yMax - 2, -1, -1) })
        {
            var corner = new List<Vector3Int>
            {
                new(x, y, 0), new(x + sx, y, 0), new(x, y + sy, 0), new(x + sx, y + sy, 0),
            };
            int want = room.random.Next(CornerClusterMin, CornerClusterMax + 1);
            foreach (Vector3Int cell in corner.OrderBy(_ => room.random.Next()).Take(want).ToList())
                TrySetGround(room, cell, SnowOrDebris(room));
        }
    }

    // 3. 서 있는 조각(기둥·석상·잔해) 주변 2칸 안 바닥의 20%에 금. 보스 방 가운데 비움 구역은 빼서 낙석 예고가 잘 보이게 한다
    private static void NearPieceCracks(Room room)
    {
        RectInt center = BossCenter(room);
        var near = new HashSet<Vector3Int>();
        foreach (Vector3Int piece in room.standing.Distinct())
            for (int dy = -NearPieceRadius; dy <= NearPieceRadius; dy++)
                for (int dx = -NearPieceRadius; dx <= NearPieceRadius; dx++)
                    near.Add(piece + new Vector3Int(dx, dy, 0));
        foreach (Vector3Int cell in near.OrderBy(c => c.y).ThenBy(c => c.x))
            if (!center.Contains((Vector2Int)cell) && room.random.NextDouble() < NearPieceCrackChance)
                TrySetGround(room, cell, Crack(room));
    }

    private static bool Walkable(RoomPreset preset, Vector3Int cell) =>
        preset.SourceBounds.Contains((Vector2Int)cell) && preset.floor.HasTile(cell) && !preset.walls.HasTile(cell) &&
        !PropRules.BlocksMovement(preset.props.GetTile(cell));

    private static int Manhattan(Vector3Int a, Vector3Int b) => Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y);

    private static int Pick(System.Random random, int[] weights)
    {
        int roll = random.Next(weights.Sum());
        for (int i = 0; i < weights.Length; i++)
        {
            if (roll < weights[i]) return i;
            roll -= weights[i];
        }
        return 0;
    }

    private static int StableHash(string text)
    {
        unchecked
        {
            int hash = 17;
            foreach (char c in text) hash = hash * 31 + c;
            return hash;
        }
    }

    // ================================================================ 씬 (없을 때만)

    private static void BuildScene()
    {
        if (!AssetDatabase.CopyAsset(SourceScene, ScenePath)) throw new Exception("Could not copy " + SourceScene);
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        // 씬을 연 다음에 경로로 불러서 넣는다 (먼저 불러 둔 참조는 씬을 열 때 끊어질 수 있다)
        DungeonBuilder builder = UnityEngine.Object.FindAnyObjectByType<DungeonBuilder>();
        Set(builder, ("generator", AssetDatabase.LoadAssetAtPath<GridPathGenerator>(GeneratorPath)),
            ("tileSet", AssetDatabase.LoadAssetAtPath<DungeonTileSet>(TileSetPath)));

        // 드래곤 칸 = 골렘 (Golem3 두 번 = Golem3 : Golem1 : Golem4 : Golem5 = 2 : 1 : 1 : 1, 골렘 2차 4절)
        EnemyController golem2 = LoadEnemy("Golem2"), golem3 = LoadEnemy("Golem3"), golem5 = LoadEnemy("Golem5");
        EntitySpawner spawner = UnityEngine.Object.FindAnyObjectByType<EntitySpawner>();
        var spawnerSo = new SerializedObject(spawner);
        SetList(spawnerSo.FindProperty("lizardPrefabs"), new EnemyController[0]);
        SetList(spawnerSo.FindProperty("dragonPrefabs"), new[] { golem3, golem3, LoadEnemy("Golem1"), LoadEnemy("Golem4"), golem5 });
        spawnerSo.FindProperty("dragonBossPrefab").objectReferenceValue = golem2;
        spawnerSo.ApplyModifiedPropertiesWithoutUndo();

        // 보스 처치 포털 = 4층 사막 계단 (1층의 2층 통로를 바꿔 쓴다. 이름·목적지는 WireGateSequence가 맞춘다)
        DungeonEntityPlacer placer = UnityEngine.Object.FindAnyObjectByType<DungeonEntityPlacer>();
        var placerSo = new SerializedObject(placer);
        placerSo.FindProperty("faction").enumValueIndex = (int)EnemyFaction.Dragon;
        SerializedProperty roomFactions = placerSo.FindProperty("roomFactions");
        roomFactions.arraySize = 1;
        roomFactions.GetArrayElementAtIndex(0).enumValueIndex = (int)EnemyFaction.Dragon;
        placerSo.FindProperty("minPackSize").intValue = 2;
        placerSo.FindProperty("maxPackSize").intValue = 3;
        placerSo.FindProperty("spreadSpacing").intValue = 3; // 방이 12~14칸이라 4 → 3
        placerSo.FindProperty("spawnBoss").boolValue = true;
        placerSo.FindProperty("bossEscortCount").intValue = 2;
        placerSo.ApplyModifiedPropertiesWithoutUndo();

        // 1층의 고블린 보스 출구(2층 계단 + 고블린 보스 처치 기록)는 쓰지 않는다
        DemoBossExits exits = placer.GetComponent<DemoBossExits>();
        if (exits != null) UnityEngine.Object.DestroyImmediate(exits);

        foreach (Abyss.UI.MapNameDisplay display in UnityEngine.Object.FindObjectsByType<Abyss.UI.MapNameDisplay>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            Set(display, ("mapName", DisplayName));

        // 차가운 빛
        foreach (UnityEngine.Rendering.Universal.Light2D light in UnityEngine.Object.FindObjectsByType<UnityEngine.Rendering.Universal.Light2D>(FindObjectsSortMode.None))
            if (light.lightType == UnityEngine.Rendering.Universal.Light2D.LightType.Global)
                light.color = new Color(0.82f, 0.9f, 1f);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private sealed class GateArt
    {
        public TileBase[] closed, halfOpen, open, runeOff, runeOn;
        public Sprite[] crystal, runeCore;
    }

    // 연출에 쓰는 타일·스프라이트. 방에 안 쓰는 반쯤 열림·열림·켜진 룬 원 타일도 여기서 만들어 남긴다
    private static GateArt GateSequenceArt()
    {
        TileBase[] Grid3(Sheet sheet, int firstColumn) =>
            Enumerable.Range(0, 9).Select(i => (TileBase)Ruin(sheet, firstColumn + i % 3, i / 3)).ToArray();
        return new GateArt
        {
            closed = Grid3(Sheet.Gate, 0),
            halfOpen = Grid3(Sheet.Gate, 3),
            open = Grid3(Sheet.Walls, 0),
            runeOff = new TileBase[] { Ruin(Sheet.Ruins, 0, 3), Ruin(Sheet.Ruins, 1, 3), Ruin(Sheet.Ruins, 0, 4), Ruin(Sheet.Ruins, 1, 4) },
            runeOn = new TileBase[] { Ruin(Sheet.Gate, 6, 0), Ruin(Sheet.Gate, 7, 0), Ruin(Sheet.Gate, 6, 1), Ruin(Sheet.Gate, 7, 1) },
            crystal = Enumerable.Range(0, 4).Select(c => RuinSprite(Sheet.Gate, c, 3)).ToArray(),
            runeCore = Enumerable.Range(4, 4).Select(c => RuinSprite(Sheet.Ruins, c, 4)).ToArray(),
        };
    }

    // ================================================================ 보스 처치 석문 연출 (8-3, 씬 연결)

    public const string NextFloorScene = "DungeonFloor04_Desert";
    public const string NextFloorPortalName = "Portal_ToFloor4_AfterGolem";
    public const string StairsOpenedMessage = "The stairs to Floor 4 are open.";

    private static void ReplaceOldMessage(SerializedProperty message, string oldDefault)
    {
        if (message.stringValue == oldDefault) message.stringValue = StairsOpenedMessage;
    }

    // 골렘 씬에 연출을 연결한다. 여러 번 실행해도 같다 (Inspector에서 고친 시간·문구는 덮어쓰지 않는다)
    private static void WireGateSequence(GateArt art)
    {
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        DungeonBuilder builder = UnityEngine.Object.FindAnyObjectByType<DungeonBuilder>();
        EnsureWallOverlays(builder);
        DungeonEntityPlacer placer = UnityEngine.Object.FindAnyObjectByType<DungeonEntityPlacer>();
        var placerSo = new SerializedObject(placer);
        var portal = placerSo.FindProperty("nextFloorPortal").objectReferenceValue as ScenePortal;
        if (portal == null) throw new Exception("Golem scene: DungeonEntityPlacer has no nextFloorPortal");
        // 석문 앞 계단 칸 포탈은 4층 사막으로 간다 (2층 → 4층이 쓰던 값과 같음)
        portal.name = NextFloorPortalName;
        Set(portal, ("targetScene", NextFloorScene), ("targetSpawnId", ""));
        PortalOpenedRelay relay = portal.GetComponent<PortalOpenedRelay>();
        if (relay == null) relay = portal.gameObject.AddComponent<PortalOpenedRelay>();
        // 알림은 석문이 열린 뒤 GolemGateSequence가 띄운다 (빈 문구면 StatusNotifications가 표시하지 않음)
        placerSo.FindProperty("portalOpenedMessage").stringValue = "";
        placerSo.ApplyModifiedPropertiesWithoutUndo();

        GolemGateSequence sequence = UnityEngine.Object.FindAnyObjectByType<GolemGateSequence>(FindObjectsInactive.Include);
        if (sequence == null) sequence = new GameObject("GolemGateSequence").AddComponent<GolemGateSequence>();
        // 수정은 유닛 아래(Characters -10), 룬핵은 바닥 장식 바로 위(World 11) (설계 7-2)
        SpriteRenderer crystal = EffectChild(sequence.transform, "GateCrystal", CrystalSortingLayer, CrystalSortingOrder, art.crystal[0]);
        SpriteRenderer core = EffectChild(sequence.transform, "RuneCore", RuneCoreSortingLayer, RuneCoreSortingOrder, art.runeCore[0]);

        var so = new SerializedObject(sequence);
        so.FindProperty("dungeonBuilder").objectReferenceValue = builder;
        so.FindProperty("portal").objectReferenceValue = relay;
        SetList(so.FindProperty("closedGate"), art.closed);
        SetList(so.FindProperty("halfOpenGate"), art.halfOpen);
        SetList(so.FindProperty("openGate"), art.open);
        SetList(so.FindProperty("runeOff"), art.runeOff);
        SetList(so.FindProperty("runeOn"), art.runeOn);
        so.FindProperty("crystal").objectReferenceValue = crystal;
        SetList(so.FindProperty("crystalFrames"), art.crystal);
        so.FindProperty("runeCore").objectReferenceValue = core;
        SetList(so.FindProperty("runeCoreFrames"), art.runeCore);
        // 옛 기본 문구(마을 포탈)만 새 문장으로 바꾼다. Inspector에서 고친 다른 문장은 그대로 둔다
        ReplaceOldMessage(so.FindProperty("openedMessage"), "The sealed gate opens. A portal back to Town awaits.");
        ReplaceOldMessage(so.FindProperty("noGateMessage"), "A portal back to Town has opened.");
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static void PointPortalToFloor4(ScenePortal portal)
    {
        portal.name = "Portal_ToFloor4_AfterGolem";
        Set(portal, ("targetScene", DesertFloorBuilder.SceneName), ("targetSpawnId", ""));
    }

    // 3층 씬을 빌드 목록에 넣는다 (없으면 2층 계단에서 씬을 불러올 수 없다). 4층 앞에 둔다
    private static void AddSceneToBuild()
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.Any(s => s.path == ScenePath)) return;
        int at = scenes.FindIndex(s => s.path == DesertFloorBuilder.ScenePath);
        scenes.Insert(at < 0 ? scenes.Count : at, new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    // ================================================================ 보스 분노 석상 깨어남 (골렘 2차 3-2, 씬 연결)

    private const string FloatingTextPrefab = "Assets/Prefabs/FloatingText.prefab";
    private const string StatueDustEffect = "Assets/Prefabs/Effects/Skills/Weapon/ArcherRainDustFX.prefab";

    private sealed class StatueArt
    {
        public TileBase[] blocks;
        public TileBase emptyPedestal;
        public Sprite glow;
    }

    private static StatueArt StatueAwakenArt() => new()
    {
        blocks = new TileBase[] { IntactBlock(0), IntactBlock(1) },
        emptyPedestal = IntactBlock(2),
        glow = IntactSprite(2, 0),
    };

    // GolemGateSequence 옆에 GolemStatueAwaken을 두고 링크·타일·골렘을 맞춘다. 여러 번 실행해도 같다.
    // 연출 그림·이펙트는 비어 있을 때만 넣는다 (Inspector에서 고친 시간·색·문구·이펙트는 덮어쓰지 않는다)
    private static void WireStatueAwaken(StatueArt art)
    {
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        GolemStatueAwaken awaken = UnityEngine.Object.FindAnyObjectByType<GolemStatueAwaken>(FindObjectsInactive.Include);
        if (awaken == null)
        {
            GolemGateSequence gate = UnityEngine.Object.FindAnyObjectByType<GolemGateSequence>(FindObjectsInactive.Include);
            awaken = new GameObject("GolemStatueAwaken").AddComponent<GolemStatueAwaken>();
            if (gate != null) awaken.transform.SetParent(gate.transform.parent, false);
        }

        var so = new SerializedObject(awaken);
        so.FindProperty("dungeonBuilder").objectReferenceValue = UnityEngine.Object.FindAnyObjectByType<DungeonBuilder>();
        so.FindProperty("entitySpawner").objectReferenceValue = UnityEngine.Object.FindAnyObjectByType<EntitySpawner>();
        SetList(so.FindProperty("statueBlocks"), art.blocks);
        SetList(so.FindProperty("golemPrefabs"), new[] { LoadEnemy("Golem1"), LoadEnemy("Golem3") });
        so.FindProperty("emptyPedestal").objectReferenceValue = art.emptyPedestal;
        SetIfEmpty(so.FindProperty("glowSprite"), art.glow);
        SetIfEmpty(so.FindProperty("alertPopup"), AssetDatabase.LoadAssetAtPath<GameObject>(FloatingTextPrefab).GetComponent<FloatingText>());
        SetIfEmpty(so.FindProperty("dustEffect"), AssetDatabase.LoadAssetAtPath<GameObject>(StatueDustEffect));
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static void SetIfEmpty(SerializedProperty property, UnityEngine.Object value)
    {
        if (property.objectReferenceValue == null) property.objectReferenceValue = value;
    }

    // 벽 위 장식 층(석문 처마·벽 횃불). 1층 씬을 복사해 와서 없던 층을 기본 구조대로 만든다 (8-1, GM8-2 A).
    // 순서와 값은 팀원 도구 Dungeon/Editor/WallOverlaysEditorTools.cs SetupScene·EnsureLayer와 같다
    // (그 클래스는 internal이라 다른 어셈블리에서 부를 수 없다): Grid 찾기 → 층 확보 → DungeonBuilder 연결.
    // Material·Tile Anchor·Chunk Size는 같은 씬의 Walls 타일맵과 같게 맞춘다.
    private static void EnsureWallOverlays(DungeonBuilder builder)
    {
        Transform grid = builder.Floor != null ? builder.Floor.transform.parent :
                         builder.Walls != null ? builder.Walls.transform.parent : null;
        if (grid == null) throw new Exception("Golem scene: no Grid above Floor/Walls");

        Transform child = grid.Find("WallOverlays");
        GameObject go;
        if (child == null)
        {
            go = new GameObject("WallOverlays", typeof(Tilemap), typeof(TilemapRenderer));
            go.transform.SetParent(grid, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
        }
        else go = child.gameObject;

        Tilemap map = go.GetComponent<Tilemap>();
        TilemapRenderer renderer = go.GetComponent<TilemapRenderer>();
        renderer.sortingLayerName = "World";
        renderer.sortingOrder = 30; // WallOverlaysEditorTools: Walls/Props = World 20, player = Characters 0
        renderer.mode = TilemapRenderer.Mode.Chunk;
        renderer.detectChunkCullingBounds = TilemapRenderer.DetectChunkCullingBounds.Auto;

        Tilemap walls = builder.Walls;
        TilemapRenderer wallRenderer = walls.GetComponent<TilemapRenderer>();
        map.tileAnchor = walls.tileAnchor;
        renderer.sharedMaterial = wallRenderer.sharedMaterial;
        renderer.chunkSize = wallRenderer.chunkSize;

        Set(builder, ("wallOverlays", map));
    }

    public const string CrystalSortingLayer = "Characters", RuneCoreSortingLayer = "World";
    public const int CrystalSortingOrder = -10, RuneCoreSortingOrder = 11;

    // 수정·룬핵 그림 (꺼 둔 SpriteRenderer). 정렬 층·순서는 매 빌드 다시 맞춘다
    private static SpriteRenderer EffectChild(Transform parent, string name, string sortingLayer, int sortingOrder, Sprite sprite)
    {
        Transform child = parent.Find(name);
        if (child == null)
        {
            child = new GameObject(name).transform;
            child.SetParent(parent, false);
        }
        SpriteRenderer renderer = child.GetComponent<SpriteRenderer>();
        if (renderer == null) renderer = child.gameObject.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.enabled = false;
        renderer.sortingLayerName = sortingLayer;
        renderer.sortingOrder = sortingOrder;
        return renderer;
    }

    // ================================================================ 도우미

    private static EnemyController LoadEnemy(string name) =>
        AssetDatabase.LoadAssetAtPath<GameObject>(GolemFolder + "/" + name + ".prefab").GetComponent<EnemyController>();

    private static T LoadOrCopy<T>(string from, string to) where T : UnityEngine.Object
    {
        CopyKeepGuid(from, to);
        return AssetDatabase.LoadAssetAtPath<T>(to);
    }

    // 처음에는 복사하고, 이미 있으면 내용만 덮어써서 GUID(.meta)를 그대로 둔다
    private static void CopyKeepGuid(string from, string to)
    {
        if (!File.Exists(to))
        {
            if (!AssetDatabase.CopyAsset(from, to)) throw new Exception("Could not copy " + from + " to " + to);
            return;
        }
        File.Copy(from, to, true);
        AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        UnityEngine.Object main = AssetDatabase.LoadMainAssetAtPath(to);
        string name = Path.GetFileNameWithoutExtension(to);
        if (main != null && main.name != name)
        {
            main.name = name;
            EditorUtility.SetDirty(main);
        }
    }

    private static void Set(UnityEngine.Object target, params (string field, object value)[] values)
    {
        if (target == null) return;
        var so = new SerializedObject(target);
        foreach (var (field, value) in values)
        {
            SerializedProperty p = so.FindProperty(field);
            if (p == null) { Debug.LogWarning($"{target.name}: no field '{field}'"); continue; }
            switch (value)
            {
                case string s: p.stringValue = s; break;
                case int i: p.intValue = i; break;
                default: p.objectReferenceValue = value as UnityEngine.Object; break;
            }
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetList<T>(SerializedProperty list, IList<T> values) where T : UnityEngine.Object
    {
        list.arraySize = values.Count;
        for (int i = 0; i < values.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    }

    // 보호 파일 전체 내용의 해시 (.meta 포함)
    public static string ProtectedHash()
    {
        var files = new List<string>();
        foreach (string path in Protected)
        {
            if (Directory.Exists(path)) files.AddRange(Directory.GetFiles(path, "*", SearchOption.AllDirectories));
            else if (File.Exists(path)) files.Add(path);
        }
        files.Sort(StringComparer.Ordinal);
        using var md5 = MD5.Create();
        using var stream = new MemoryStream();
        foreach (string file in files)
        {
            byte[] name = System.Text.Encoding.UTF8.GetBytes(file.Replace('\\', '/'));
            stream.Write(name, 0, name.Length);
            byte[] bytes = File.ReadAllBytes(file);
            stream.Write(bytes, 0, bytes.Length);
        }
        return BitConverter.ToString(md5.ComputeHash(stream.ToArray()));
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
