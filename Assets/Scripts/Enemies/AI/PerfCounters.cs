using System.Diagnostics;
using UnityEngine;

// 성능 측정용 호출 수·시간 계측 (에디터 전용). 메서드에 Conditional("UNITY_EDITOR")이 붙어 있어 빌드에서는 호출 자체가 지워진다.
// 벤치마크(PerfBenchmarks)와 동일성 테스트(PathingEquivalenceTests)가 읽는다. 게임 판단에는 쓰지 않는다.
public enum PerfCounter
{
    FindPath,        // GridPathfinder.FindPath 호출 (EnemyPathing에서 감싸서 셈)
    GetEnemyAtCell,  // EnemyController.GetEnemyAtCell 호출
    ReachableCells,  // EnemyDirector 소음·알림 범위 계산
    StepFast,        // TryGetStep: 적을 피하는 최단 경로가 적 무시 최단 거리와 같음
    StepDetour,      // TryGetStep: 막혀서 국소 우회 BFS로 정함
    StepQueue,       // TryGetStep: 줄 서기
    StepNone,        // TryGetStep: 이동 없음
    FieldBuild       // 거리장 BFS를 새로 만든 횟수
}

public static class PerfCounters
{
    private static readonly int CounterCount = System.Enum.GetValues(typeof(PerfCounter)).Length;
    private static readonly long[] Counts = new long[CounterCount];
    private static readonly long[] Ticks = new long[CounterCount];
    private static long timerStart;

    // 동일성 테스트가 TryGetStep의 결정을 받아 보는 곳 (에디터 전용)
    public static event System.Action<EnemyController, Vector3Int, bool, Vector3Int> StepDecided;

    public static long Get(PerfCounter counter) => Counts[(int)counter];
    public static double Milliseconds(PerfCounter counter) => Ticks[(int)counter] * 1000.0 / Stopwatch.Frequency;

    public static void Reset()
    {
        System.Array.Clear(Counts, 0, Counts.Length);
        System.Array.Clear(Ticks, 0, Ticks.Length);
    }

    [Conditional("UNITY_EDITOR")]
    public static void Count(PerfCounter counter)
    {
        Counts[(int)counter]++;
    }

    // BeginTime → EndTime 사이 시간을 누적한다 (중첩하지 않는다)
    [Conditional("UNITY_EDITOR")]
    public static void BeginTime()
    {
        timerStart = Stopwatch.GetTimestamp();
    }

    [Conditional("UNITY_EDITOR")]
    public static void EndTime(PerfCounter counter)
    {
        Ticks[(int)counter] += Stopwatch.GetTimestamp() - timerStart;
    }

    [Conditional("UNITY_EDITOR")]
    public static void ReportStep(EnemyController enemy, Vector3Int target, bool moved, Vector3Int step)
    {
        StepDecided?.Invoke(enemy, target, moved, step);
    }
}
