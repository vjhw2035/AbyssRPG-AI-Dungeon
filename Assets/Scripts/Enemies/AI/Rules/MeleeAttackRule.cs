// 근접 공격 (전투 후보): 플레이어가 주변 8칸 안에 있으면 1회 100% 공격을 기본 후보로 넣는다.
public class MeleeAttackRule : ICombatOption
{
    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (candidates.HasBasic || !context.IsHostile || !context.IsAdjacentToPlayer)
            return;

        candidates.TryAddBasic(this, EnemyAction.MeleeAttack(), "Attack");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
    }
}
