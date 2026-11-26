using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// 성능 측정 (Explicit: 일반 테스트 실행에서는 돌지 않고 이름을 지정해서만 실행한다).
//   Measure_After    → _ai_work/perf_after.md    (최적화 후 코드로 실행)
// 측정: Stopwatch(ms), GC.Collect 후 GC.GetTotalMemory 차이(힙 증가 기준, 참고값), PerfCounters(호출 수)
[TestFixture, Category("Perf"), Explicit]
public class PerfBenchmarks
{
    private const int MapSeed = 42;
    private const int WarmupRounds = 2;
    private const int MeasuredRounds = 20;
    private const int GenerationSeeds = 300;
    private static readonly int[] EnemyCounts = { 10, 30, 60 };

    [Test]
    public void Measure_After()
    {
        Measure("perf_after.md", "최적화 후 (A·C 적용 후 코드)");
    }

    // 라운드 단위 실제 할당 (ProfilerRecorder "GC Allocated In Frame").
    // 1라운드를 한 프레임에 돌리고, 바로 앞의 빈 프레임과 번갈아 20번 재서 중앙값을 비교한다 → _ai_work/perf_alloc_after.md
    [UnityTest]
    public IEnumerator Measure_RoundAllocation()
    {
        bool logEnabled = Debug.unityLogger.logEnabled;
        Debug.unityLogger.logEnabled = false;
        StringBuilder report = new StringBuilder();
        report.AppendLine("# 라운드 단위 실제 할당 (ProfilerRecorder \"GC Allocated In Frame\")");
        report.AppendLine();
        report.AppendLine($"- 측정 날짜: {DateTime.Now:yyyy-MM-dd HH:mm}, Unity {Application.unityVersion} 배치모드 EditMode");
        report.AppendLine($"- 시나리오: 시드 {MapSeed} Medium, Random.InitState(1234), 워밍업 {WarmupRounds}라운드 뒤 빈 프레임과 라운드 프레임을 번갈아 {MeasuredRounds}번, 중앙값");
        report.AppendLine();
        report.AppendLine("- 에디터를 켠 직후에는 다른 작업이 만든 할당이 프레임에 크게 섞이므로(할당 없는 빈 루프 20 ms에도 수 MB), 빈 프레임 할당이 연속 20프레임 동안 30회 이하가 될 때까지 기다린 뒤 잰다");
        report.AppendLine();
        report.AppendLine("| 적 수 | 라운드 프레임 중앙값 (B / 회) | 빈 프레임 중앙값 (B / 회) | 차이 (B / 회) |");
        report.AppendLine("|---|---|---|---|");
        StringBuilder quietNotes = new StringBuilder("- 대기: ");

        try
        {
            foreach (int count in EnemyCounts)
            {
                Random.InitState(1234);
                using PerfScenario scenario = PerfScenario.Create(MapSeed, count);
                for (int i = 0; i < WarmupRounds; i++)
                {
                    scenario.RunEnemyRound();
                    scenario.AdvancePlayer();
                }

                using ProfilerRecorder bytes = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
                using ProfilerRecorder allocations = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocation In Frame Count");
                QuietWait quiet = new QuietWait();
                yield return WaitForQuietEditor(allocations, quiet);
                quietNotes.Append($"{count}마리: {quiet.Frames}프레임 대기{(quiet.Reached ? "" : " (조용해지지 않음, 값에 잡음 섞임)")} / ");

                long[] emptyBytes = new long[MeasuredRounds];
                long[] roundBytes = new long[MeasuredRounds];
                long[] emptyCount = new long[MeasuredRounds];
                long[] roundCount = new long[MeasuredRounds];

                for (int i = 0; i < MeasuredRounds; i++)
                {
                    yield return null;   // 빈 프레임
                    emptyBytes[i] = bytes.LastValue;
                    emptyCount[i] = allocations.LastValue;

                    scenario.RunEnemyRound();
                    scenario.AdvancePlayer();
                    yield return null;   // 라운드 프레임
                    roundBytes[i] = bytes.LastValue;
                    roundCount[i] = allocations.LastValue;
                }

                double round = Median(roundBytes);
                double empty = Median(emptyBytes);
                double roundN = Median(roundCount);
                double emptyN = Median(emptyCount);
                report.AppendLine($"| {count} | {round:0} / {roundN:0} | {empty:0} / {emptyN:0} | {round - empty:0} / {roundN - emptyN:0} |");
            }
        }
        finally
        {
            Debug.unityLogger.logEnabled = logEnabled;
        }

        report.AppendLine();
        report.AppendLine(quietNotes.ToString());
        File.WriteAllText(Path.Combine(Application.dataPath, "..", "_ai_work", "perf_alloc_after.md"), report.ToString());
        Debug.Log(report.ToString());
    }

    public sealed class QuietWait
    {
        public int Frames;
        public bool Reached;
    }

    // 빈 프레임의 할당 횟수가 연속 20프레임 동안 30회 이하가 될 때까지 기다린다 (최대 3000프레임)
    public static IEnumerator WaitForQuietEditor(ProfilerRecorder allocationCount, QuietWait result)
    {
        int quietFrames = 0;
        for (result.Frames = 0; result.Frames < 3000; result.Frames++)
        {
            yield return null;
            quietFrames = allocationCount.LastValue <= 30 ? quietFrames + 1 : 0;
            if (quietFrames >= 20)
            {
                result.Reached = true;
                yield break;
            }
        }
    }

    private static double Median(long[] values)
    {
        Array.Sort(values);
        int middle = values.Length / 2;
        return values.Length % 2 == 1 ? values[middle] : (values[middle - 1] + values[middle]) / 2.0;
    }

    private static void Measure(string fileName, string title)
    {
        bool logEnabled = Debug.unityLogger.logEnabled;
        Debug.unityLogger.logEnabled = false;   // 게임 로그 출력 시간을 빼고 잰다 (문자열 생성 할당은 남는다)

        StringBuilder report = new StringBuilder();
        try
        {
            report.AppendLine($"# 성능 측정: {title}");
            report.AppendLine();
            report.AppendLine($"- 측정 날짜: {DateTime.Now:yyyy-MM-dd HH:mm}");
            report.AppendLine($"- 에디터: Unity {Application.unityVersion} (배치모드 EditMode)");
            report.AppendLine($"- CPU: {SystemInfo.processorType} ({SystemInfo.processorCount} 논리 코어)");
            report.AppendLine($"- 적 턴 시나리오: GridPathGenerator 시드 {MapSeed}, Medium, Random.InitState(1234), 워밍업 {WarmupRounds}라운드 제외 후 {MeasuredRounds}라운드");
            report.AppendLine("- 1라운드 = 모든 적의 TakeHiddenTurn(). 게임 로그 출력은 끄고 잰다(로그 문자열 생성은 그대로)");
            report.AppendLine();

            MeasureEnemyTurns(report);
            MeasureGeneration(report);
        }
        finally
        {
            Debug.unityLogger.logEnabled = logEnabled;
        }

        string path = Path.Combine(Application.dataPath, "..", "_ai_work", fileName);
        File.WriteAllText(path, report.ToString());
        Debug.Log(report.ToString());
    }

    // ── ② 적 턴 판단 ─────────────────────────────────────────

    private static void MeasureEnemyTurns(StringBuilder report)
    {
        report.AppendLine("## 적 턴 판단 (라운드 단위)");
        report.AppendLine();
        report.AppendLine("| 시나리오 | 적 수 | 라운드 평균 ms | 최악 ms | FindPath 호출/라운드 | FindPath ms/라운드 | GetEnemyAtCell 호출/라운드 | GC 바이트/라운드 (힙 증가 기준, 참고) | 거리장 BFS/라운드 | 빠른 길 / 우회 / 줄 서기 / 이동 없음 (라운드당) |");
        report.AppendLine("|---|---|---|---|---|---|---|---|---|---|");

        foreach (int count in EnemyCounts)
        {
            Random.InitState(1234);
            using PerfScenario scenario = PerfScenario.Create(MapSeed, count);

            for (int i = 0; i < WarmupRounds; i++)
            {
                scenario.RunEnemyRound();
                scenario.AdvancePlayer();
            }

            PerfCounters.Reset();
            double totalMs = 0;
            double worstMs = 0;
            long totalBytes = 0;
            Stopwatch watch = new Stopwatch();

            for (int i = 0; i < MeasuredRounds; i++)
            {
                long before = BeginAllocation();
                watch.Restart();
                scenario.RunEnemyRound();
                watch.Stop();
                totalBytes += EndAllocation(before);

                double ms = watch.Elapsed.TotalMilliseconds;
                totalMs += ms;
                worstMs = Math.Max(worstMs, ms);

                // 플레이어 이동은 측정 밖에서 한다 (GetEnemyAtCell 1회는 카운터에 들어간다)
                scenario.AdvancePlayer();
            }

            double rounds = MeasuredRounds;
            report.AppendLine($"| 적 {count}마리 | {scenario.Enemies.Count} | {totalMs / rounds:0.00} | {worstMs:0.00} | " +
                              $"{PerfCounters.Get(PerfCounter.FindPath) / rounds:0.0} | {PerfCounters.Milliseconds(PerfCounter.FindPath) / rounds:0.00} | " +
                              $"{PerfCounters.Get(PerfCounter.GetEnemyAtCell) / rounds:0} | {totalBytes / rounds:0} | " +
                              $"{PerfCounters.Get(PerfCounter.FieldBuild) / rounds:0.0} | " +
                              $"{PerfCounters.Get(PerfCounter.StepFast) / rounds:0.0} / {PerfCounters.Get(PerfCounter.StepDetour) / rounds:0.0} / " +
                              $"{PerfCounters.Get(PerfCounter.StepQueue) / rounds:0.0} / {PerfCounters.Get(PerfCounter.StepNone) / rounds:0.0} |");
        }

        // 할당 측정 보정: 1 MB를 일부러 할당했을 때 같은 방법으로 얼마가 잡히는지
        long calibrationStart = BeginAllocation();
        byte[] probe = new byte[1024 * 1024];
        long calibration = EndAllocation(calibrationStart);
        GC.KeepAlive(probe);

        report.AppendLine();
        report.AppendLine($"- GC 바이트 측정: 라운드 직전에 GC.Collect()를 하고 GC.GetTotalMemory(false) 차이를 잰다 " +
                          $"(이 Unity Mono에서는 GC.GetAllocatedBytesForCurrentThread가 항상 0을 돌려줘서 쓰지 않음). " +
                          $"보정: 1,048,576 바이트 할당 → {calibration:N0} 바이트로 측정됨");
        report.AppendLine("- 분해능: GetTotalMemory는 힙 블록(약 4 KB) 단위로 바뀌므로, 라운드당 몇 KB 이하의 할당은 0 또는 몇 KB로 들쭉날쭉하게 잡힌다. " +
                          "에디터에서는 GC를 끌 수 없어(GarbageCollector.GCMode 설정 불가) 더 정밀하게 잴 수 없었다");
        report.AppendLine("- FindPath ms는 EnemyPathing에서 FindPath 호출을 감싸서 잰 값이다(Core 코드는 계측하지 않음)");
        report.AppendLine("- 빠른 길/우회/줄 서기 칸은 최적화 후 구현만 센다(최적화 전에는 0)");
        report.AppendLine();
    }

    // 측정 전에 쓰레기를 치워 두고, 측정 뒤 힙 사용량 차이를 할당량으로 본다 (측정 중 GC가 돌면 0으로 잡힌다)
    private static long BeginAllocation()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        return GC.GetTotalMemory(false);
    }

    private static long EndAllocation(long before)
    {
        return Math.Max(0, GC.GetTotalMemory(false) - before);
    }

    // ── ① 던전 생성 ──────────────────────────────────────────

    private static void MeasureGeneration(StringBuilder report)
    {
        report.AppendLine("## 던전 생성 (시드 0~299)");
        report.AppendLine();
        report.AppendLine("| 생성기 | 난이도 | 평균 ms | 최악 ms | 시도 1회 | 2~5 | 6~20 | 21~100 | 실패(경로 미완성) |");
        report.AppendLine("|---|---|---|---|---|---|---|---|---|");

        GridPathGenerator gridPath = ScriptableObject.CreateInstance<GridPathGenerator>();
        BspGenerator bsp = ScriptableObject.CreateInstance<BspGenerator>();

        try
        {
            foreach (DungeonDifficulty difficulty in new[] { DungeonDifficulty.Easy, DungeonDifficulty.Medium, DungeonDifficulty.Hard })
            {
                int[] buckets = new int[5];
                List<double> times = new();

                gridPath.Generate(0, difficulty);   // 워밍업 (JIT)
                for (int seed = 0; seed < GenerationSeeds; seed++)
                {
                    Stopwatch watch = Stopwatch.StartNew();
                    gridPath.Generate(seed, difficulty);
                    times.Add(watch.Elapsed.TotalMilliseconds);

                    int attempts = gridPath.LastLayoutAttempts;
                    if (!gridPath.LastLayoutComplete) buckets[4]++;
                    else if (attempts <= 1) buckets[0]++;
                    else if (attempts <= 5) buckets[1]++;
                    else if (attempts <= 20) buckets[2]++;
                    else buckets[3]++;
                }

                report.AppendLine($"| GridPath | {difficulty} | {times.Average():0.00} | {times.Max():0.00} | " +
                                  $"{buckets[0]} | {buckets[1]} | {buckets[2]} | {buckets[3]} | {buckets[4]} |");
            }

            foreach (DungeonDifficulty difficulty in new[] { DungeonDifficulty.Easy, DungeonDifficulty.Medium, DungeonDifficulty.Hard })
            {
                List<double> times = new();
                bsp.Generate(0, difficulty);
                for (int seed = 0; seed < GenerationSeeds; seed++)
                {
                    Stopwatch watch = Stopwatch.StartNew();
                    bsp.Generate(seed, difficulty);
                    times.Add(watch.Elapsed.TotalMilliseconds);
                }

                report.AppendLine($"| BSP (기준) | {difficulty} | {times.Average():0.00} | {times.Max():0.00} | - | - | - | - | - |");
            }
        }
        finally
        {
            Object.DestroyImmediate(gridPath);
            Object.DestroyImmediate(bsp);
        }

        report.AppendLine();
        report.AppendLine("- 시도 횟수 = GridPathGenerator.LastLayoutAttempts(레이아웃을 뽑은 횟수, 최대 100). 실패 = 100번 안에 잘못된 길을 다 놓지 못함(LastLayoutComplete == false)");
        report.AppendLine("- 기둥 재시도 분포는 측정하지 않았다: 기둥 배치는 DungeonPostProcessor(static)에 있어 설계가 허용한 수정 범위(GridPathGenerator 통계) 밖이다");
    }
}
