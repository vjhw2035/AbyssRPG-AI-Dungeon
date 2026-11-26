using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

// 소음과 전투 이벤트를 받아 주변 적에게 "조사할 위치"만 한 번 전달한다.
// 플레이어의 현재 위치를 계속 알려주지 않으며, 전달받은 뒤의 행동은 각 적의 규칙이 정한다.
public class EnemyDirector : MonoBehaviour
{
    [Header("Noise")]
    [Tooltip("소음이 들리는 거리. 벽을 돌아가는 실제 이동 거리(칸)로 잰다")]
    [SerializeField, Min(1)] private int noiseRadius = 10;

    [Header("Alert Sharing")]
    [Tooltip("적이 플레이어를 발견했을 때 알려줄 거리. 발견한 적 기준의 실제 이동 거리(칸)로 잰다")]
    [SerializeField, Min(0)] private int alertShareRadius = 5;

    [Header("Investigation")]
    [Tooltip("조사 위치에 도착한 뒤 주변을 둘러보는 턴 수")]
    [SerializeField, Min(1)] private int investigateTurns = 3;

    private static EnemyDirector instance;

    // 씬에 없으면 기본값으로 만든다. 값을 바꾸려면 씬의 EnemyDirector 오브젝트에서 조정한다.
    public static EnemyDirector Instance
    {
        get
        {
            if (instance == null)
                instance = FindFirstObjectByType<EnemyDirector>();

            if (instance == null)
                instance = new GameObject(nameof(EnemyDirector)).AddComponent<EnemyDirector>();

            return instance;
        }
    }

    public int InvestigateTurns => investigateTurns;

    // 트랩 등 소리를 내는 모든 것이 호출한다. radius를 생략하면 인스펙터의 Noise Radius를 쓴다.
    public void ReportNoise(Vector3Int cell, int radius = -1)
    {
        EnemyController reference = EnemyController.AllEnemies.Find(e => e != null && e.Floor != null);
        if (reference == null)
            return;

        int range = radius >= 0 ? radius : noiseRadius;
        if (ReachableCells(cell, range, reference.Floor, reference.Walls))
            Notify(cell, cell, EnemyInvestigateReason.Noise, sender: null);
    }

    // 적이 스스로 플레이어를 발견했을 때 EnemyPerception이 호출한다. 그 순간의 위치만 전달한다.
    public void ReportPlayerSpotted(EnemyController spotter, Vector3Int playerCell)
    {
        if (ReachableCells(spotter.CurrentCell, alertShareRadius, spotter.Floor, spotter.Walls))
            Notify(spotter.CurrentCell, playerCell, EnemyInvestigateReason.AllyAlert, spotter);
    }

    // 소음·알림 범위 BFS 버퍼와 받는 적 목록. 매번 새로 만들지 않고 재사용한다 (Notify는 겹쳐 불리지 않는다).
    private static readonly GridDistanceField HeardField = new();
    private static readonly HashSet<EnemyController> Receivers = new();

    // origin 칸은 걸을 수 없어도 들린다 (기존과 같음)
    private static bool IsHeard(Vector3Int cell, Vector3Int origin)
    {
        return cell == origin || HeardField.Distance(cell) >= 0;
    }

    private static void Notify(Vector3Int origin, Vector3Int target,
        EnemyInvestigateReason reason, EnemyController sender)
    {
        // 무리는 한 마리만 들어도 전체가 함께 움직인다
        HashSet<EnemyController> receivers = Receivers;
        receivers.Clear();

        foreach (EnemyController enemy in EnemyController.AllEnemies)
        {
            if (enemy == null || !IsHeard(enemy.CurrentCell, origin))
                continue;

            if (enemy.Pack != null)
            {
                IReadOnlyList<EnemyController> members = enemy.Pack.Members;
                for (int i = 0; i < members.Count; i++)
                    receivers.Add(members[i]);
            }
            else
            {
                receivers.Add(enemy);
            }
        }

        foreach (EnemyController enemy in receivers)
        {
            // 이미 전투 중인 적은 무시한다
            if (enemy == null || enemy.IsDead || enemy == sender || enemy.IsHostile || !enemy.CanInvestigate)
                continue;

            // 전달받은 적은 다시 알리지 않는다 (던전 전체로 연쇄되는 것을 막는다)
            if (reason == EnemyInvestigateReason.AllyAlert)
                enemy.Memory.AlertShared = true;

            EnemyPerception.BeginInvestigating(enemy, target, reason);
        }
    }

    // origin에서 radius칸 안에 실제로 걸어서 닿는 칸들을 HeardField에 계산한다 (할당 없음).
    // 소리는 걸을 수 있는 칸(DungeonCellRules.IsWalkable)으로만 퍼진다. 문을 만들면 닫힌 문은 그 판정에서 막는다.
    // floor나 walls가 없으면 false.
    private static bool ReachableCells(Vector3Int origin, int radius, Tilemap floor, Tilemap walls)
    {
        PerfCounters.Count(PerfCounter.ReachableCells);

        if (!HeardField.Prepare(floor, walls))
            return false;

        HeardField.BuildWithin(origin, radius);
        return true;
    }
}
