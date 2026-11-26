using System.Collections.Generic;
using UnityEngine;

// 수색: 시야를 놓친 적이 마지막으로 본 위치까지 간 뒤, 그 주변을 몇 턴 둘러보고 순찰로 돌아간다.
public class SearchRule : IEnemyRule
{
    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        action = default;

        if (context.Enemy.AlertState != EnemyAlertState.Searching)
            return false;

        Vector3Int next = NextSearchCell(context.Enemy);
        action = next != context.Cell
            ? EnemyAction.MoveTo(next, recheckDetection: true)
            : EnemyAction.Wait(recheckDetection: true);
        return true;
    }

    // 이번 턴에 갈 칸 하나. 기다릴 때는 현재 칸을 돌려준다.
    private static Vector3Int NextSearchCell(EnemyController enemy)
    {
        EnemyMemory memory = enemy.Memory;

        if (!memory.HasLastKnownPlayerCell)
        {
            EnemyPerception.FinishSearching(enemy);
            return enemy.CurrentCell;
        }

        if (!memory.ReachedLastKnownArea)
        {
            if (enemy.CurrentCell == memory.LastKnownPlayerCell)
            {
                memory.ReachedLastKnownArea = true;
            }
            else
            {
                if (EnemyPathing.TryGetStep(enemy, memory.LastKnownPlayerCell, out Vector3Int step))
                {
                    if (step == memory.LastKnownPlayerCell)
                        memory.ReachedLastKnownArea = true;

                    return step;
                }

                // 목표에 갈 수 없게 되면 영원히 수색 상태에 갇히지 않도록 그 자리 주변을 둘러본다
                memory.ReachedLastKnownArea = true;
            }
        }

        if (memory.SearchTurnsRemaining <= 0)
        {
            EnemyPerception.FinishSearching(enemy);
            return enemy.CurrentCell;
        }

        memory.SearchTurnsRemaining--;
        List<Vector3Int> choices = new();

        foreach (Vector3Int direction in EnemyController.CardinalDirectionArray)
        {
            Vector3Int next = enemy.CurrentCell + direction;

            if (!enemy.CanMoveTo(next))
                continue;

            if (Mathf.Abs(next.x - memory.LastKnownPlayerCell.x) <= enemy.SearchRadius &&
                Mathf.Abs(next.y - memory.LastKnownPlayerCell.y) <= enemy.SearchRadius)
            {
                choices.Add(next);
            }
        }

        return choices.Count > 0
            ? choices[Random.Range(0, choices.Count)]
            : enemy.CurrentCell;
    }
}
