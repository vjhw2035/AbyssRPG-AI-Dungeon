using UnityEngine;

// 화면 밖 대기: 플레이어가 볼 수 없는 적은 기습 공격을 하지 않는다.
// 플레이어 옆이면 그 자리에서 기다린다.
// 원거리 적은 사거리 안이어도 플레이어 화면에 들어올 때까지 다가간다.
// 벽 모서리에서는 적만 플레이어를 볼 수 있어, 멈추면 쏘지도 못하고 서 있게 된다.
public class HoldWhenHiddenRule : IEnemyRule
{
    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        action = default;

        if (context.IsVisible || !context.IsHostile)
            return false;

        EnemyController enemy = context.Enemy;
        bool ranged = enemy.CombatStyle == EnemyCombatStyle.Ranged;
        Vector3Int delta = context.PlayerCell - context.Cell;

        if (Mathf.Abs(delta.x) <= 1 && Mathf.Abs(delta.y) <= 1)
        {
            action = EnemyAction.Wait();
            return true;
        }

        if (!ranged || context.DistanceToPlayer > enemy.RangedAttackRange)
            return false;

        action = EnemyPathing.TryGetStep(enemy, context.PlayerCell, out Vector3Int step)
            ? EnemyAction.MoveTo(step)
            : EnemyAction.Wait();
        return true;
    }
}
