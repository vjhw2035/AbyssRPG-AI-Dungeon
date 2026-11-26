using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[CustomEditor(typeof(DungeonBuilder))]
public class DungeonBuilderEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.Space();

        DungeonBuilder builder = (DungeonBuilder)target;

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Generate"))
                Run(builder, "Generate Dungeon", builder.Build);

            if (GUILayout.Button("Clear"))
                Run(builder, "Clear Dungeon", builder.Clear);
        }
    }

    private void Run(DungeonBuilder builder, string undoName, System.Action action)
    {
        // Use the public Tilemap references instead of old serialized field names.
        // This keeps the editor compatible with the six-layer painting setup.
        var undoTargets = new List<Object>();

        AddIfPresent(undoTargets, builder);
        AddIfPresent(undoTargets, builder.Floor);
        AddIfPresent(undoTargets, builder.Walls);
        AddIfPresent(undoTargets, builder.GroundDecor);
        AddIfPresent(undoTargets, builder.Props);
        AddIfPresent(undoTargets, builder.OpaqueProps);
        AddIfPresent(undoTargets, builder.Overlays);

        Undo.RegisterCompleteObjectUndo(undoTargets.ToArray(), undoName);

        action();

        if (!Application.isPlaying && builder.gameObject.scene.IsValid())
            EditorSceneManager.MarkSceneDirty(builder.gameObject.scene);
    }

    private static void AddIfPresent(List<Object> results, Object value)
    {
        if (value != null && !results.Contains(value))
            results.Add(value);
    }
}
