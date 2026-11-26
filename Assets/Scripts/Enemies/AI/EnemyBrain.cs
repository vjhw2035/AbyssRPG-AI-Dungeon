using System.Collections.Generic;

// 규칙 기반 의사결정: 규칙을 우선순위 순서대로 검사해서, 조건이 처음 맞는 규칙의 행동을 고른다.
// 어떤 규칙도 맞지 않으면 대기한다.
public class EnemyBrain
{
    private readonly IReadOnlyList<IEnemyRule> rules;

    public EnemyBrain(IReadOnlyList<IEnemyRule> rules)
    {
        this.rules = rules;
    }

    // CombatChoiceRule 안에 묶인 전투 후보 규칙(Guard, MeleeAttack, Retreat 등)은 찾지 못한다.
    // 지금 HasRule로 찾는 것은 InvestigateRule뿐이라 영향이 없다.
    public bool HasRule<T>() where T : IEnemyRule
    {
        foreach (IEnemyRule rule in rules)
        {
            if (rule is T)
                return true;
        }

        return false;
    }

    public EnemyAction Decide(in EnemyContext context)
    {
        foreach (IEnemyRule rule in rules)
        {
            if (rule.TryDecide(context, out EnemyAction action))
                return action;
        }

        return EnemyAction.Wait();
    }
}
