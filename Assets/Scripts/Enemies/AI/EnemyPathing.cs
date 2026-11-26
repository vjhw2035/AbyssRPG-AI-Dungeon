using UnityEngine;

// 규칙이 쓰는 이번 턴의 한 걸음. 다른 적을 돌아가는 길이 충분히 짧으면 그 길로 가고,
// 돌아갈 길이 없거나 너무 멀면 앞의 적을 무시한 최단 경로로 줄지어 따라간다.
//
// 거리 계산은 공유 거리장(GridDistanceField)으로 하고, 적마다 A*를 돌리지 않는다.
//   거리장 F: 적을 무시한 목표까지의 거리. 목표가 플레이어 칸이면 라운드에 한 번 만들어 모든 적이 함께 쓴다.
//   [빠른 길] F가 1씩 줄어드는 길에 다른 적이 없으면, 적을 피하는 최단 경로 길이 = F(현재 칸)이다.
//            그런 첫 칸 중 CanMoveTo인 칸 하나로 간다.
//   [우회]   빠른 길이 없으면(앞이 동료에 막힘) 이 적만을 위해 적 회피 BFS를 F + maxDetourSteps 깊이까지 돌린다.
//            최단 첫 칸 후보 중 CanMoveTo인 칸 하나로 간다.
//   [줄 서기] 위가 안 되면 F가 줄어드는 칸 중 CanMoveTo인 칸 하나로 간다.
// 세 경우 모두 거리가 같은 칸이 여럿이면 무작위로 고른다(한쪽만 고르면 플레이어와 나란히만 움직여 대치한다).
// 이전 구현(GridPathfinder.FindPath + BFS)과 같은 길이의 칸을 고른다. 비교 테스트는 PathingEquivalenceTests에 있다.
public static class EnemyPathing
{
    // 목표가 플레이어 칸인 호출(Chase, HoldWhenHidden)이 함께 쓰는 거리장
    private static readonly GridDistanceField SharedPlayerField = new();
    // 목표가 다른 호출(Surround 슬롯, Investigate, Search)이 재사용하는 거리장
    private static readonly GridDistanceField ScratchField = new();
    // 우회 BFS 전용 버퍼
    private static readonly GridDistanceField DetourField = new();

    private static bool sharedValid;
    private static Vector3Int sharedTarget;
    private static int sharedGeneration;

    public static bool TryGetStep(EnemyController enemy, Vector3Int target, out Vector3Int step)
    {
        bool moved = Decide(enemy, target, out step);
        PerfCounters.ReportStep(enemy, target, moved, step);
        return moved;
    }

    private static bool Decide(EnemyController enemy, Vector3Int target, out Vector3Int step)
    {
        Vector3Int cell = enemy.CurrentCell;
        step = cell;

        GridDistanceField field = cell == target ? null : FieldFor(enemy, target);
        int current = field != null ? field.Distance(cell) : -1;

        if (current < 0)
        {
            PerfCounters.Count(PerfCounter.StepNone);
            return false;
        }

        if (TryShortestStep(enemy, target, field, current, out step))
            return true;

        // 줄 서기: 앞의 적을 무시한 최단 거리가 줄어드는 칸
        int ties = 0;
        for (int k = 0; k < 4; k++)
        {
            Vector3Int next = cell + Direction(k);
            int distance = field.Distance(next);

            if (distance >= 0 && distance < current && enemy.CanMoveTo(next) && KeepTie(ref ties))
                step = next;
        }

        if (ties > 0)
        {
            PerfCounters.Count(PerfCounter.StepQueue);
            return true;
        }

        step = cell;
        PerfCounters.Count(PerfCounter.StepNone);
        return false;
    }

    // 적을 피하는 최단 경로가 F + maxDetourSteps 이하이고, 그 최단 첫 칸 중 갈 수 있는 칸이 있으면 그 칸
    private static bool TryShortestStep(EnemyController enemy, Vector3Int target, GridDistanceField field,
        int current, out Vector3Int step)
    {
        Vector3Int cell = enemy.CurrentCell;
        step = cell;

        // [빠른 길] 최단 경로 길이가 current와 같은지
        bool fastPathExists = false;
        int ties = 0;
        field.BeginDescentQuery();

        for (int k = 0; k < 4; k++)
        {
            Vector3Int next = cell + Direction(k);
            if (field.Distance(next) != current - 1)
                continue;

            if (next != target && GridDistanceField.IsBlockedByOther(next, enemy))
                continue;

            if (!field.HasFreeDescent(next, enemy, target))
                continue;

            fastPathExists = true;
            if (enemy.CanMoveTo(next) && KeepTie(ref ties))
                step = next;
        }

        if (ties > 0)
        {
            PerfCounters.Count(PerfCounter.StepFast);
            return true;
        }

        // 최단 길이가 current인데 갈 수 있는 첫 칸이 없으면 줄 서기 (기존: A* 첫 칸이 CanMoveTo가 아니면 줄 서기)
        if (fastPathExists)
            return false;

        // [우회] 앞이 막혔을 때만, 이 적 하나를 위해 국소 BFS
        if (!DetourField.Prepare(enemy.Floor, enemy.Walls) ||
            !DetourField.BuildDetour(enemy, target, current + enemy.MaxDetourSteps, out _, out int firstMask))
            return false;

        for (int k = 0; k < 4; k++)
        {
            Vector3Int next = cell + Direction(k);
            if ((firstMask & (1 << k)) != 0 && enemy.CanMoveTo(next) && KeepTie(ref ties))
                step = next;
        }

        if (ties > 0)
        {
            PerfCounters.Count(PerfCounter.StepDetour);
            return true;
        }

        return false;
    }

    private static GridDistanceField FieldFor(EnemyController enemy, Vector3Int target)
    {
        bool targetIsPlayer = enemy.Player != null && target == enemy.Player.CurrentCell;

        if (targetIsPlayer)
        {
            if (!SharedPlayerField.Prepare(enemy.Floor, enemy.Walls))
                return null;

            // 플레이어 칸이나 맵이 바뀔 때만 전체 BFS를 다시 만든다 (적 라운드 동안은 한 번)
            if (!sharedValid || sharedTarget != target || sharedGeneration != SharedPlayerField.Generation)
            {
                SharedPlayerField.BuildFrom(target, false, default);
                sharedValid = true;
                sharedTarget = target;
                sharedGeneration = SharedPlayerField.Generation;
            }

            return SharedPlayerField;
        }

        if (!ScratchField.Prepare(enemy.Floor, enemy.Walls))
            return null;

        // 목표에서 거리를 재다가 현재 칸에 닿으면 멈춘다 (기존과 같음)
        ScratchField.BuildFrom(target, true, enemy.CurrentCell);
        return ScratchField;
    }

    // 동점 칸을 하나씩 보여 주면 모두 같은 확률로 남긴다. 목록을 만들지 않고, 하나뿐이면 난수를 쓰지 않는다
    private static bool KeepTie(ref int ties)
    {
        ties++;
        return ties == 1 || Random.Range(0, ties) == 0;
    }

    // EnemyController.CardinalDirections와 같은 순서(상, 하, 좌, 우). 인터페이스 열거 할당을 피하려고 인덱스로 꺼낸다.
    private static Vector3Int Direction(int index)
    {
        return EnemyController.CardinalDirections[index];
    }
}
