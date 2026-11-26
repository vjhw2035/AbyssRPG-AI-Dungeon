using System.Collections.Generic;
using UnityEngine;

// 순찰: 플레이어를 모를 때 시작 지점 주변(patrolRadius)을 확률적으로 한 칸씩 돌아다닌다.
public class PatrolRule : IEnemyRule
{
    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        action = default;

        if (context.IsHostile)
            return false;

        EnemyController enemy = context.Enemy;

        if (!enemy.EnablePatrol || Random.value > enemy.PatrolMoveChance)
        {
            action = EnemyAction.Wait(recheckDetection: true);
            return true;
        }

        Vector3Int direction = PickPatrolDirection(enemy);
        action = direction == Vector3Int.zero
            ? EnemyAction.Wait(recheckDetection: true)
            : EnemyAction.MoveTo(enemy.CurrentCell + direction, recheckDetection: true);
        return true;
    }

    private static Vector3Int PickPatrolDirection(EnemyController enemy)
    {
        Vector3Int origin = enemy.Memory.PatrolOrigin;
        List<Vector3Int> choices = new();

        foreach (Vector3Int direction in EnemyController.CardinalDirectionArray)
        {
            Vector3Int next = enemy.CurrentCell + direction;

            if (Mathf.Abs(next.x - origin.x) > enemy.PatrolRadius ||
                Mathf.Abs(next.y - origin.y) > enemy.PatrolRadius)
                continue;

            if (enemy.CanMoveTo(next))
                choices.Add(direction);
        }

        if (choices.Count == 0)
            return Vector3Int.zero;

        return choices[Random.Range(0, choices.Count)];
    }
}
