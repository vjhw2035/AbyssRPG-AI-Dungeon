using UnityEngine;

// 내려찍기 (전투 후보, CrushingBlowSettings가 있는 적만, 예고형):
//   인접하면 기합 후보(점수 = windUpChance)를 넣는다. 기합하면 칸 3개를 고정해 붉게 표시한다.
//     상하좌우: 플레이어 칸과 수직 양옆 (일직선 3칸) / 대각선: 플레이어 칸과 둘 다에 붙은 2칸 (ㄱ자)
//   다음 턴에 플레이어가 표시 칸 안에 있으면 강타, 아니면 헛스윙. 인접 여부는 다시 보지 않는다.
public class CrushingBlowRule : ICombatOption
{
    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (!context.IsHostile || !context.IsVisible ||
            !context.Enemy.TryGetSettings(out CrushingBlowSettings settings))
            return;

        EnemyMemory memory = context.Memory;

        // 기합한 다음 턴: 강타 또는 헛스윙 (다른 몫이 0이라 난수 없이 결정된다)
        if (memory.PendingWindUp == EnemyWindUp.CrushingBlow)
        {
            if (EnemyTelegraph.Contains(memory, context.PlayerCell))
                candidates.AddSpecial(this, EnemyAction.MeleeAttack(1, settings.DamageScale, specialMelee: true), 1f, "CrushingBlow");
            else
                candidates.AddSpecial(this, EnemyAction.Wait(), 1f, "Whiff");
            return;
        }

        if (memory.PendingWindUp != EnemyWindUp.None || memory.CrushingBlowCooldownRemaining > 0)
            return;

        if (context.IsAdjacentToPlayer)
            candidates.AddSpecial(this, EnemyAction.WindUp(context.PlayerCell), settings.WindUpChance, "BlowWindUp");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
        if (!context.Enemy.TryGetSettings(out CrushingBlowSettings settings))
            return;

        EnemyMemory memory = context.Memory;

        if (chosen.Action.Type == EnemyActionType.WindUp)
        {
            EnemyTelegraph.Begin(memory, EnemyWindUp.CrushingBlow);
            AddBlowCells(context.Enemy, chosen.Action.TargetCell);
            // BeginTurn이 매 턴 1씩 줄이므로 +1: 기합한 턴 T 기준 T+N+1부터 다시 기합할 수 있다
            memory.CrushingBlowCooldownRemaining = settings.CooldownTurns + 1;
            return;
        }

        // 실행 턴: 맞든 빗나가든 예고 중심 칸(기합 때 플레이어 칸, 첫 칸)에 내려찍는 이펙트를 재생한다. 칸을 지우기 전에.
        EnemyController enemy = context.Enemy;
        if (memory.TelegraphCells.Count > 0 && enemy.MovementGrid != null)
        {
            Vector3 at = enemy.MovementGrid.GetCellCenterWorld(memory.TelegraphCells[0]);
            Vector3 direction = (at - enemy.transform.position).normalized;
            EnemyController.SpawnEffect(settings.SwingEffect, at - direction, at, Color.white);
        }

        EnemyTelegraph.Clear(memory);

        if (chosen.Action.Type == EnemyActionType.Wait)
            Debug.Log($"{context.Enemy.name} whiffs", context.Enemy);
    }

    // 내려찍기 칸 3개 (벽 칸은 빼고, 다른 적이 선 칸은 넣는다)
    public static void AddBlowCells(EnemyController enemy, Vector3Int playerCell)
    {
        Vector3Int d = playerCell - enemy.CurrentCell;

        if (d.x == 0 || d.y == 0)
        {
            Vector3Int perpendicular = new Vector3Int(d.y, d.x, 0);
            EnemyTelegraph.AddIfWalkable(enemy, playerCell);
            EnemyTelegraph.AddIfWalkable(enemy, playerCell + perpendicular);
            EnemyTelegraph.AddIfWalkable(enemy, playerCell - perpendicular);
        }
        else
        {
            EnemyTelegraph.AddIfWalkable(enemy, playerCell);
            EnemyTelegraph.AddIfWalkable(enemy, enemy.CurrentCell + new Vector3Int(d.x, 0, 0));
            EnemyTelegraph.AddIfWalkable(enemy, enemy.CurrentCell + new Vector3Int(0, d.y, 0));
        }
    }
}
