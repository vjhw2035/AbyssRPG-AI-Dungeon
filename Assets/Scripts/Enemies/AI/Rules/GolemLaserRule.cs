using System.Collections.Generic;
using UnityEngine;

// 레이저 (전투 후보, GolemLaserSettings가 있는 적만, 예고형, Golem5):
//   플레이어가 보이고(시야선) maxLineCells 안이면 예고 후보를 넣는다. 상하좌우·대각으로 정렬하지 않아도 된다.
//   예고하면 시전자에서 플레이어 칸을 지나 벽 앞까지(최대 maxLineCells칸) 곧은 선을 붉게 표시한다. 다른 적은 지나간다.
//   선 칸은 GridVision.HasLineOfSight와 같은 선 긋기(브레즌햄)로 고르므로, 보이는 플레이어 칸은 항상 선 안에 든다.
//   다음 턴에 플레이어가 그 칸 안이면 마법 피해(EnemyController.ExecuteSpellHit), 아니면 헛친다.
public class GolemLaserRule : ICombatOption
{
    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (!context.IsHostile || !context.IsVisible ||
            !context.Enemy.TryGetSettings(out GolemLaserSettings settings))
            return;

        EnemyMemory memory = context.Memory;

        if (memory.PendingWindUp == EnemyWindUp.GolemLaser)
        {
            if (EnemyTelegraph.Contains(memory, context.PlayerCell))
                candidates.AddSpecial(this, EnemyAction.SpellHit(settings.DamageScale, AbyssEnemyAbility.GolemLaser), 1f, "GolemLaser");
            else
                candidates.AddSpecial(this, EnemyAction.Wait(), 1f, "Whiff");
            return;
        }

        if (memory.PendingWindUp != EnemyWindUp.None || memory.GolemLaserCooldownRemaining > 0 ||
            context.DistanceToPlayer < 1 || context.DistanceToPlayer > settings.MaxLineCells ||
            !TraceLine(context.Enemy, context.PlayerCell, settings.MaxLineCells, null))
            return;

        candidates.AddSpecial(this, EnemyAction.WindUp(context.PlayerCell), settings.Chance, "GolemLaserWindUp");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
        if (!context.Enemy.TryGetSettings(out GolemLaserSettings settings))
            return;

        EnemyController enemy = context.Enemy;
        EnemyMemory memory = context.Memory;

        if (chosen.Action.Type == EnemyActionType.WindUp)
        {
            EnemyTelegraph.Begin(memory, EnemyWindUp.GolemLaser);
            TraceLine(enemy, chosen.Action.TargetCell, settings.MaxLineCells, memory.TelegraphCells);
            if (enemy.TryGetComponent(out GolemLaserVisual beam)) beam.BeginCharge(enemy, memory.TelegraphCells);
            else EnemyController.SpawnEffect(settings.CastEffect, enemy.transform.position, enemy.transform.position, Color.white);

            // BeginTurn이 매 턴 1씩 줄이므로 +1: 예고한 턴 T 기준 T+N+1부터 다시 예고할 수 있다
            memory.GolemLaserCooldownRemaining = settings.CooldownTurns + 1;
            return;
        }

        // 발사 턴: 맞든 빗나가든 선 칸마다 이펙트가 터진다
        if (enemy.TryGetComponent(out GolemLaserVisual beamView)) beamView.Fire(enemy, memory.TelegraphCells);
        else if (enemy.MovementGrid != null)
        {
            for (int i = 0; i < memory.TelegraphCells.Count; i++)
            {
                Vector3 point = enemy.MovementGrid.GetCellCenterWorld(memory.TelegraphCells[i]);
                EnemyController.SpawnEffect(settings.ImpactEffect, point, point, Color.white);
            }
        }

        EnemyTelegraph.Clear(memory);

        if (chosen.Action.Type == EnemyActionType.Wait)
            Debug.Log($"{enemy.name} laser misses", enemy);
    }

    // 시전자 칸에서 target 쪽으로 곧은 선을 최대 maxCells칸(8방향 거리) 긋는다. target을 지나서도 계속 긋는다.
    // 시야를 막는 칸(벽·불투명 소품)이나 바닥이 없는 칸에서 멈춘다. 걷지 못하는 소품 칸은 표시하지 않고 지나간다.
    // cells가 있으면 표시할 칸을 넣는다. target 칸에 닿았는지 돌려준다.
    // 선 긋기는 GridVision.HasLineOfSight와 같은 순서라 target까지의 칸이 그 시야선과 같다.
    public static bool TraceLine(EnemyController enemy, Vector3Int target, int maxCells, List<Vector3Int> cells)
    {
        Vector3Int start = enemy.CurrentCell;
        int dx = Mathf.Abs(target.x - start.x), dy = Mathf.Abs(target.y - start.y);
        int stepX = start.x < target.x ? 1 : -1;
        int stepY = start.y < target.y ? 1 : -1;
        int error = dx - dy;
        int x = start.x, y = start.y;
        bool reached = false;

        if (dx == 0 && dy == 0)
            return false;

        for (int i = 0; i < maxCells; i++)
        {
            int twice = error * 2;
            if (twice > -dy) { error -= dy; x += stepX; }
            if (twice < dx) { error += dx; y += stepY; }

            Vector3Int cell = new Vector3Int(x, y, 0);
            if (DungeonCellRules.BlocksVision(cell, enemy.Walls) || enemy.Floor == null || !enemy.Floor.HasTile(cell))
                break;

            if (cell == target)
                reached = true;

            if (cells != null && DungeonCellRules.IsWalkable(cell, enemy.Floor, enemy.Walls))
                cells.Add(cell);
        }

        return reached;
    }
}
