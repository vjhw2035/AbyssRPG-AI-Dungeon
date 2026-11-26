using UnityEngine;

// 포위: 무리에 속한 근접 적이 플레이어 주변의 자기 칸으로 흩어져 다가간다.
// 무리가 없거나 맡을 칸이 없으면 Chase로 넘긴다.
public class SurroundRule : IEnemyRule
{
    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        action = default;

        EnemyController enemy = context.Enemy;

        if (!context.IsHostile || enemy.Pack == null || enemy.CombatStyle != EnemyCombatStyle.Melee)
            return false;

        if (!enemy.Pack.TryGetSlot(enemy, context.PlayerCell, out Vector3Int slot))
            return false;

        if (slot == context.Cell)
        {
            action = EnemyAction.Wait();
            return true;
        }

        if (!EnemyPathing.TryGetStep(enemy, slot, out Vector3Int step))
            return false;

        action = EnemyAction.MoveTo(step);
        return true;
    }
}
