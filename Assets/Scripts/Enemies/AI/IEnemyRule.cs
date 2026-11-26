// 행동 규칙 하나 = "조건 → 행동".
// 조건이 맞으면 action을 채우고 true를 돌려준다. 맞지 않으면 false → EnemyBrain이 다음 규칙을 검사한다.
public interface IEnemyRule
{
    bool TryDecide(in EnemyContext context, out EnemyAction action);
}
