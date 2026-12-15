using System.Collections.Generic;
using UnityEngine;

// 거리 유지 (전투 후보, KeepDistanceSettings가 있는 적만):
//   플레이어가 retreatWithin 이하로 가까우면, 멀어지는 상하좌우 칸마다 물러나기 후보(점수 = retreatChance ÷ 칸 수)를 넣는다.
//   holdMin~holdMax 거리면 버티기(Wait)를 기본 후보로 넣는다 → 다가가지 않고 스킬을 쓴다. 더 멀면 넘김 → Chase.
//   예고 중이면 아무 후보도 넣지 않는다. 이동이라 예고하지 않는다.
public class KeepDistanceRule : ICombatOption
{
    // 턴마다 새로 만들지 않고 재사용한다 (적의 턴은 한 마리씩 진행)
    private static readonly List<Vector3Int> StepCells = new(4);

    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (!context.IsHostile || !context.IsVisible ||
            !context.Enemy.TryGetSettings(out KeepDistanceSettings settings) ||
            context.Memory.PendingWindUp != EnemyWindUp.None)
            return;

        int distance = context.DistanceToPlayer;

        if (distance <= settings.RetreatWithin && PresentationCombatSettings.CanRetreat(context.Enemy))
        {
            CollectStepBackCells(context.Enemy, context.PlayerCell, distance);

            if (StepCells.Count > 0)
            {
                float score = settings.RetreatChance / StepCells.Count;
                foreach (Vector3Int cell in StepCells)
                    candidates.AddSpecial(this, EnemyAction.MoveTo(cell), score, "StepBack");
            }
        }

        if (distance >= settings.HoldMin && distance <= settings.HoldMax)
            candidates.TryAddBasic(this, EnemyAction.Wait(), "Hold");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
        if (chosen.Action.Type == EnemyActionType.Move) PresentationCombatSettings.MarkRetreat(context.Enemy);
    }

    // 상하좌우 중 갈 수 있고 지금보다 멀어지는 칸 중에서, 가장 멀어지는 칸들(동점 전부)
    private static void CollectStepBackCells(EnemyController enemy, Vector3Int playerCell, int currentDistance)
    {
        StepCells.Clear();
        int best = currentDistance;

        foreach (Vector3Int direction in EnemyController.CardinalDirectionArray)
        {
            Vector3Int next = enemy.CurrentCell + direction;

            if (!enemy.CanMoveTo(next))
                continue;

            int distance = EnemyController.GridDistance(next, playerCell);

            if (distance > best)
            {
                best = distance;
                StepCells.Clear();
                StepCells.Add(next);
            }
            else if (distance == best && distance > currentDistance)
            {
                StepCells.Add(next);
            }
        }
    }
}
