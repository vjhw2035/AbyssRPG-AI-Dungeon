using UnityEngine;

// 추적: A* 경로로 플레이어에게 한 칸 다가간다. 경로가 없으면 기다린다.
public class ChaseRule : IEnemyRule
{
    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        action = default;

        if (!context.IsHostile)
            return false;

        action = EnemyPathing.TryGetStep(context.Enemy, context.PlayerCell, out Vector3Int step)
            ? EnemyAction.MoveTo(step)
            : EnemyAction.Wait();
        return true;
    }
}
