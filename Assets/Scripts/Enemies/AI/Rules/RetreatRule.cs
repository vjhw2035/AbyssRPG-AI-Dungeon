using System.Collections.Generic;
using UnityEngine;

// 후퇴 (전투 후보): 플레이어가 붙으면 물러날 칸마다 후퇴 후보를 넣는다 (점수 = retreatChance ÷ 동점 칸 수).
// 쿨다운과 교전당 최대 횟수가 있어 무한히 도망치지 않는다. 물러날 칸이 없으면 후보를 넣지 않는다.
// 쿨다운과 사용 횟수는 후퇴가 실제로 뽑혔을 때만(OnChosen) 바꾼다.
public class RetreatRule : ICombatOption
{
    // 턴마다 새로 만들지 않고 재사용한다 (적의 턴은 한 마리씩 진행)
    private static readonly List<Vector3Int> Directions = new(4);

    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (!context.IsHostile)
            return;

        EnemyController enemy = context.Enemy;
        EnemyMemory memory = context.Memory;

        if (context.DistanceToPlayer > enemy.RetreatDistance ||
            memory.RetreatCooldownRemaining != 0 ||
            memory.RetreatsUsedThisEncounter >= enemy.MaxRetreatsPerEncounter)
            return;

        CollectBestRetreatDirections(enemy, context.PlayerCell);

        if (Directions.Count == 0)
            return;

        // 상황 배율을 적용한 점수를 물러날 칸 수로 나눈다 (튜닝 에셋이 없으면 기본 확률 그대로)
        CombatSituationTuning tuning = enemy.SituationTuning;
        float chance = tuning != null
            ? tuning.Apply(enemy.RetreatChance, context)
            : enemy.RetreatChance;
        float score = chance / Directions.Count;

        foreach (Vector3Int direction in Directions)
            candidates.AddSpecial(this, EnemyAction.MoveTo(enemy.CurrentCell + direction), score, "Retreat");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
        EnemyMemory memory = context.Memory;
        memory.RetreatsUsedThisEncounter++;
        memory.RetreatCooldownRemaining = context.Enemy.RetreatCooldownTurns;
    }

    // 플레이어에게서 멀어지는 칸 중, 계속 쏠 수 있고 선호 거리에 가까운 칸들(동점 전부)을 모은다.
    private static void CollectBestRetreatDirections(EnemyController enemy, Vector3Int playerCell)
    {
        Directions.Clear();
        int currentDistance = EnemyController.GridDistance(enemy.CurrentCell, playerCell);
        int bestScore = int.MinValue;

        foreach (Vector3Int direction in EnemyController.CardinalDirectionArray)
        {
            Vector3Int next = enemy.CurrentCell + direction;

            if (!enemy.CanMoveTo(next))
                continue;

            int distance = EnemyController.GridDistance(next, playerCell);

            if (distance <= currentDistance)
                continue;

            int score = 10 * distance;

            if (distance <= enemy.RangedAttackRange && enemy.HasClearShot(next, playerCell))
                score += 3;

            score -= Mathf.Abs(distance - enemy.PreferredRangedDistance);

            if (score > bestScore)
            {
                bestScore = score;
                Directions.Clear();
                Directions.Add(direction);
            }
            else if (score == bestScore)
            {
                Directions.Add(direction);
            }
        }
    }
}
