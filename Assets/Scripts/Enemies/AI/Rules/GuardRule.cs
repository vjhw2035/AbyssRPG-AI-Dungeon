// 방어 자세 (전투 후보): 플레이어가 붙어 있으면 방어 후보를 넣는다 (GuardSettings가 있는 적만). 점수 = guardChance.
// 방어는 자기 다음 턴 시작에 풀리고, 그 뒤 쿨다운 동안은 후보를 넣지 않는다.
public class GuardRule : ICombatOption
{
    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (!context.IsHostile || !context.IsAdjacentToPlayer)
            return;

        if (!context.Enemy.TryGetSettings(out GuardSettings settings))
            return;

        EnemyMemory memory = context.Memory;

        if (memory.IsGuarding || memory.GuardCooldownRemaining != 0)
            return;

        // 상황 배율 (튜닝 에셋이 없으면 기본 확률 그대로)
        CombatSituationTuning tuning = context.Enemy.SituationTuning;
        float score = tuning != null
            ? tuning.Apply(settings.GuardChance, context)
            : settings.GuardChance;

        candidates.AddSpecial(this, EnemyAction.Guard(), score, "Guard");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
    }
}
