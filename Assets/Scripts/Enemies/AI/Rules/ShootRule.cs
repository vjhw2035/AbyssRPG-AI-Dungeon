// 사격 (전투 후보): 사거리 안이고 벽·아군에 막히지 않은 사선이 있으면 사격을 기본 후보로 넣는다.
// 사선은 EnemyContext.HasClearShot 하나로 공유한다.
public class ShootRule : ICombatOption
{
    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (candidates.HasBasic ||
            !context.IsHostile ||
            context.DistanceToPlayer > context.Enemy.RangedAttackRange ||
            !context.HasClearShot)
            return;

        candidates.TryAddBasic(this, EnemyAction.RangedAttack(), "Shoot");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
    }
}
