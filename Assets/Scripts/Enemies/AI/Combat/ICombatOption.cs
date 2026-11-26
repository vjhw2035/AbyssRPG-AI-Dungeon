// 전투 후보 규칙: 행동을 바로 고르지 않고 이번 턴에 가능한 후보를 목록에 넣는다.
// 두뇌를 만들 때 이런 규칙들은 CombatChoiceRule 하나로 묶여 점수로 비교된다.
// 혼자 쓰일 때(TryDecide)는 CombatChoiceRule.DecideSingle로 자기 하나만 넣은 비교를 한다.
public interface ICombatOption : IEnemyRule
{
    void AddCandidates(in EnemyContext context, CombatCandidates candidates);

    // 이 규칙이 넣은 후보가 뽑혔을 때만 불린다. 상태 변경(쿨다운 등)은 여기서 한다.
    void OnChosen(in EnemyContext context, in CombatCandidate chosen);
}
