using System.Collections.Generic;
using UnityEngine;

// 조사: 전달받은 위치까지 가서 주변을 둘러보고, 플레이어를 못 찾으면 원래 자리로 돌아간다.
// 발견하면 EnemyPerception이 Hostile로 바꾸므로 이 규칙에서 빠져나간다.
public class InvestigateRule : IEnemyRule
{
    private const int MaxBlockedReturnTurns = 3;

    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        action = default;

        if (context.Enemy.AlertState != EnemyAlertState.Investigating)
            return false;

        Vector3Int next = NextCell(context.Enemy);
        action = next != context.Cell
            ? EnemyAction.MoveTo(next, recheckDetection: true)
            : EnemyAction.Wait(recheckDetection: true);
        return true;
    }

    private static Vector3Int NextCell(EnemyController enemy)
    {
        EnemyMemory memory = enemy.Memory;

        if (memory.InvestigatePhase == EnemyInvestigatePhase.GoToTarget)
        {
            // 무리는 조사 위치를 둘러싸듯 흩어져 간다
            Vector3Int destination = memory.InvestigateTarget;
            if (enemy.Pack != null && enemy.Pack.TryGetSlot(enemy, destination, out Vector3Int slot))
                destination = slot;

            if (EnemyPathing.TryGetStep(enemy, destination, out Vector3Int step))
                return step;

            // 도착했거나, 다른 적·플레이어에 막혀 더 못 가면 거기서 둘러본다
            memory.InvestigatePhase = EnemyInvestigatePhase.LookAround;
        }

        if (memory.InvestigatePhase == EnemyInvestigatePhase.LookAround)
        {
            if (memory.InvestigateTurnsRemaining > 0)
            {
                memory.InvestigateTurnsRemaining--;
                return RandomCellNearTarget(enemy);
            }

            memory.InvestigatePhase = EnemyInvestigatePhase.ReturnHome;
            memory.BlockedReturnTurns = 0;
        }

        if (enemy.CurrentCell == memory.PatrolOrigin)
        {
            EnemyPerception.FinishInvestigating(enemy);
            return enemy.CurrentCell;
        }

        if (EnemyPathing.TryGetStep(enemy, memory.PatrolOrigin, out Vector3Int homeStep))
        {
            memory.BlockedReturnTurns = 0;
            return homeStep;
        }

        if (++memory.BlockedReturnTurns >= MaxBlockedReturnTurns)
        {
            // 무리는 기준점을 함께 쓰므로 순찰 범위 안에서 막혔으면 복귀한 것으로 본다.
            // 범위 밖이면 동료가 비켜 줄 때까지 기다려, 복도에 눌러앉지 않게 한다.
            if (enemy.Pack == null)
            {
                memory.PatrolOrigin = enemy.CurrentCell;
                EnemyPerception.FinishInvestigating(enemy);
            }
            else if (IsInPatrolArea(enemy))
            {
                EnemyPerception.FinishInvestigating(enemy);
            }
        }

        return enemy.CurrentCell;
    }

    private static bool IsInPatrolArea(EnemyController enemy)
    {
        Vector3Int origin = enemy.Memory.PatrolOrigin;

        return Mathf.Abs(enemy.CurrentCell.x - origin.x) <= enemy.PatrolRadius &&
               Mathf.Abs(enemy.CurrentCell.y - origin.y) <= enemy.PatrolRadius;
    }

    private static Vector3Int RandomCellNearTarget(EnemyController enemy)
    {
        Vector3Int target = enemy.Memory.InvestigateTarget;
        List<Vector3Int> choices = new();

        foreach (Vector3Int direction in EnemyController.CardinalDirectionArray)
        {
            Vector3Int next = enemy.CurrentCell + direction;

            if (enemy.CanMoveTo(next) &&
                Mathf.Abs(next.x - target.x) <= enemy.SearchRadius &&
                Mathf.Abs(next.y - target.y) <= enemy.SearchRadius)
            {
                choices.Add(next);
            }
        }

        return choices.Count > 0
            ? choices[Random.Range(0, choices.Count)]
            : enemy.CurrentCell;
    }
}
