// 근접 공격 (전투 후보): 플레이어가 무기 사거리 안에 있으면 기본 공격을 후보로 넣는다.
public class MeleeAttackRule : ICombatOption
{
    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (candidates.HasBasic || !context.IsHostile || context.Player == null || !context.Enemy.CanBasicMeleeAttack(context.PlayerCell))
            return;

        candidates.TryAddBasic(this, EnemyAction.MeleeAttack(), "Attack");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
    }
}
