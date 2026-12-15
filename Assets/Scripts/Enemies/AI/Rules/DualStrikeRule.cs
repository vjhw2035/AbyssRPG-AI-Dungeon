using UnityEngine;

// 쌍검 공격 (전투 후보, DualStrikeSettings가 있는 적만):
//   플레이어가 상하좌우면 기본 후보 = 두 손으로 여러 번 공격.
//   대각선이면 기본 후보 = 한 손으로 한 번 공격, 그리고 갈 수 있는 십자 칸마다 이동 후보
//   (점수 = moveToCrossChance ÷ 칸 수). 다음 턴에 여러 번 공격하려는 것이다.
public class DualStrikeRule : ICombatOption
{
    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (!context.IsHostile || !context.IsAdjacentToPlayer)
            return;

        EnemyController enemy = context.Enemy;

        // 설정이 없으면 다음 후보 규칙(MeleeAttack)이 1회 공격 후보를 넣는다
        if (!enemy.TryGetSettings(out DualStrikeSettings settings))
            return;

        if (context.IsCrossAdjacent)
        {
            candidates.TryAddBasic(this, EnemyAction.MeleeAttack(settings.CrossHits, settings.DamageScale), "Attack");
            return;
        }

        // 대각선: 두 칸은 적과 플레이어 모두에게 상하좌우로 붙어 있다
        Vector3Int delta = context.PlayerDelta;
        Vector3Int horizontal = context.Cell + new Vector3Int(delta.x, 0, 0);
        Vector3Int vertical = context.Cell + new Vector3Int(0, delta.y, 0);
        bool canHorizontal = enemy.CanMoveTo(horizontal);
        bool canVertical = enemy.CanMoveTo(vertical);
        int cellCount = (canHorizontal ? 1 : 0) + (canVertical ? 1 : 0);

        if (cellCount > 0)
        {
            float score = settings.MoveToCrossChance / cellCount;

            if (canHorizontal)
                candidates.AddSpecial(this, EnemyAction.MoveTo(horizontal), score, "MoveToCross");
            if (canVertical)
                candidates.AddSpecial(this, EnemyAction.MoveTo(vertical), score, "MoveToCross");
        }

        if (GridVision.HasLineOfSight(context.Cell, context.PlayerCell, enemy.Walls))
            candidates.TryAddBasic(this, EnemyAction.MeleeAttack(1, settings.DamageScale), "Attack");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
    }
}
