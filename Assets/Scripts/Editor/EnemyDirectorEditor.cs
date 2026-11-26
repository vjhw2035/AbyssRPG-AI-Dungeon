using UnityEditor;
using UnityEngine;

// EnemyDirector 인스펙터 아래에 소음 테스트 버튼을 추가한다. Play 중에만 누를 수 있다.
[CustomEditor(typeof(EnemyDirector))]
public class EnemyDirectorEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        EditorGUILayout.Space();

        using (new EditorGUI.DisabledScope(!Application.isPlaying))
        {
            if (GUILayout.Button("Test Noise At Player"))
                EmitNoiseAtPlayer();
        }

        if (!Application.isPlaying)
            EditorGUILayout.HelpBox("Play 중에 누르면 플레이어 위치에서 소음이 발생합니다.", MessageType.Info);
    }

    private void EmitNoiseAtPlayer()
    {
        PlayerController player = FindFirstObjectByType<PlayerController>();
        if (player == null)
        {
            Debug.LogWarning("EnemyDirector: 씬에서 플레이어를 찾지 못했습니다.");
            return;
        }

        ((EnemyDirector)target).ReportNoise(player.CurrentCell);

        int investigating = 0;
        foreach (EnemyController enemy in EnemyController.AllEnemies)
        {
            if (enemy.AlertState == EnemyAlertState.Investigating)
                investigating++;
        }

        Debug.Log($"[EnemyDirector] 소음 발생 {player.CurrentCell}, 조사 중인 적 {investigating}마리");
    }
}
