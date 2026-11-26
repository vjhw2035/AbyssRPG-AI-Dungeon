using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Tilemaps;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// 최적화 전후 동작 비교.
//   ① 칸 색인 회귀: 무작위 생성·이동·비활성화·파괴 500번 동안 GetEnemyAtCell이 기존 선형 탐색과 매번 같다
//   ② 결정 단위 비교: 새 EnemyPathing.TryGetStep이 결정할 때마다 같은 상태에서 기존 구현(ReferencePathing)도 불러
//      "같은 길이"인지 확인한다 (시드 42 × 적 30 × 40라운드)
public class PathingEquivalenceTests
{
    // ── 기존 구현 복사본 (최적화 전 EnemyPathing.TryGetStep) ──────────────

    public enum ReferenceMode { None, Path, Queue }

    public static class ReferencePathing
    {
        public static bool TryGetStep(EnemyController enemy, Vector3Int target, out Vector3Int step, out ReferenceMode mode)
        {
            step = enemy.CurrentCell;
            mode = ReferenceMode.None;

            if (enemy.CurrentCell == target)
                return false;

            List<Vector3Int> path = GridPathfinder.FindPath(
                enemy.CurrentCell, target, enemy.Floor, enemy.Walls, enemy);

            Dictionary<Vector3Int, int> distances = DistancesToTarget(enemy, target);

            if (!distances.TryGetValue(enemy.CurrentCell, out int current))
                return false;

            if (path.Count > 0 && path.Count <= current + enemy.MaxDetourSteps && enemy.CanMoveTo(path[0]))
            {
                step = path[0];
                mode = ReferenceMode.Path;
                return true;
            }

            foreach (Vector3Int direction in EnemyController.CardinalDirections)
            {
                Vector3Int next = enemy.CurrentCell + direction;

                if (distances.TryGetValue(next, out int distance) && distance < current && enemy.CanMoveTo(next))
                {
                    step = next;
                    mode = ReferenceMode.Queue;
                    return true;
                }
            }

            return false;
        }

        public static Dictionary<Vector3Int, int> DistancesToTarget(EnemyController enemy, Vector3Int target)
        {
            Dictionary<Vector3Int, int> distances = new() { [target] = 0 };
            Queue<Vector3Int> queue = new();
            queue.Enqueue(target);

            while (queue.Count > 0 && !distances.ContainsKey(enemy.CurrentCell))
            {
                Vector3Int cell = queue.Dequeue();

                foreach (Vector3Int direction in EnemyController.CardinalDirections)
                {
                    Vector3Int next = cell + direction;

                    if (!distances.ContainsKey(next) &&
                        DungeonCellRules.IsWalkable(next, enemy.Floor, enemy.Walls))
                    {
                        distances[next] = distances[cell] + 1;
                        queue.Enqueue(next);
                    }
                }
            }

            return distances;
        }

        // 기존 GetEnemyAtCell (AllEnemies 선형 탐색)
        public static EnemyController LinearEnemyAt(Vector3Int cell)
        {
            foreach (EnemyController enemy in EnemyController.AllEnemies)
            {
                if (enemy != null && enemy.CurrentCell == cell)
                    return enemy;
            }
            return null;
        }
    }

    // ── ① 칸 색인 회귀 ─────────────────────────────────────

    [Test]
    public void CellIndex_MatchesLinearSearch_500RandomOperations()
    {
        const int size = 6;   // 좁은 칸에 몰아 겹치는 경우를 자주 만든다
        List<Object> created = new();
        GameObject gridObject = new GameObject("IndexGrid");
        created.Add(gridObject);
        Grid grid = gridObject.AddComponent<Grid>();
        Tilemap floor = new GameObject("Floor").AddComponent<Tilemap>();
        floor.transform.SetParent(gridObject.transform);
        Tilemap walls = new GameObject("Walls").AddComponent<Tilemap>();
        walls.transform.SetParent(gridObject.transform);

        List<EnemyController> pool = new();
        List<EnemyController> destroyed = new();
        EnemyController.AllEnemies.Clear();
        Random.InitState(777);
        int mismatches = 0;

        try
        {
            for (int op = 0; op < 500; op++)
            {
                int roll = Random.Range(0, 100);
                EnemyController target = pool.Count > 0 ? pool[Random.Range(0, pool.Count)] : null;
                Vector3Int cell = new Vector3Int(Random.Range(0, size), Random.Range(0, size), 0);

                if (roll < 20 || target == null)
                {
                    GameObject go = new GameObject("IndexEnemy");
                    created.Add(go);
                    EnemyController enemy = go.AddComponent<EnemyController>();
                    enemy.Initialize(grid, walls, floor, null);
                    float order = Random.value;
                    if (order < 0.35f)
                    {
                        Lifecycle(enemy, "OnEnable");            // Instantiate → OnEnable (칸을 받기 전 (0,0,0))
                        if (Random.value < 0.7f)
                            enemy.PlaceAtCell(cell);              // → PlaceAtCell (EntitySpawner 순서)
                    }
                    else if (order < 0.7f)
                    {
                        enemy.PlaceAtCell(cell);                  // 에디터 도구·테스트 방식: 칸을 주고 목록에 직접 Add
                        EnemyController.AllEnemies.Add(enemy);
                    }
                    else
                    {
                        EnemyController.AllEnemies.Add(enemy);   // 칸도 OnEnable도 없이 목록에만 직접 Add ((0,0,0))
                        if (Random.value < 0.5f)
                            enemy.PlaceAtCell(cell);
                    }
                    pool.Add(enemy);
                }
                else if (roll < 55)
                {
                    target.PlaceAtCell(cell);                      // 이동 (겹침 포함)
                }
                else if (roll < 63)
                {
                    Lifecycle(target, "OnDisable");                // 비활성화
                }
                else if (roll < 71)
                {
                    Lifecycle(target, "OnEnable");                 // 다시 활성화
                }
                else if (roll < 77)
                {
                    EnemyController.AllEnemies.Remove(target);    // 목록에서 직접 빼기
                }
                else if (roll < 82)
                {
                    if (!EnemyController.AllEnemies.Contains(target))
                        EnemyController.AllEnemies.Add(target);   // 목록에 직접 다시 넣기
                }
                else if (roll < 87)
                {
                    // 팀원 에디터 검사 패턴: 저장 → Clear → 시험용 적 Add → 원래대로 AddRange
                    EnemyController[] saved = EnemyController.AllEnemies.ToArray();
                    EnemyController.AllEnemies.Clear();
                    EnemyController.AllEnemies.Add(target);
                    CompareAll(size, ref mismatches);
                    EnemyController.AllEnemies.Clear();
                    EnemyController.AllEnemies.AddRange(System.Linq.Enumerable.Where(saved, e => e != null));
                }
                else if (roll < 95)
                {
                    pool.Remove(target);
                    destroyed.Add(target);
                    Object.DestroyImmediate(target.gameObject);   // 파괴 (OnDisable 없이 목록에 남은 채로)
                }
                else if (destroyed.Count > 0)
                {
                    EnemyController gone = destroyed[Random.Range(0, destroyed.Count)];
                    destroyed.Remove(gone);
                    EnemyController.AllEnemies.Remove(gone);      // 파괴된 적을 나중에 목록에서 빼기
                }
                else
                {
                    EnemyController.AllEnemies.Remove(target);
                }

                CompareAll(size, ref mismatches);
            }
        }
        finally
        {
            EnemyController.AllEnemies.Clear();
            foreach (Object obj in created)
            {
                if (obj != null)
                    Object.DestroyImmediate(obj);
            }
        }

        Assert.AreEqual(0, mismatches, "GetEnemyAtCell mismatches over 500 operations x 36 cells");
    }

    // 모든 칸에서 색인 결과와 기존 선형 탐색 결과를 비교한다 ((0,0,0) 포함)
    private static void CompareAll(int size, ref int mismatches)
    {
        for (int x = 0; x < size; x++)
        {
            for (int y = 0; y < size; y++)
            {
                Vector3Int probe = new Vector3Int(x, y, 0);
                if (ReferencePathing.LinearEnemyAt(probe) != EnemyController.GetEnemyAtCell(probe))
                    mismatches++;
            }
        }
    }

    // EditMode에서는 OnEnable/OnDisable이 불리지 않으므로 직접 부른다
    private static void Lifecycle(EnemyController enemy, string method)
    {
        typeof(EnemyController).GetMethod(method, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            .Invoke(enemy, null);
    }

    // ── 대치 방지 ──────────────────────────────────────────

    // 플레이어가 옆으로 왔다 갔다 해도 추적하는 적은 네 방향 어디서든 간격을 줄여 붙는다
    [TestCase(-1, 0)]
    [TestCase(1, 0)]
    [TestCase(0, 1)]
    [TestCase(0, -1)]
    public void Chase_ClosesGapOnWeavingPlayer(int x, int y)
    {
        List<Object> created = new();
        Random.State saved = Random.state;
        Random.InitState(1);
        try
        {
            CreateChase(created, out EnemyController enemy, out PlayerController player);
            Vector3Int side = new Vector3Int(y != 0 ? 1 : 0, x != 0 ? 1 : 0, 0);
            int[] wave = { 1, 2, 1, 0, -1, -2, -1, 0 };
            enemy.PlaceAtCell(new Vector3Int(x, y, 0) * 6);

            for (int turn = 0; turn < 32; turn++)
            {
                player.PlaceAtCell(side * wave[turn % wave.Length]);
                if (EnemyController.GridDistance(enemy.CurrentCell, player.CurrentCell) <= 1)
                    return;
                if (EnemyPathing.TryGetStep(enemy, player.CurrentCell, out Vector3Int step))
                    enemy.PlaceAtCell(step);
            }

            Assert.Fail($"never adjacent: enemy {enemy.CurrentCell}, player {player.CurrentCell}");
        }
        finally
        {
            Random.state = saved;
            foreach (Object item in created)
                Object.DestroyImmediate(item);
        }
    }

    // 거리가 같은 두 칸은 어느 쪽도 나온다
    //   0 0 M      0 M 0      0 0 0
    //   P 0 0  →   P 0 0  또는 P 0 M
    [TestCase(2, 1)]
    [TestCase(-2, 1)]
    [TestCase(2, -1)]
    [TestCase(-2, -1)]
    [TestCase(1, 3)]
    public void Chase_PicksBothEqualSteps(int x, int y)
    {
        List<Object> created = new();
        Random.State saved = Random.state;
        try
        {
            CreateChase(created, out EnemyController enemy, out PlayerController player);
            Vector3Int from = new Vector3Int(x, y, 0);
            Vector3Int sideways = from - new Vector3Int(System.Math.Sign(x), 0, 0);
            Vector3Int vertical = from - new Vector3Int(0, System.Math.Sign(y), 0);
            Random.InitState(1);
            int sidewaysCount = 0;

            for (int i = 0; i < 400; i++)
            {
                enemy.PlaceAtCell(from);
                Assert.IsTrue(EnemyPathing.TryGetStep(enemy, player.CurrentCell, out Vector3Int step));
                Assert.That(step, Is.EqualTo(sideways).Or.EqualTo(vertical));
                if (step == sideways)
                    sidewaysCount++;
            }

            Assert.That(sidewaysCount, Is.InRange(140, 260), "both about half");
        }
        finally
        {
            Random.state = saved;
            foreach (Object item in created)
                Object.DestroyImmediate(item);
        }
    }

    // 동점 둘 중 하나가 막히면 남은 칸으로 간다
    [Test]
    public void Chase_TakesTheOpenStepWhenOtherTieIsBlocked()
    {
        List<Object> created = new();
        try
        {
            CreateChase(created, out EnemyController enemy, out PlayerController player);
            Tile tile = ScriptableObject.CreateInstance<Tile>();
            created.Add(tile);
            enemy.Walls.SetTile(new Vector3Int(2, 0, 0), tile);
            DungeonCellRules.Rebuild(null, null);

            for (int i = 0; i < 50; i++)
            {
                enemy.PlaceAtCell(new Vector3Int(2, 1, 0));
                Assert.IsTrue(EnemyPathing.TryGetStep(enemy, player.CurrentCell, out Vector3Int step));
                Assert.AreEqual(new Vector3Int(1, 1, 0), step);
            }
        }
        finally
        {
            foreach (Object item in created)
                Object.DestroyImmediate(item);
        }
    }

    // 21x21 빈 방, 플레이어는 (0,0)
    private static void CreateChase(List<Object> created, out EnemyController enemy, out PlayerController player)
    {
        GameObject gridObject = new GameObject("ChaseGrid");
        created.Add(gridObject);
        Grid grid = gridObject.AddComponent<Grid>();
        Tilemap floor = new GameObject("Floor").AddComponent<Tilemap>();
        floor.transform.SetParent(gridObject.transform);
        Tilemap walls = new GameObject("Walls").AddComponent<Tilemap>();
        walls.transform.SetParent(gridObject.transform);
        Tile tile = ScriptableObject.CreateInstance<Tile>();
        created.Add(tile);
        for (int x = -10; x <= 10; x++)
            for (int y = -10; y <= 10; y++)
                floor.SetTile(new Vector3Int(x, y, 0), tile);
        DungeonCellRules.Rebuild(null, null);

        GameObject playerObject = new GameObject("ChasePlayer");
        created.Add(playerObject);
        player = playerObject.AddComponent<PlayerController>();
        player.Initialize(grid, null, walls, floor);
        player.PlaceAtCell(Vector3Int.zero);
        GameObject enemyObject = new GameObject("ChaseEnemy");
        created.Add(enemyObject);
        enemy = enemyObject.AddComponent<EnemyController>();
        enemy.Initialize(grid, walls, floor, player);
    }

    // ── ② 결정 단위 비교 ───────────────────────────────────

    private static readonly int[] MapSeeds = { 42 };
    private static readonly int[] EnemyCounts = { 30 };
    private const int Rounds = 40;

    private sealed class Tally
    {
        public int Decisions;
        public int ExactCell;
        public int SameLength;
        public int Mismatches;
        public readonly List<string> Samples = new();
    }

    [Test]
    public void TryGetStep_SameLengthAsReference()
    {
        bool logEnabled = Debug.unityLogger.logEnabled;
        Debug.unityLogger.logEnabled = false;
        StringBuilder report = new StringBuilder();
        report.AppendLine("| 맵 시드 | 적 수 | 결정 수 | 칸까지 일치 | 길이만 일치 | 불일치 |");
        report.AppendLine("|---|---|---|---|---|---|");
        Tally total = new Tally();

        try
        {
            foreach (int seed in MapSeeds)
            {
                foreach (int count in EnemyCounts)
                {
                    Tally tally = RunComparison(seed, count);
                    report.AppendLine($"| {seed} | {count} | {tally.Decisions} | {tally.ExactCell} | {tally.SameLength} | {tally.Mismatches} |");
                    total.Decisions += tally.Decisions;
                    total.ExactCell += tally.ExactCell;
                    total.SameLength += tally.SameLength;
                    total.Mismatches += tally.Mismatches;
                    total.Samples.AddRange(tally.Samples);
                }
            }
        }
        finally
        {
            Debug.unityLogger.logEnabled = logEnabled;
        }

        report.AppendLine($"| **합계** | | {total.Decisions} | {total.ExactCell} ({100.0 * total.ExactCell / Mathf.Max(1, total.Decisions):0.0}%) | {total.SameLength} | {total.Mismatches} |");
        foreach (string sample in total.Samples)
            report.AppendLine($"- 불일치 예: {sample}");

        Debug.Log(report.ToString());

        Assert.Greater(total.Decisions, 0);
        Assert.AreEqual(0, total.Mismatches, report.ToString());
    }

    private static Tally RunComparison(int mapSeed, int enemyCount)
    {
        Tally tally = new Tally();
        Random.InitState(1234);
        using PerfScenario scenario = PerfScenario.Create(mapSeed, enemyCount);
        long lastQueue = PerfCounters.Get(PerfCounter.StepQueue);

        void OnStep(EnemyController enemy, Vector3Int target, bool moved, Vector3Int step)
        {
            long queueNow = PerfCounters.Get(PerfCounter.StepQueue);
            bool newQueued = queueNow != lastQueue;
            lastQueue = queueNow;

            bool refMoved = ReferencePathing.TryGetStep(enemy, target, out Vector3Int refStep, out ReferenceMode refMode);
            tally.Decisions++;

            if (moved != refMoved)
            {
                Fail(tally, $"seed {mapSeed}, {enemyCount}: move {moved} vs ref {refMoved} at {enemy.CurrentCell} → {target}");
                return;
            }

            if (!moved || step == refStep)
            {
                tally.ExactCell++;
                return;
            }

            // 같은 방식이면 같은 길이인지 본다: 최단 경로 쪽은 적 회피 거리, 줄 서기 쪽은 적 무시 거리
            if (refMode == ReferenceMode.Path && !newQueued &&
                AvoidingDistance(enemy, step, target) == AvoidingDistance(enemy, refStep, target))
            {
                tally.SameLength++;
                return;
            }

            if (refMode == ReferenceMode.Queue && newQueued)
            {
                Dictionary<Vector3Int, int> field = ReferencePathing.DistancesToTarget(enemy, target);
                if (field.TryGetValue(step, out int a) && field.TryGetValue(refStep, out int b) && a == b)
                {
                    tally.SameLength++;
                    return;
                }
            }

            Fail(tally, $"seed {mapSeed}, {enemyCount}: {enemy.CurrentCell} → {target}: new {step}({(newQueued ? "queue" : "path")}) vs ref {refStep}({refMode})");
        }

        PerfCounters.StepDecided += OnStep;
        try
        {
            for (int round = 0; round < Rounds; round++)
            {
                scenario.RunEnemyRound();
                scenario.AdvancePlayer();
            }
        }
        finally
        {
            PerfCounters.StepDecided -= OnStep;
        }

        return tally;
    }

    private static void Fail(Tally tally, string sample)
    {
        tally.Mismatches++;
        if (tally.Samples.Count < 10)
            tally.Samples.Add(sample);
    }

    // from에서 target까지 다른 적을 피하는 최단 거리 (self 칸은 통과, target 칸은 적이 있어도 통과). 못 가면 -1
    private static int AvoidingDistance(EnemyController self, Vector3Int from, Vector3Int target)
    {
        if (from == target)
            return 0;

        Dictionary<Vector3Int, int> distances = new() { [from] = 0 };
        Queue<Vector3Int> queue = new();
        queue.Enqueue(from);

        while (queue.Count > 0)
        {
            Vector3Int cell = queue.Dequeue();
            foreach (Vector3Int direction in EnemyController.CardinalDirections)
            {
                Vector3Int next = cell + direction;
                if (distances.ContainsKey(next) || !DungeonCellRules.IsWalkable(next, self.Floor, self.Walls))
                    continue;

                EnemyController occupant = EnemyController.GetEnemyAtCell(next);
                if (next != target && occupant != null && occupant != self)
                    continue;

                distances[next] = distances[cell] + 1;
                if (next == target)
                    return distances[next];
                queue.Enqueue(next);
            }
        }

        return -1;
    }
}
