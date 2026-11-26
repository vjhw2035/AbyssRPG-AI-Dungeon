// 전투 후보 하나.
//   특수 후보: 확률로 하는 행동. Score가 곧 점수(0~1)다.
//   기본 후보: 특수 행동을 하지 않을 때 하는 행동. 점수는 고를 때 "1 - 특수 점수 합"으로 정해진다.
public readonly struct CombatCandidate
{
    public readonly EnemyAction Action;
    public readonly float Score;
    public readonly bool IsBasic;
    public readonly ICombatOption Owner;
    public readonly string Label;

    public CombatCandidate(EnemyAction action, float score, bool isBasic, ICombatOption owner, string label)
    {
        Action = action;
        Score = score;
        IsBasic = isBasic;
        Owner = owner;
        Label = label;
    }
}
