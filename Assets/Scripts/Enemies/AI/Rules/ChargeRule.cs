using UnityEngine;

// 돌진 (전투 후보, ChargeSettings가 있는 적만):
//   플레이어가 상하좌우 일직선 2~4칸이고 사이가 비어 있으면 예고 후보(점수 = windUpChance)를 넣는다.
//   예고하면 돌진할 직선 칸을 붉게 표시한다(EnemyTelegraph).
//   예고한 다음 턴에는 돌진 후보(점수 1)만 넣는다. 벽·다른 적·최대 칸 수에 막힐 때까지 직선으로 달린다.
//   플레이어에게 부딪히면 그 앞에서 멈춰 한 대 치고, 빗나가면 다음 자기 턴에 허덕인다.
public class ChargeRule : ICombatOption
{
    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (!context.IsHostile || !context.IsVisible ||
            !context.Enemy.TryGetSettings(out ChargeSettings settings))
            return;

        EnemyMemory memory = context.Memory;

        // 예고한 다음 턴: 돌진만 한다 (다른 몫이 0이라 난수 없이 결정된다)
        if (memory.PendingWindUp == EnemyWindUp.Charge)
        {
            Vector3Int stop = TraceCharge(context.Enemy, memory.WindUpDirection, settings.MaxChargeCells,
                out bool hitsPlayer);
            candidates.AddSpecial(this, EnemyAction.Charge(stop, hitsPlayer, settings.DamageScale), 1f, "Charge");
            return;
        }

        if (memory.PendingWindUp != EnemyWindUp.None || memory.ChargeCooldownRemaining > 0)
            return;

        if (!TryGetClearLine(context, settings.MinTriggerDistance, settings.MaxTriggerDistance,
                out Vector3Int direction))
            return;

        // 분노(BossRageSettings)가 있는 적만 배율. 지금 돌진과 분노를 함께 가진 프리팹은 Golem2뿐이다 (골렘 2차 3-1)
        float score = BossRage.Apply(settings.WindUpChance, context.Enemy);
        candidates.AddSpecial(this, EnemyAction.WindUp(context.Cell + direction), score, "ChargeWindUp");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
        if (!context.Enemy.TryGetSettings(out ChargeSettings settings))
            return;

        EnemyMemory memory = context.Memory;

        if (chosen.Action.Type == EnemyActionType.WindUp)
        {
            EnemyTelegraph.Begin(memory, EnemyWindUp.Charge);
            memory.WindUpDirection = chosen.Action.TargetCell - context.Cell;
            AddChargeLine(context.Enemy, memory.WindUpDirection, settings.MaxChargeCells);
            // BeginTurn이 매 턴 1씩 줄이므로 +1: 예고한 턴 T 기준 T+N+1부터 다시 예고할 수 있다
            memory.ChargeCooldownRemaining = settings.CooldownTurns + 1;
        }
        else if (chosen.Action.Type == EnemyActionType.Charge)
        {
            EnemyTelegraph.Clear(memory);

            if (chosen.Action.HitCount == 0)
                memory.StaggerTurnsRemaining = settings.StaggerTurns;
        }
    }

    // 예고 칸: 예고 방향으로 걸을 수 있고 다른 적이 없는 칸을 최대 maxCells칸까지 잇는다.
    // 플레이어 칸도 넣고 그 뒤로도 계속 긋는다 (플레이어가 비키면 벽까지 달리기 때문).
    public static void AddChargeLine(EnemyController enemy, Vector3Int direction, int maxCells)
    {
        Vector3Int cell = enemy.CurrentCell;

        for (int i = 0; i < maxCells; i++)
        {
            Vector3Int next = cell + direction;

            if (!DungeonCellRules.IsWalkable(next, enemy.Floor, enemy.Walls))
                return;

            EnemyController other = EnemyController.GetEnemyAtCell(next);
            if (other != null && other != enemy)
                return;

            enemy.Memory.TelegraphCells.Add(next);
            cell = next;
        }
    }

    // 플레이어가 상하좌우 일직선으로 minDistance~maxDistance칸이고, 사이 칸이 모두 비어 있는지.
    // 사이 칸 검사는 최대 (maxDistance - 1)번의 CanMoveTo다. 찌르기(ThrustRule)도 같이 쓴다.
    public static bool TryGetClearLine(in EnemyContext context, int minDistance, int maxDistance,
        out Vector3Int direction)
    {
        direction = Vector3Int.zero;
        Vector3Int delta = context.PlayerDelta;

        if (delta.x != 0 && delta.y != 0)
            return false;

        int distance = context.DistanceToPlayer;
        if (distance < minDistance || distance > maxDistance)
            return false;

        direction = new Vector3Int(System.Math.Sign(delta.x), System.Math.Sign(delta.y), 0);

        for (int step = 1; step < distance; step++)
        {
            if (!context.Enemy.CanMoveTo(context.Cell + direction * step))
                return false;
        }

        return true;
    }

    // 현재 칸에서 direction으로 나아가며 멈출 칸을 찾는다.
    // 다음 칸이 플레이어면 그 앞에서 멈추고 친다. 벽·다른 적·바닥 아님이면 그 앞에서 멈춘다.
    public static Vector3Int TraceCharge(EnemyController enemy, Vector3Int direction, int maxCells,
        out bool hitsPlayer)
    {
        hitsPlayer = false;
        Vector3Int cell = enemy.CurrentCell;

        for (int i = 0; i < maxCells; i++)
        {
            Vector3Int next = cell + direction;

            if (enemy.Player != null && next == enemy.Player.CurrentCell)
            {
                hitsPlayer = true;
                return cell;
            }

            if (!enemy.CanMoveTo(next))
                return cell;

            cell = next;
        }

        return cell;
    }
}
