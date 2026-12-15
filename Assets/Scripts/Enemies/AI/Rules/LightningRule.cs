using UnityEngine;

// 번개 직선 (전투 후보, LightningSettings가 있는 적만, 예고형, Gob5):
//   플레이어가 상하좌우·대각 일직선 maxTriggerDistance 안이고 사이 칸이 모두 걸을 수 있으면 예고 후보를 넣는다(적은 막지 않음).
//   예고하면 시전자 다음 칸부터 그 방향으로 벽 앞까지(최대 maxLineCells칸) 붉게 표시한다. 플레이어와 다른 적을 지나 계속 긋는다.
//   다음 턴에 플레이어가 그 칸 안이면 마법 피해(EnemyController.ExecuteSpellHit), 아니면 헛친다.
public class LightningRule : ICombatOption
{
    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (!context.IsHostile || !context.IsVisible ||
            !context.Enemy.TryGetSettings(out LightningSettings settings))
            return;

        EnemyMemory memory = context.Memory;

        if (memory.PendingWindUp == EnemyWindUp.Lightning)
        {
            if (EnemyTelegraph.Contains(memory, context.PlayerCell))
                candidates.AddSpecial(this, EnemyAction.SpellHit(settings.DamageScale, AbyssEnemyAbility.Lightning), 1f, "Lightning");
            else
                candidates.AddSpecial(this, EnemyAction.Wait(), 1f, "Whiff");
            return;
        }

        if (memory.PendingWindUp != EnemyWindUp.None || memory.LightningCooldownRemaining > 0 ||
            !IsClearLine(context, settings.MaxTriggerDistance))
            return;

        float score = BossRage.Apply(settings.Chance, context.Enemy);
        candidates.AddSpecial(this, EnemyAction.WindUp(context.PlayerCell), score, "LightningWindUp");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
        if (!context.Enemy.TryGetSettings(out LightningSettings settings))
            return;

        EnemyController enemy = context.Enemy;
        EnemyMemory memory = context.Memory;

        if (chosen.Action.Type == EnemyActionType.WindUp)
        {
            EnemyTelegraph.Begin(memory, EnemyWindUp.Lightning);
            Vector3Int step = Direction(chosen.Action.TargetCell - context.Cell);
            memory.WindUpDirection = step;

            for (int i = 1; i <= settings.MaxLineCells; i++)
            {
                Vector3Int cell = context.Cell + step * i;
                if (!DungeonCellRules.IsWalkable(cell, enemy.Floor, enemy.Walls))
                    break;
                memory.TelegraphCells.Add(cell);
            }

            EnemyController.SpawnEffect(settings.CastEffect, enemy.transform.position);

            // BeginTurn이 매 턴 1씩 줄이므로 +1: 예고한 턴 T 기준 T+N+1부터 다시 예고할 수 있다
            memory.LightningCooldownRemaining = settings.CooldownTurns + 1;
            return;
        }

        // 실행 턴: 맞든 빗나가든 표시 칸마다 번개가 떨어진다
        if (enemy.MovementGrid != null)
        {
            for (int i = 0; i < memory.TelegraphCells.Count; i++)
            {
                Vector3 point = enemy.MovementGrid.GetCellCenterWorld(memory.TelegraphCells[i]);
                EnemyController.SpawnEffect(settings.ImpactEffect, point, point, Color.white);
            }
        }

        EnemyTelegraph.Clear(memory);

        if (chosen.Action.Type == EnemyActionType.Wait)
            Debug.Log($"{enemy.name} whiffs", enemy);
    }

    // 일직선(상하좌우·대각)이고 1 ≤ 거리 ≤ maxDistance이며, 시전자와 플레이어 사이 칸이 모두 걸을 수 있는 칸인지.
    // 적은 막지 않는다. 대각선은 칸 자체만 보고 모서리 벽은 따지지 않는다.
    private static bool IsClearLine(in EnemyContext context, int maxDistance)
    {
        Vector3Int delta = context.PlayerDelta;
        int distance = context.DistanceToPlayer;

        if (distance < 1 || distance > maxDistance)
            return false;

        if (delta.x != 0 && delta.y != 0 && Mathf.Abs(delta.x) != Mathf.Abs(delta.y))
            return false;

        Vector3Int step = Direction(delta);
        EnemyController enemy = context.Enemy;

        for (int i = 1; i < distance; i++)
        {
            if (!DungeonCellRules.IsWalkable(context.Cell + step * i, enemy.Floor, enemy.Walls))
                return false;
        }

        return true;
    }

    private static Vector3Int Direction(Vector3Int delta)
    {
        return new Vector3Int(System.Math.Sign(delta.x), System.Math.Sign(delta.y), 0);
    }
}
