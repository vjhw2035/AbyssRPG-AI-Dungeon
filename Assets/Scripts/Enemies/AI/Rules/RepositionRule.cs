using System.Collections.Generic;
using UnityEngine;

// 사선 확보 (전투 후보): 사거리 안인데 아군 등에 사선이 막히면, 쏠 수 있는 옆 칸으로 한 칸 옮기는 것을 기본 후보로 넣는다.
// 그런 칸이 없으면 대기가 기본 후보다. 기본 후보(사격 등)가 이미 있으면 계산하지 않는다.
public class RepositionRule : ICombatOption
{
    // 턴마다 새로 만들지 않고 재사용한다 (적의 턴은 한 마리씩 진행)
    private static readonly List<Vector3Int> Options = new(4);

    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (candidates.HasBasic ||
            !context.IsHostile ||
            context.DistanceToPlayer > context.Enemy.RangedAttackRange)
            return;

        Vector3Int firingCell = FindBetterFiringCell(context.Enemy, context.PlayerCell);

        if (firingCell != context.Cell)
            candidates.TryAddBasic(this, EnemyAction.MoveTo(firingCell), "Reposition");
        else
            candidates.TryAddBasic(this, EnemyAction.Wait(), "Wait");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
    }

    private static Vector3Int FindBetterFiringCell(EnemyController enemy, Vector3Int playerCell)
    {
        Options.Clear();
        int bestScore = int.MinValue;

        foreach (Vector3Int direction in EnemyController.CardinalDirectionArray)
        {
            Vector3Int next = enemy.CurrentCell + direction;

            if (!enemy.CanMoveTo(next))
                continue;

            int distance = EnemyController.GridDistance(next, playerCell);

            if (distance > enemy.RangedAttackRange || !enemy.HasClearShot(next, playerCell))
                continue;

            int score = -Mathf.Abs(distance - enemy.PreferredRangedDistance);

            if (score > bestScore)
            {
                bestScore = score;
                Options.Clear();
                Options.Add(next);
            }
            else if (score == bestScore)
            {
                Options.Add(next);
            }
        }

        return Options.Count > 0
            ? Options[Random.Range(0, Options.Count)]
            : enemy.CurrentCell;
    }
}
