using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// 메뉴 AbyssRPG > Link Floors (2 → Golem 3 → Desert 4)   (_ai_work/design_floor_link.md 1-1·1-2, 태훈 합의)
//  - 2층(DungeonTest) 보스 출구 계단이 골렘 층으로 가게 DemoBossExits.nextFloorScene과 알림 문구 2개만 바꾼다.
//  - Build Settings에 골렘 씬을 사막 씬 바로 앞에 넣는다 (이미 있으면 위치·enabled만 맞춘다).
//  - 골렘 층 → 사막은 골렘 빌더(GolemFloorBuilder.WireGateSequence)가 맞춘다.
// 여러 번 실행해도 결과가 같다. 사막 빌더(DesertFloorBuilder)를 다시 돌리면 2층이 사막을 가리키게 되니, 그 뒤에 이 메뉴를 다시 실행한다.
public static class GolemFloorLink
{
    public const string Floor2ScenePath = "Assets/Scenes/Dungeons Floor/DungeonTest.unity";
    public const string DesertScenePath = "Assets/Scenes/Dungeons Floor/DungeonFloor04_Desert.unity";
    public const string Floor2StairsMessage = "Floor 3 stairs and the Town return portal are now open.";
    public const string Floor2PortalMessage = "The stairs to Floor 3 are open.";

    [MenuItem("AbyssRPG/Link Floors (2 → Golem 3 → Desert 4)")]
    private static void LinkFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Debug.Log(Link());
    }

    public static string Link()
    {
        string previous = SceneManager.GetActiveScene().path;
        string log = LinkFloor2() + "\n" + AddGolemSceneToBuild();
        if (!string.IsNullOrEmpty(previous) && previous != Floor2ScenePath)
            EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        return log;
    }

    // 2층 보스 출구: 계단 → 골렘 층, 문구 "Floor 3"
    private static string LinkFloor2()
    {
        Scene scene = EditorSceneManager.OpenScene(Floor2ScenePath, OpenSceneMode.Single);
        DungeonEntityPlacer placer = Object.FindAnyObjectByType<DungeonEntityPlacer>();
        DemoBossExits exits = placer != null ? placer.GetComponent<DemoBossExits>() : null;
        if (exits == null) return "DungeonTest: DungeonEntityPlacer with DemoBossExits not found, nothing changed";

        var exitsSo = new SerializedObject(exits);
        exitsSo.FindProperty("nextFloorScene").stringValue = GolemFloorBuilder.SceneName;
        exitsSo.FindProperty("openedMessage").stringValue = Floor2StairsMessage;
        var placerSo = new SerializedObject(placer);
        placerSo.FindProperty("portalOpenedMessage").stringValue = Floor2PortalMessage;

        bool changed = exitsSo.ApplyModifiedPropertiesWithoutUndo() | placerSo.ApplyModifiedPropertiesWithoutUndo();
        if (!changed) return "DungeonTest: already linked to " + GolemFloorBuilder.SceneName;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return "DungeonTest: boss stairs now go to " + GolemFloorBuilder.SceneName;
    }

    // Build Settings: 골렘 씬을 사막 씬 바로 앞에 enabled로
    private static string AddGolemSceneToBuild()
    {
        List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.ToList();
        int golem = scenes.FindIndex(s => s.path == GolemFloorBuilder.ScenePath);
        int desert = scenes.FindIndex(s => s.path == DesertScenePath);
        if (golem >= 0 && scenes[golem].enabled && (desert < 0 || golem == desert - 1))
            return "Build Settings: golem scene already in place";

        if (golem >= 0) scenes.RemoveAt(golem);
        desert = scenes.FindIndex(s => s.path == DesertScenePath);
        var entry = new EditorBuildSettingsScene(GolemFloorBuilder.ScenePath, true);
        if (desert >= 0) scenes.Insert(desert, entry);
        else scenes.Add(entry);
        EditorBuildSettings.scenes = scenes.ToArray();
        AssetDatabase.SaveAssets();
        return "Build Settings: golem scene placed before the desert scene";
    }
}
