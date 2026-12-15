using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Abyss;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using Object = UnityEngine.Object;

// 3층 골렘 층 맵 (_ai_work/design_golem_map.md 7-7). GolemFloorBuilder가 만든 결과물을 읽기만 한다.
public class GolemFloorTests
{
    private static readonly Vector2Int[] Directions = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };
    private const string Floor1ScenePath = "Assets/Scenes/Dungeons Floor/DungeonFloor01_Goblins.unity";

    private static List<RoomPreset> Rooms(string libraryPath)
    {
        var library = AssetDatabase.LoadAssetAtPath<RoomPresetLibrary>(libraryPath);
        Assert.IsNotNull(library, libraryPath);
        SerializedProperty list = new SerializedObject(library).FindProperty("roomPrefabs");
        var rooms = new List<RoomPreset>();
        for (int i = 0; i < list.arraySize; i++) rooms.Add(list.GetArrayElementAtIndex(i).objectReferenceValue as RoomPreset);
        return rooms;
    }

    private static RoomPreset Source(RoomPreset golem) =>
        Rooms(GolemFloorBuilder.SourceLibraryPath).Single(r => "GL3_" + r.name == golem.name);

    private static int DoorMask(RoomPreset room) =>
        (room.data.doorUp ? 1 : 0) | (room.data.doorDown ? 2 : 0) | (room.data.doorLeft ? 4 : 0) | (room.data.doorRight ? 8 : 0);

    private static IEnumerable<(Tilemap map, Vector3Int cell, TileBase tile)> Tiles(RoomPreset room)
    {
        foreach (Tilemap tilemap in room.GetComponentsInChildren<Tilemap>(true))
            foreach (Vector3Int cell in tilemap.cellBounds.allPositionsWithin)
            {
                TileBase tile = tilemap.GetTile(cell);
                if (tile != null) yield return (tilemap, cell, tile);
            }
    }

    private static string Ruin(GolemFloorBuilder.Sheet sheet, int column, int row) => GolemFloorBuilder.CellName(sheet, column, row);
    private static string Ice(int index) => "Tiles_Desert_Ice_" + index;

    // 옆문·남문 옆 칸 (설계 7-1): 복도 모서리 타일 또는 전환 타일
    private static bool IsDoorSideTile(TileBase tile) =>
        tile.name == Ice(GolemFloorBuilder.CorridorFaceLeft) || tile.name == Ice(GolemFloorBuilder.CorridorFaceRight) ||
        tile.name.StartsWith(GolemFloorBuilder.SheetName(GolemFloorBuilder.Sheet.DoorTransitions) + "_");

    // 1. 방 106개, 2층과 같은 방 종류·문 조합 구성
    [Test]
    public void Library_HasSameRoomsAsFloor2()
    {
        List<RoomPreset> golem = Rooms(GolemFloorBuilder.LibraryPath);
        List<RoomPreset> source = Rooms(GolemFloorBuilder.SourceLibraryPath);
        Assert.AreEqual(106, golem.Count);
        Assert.IsTrue(golem.All(r => r != null && AssetDatabase.GetAssetPath(r).StartsWith(GolemFloorBuilder.RoomFolder + "/GL3_")));
        Assert.AreEqual(golem.Count, golem.Distinct().Count(), "no duplicates");
        CollectionAssert.AreEqual(source.Select(r => (r.data.roomType, DoorMask(r))).OrderBy(k => k.ToString()),
            golem.Select(r => (r.data.roomType, DoorMask(r))).OrderBy(k => k.ToString()));
        Assert.IsTrue(golem.All(r => AssetDatabase.GetAssetPath(r.data).StartsWith(GolemFloorBuilder.RoomDataFolder)), "own room data");
    }

    // 2. 크기는 원본 + 4 (보스 방은 + (5, 4) = 15x14, 9-1a), 문 칸은 원본 문 칸에서 각 변 방향으로 2칸 (보스 방은 9-1a·9-2 규칙)
    [Test]
    public void Rooms_AreWidenedByTwo()
    {
        var problems = new List<string>();
        foreach (RoomPreset room in Rooms(GolemFloorBuilder.LibraryPath))
        {
            RoomPreset source = Source(room);
            bool boss = room.data.roomType == RoomType.Boss;
            Vector2Int growth = boss ? new Vector2Int(5, 4) : new Vector2Int(4, 4);
            if (room.data.roomSize != source.data.roomSize + growth) problems.Add(room.name + " size " + room.data.roomSize);
            foreach (Vector2Int direction in Directions)
            {
                bool has = source.TryGetDoorCell(direction, out Vector3Int before);
                if (has != room.TryGetDoorCell(direction, out Vector3Int after)) { problems.Add(room.name + " door " + direction); continue; }
                if (!has) continue;
                Vector3Int expected = before + (Vector3Int)direction * GolemFloorBuilder.Grow;
                if (boss) expected = GolemFloorBuilder.BossDoorCell(room.SourceBounds, direction, expected);
                if (after != expected) problems.Add($"{room.name} door {direction} {after}, expected {expected}");
            }
        }
        List<RoomPreset> bosses = Rooms(GolemFloorBuilder.LibraryPath).Where(r => r.data.roomType == RoomType.Boss).ToList();
        Assert.AreEqual(4, bosses.Count);
        Assert.IsTrue(bosses.All(r => r.data.roomSize == new Vector2Int(15, 14) && r.SourceBounds.xMin == -7), "boss rooms 15x14, origin -7");
        Assert.AreEqual(17, GolemFloorBuilder.CellSize);
        Assert.IsEmpty(problems, string.Join("\n", problems.Take(20)));
    }

    // 3. 2층 그림(시트 A)·보라 물·박스·통이 남지 않는다 (레일·수레·건물은 시트 A 그림이라 같이 걸린다)
    [Test]
    public void Rooms_HaveNoFloor2Art()
    {
        var problems = new List<string>();
        foreach (RoomPreset room in Rooms(GolemFloorBuilder.LibraryPath))
            foreach (var (map, cell, tile) in Tiles(room))
            {
                Sprite sprite = tile is Tile t ? t.sprite : null;
                bool sheetA = sprite != null && AssetDatabase.GetAssetPath(sprite.texture) == GolemFloorBuilder.SheetA;
                bool water = tile.name.Contains("Water_Purple");
                bool boxOrBarrel = tile is PropTile && (tile.name.Contains("Box") || tile.name.Contains("Barrel"));
                if (sheetA || water || boxOrBarrel || tile.name.StartsWith("NarrowPillar")) problems.Add($"{room.name}/{map.name} {cell}: {tile.name}");
            }
        Assert.IsEmpty(problems, string.Join("\n", problems.Take(20)));
    }

    // 4. 둘레 벽 줄은 전부 A 석벽 (문 칸은 비어 있음, 보스 방 북벽의 닫힌 석문 몸체는 석문 시트)
    [Test]
    public void RoomEdges_AreTempleWalls()
    {
        var problems = new List<string>();
        foreach (RoomPreset room in Rooms(GolemFloorBuilder.LibraryPath))
        {
            RectInt b = room.SourceBounds;
            var doors = new HashSet<Vector3Int>();
            foreach (Vector2Int direction in Directions)
                if (room.TryGetDoorCell(direction, out Vector3Int door)) doors.Add(door);
            foreach (Vector2Int position in b.allPositionsWithin)
            {
                var cell = (Vector3Int)position;
                bool edge = cell.x == b.xMin || cell.x == b.xMax - 1 || cell.y == b.yMin || cell.y == b.yMax - 1;
                if (!edge) continue;
                TileBase wall = room.walls.GetTile(cell);
                if (doors.Contains(cell)) { if (wall != null) problems.Add($"{room.name} door {cell} blocked"); }
                else if (wall == null || !(wall.name.StartsWith("GolemWalls_A_Temple_") || wall.name.StartsWith("GolemGate_") || IsDoorSideTile(wall)))
                    problems.Add($"{room.name} {cell}: {(wall ? wall.name : "none")}");
            }
        }
        Assert.IsEmpty(problems, string.Join("\n", problems.Take(20)));
    }

    // 설계 7-1. 투명한 둘레 벽(옆·남·모서리) 칸마다 아래 GroundDecor에 단색 채움(GolemIceTiles wall.blank), 다른 칸에는 없음
    [Test]
    public void RingWalls_HaveFillUnderSeeThroughCells()
    {
        var problems = new List<string>();
        var tileSet = new SerializedObject(AssetDatabase.LoadAssetAtPath<DungeonTileSet>(GolemFloorBuilder.TileSetPath));
        Assert.AreEqual(Ice(GolemFloorBuilder.WallFillIceIndex), tileSet.FindProperty("wall.blank").objectReferenceValue.name, "fill = corridor blank");
        int filled = 0;
        foreach (RoomPreset room in Rooms(GolemFloorBuilder.LibraryPath))
        {
            RectInt b = room.SourceBounds;
            foreach (var (map, cell, tile) in Tiles(room))
            {
                if (map != room.groundDecor || tile.name != Ice(GolemFloorBuilder.WallFillIceIndex)) continue;
                bool ring = cell.x == b.xMin || cell.x == b.xMax - 1 || cell.y == b.yMin || cell.y == b.yMax - 1;
                if (!ring || !GolemFloorBuilder.IsSeeThroughRingWall(room.walls.GetTile(cell))) problems.Add($"{room.name} extra fill {cell}");
            }
            foreach (Vector2Int position in b.allPositionsWithin)
            {
                var cell = (Vector3Int)position;
                if (!GolemFloorBuilder.IsSeeThroughRingWall(room.walls.GetTile(cell))) continue;
                TileBase under = room.groundDecor.GetTile(cell);
                if (under == null || under.name != Ice(GolemFloorBuilder.WallFillIceIndex)) problems.Add($"{room.name} {cell}: {room.walls.GetTile(cell).name} over {(under ? under.name : "nothing")}");
                else filled++;
            }
        }
        Assert.Greater(filled, 0);
        Assert.IsEmpty(problems, string.Join("\n", problems.Take(20)));
    }

    // 설계 7-1 문 옆 칸: 옆문 위 = 복도 모서리(오른쪽 문 273, 왼쪽 문 274), 옆문 아래·남문 양옆 = 전환 타일 0~3, 북문 양옆 = (5,1)·(4,1)
    [Test]
    public void DoorSides_JoinTheCorridorWalls()
    {
        string T(int k) => Ruin(GolemFloorBuilder.Sheet.DoorTransitions, k, 0);
        var expected = new Dictionary<Vector2Int, (Vector3Int offset, string name)[]>
        {
            { Vector2Int.right, new[] { (Vector3Int.up, Ice(GolemFloorBuilder.CorridorFaceLeft)), (Vector3Int.down, T(0)) } },
            { Vector2Int.left, new[] { (Vector3Int.up, Ice(GolemFloorBuilder.CorridorFaceRight)), (Vector3Int.down, T(1)) } },
            { Vector2Int.down, new[] { (Vector3Int.left, T(2)), (Vector3Int.right, T(3)) } },
            { Vector2Int.up, new[] { (Vector3Int.left, Ruin(GolemFloorBuilder.Sheet.Walls, 5, 1)), (Vector3Int.right, Ruin(GolemFloorBuilder.Sheet.Walls, 4, 1)) } },
        };
        var problems = new List<string>();
        var seen = new HashSet<Vector2Int>();
        foreach (RoomPreset room in Rooms(GolemFloorBuilder.LibraryPath))
            foreach (Vector2Int direction in Directions)
            {
                if (!room.TryGetDoorCell(direction, out Vector3Int door)) continue;
                seen.Add(direction);
                foreach ((Vector3Int offset, string name) in expected[direction])
                {
                    TileBase wall = room.walls.GetTile(door + offset);
                    // 보스 방 북벽은 석문이 덮을 수 있다 (석문 테스트가 따로 본다)
                    if (direction == Vector2Int.up && wall != null && wall.name.StartsWith("GolemGate_")) continue;
                    if (wall == null || wall.name != name) problems.Add($"{room.name} door {direction} {door + offset}: {(wall ? wall.name : "none")} (want {name})");
                }
            }
        Assert.AreEqual(4, seen.Count, "rooms have doors on all four sides");
        Assert.IsEmpty(problems, string.Join("\n", problems.Take(20)));

        // 전환 그림 4칸: 32x32, 가져오기 설정은 다른 골렘 시트와 같음
        string path = GolemFloorBuilder.SheetPath(GolemFloorBuilder.Sheet.DoorTransitions);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        Assert.AreEqual(FilterMode.Point, importer.filterMode);
        Assert.AreEqual(32f, importer.spritePixelsPerUnit);
        Assert.AreEqual(TextureImporterCompression.Uncompressed, importer.textureCompression);
        CollectionAssert.AreEquivalent(Enumerable.Range(0, 4).Select(T),
            AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().Select(s => s.name));
    }

    // 5. 모든 방이 검증을 통과한다 (골렘 층은 9x9 기준 없음)
    [Test]
    public void Rooms_AreValid()
    {
        var problems = new List<string>();
        foreach (RoomPreset room in Rooms(GolemFloorBuilder.LibraryPath))
            if (!RoomPresetValidator.ValidatePreset(room, out string reason)) problems.Add(room.name + ": " + reason);
        Assert.IsEmpty(problems, problems.Count + " problems\n" + string.Join("\n", problems));
    }

    // 6. 시드 100개 생성이 모두 성공 (Easy). 생성 시간은 2층 원본 생성기와 함께 출력
    [Test]
    public void Generator_Succeeds100Seeds()
    {
        var source = AssetDatabase.LoadAssetAtPath<GridPathGenerator>(GolemFloorBuilder.GeneratorPath);
        Assert.IsNotNull(source);
        var settings = new SerializedObject(source);
        Assert.AreEqual(AssetDatabase.LoadAssetAtPath<RoomPresetLibrary>(GolemFloorBuilder.LibraryPath),
            settings.FindProperty("roomLibrary").objectReferenceValue);
        Assert.AreEqual(GolemFloorBuilder.CellSize, settings.FindProperty("cellSize").intValue);

        var failures = new List<string>();
        double golemSeconds = Run100(source, (seed, map) =>
        {
            if (map == null || !map.PresetRooms.Any()) failures.Add(seed + ": empty");
            else if (map.PresetRooms.Count() != map.Rooms.Count) failures.Add(seed + ": a room without a preset");
            else if (map.PresetRooms.Any(p => !AssetDatabase.GetAssetPath(p.Preset).StartsWith(GolemFloorBuilder.RoomFolder)))
                failures.Add(seed + ": non-golem room");
        }, failures);
        double sourceSeconds = Run100(AssetDatabase.LoadAssetAtPath<GridPathGenerator>(GolemFloorBuilder.SourceGeneratorPath), (_, _) => { }, new List<string>());
        TestContext.WriteLine($"100 seeds: golem {golemSeconds:F2}s, floor 2 source {sourceSeconds:F2}s");
        UnityEngine.Debug.Log($"GolemFloorTests: 100 seeds: golem {golemSeconds:F2}s, floor 2 source {sourceSeconds:F2}s");
        Assert.IsEmpty(failures, string.Join("\n", failures.Take(10)));
    }

    private static double Run100(GridPathGenerator asset, Action<int, DungeonMap> check, List<string> failures)
    {
        GridPathGenerator generator = Object.Instantiate(asset);
        var watch = Stopwatch.StartNew();
        try
        {
            for (int seed = 0; seed < 100; seed++)
            {
                try { check(seed, generator.Generate(seed, DungeonDifficulty.Easy)); }
                catch (Exception error) { failures.Add(seed + ": " + error.Message); }
            }
        }
        finally { Object.DestroyImmediate(generator); }
        return watch.Elapsed.TotalSeconds;
    }

    // 7. 1x2·2x2 조각: 아래 칸은 Props(막힘), 위 칸은 Overlays. 바닥 장식은 빈 바닥 칸에만 (한 칸에 하나)
    [Test]
    public void TallPieces_AreSplitPropsAndOverlays()
    {
        var problems = new List<string>();
        int tops = 0;
        foreach (RoomPreset room in Rooms(GolemFloorBuilder.LibraryPath))
        {
            foreach (var (map, cell, tile) in Tiles(room))
            {
                if (map == room.overlays)
                {
                    string below = TallBottomName(tile.name);
                    if (below == null) { problems.Add($"{room.name} overlay {cell}: {tile.name}"); continue; }
                    tops++;
                    TileBase bottom = room.props.GetTile(cell + Vector3Int.down);
                    if (!(bottom is PropTile prop) || bottom.name != below + "_Block" || !prop.blocksMovement)
                        problems.Add($"{room.name} {cell}: {tile.name} over {(bottom ? bottom.name : "nothing")}");
                }
                if (map == room.groundDecor && tile.name != Ice(GolemFloorBuilder.WallFillIceIndex) &&
                    (!room.floor.HasTile(cell) || room.walls.HasTile(cell) || room.props.HasTile(cell)))
                    problems.Add($"{room.name} ground decor {cell} not on open floor");
                if (map == room.opaqueProps) problems.Add($"{room.name} opaque prop {cell}");
            }
        }
        Assert.Greater(tops, 0);
        Assert.IsEmpty(problems, string.Join("\n", problems.Take(20)));
    }

    // 위 칸 그림 이름 → 아래 칸 그림 이름 (기둥·석상·거치대·제단)
    private static string TallBottomName(string top)
    {
        foreach (var (sheet, columns) in new[]
                 {
                     (GolemFloorBuilder.Sheet.Ruins, new[] { 0, 1, 2, 3 }),
                     (GolemFloorBuilder.Sheet.Sanctum, new[] { 0, 1, 2, 3 }),
                 })
            foreach (int column in columns)
                if (top == Ruin(sheet, column, 0)) return Ruin(sheet, column, 1);
        for (int column = 0; column < 2; column++)   // 보스 방 온전한 석상 (골렘 2차 3-2)
            if (top == GolemFloorBuilder.IntactCellName(column, 0)) return GolemFloorBuilder.IntactCellName(column, 1);
        return null;
    }

    // 8. 씬 설정 (드래곤 칸 = 골렘, 무리 간격 3)
    [Test]
    public void Scene_IsWiredForGolems()
    {
        Scene scene = EditorSceneManager.OpenScene(GolemFloorBuilder.ScenePath, OpenSceneMode.Additive);
        try
        {
            T Find<T>() where T : Component =>
                scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).Single();

            var golem3 = AssetDatabase.LoadAssetAtPath<GameObject>(GolemFloorBuilder.GolemFolder + "/Golem3.prefab");
            var golem5 = AssetDatabase.LoadAssetAtPath<GameObject>(GolemFloorBuilder.GolemFolder + "/Golem5.prefab");
            var golem2 = AssetDatabase.LoadAssetAtPath<GameObject>(GolemFloorBuilder.GolemFolder + "/Golem2.prefab");

            var golem1 = AssetDatabase.LoadAssetAtPath<GameObject>(GolemFloorBuilder.GolemFolder + "/Golem1.prefab");
            var golem4 = AssetDatabase.LoadAssetAtPath<GameObject>(GolemFloorBuilder.GolemFolder + "/Golem4.prefab");

            // Core cs:377 재조정: Golem1 : Golem3 : Golem4 : Golem5 = 2 : 3 : 2 : 3 (전 골렘 2차 4절 3·1·4·5 = 2:1:1:1)
            var spawner = new SerializedObject(Find<EntitySpawner>());
            SerializedProperty dragons = spawner.FindProperty("dragonPrefabs");
            var dragonList = Enumerable.Range(0, dragons.arraySize)
                .Select(i => (dragons.GetArrayElementAtIndex(i).objectReferenceValue as Component)?.gameObject).ToArray();
            CollectionAssert.AreEqual(new[] { golem1, golem1, golem3, golem3, golem3, golem4, golem4, golem5, golem5, golem5 }, dragonList);
            Assert.AreEqual(golem2, (spawner.FindProperty("dragonBossPrefab").objectReferenceValue as Component)?.gameObject);
            Assert.AreEqual(0, spawner.FindProperty("lizardPrefabs").arraySize);

            var placer = new SerializedObject(Find<DungeonEntityPlacer>());
            Assert.AreEqual((int)EnemyFaction.Dragon, placer.FindProperty("faction").enumValueIndex);
            Assert.AreEqual(1, placer.FindProperty("roomFactions").arraySize);
            Assert.AreEqual((int)EnemyFaction.Dragon, placer.FindProperty("roomFactions").GetArrayElementAtIndex(0).enumValueIndex);
            Assert.AreEqual(2, placer.FindProperty("minPackSize").intValue);
            Assert.AreEqual(3, placer.FindProperty("maxPackSize").intValue);
            Assert.AreEqual(3, placer.FindProperty("spreadSpacing").intValue);
            Assert.IsTrue(placer.FindProperty("spawnBoss").boolValue);
            Assert.AreEqual(2, placer.FindProperty("bossEscortCount").intValue);

            // 층 연결 1-3: 석문 계단 포탈 하나 = 4층 사막행 (씬에서는 꺼 두고, 마을 포탈은 없음)
            var portalObject = placer.FindProperty("nextFloorPortal").objectReferenceValue as Component;
            var portal = new SerializedObject(portalObject);
            Assert.AreEqual(GolemFloorBuilder.NextFloorScene, portal.FindProperty("targetScene").stringValue);
            Assert.AreEqual("", portal.FindProperty("targetSpawnId").stringValue);
            Assert.AreEqual(GolemFloorBuilder.NextFloorPortalName, portalObject.name);
            Assert.IsFalse(portalObject.gameObject.activeSelf, "portal is off until the boss falls");
            Assert.IsFalse(scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<ScenePortal>(true))
                .Any(p => new SerializedObject(p).FindProperty("targetScene").stringValue == "Town"), "no Town portal on the golem floor");
            Assert.IsFalse(scene.GetRootGameObjects().Any(root => root.GetComponentsInChildren<DemoBossExits>(true).Length > 0),
                "no goblin boss exits (no floor-2 stairs, no goblin boss cleared mark)");

            // 8-3. 보스 처치 석문 연출: 포탈에 PortalOpenedRelay, 알림은 연출이 띄우므로 placer 문구는 비움
            Assert.AreEqual("", placer.FindProperty("portalOpenedMessage").stringValue);
            var relay = (placer.FindProperty("nextFloorPortal").objectReferenceValue as Component).GetComponent<PortalOpenedRelay>();
            Assert.IsNotNull(relay, "PortalOpenedRelay on the portal");
            var sequence = new SerializedObject(Find<GolemGateSequence>());
            Assert.AreEqual(GolemFloorBuilder.StairsOpenedMessage, sequence.FindProperty("openedMessage").stringValue);
            Assert.AreEqual(GolemFloorBuilder.StairsOpenedMessage, sequence.FindProperty("noGateMessage").stringValue);
            Assert.AreEqual(Find<DungeonBuilder>(), sequence.FindProperty("dungeonBuilder").objectReferenceValue);
            Assert.AreEqual(relay, sequence.FindProperty("portal").objectReferenceValue);
            foreach (var (field, size) in new[] { ("closedGate", 9), ("halfOpenGate", 9), ("openGate", 9), ("runeOff", 4), ("runeOn", 4), ("crystalFrames", 4), ("runeCoreFrames", 4) })
            {
                SerializedProperty list = sequence.FindProperty(field);
                Assert.AreEqual(size, list.arraySize, field);
                for (int i = 0; i < size; i++) Assert.IsNotNull(list.GetArrayElementAtIndex(i).objectReferenceValue, field + "[" + i + "]");
            }
            Assert.AreEqual(Ruin(GolemFloorBuilder.Sheet.Gate, 1, 1), sequence.FindProperty("closedGate").GetArrayElementAtIndex(4).objectReferenceValue.name);
            Assert.AreEqual(Ruin(GolemFloorBuilder.Sheet.Walls, 1, 1), sequence.FindProperty("openGate").GetArrayElementAtIndex(4).objectReferenceValue.name);
            Assert.AreEqual(Ruin(GolemFloorBuilder.Sheet.Ruins, 0, 4), sequence.FindProperty("runeOff").GetArrayElementAtIndex(2).objectReferenceValue.name);
            Assert.IsNotNull(sequence.FindProperty("crystal").objectReferenceValue);
            Assert.IsNotNull(sequence.FindProperty("runeCore").objectReferenceValue);
            // 설계 7-2: 수정은 유닛 아래(Characters -10), 룬핵은 바닥 장식 바로 위(World 11)
            var crystal = (SpriteRenderer)sequence.FindProperty("crystal").objectReferenceValue;
            var runeCore = (SpriteRenderer)sequence.FindProperty("runeCore").objectReferenceValue;
            Assert.AreEqual(("Characters", -10), (crystal.sortingLayerName, crystal.sortingOrder), "crystal under units");
            Assert.AreEqual(("World", 11), (runeCore.sortingLayerName, runeCore.sortingOrder), "rune core over ground decor");

            // 골렘 2차 3-2. 석상 깨어남: 링크, 석상 아래 칸 타일(Golem1형·Golem3형) → Golem1·Golem3, 빈 받침, 연출 그림
            var awaken = new SerializedObject(Find<GolemStatueAwaken>());
            Assert.AreEqual(Find<DungeonBuilder>(), awaken.FindProperty("dungeonBuilder").objectReferenceValue);
            Assert.AreEqual(Find<EntitySpawner>(), awaken.FindProperty("entitySpawner").objectReferenceValue);
            SerializedProperty blocks = awaken.FindProperty("statueBlocks"), golems = awaken.FindProperty("golemPrefabs");
            Assert.AreEqual(2, blocks.arraySize);
            Assert.AreEqual(2, golems.arraySize);
            for (int k = 0; k < 2; k++)
                Assert.AreEqual(GolemFloorBuilder.IntactCellName(k, 1) + "_Block", blocks.GetArrayElementAtIndex(k).objectReferenceValue.name);
            Assert.AreEqual(golem1, (golems.GetArrayElementAtIndex(0).objectReferenceValue as Component).gameObject);
            Assert.AreEqual(golem3, (golems.GetArrayElementAtIndex(1).objectReferenceValue as Component).gameObject);
            Assert.AreEqual(GolemFloorBuilder.IntactCellName(2, 1) + "_Block", awaken.FindProperty("emptyPedestal").objectReferenceValue.name);
            foreach (string field in new[] { "glowSprite", "alertPopup", "dustEffect" })
                Assert.IsNotNull(awaken.FindProperty(field).objectReferenceValue, field);
            Assert.AreEqual(1.6f, awaken.FindProperty("alertHeight").floatValue, 0.001f, "\"!!\" just above the statue head (floor link 1-4)");

            // 8-1 / GM8-2 A. WallOverlays 층: Floor·Walls와 같은 Grid 아래, World 30, Chunk, Auto, Walls와 같은 Material·Anchor·Chunk Size
            DungeonBuilder dungeon = Find<DungeonBuilder>();
            Tilemap overlays = dungeon.WallOverlays;
            Assert.IsNotNull(overlays, "DungeonBuilder.wallOverlays");
            Assert.AreEqual("WallOverlays", overlays.name);
            Assert.AreEqual(dungeon.Walls.transform.parent, overlays.transform.parent);
            Assert.AreEqual(Vector3.zero, overlays.transform.localPosition);
            Assert.AreEqual(Vector3.one, overlays.transform.localScale);
            CollectionAssert.AreEquivalent(new[] { typeof(Transform), typeof(Tilemap), typeof(TilemapRenderer) },
                overlays.GetComponents<Component>().Select(c => c.GetType()));
            var overlayRenderer = overlays.GetComponent<TilemapRenderer>();
            var wallRenderer = dungeon.Walls.GetComponent<TilemapRenderer>();
            Assert.AreEqual("World", overlayRenderer.sortingLayerName);
            Assert.AreEqual(30, overlayRenderer.sortingOrder);
            Assert.AreEqual(TilemapRenderer.Mode.Chunk, overlayRenderer.mode);
            Assert.AreEqual(TilemapRenderer.DetectChunkCullingBounds.Auto, overlayRenderer.detectChunkCullingBounds);
            Assert.AreEqual(wallRenderer.sharedMaterial, overlayRenderer.sharedMaterial);
            Assert.AreEqual(wallRenderer.chunkSize, overlayRenderer.chunkSize);
            Assert.AreEqual(dungeon.Walls.tileAnchor, overlays.tileAnchor);

            var builder = new SerializedObject(Find<DungeonBuilder>());
            Assert.AreEqual(AssetDatabase.LoadAssetAtPath<GridPathGenerator>(GolemFloorBuilder.GeneratorPath),
                builder.FindProperty("generator").objectReferenceValue);
            Assert.AreEqual(AssetDatabase.LoadAssetAtPath<DungeonTileSet>(GolemFloorBuilder.TileSetPath),
                builder.FindProperty("tileSet").objectReferenceValue);
        }
        finally { EditorSceneManager.CloseScene(scene, true); }
    }

    // 9. 2층 원본·사막·1층이 골렘 층을 가리키지 않고 원래 값 그대로 (전체 내용 해시 비교는 빌더 로그에 남는다)
    [Test]
    public void OtherFloors_AreUntouched()
    {
        Assert.IsTrue(Rooms(GolemFloorBuilder.SourceLibraryPath).All(r =>
            AssetDatabase.GetAssetPath(r).StartsWith("Assets/Prefabs/Dungeon/RoomPrefabs/SkeletonRoom/") &&
            !AssetDatabase.GetAssetPath(r.data).StartsWith(GolemFloorBuilder.DataFolder) &&
            r.walls.GetTilesBlock(r.walls.cellBounds).All(t => t == null || !t.name.StartsWith("GolemWalls"))));
        var shell = new SerializedObject(AssetDatabase.LoadAssetAtPath<GridPathGenerator>(GolemFloorBuilder.SourceGeneratorPath));
        Assert.AreEqual(12, shell.FindProperty("cellSize").intValue);
        Assert.AreEqual(AssetDatabase.LoadAssetAtPath<RoomPresetLibrary>(GolemFloorBuilder.SourceLibraryPath), shell.FindProperty("roomLibrary").objectReferenceValue);
        var tileSet = AssetDatabase.LoadAssetAtPath<DungeonTileSet>(GolemFloorBuilder.SourceTileSetPath);
        Assert.AreEqual(GolemFloorBuilder.SheetA, AssetDatabase.GetAssetPath(((Tile)tileSet.Floor).sprite.texture));

        Assert.IsTrue(Rooms("Assets/Data/DungeonFloors/Goblins/GoblinRoomLibrary.asset").All(r => AssetDatabase.GetAssetPath(r).StartsWith("Assets/Prefabs/Dungeon/RoomPrefabs/GoblinFloor/")));
        Assert.IsTrue(Rooms("Assets/Data/DungeonFloors/Desert/DesertRoomLibrary.asset").All(r => AssetDatabase.GetAssetPath(r).StartsWith("Assets/Prefabs/Dungeon/RoomPrefabs/DesertFloor/")));
    }

    // 층 연결 1-1·1-2 (_ai_work/design_floor_link.md): 2층 계단 → 골렘 층, Build Settings에서 골렘 씬이 사막 바로 앞.
    // 사막 빌더를 다시 돌려 2층이 사막을 가리키게 되면 여기서 걸린다 → AbyssRPG > Link Floors를 다시 실행한다
    [Test]
    public void FloorLink_Floor2ToGolemsToDesert()
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        int golem = scenes.FindIndex(s => s.path == GolemFloorBuilder.ScenePath);
        int desert = scenes.FindIndex(s => s.path == GolemFloorLink.DesertScenePath);
        Assert.GreaterOrEqual(golem, 0, "golem scene in Build Settings");
        Assert.IsTrue(scenes[golem].enabled);
        Assert.AreEqual(golem + 1, desert, "golem scene right before the desert scene");

        string floor2 = System.IO.File.ReadAllText(GolemFloorLink.Floor2ScenePath);
        StringAssert.Contains("nextFloorScene: " + GolemFloorBuilder.SceneName + "\n", floor2);
        StringAssert.Contains("openedMessage: " + GolemFloorLink.Floor2StairsMessage + "\n", floor2);
        StringAssert.Contains("portalOpenedMessage: " + GolemFloorLink.Floor2PortalMessage + "\n", floor2);
        StringAssert.DoesNotContain("DungeonFloor04_Desert", floor2);
    }

    // 층 연결 1-5: 맵 목록에 골렘 층(이름 = 씬 MapNameDisplay, 얼음 발소리, 배경음악 있음), 번역표(ko·ru)에 연결·골렘 문장
    [Test]
    public void FloorLink_MapCatalogAndTranslations()
    {
        var catalog = new SerializedObject(AssetDatabase.LoadAssetAtPath<MapCatalog>("Assets/GameData/MapCatalog.asset"));
        SerializedProperty entries = catalog.FindProperty("entries");
        SerializedProperty entry = Enumerable.Range(0, entries.arraySize).Select(entries.GetArrayElementAtIndex)
            .SingleOrDefault(e => e.FindPropertyRelative("sceneName").stringValue == GolemFloorBuilder.SceneName);
        Assert.IsNotNull(entry, "MapCatalog entry for the golem floor");
        Assert.AreEqual(GolemFloorBuilder.DisplayName, entry.FindPropertyRelative("displayName").stringValue);
        Assert.AreEqual((int)MapCatalog.Ground.Ice, entry.FindPropertyRelative("ground").enumValueIndex);
        Assert.IsNotNull(entry.FindPropertyRelative("music").objectReferenceValue, "golem floor BGM (태훈 cs:340)");
        Assert.IsNotNull(entry.FindPropertyRelative("icon").objectReferenceValue);

        string[] sentences =
        {
            GolemFloorBuilder.DisplayName, GolemFloorBuilder.StairsOpenedMessage, "The statues awaken!",
            GolemFloorLink.Floor2StairsMessage, GolemFloorLink.Floor2PortalMessage,
        };
        foreach (string table in new[] { "Assets/Localization/Korean/ko_ui.txt", "Assets/Localization/Russian/ru_ui.txt" })
        {
            var keys = new HashSet<string>(System.IO.File.ReadAllLines(table).Where(line => line.Contains('\t')).Select(line => line.Split('\t')[0]));
            foreach (string sentence in sentences) Assert.IsTrue(keys.Contains(sentence), table + ": " + sentence);
        }
    }

    // 1~3층 보스 처치 뒤에는 다음 층 계단과 마을 포탈이 함께 열린다 (보스 퀘스트를 깨고 마을로 돌아가 보고할 수 있어야 한다).
    //  - 1·2층 DemoBossExits, 3층 GolemGateSequence의 townPortalPrefab이 Prefabs/World/Portal.prefab에 연결되어 있다.
    //    (cs:344의 "4층에서만 마을로" 결정은 되돌림. Core의 ABYSS_BossExitInstaller가 이 칸을 채운다.)
    //  - 보스 처치 알림은 "The stairs to Floor N are open." 한 모양이고, 번역표의 숫자 틀 한 줄로 번역된다.
    [Test]
    public void FloorLink_BossFloorsReturnToTown()
    {
        const string portalPrefabGuid = "407c703bd34b1bb4085f2c38cb822c3a";   // Assets/Prefabs/World/Portal.prefab
        foreach (string scene in new[] { Floor1ScenePath, GolemFloorLink.Floor2ScenePath, GolemFloorBuilder.ScenePath })
        {
            string[] lines = System.IO.File.ReadAllLines(scene).Where(line => line.Contains("townPortalPrefab:")).ToArray();
            Assert.AreEqual(1, lines.Length, scene + ": one boss exit with a town portal slot");
            StringAssert.Contains("guid: " + portalPrefabGuid, lines[0], scene + ": town portal must be linked");
        }

        StringAssert.Contains("  portalOpenedMessage: The stairs to Floor 2 are open.\n", System.IO.File.ReadAllText(Floor1ScenePath));
        StringAssert.Contains("  portalOpenedMessage: " + GolemFloorLink.Floor2PortalMessage + "\n", System.IO.File.ReadAllText(GolemFloorLink.Floor2ScenePath));
        Assert.AreEqual("The stairs to Floor 3 are open.", GolemFloorLink.Floor2PortalMessage);
        Assert.AreEqual("The stairs to Floor 4 are open.", GolemFloorBuilder.StairsOpenedMessage);

        GameLanguage before = GameSettings.Language;
        var settings = Resources.Load<LocalizationSettings>(LocalizationSettings.ResourcePath);
        try
        {
            var expected = new Dictionary<GameLanguage, string>
            {
                { GameLanguage.Korean, "{0}층으로 가는 계단이 열렸어요." },
                { GameLanguage.Russian, "Лестница на {0}-й этаж открыта." },
            };
            foreach (var pair in expected)
            {
                GameSettings.Language = pair.Key;   // 메모리에서만 (저장 안 함)
                Localization.Load(settings);        // 번역 캐시도 비운다
                for (int floor = 2; floor <= 5; floor++)
                    Assert.AreEqual(string.Format(pair.Value, floor), Localization.Translate($"The stairs to Floor {floor} are open."), $"{pair.Key} floor {floor}");
            }
        }
        finally
        {
            GameSettings.Language = before;
            Localization.Load(settings);
        }
    }

    // 통로 타일셋: 모든 칸이 얼음 아래 절반 그림이거나 유적 기둥
    [Test]
    public void TileSet_UsesIceOrRuinArt()
    {
        var set = AssetDatabase.LoadAssetAtPath<DungeonTileSet>(GolemFloorBuilder.TileSetPath);
        Assert.IsNotNull(set);
        int count = 0;
        SerializedProperty it = new SerializedObject(set).GetIterator();
        while (it.Next(true))
        {
            if (it.propertyType != SerializedPropertyType.ObjectReference || !(it.objectReferenceValue is Tile tile)) continue;
            count++;
            bool ice = GolemFloorBuilder.IceIndex(tile.sprite) >= 167;
            bool ruin = AssetDatabase.GetAssetPath(tile).StartsWith(GolemFloorBuilder.RuinTileFolder);
            Assert.IsTrue(ice || ruin, it.propertyPath + ": " + tile.name);
        }
        Assert.Greater(count, 0);
    }

    // 8-1·9-3. 보스 방 4개 모두: 북벽 가운데 닫힌 석문 9칸(처마는 북벽 줄 WallOverlays + 1칸 위 Transform, 몸체는 Walls, 계단은 GroundDecor·걸을 수 있음),
    // 계단 줄 가운데 ±3에 석상 2개(왼쪽 Golem1 = 유적 2열, 오른쪽 Golem3 = 3열), 가운데 룬 원(반 칸 오른쪽 Transform). 모두 가운데 세로줄 기준 좌우 대칭
    [Test]
    public void BossGate_SitsInNorthWall()
    {
        var problems = new List<string>();
        int gates = 0;
        foreach (RoomPreset room in Rooms(GolemFloorBuilder.LibraryPath).Where(r => r.data.roomType == RoomType.Boss))
        {
            RectInt b = room.SourceBounds;
            int wallRow = b.yMax - 1, centerX = b.xMin + b.width / 2;
            if (centerX - b.xMin != b.xMax - 1 - centerX) problems.Add($"{room.name} not symmetric: width {b.width}");
            for (int k = 0; k < 3; k++)
            {
                var eave = new Vector3Int(centerX - 1 + k, wallRow, 0);
                var stairs = eave + Vector3Int.down;
                if (room.wallOverlays.GetTile(eave)?.name != Ruin(GolemFloorBuilder.Sheet.Gate, k, 0)) problems.Add($"{room.name} eave {eave}");
                if (room.wallOverlays.GetTransformMatrix(eave) != GolemFloorBuilder.GateEaveOffset) problems.Add($"{room.name} eave {eave} transform {room.wallOverlays.GetTransformMatrix(eave).GetColumn(3)}");
                if (room.walls.GetTile(eave)?.name != Ruin(GolemFloorBuilder.Sheet.Gate, k, 1)) problems.Add($"{room.name} body {eave}");
                if (room.groundDecor.GetTile(stairs)?.name != Ruin(GolemFloorBuilder.Sheet.Gate, k, 2)) problems.Add($"{room.name} stairs {stairs}");
                if (!room.floor.HasTile(stairs) || room.walls.HasTile(stairs) || room.props.HasTile(stairs)) problems.Add($"{room.name} stairs {stairs} not walkable");
            }
            // 골렘 2차 3-2: 보스 방 석상은 온전한 석상 (왼쪽 Golem1형 = 0열, 오른쪽 Golem3형 = 1열)
            foreach ((int dx, int column) in new[] { (-3, 0), (3, 1) })
            {
                var statue = new Vector3Int(centerX + dx, wallRow - 1, 0);
                if (room.props.GetTile(statue)?.name != GolemFloorBuilder.IntactCellName(column, 1) + "_Block") problems.Add($"{room.name} statue {statue}: {room.props.GetTile(statue)?.name}");
                if (room.overlays.GetTile(statue + Vector3Int.up)?.name != GolemFloorBuilder.IntactCellName(column, 0)) problems.Add($"{room.name} statue top {statue}");
            }
            var rune = new Vector3Int(centerX - 1, b.yMin + b.height / 2 - 1, 0);
            foreach ((Vector3Int offset, int column, int row) in new[] { (Vector3Int.zero, 0, 4), (Vector3Int.right, 1, 4), (Vector3Int.up, 0, 3), (new Vector3Int(1, 1, 0), 1, 3) })
            {
                Vector3Int cell = rune + offset;
                if (room.groundDecor.GetTile(cell)?.name != Ruin(GolemFloorBuilder.Sheet.Ruins, column, row)) problems.Add($"{room.name} rune {cell}");
                if (room.groundDecor.GetTransformMatrix(cell) != GolemFloorBuilder.RuneOffset) problems.Add($"{room.name} rune {cell} transform");
            }
            gates++;
        }
        Assert.AreEqual(4, gates);
        Assert.IsEmpty(problems, string.Join("\n", problems));
    }

    // 9-2. 북쪽 문 보스 방(U): 문 칸은 (왼쪽 벽 + 2, 북벽 줄), 양옆은 전환 타일 (5,1)·(4,1), 문 칸과 안쪽 칸은 걸을 수 있다
    [Test]
    public void BossNorthDoor_IsInCorner()
    {
        RoomPreset room = Rooms(GolemFloorBuilder.LibraryPath).Single(r => r.data.roomType == RoomType.Boss && r.data.doorUp);
        RectInt b = room.SourceBounds;
        Assert.IsTrue(room.TryGetDoorCell(Vector2Int.up, out Vector3Int door));
        Assert.AreEqual(new Vector3Int(b.xMin + GolemFloorBuilder.BossNorthDoorColumn, b.yMax - 1, 0), door);
        Assert.AreEqual(new Vector3Int(-5, 6, 0), door);
        Assert.AreEqual(Ruin(GolemFloorBuilder.Sheet.Walls, 5, 1), room.walls.GetTile(door + Vector3Int.left)?.name);
        Assert.AreEqual(Ruin(GolemFloorBuilder.Sheet.Walls, 4, 1), room.walls.GetTile(door + Vector3Int.right)?.name);
        foreach (Vector3Int cell in new[] { door, door + Vector3Int.down })
        {
            Assert.IsTrue(room.floor.HasTile(cell) && !room.walls.HasTile(cell), "floor " + cell);
            Assert.IsFalse(PropRules.BlocksMovement(room.props.GetTile(cell)), "not blocked " + cell);
        }
    }

    // 8-2 A. 기둥·부러진 기둥·석상 2종의 아래 칸만 시야(레이저)를 막는다. 잔해·넘어진 기둥·거치대·제단·얼음 장식은 막지 않는다.
    // 골렘 2차: 보스 방 온전한 석상 2종과 빈 받침도 막는다 (깨어날 때 막힘 목록이 그대로이게)
    [Test]
    public void TallBlocks_BlockVision_OthersDoNot()
    {
        var problems = new List<string>();
        int tall = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:PropTile", new[] { GolemFloorBuilder.PropFolder }))
        {
            var prop = AssetDatabase.LoadAssetAtPath<PropTile>(AssetDatabase.GUIDToAssetPath(guid));
            bool expected = Enumerable.Range(0, 4).Any(c => prop.name == Ruin(GolemFloorBuilder.Sheet.Ruins, c, 1) + "_Block") ||
                            Enumerable.Range(0, 3).Any(c => prop.name == GolemFloorBuilder.IntactCellName(c, 1) + "_Block");
            if (prop.blocksVision != expected) problems.Add(prop.name + " blocksVision " + prop.blocksVision);
            if (expected) tall++;
        }
        Assert.AreEqual(7, tall, "pillar, broken pillar, two broken statues, two intact statues, empty pedestal");
        Assert.IsEmpty(problems, string.Join("\n", problems));
    }
}
