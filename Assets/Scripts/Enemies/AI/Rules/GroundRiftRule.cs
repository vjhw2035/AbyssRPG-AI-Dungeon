using System.Collections.Generic;
using UnityEngine;

// 지면 가르기 (전투 후보, GroundRiftSettings가 있는 적만, 예고형, Golem4). InfernoRule처럼 여러 턴에 걸쳐 번진다.
//   시작: 플레이어가 보이고(시야선) 상하좌우·대각 일직선 minRange~maxRange칸이면 예고 후보(점수 = chance)를 넣는다.
//   예고하면 Golem4 다음 칸부터 플레이어 쪽으로 length칸을 한 번에 붉게 표시한다. 벽·막힌 칸 앞에서 끊기고, 다른 적 칸은 지나간다.
//   다음 턴부터 매 턴: 남은 예고 칸 중 가까운 cellsPerTurn칸이 갈라지고 예고에서 지워진다(남은 붉은 칸이 아직 위험한 곳).
//   이번 턴에 갈라진 칸에 플레이어가 있으면 마법 피해(SpellHit, 공격력 × damageScale). 한 번 쓸 때 한 번만 맞는다. 다른 적은 맞지 않는다.
//   번지는 동안 Golem4는 움직이거나 다른 공격을 하지 않는다 (점수 10의 후보만 넣는다).
//   쿨타임은 예고할 때 "번지는 턴 수 + cooldownTurns + 1"로 정한다 = 마지막 칸이 갈라진 턴부터 cooldownTurns (+1 규칙).
//   그래서 도중에 예고가 지워져도(사망·전투 종료) 바로 다시 쓰지 않는다.
public class GroundRiftRule : ICombatOption
{
    private static readonly List<Vector3> BladePoints = new(4);
    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (!context.IsHostile || !context.Enemy.TryGetSettings(out GroundRiftSettings settings))
            return;

        EnemyMemory memory = context.Memory;

        // 번지는 중: 반드시 다음 칸들을 가른다. 이번에 갈라질 칸에 플레이어가 있으면 맞힌다
        if (memory.PendingWindUp == EnemyWindUp.GroundRift)
        {
            if (!memory.GroundRiftPlayerHit && CracksThisTurn(memory, settings, context.PlayerCell))
                candidates.AddSpecial(this, EnemyAction.SpellHit(settings.DamageScale, AbyssEnemyAbility.GroundRift), 10f, "GroundRiftHit");
            else
                candidates.AddSpecial(this, EnemyAction.Wait(), 10f, "GroundRiftCrack");
            return;
        }

        if (!context.IsVisible || memory.PendingWindUp != EnemyWindUp.None || memory.GroundRiftCooldownRemaining > 0 ||
            context.DistanceToPlayer < settings.MinRange || context.DistanceToPlayer > settings.MaxRange ||
            !TryGetDirection(context.PlayerDelta, out Vector3Int direction) ||
            !GridVision.HasLineOfSight(context.Cell, context.PlayerCell, context.Enemy.Walls) ||
            TraceLine(context.Enemy, direction, settings.Length, null) == 0)
            return;

        candidates.AddSpecial(this, EnemyAction.WindUp(context.Cell + direction), settings.Chance, "GroundRiftWindUp");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
        if (!context.Enemy.TryGetSettings(out GroundRiftSettings settings))
            return;

        EnemyController enemy = context.Enemy;
        EnemyMemory memory = context.Memory;

        if (chosen.Action.Type == EnemyActionType.WindUp)
        {
            EnemyTelegraph.Begin(memory, EnemyWindUp.GroundRift);
            memory.GroundRiftDirection = chosen.Action.TargetCell - context.Cell;
            memory.GroundRiftStep = 0;
            memory.GroundRiftPlayerHit = false;
            memory.GroundRiftCellSteps.Clear();
            int cells = settings.SideLines
                ? MarkThreeLines(enemy, memory.GroundRiftDirection, settings, memory)
                : TraceLine(enemy, memory.GroundRiftDirection, settings.Length, memory.TelegraphCells);
            int crackTurns = (cells + settings.CellsPerTurn - 1) / settings.CellsPerTurn;
            memory.GroundRiftCooldownRemaining = crackTurns + settings.CooldownTurns + 1;

            if (!enemy.SkillMotionDrawsSpell(out _))
                EnemyController.SpawnEffect(settings.CastEffect, enemy.transform.position, enemy.transform.position, Color.white);
            GameSfx.PlayFrom(SfxId.Telegraph, enemy);
            return;
        }

        // 갈라지는 턴: 가까운 칸부터 cellsPerTurn칸을 예고에서 지우며 균열 이펙트를 낸다 (피해는 SpellHit 행동이 준다)
        if (chosen.Action.Type == EnemyActionType.SpellHit)
            memory.GroundRiftPlayerHit = true;

        int count = CellsThisTurn(memory, settings);
        if (enemy.MovementGrid != null && enemy.SkillMotionDrawsSpell(out BossSkillMotion motion))
        {
            // 돌칼날 연출(Golem4): 칸마다 진행축에 맞는 솟는 칼날. 피해 표시는 칼날이 가장 높이 솟는 순간으로 늦춘다
            BladePoints.Clear();
            for (int i = 0; i < count; i++)
                BladePoints.Add(enemy.MovementGrid.GetCellCenterWorld(memory.TelegraphCells[i]));
            float peak = motion.PlayBladeCracks(BladePoints, memory.GroundRiftDirection, memory.GroundRiftStep == 0,
                count == memory.TelegraphCells.Count);
            if (chosen.Action.Type == EnemyActionType.SpellHit)
                enemy.SpellHitLeadTime = peak;
        }
        else
        {
            for (int i = 0; i < count; i++)
            {
                if (enemy.MovementGrid != null)
                {
                    Vector3 point = enemy.MovementGrid.GetCellCenterWorld(memory.TelegraphCells[i]);
                    EnemyController.SpawnEffect(settings.CrackEffect, point, point, Color.white);
                }
            }
        }
        memory.TelegraphCells.RemoveRange(0, count);
        if (memory.GroundRiftCellSteps.Count >= count)
            memory.GroundRiftCellSteps.RemoveRange(0, count);
        memory.TelegraphVersion++;
        memory.GroundRiftStep += count;
        GameSfx.PlayFrom(SfxId.FireballImpact, enemy);

        if (memory.TelegraphCells.Count == 0)
            EnemyTelegraph.Clear(memory);
    }

    // 이번 턴에 갈라질 칸(남은 예고의 앞 cellsPerTurn칸)에 cell이 있는지
    public static bool CracksThisTurn(EnemyMemory memory, GroundRiftSettings settings, Vector3Int cell)
    {
        int count = CellsThisTurn(memory, settings);
        for (int i = 0; i < count; i++)
        {
            if (memory.TelegraphCells[i] == cell)
                return true;
        }

        return false;
    }

    // 이번 턴에 갈라질 칸 수 (남은 예고의 앞쪽). 한 줄이면 cellsPerTurn칸,
    // 세 줄이면 남은 칸 중 가장 가까운 단계부터 cellsPerTurn단계 안의 칸 전부 (세 줄이 같은 거리만큼 함께 진행)
    public static int CellsThisTurn(EnemyMemory memory, GroundRiftSettings settings)
    {
        List<int> steps = memory.GroundRiftCellSteps;
        int total = memory.TelegraphCells.Count;
        if (steps.Count != total || total == 0)
            return Mathf.Min(settings.CellsPerTurn, total);

        int last = steps[0] + settings.CellsPerTurn - 1;
        int count = 0;
        while (count < total && steps[count] <= last)
            count++;
        return count;
    }

    // 세 줄: 가운데 줄 + 진행 방향에 수직(대각이면 대각 기준)으로 gap칸 떨어진 양옆 줄. 줄마다 걸을 수 없는 칸에서 끊긴다.
    // 예고 칸은 단계 순서(1단계 세 줄 → 2단계 세 줄 …)로 넣는다. 가장 긴 줄의 칸 수를 돌려준다(진행 턴 수 계산용)
    public static int MarkThreeLines(EnemyController enemy, Vector3Int direction, GroundRiftSettings settings, EnemyMemory memory)
    {
        Vector3Int side = new Vector3Int(-direction.y, direction.x, 0) * settings.SideLineGap;
        Vector3Int[] origins = { enemy.CurrentCell, enemy.CurrentCell + side, enemy.CurrentCell - side };
        bool[] open = { true, true, true };
        int longest = 0;
        for (int step = 1; step <= settings.Length; step++)
        {
            for (int line = 0; line < origins.Length; line++)
            {
                if (!open[line])
                    continue;
                Vector3Int cell = origins[line] + direction * step;
                if (!DungeonCellRules.IsWalkable(cell, enemy.Floor, enemy.Walls))
                {
                    open[line] = false;
                    continue;
                }
                memory.TelegraphCells.Add(cell);
                memory.GroundRiftCellSteps.Add(step);
                longest = Mathf.Max(longest, step);
            }
        }
        return longest;
    }

    // 상하좌우·대각 일직선이면 8방향 단위 방향을 돌려준다
    public static bool TryGetDirection(Vector3Int delta, out Vector3Int direction)
    {
        direction = Vector3Int.zero;
        int ax = Mathf.Abs(delta.x), ay = Mathf.Abs(delta.y);
        if ((ax == 0 && ay == 0) || (ax != 0 && ay != 0 && ax != ay))
            return false;

        direction = new Vector3Int(System.Math.Sign(delta.x), System.Math.Sign(delta.y), 0);
        return true;
    }

    // 시전자 다음 칸부터 direction으로 최대 maxCells칸. 걸을 수 없는 칸(벽·막힌 소품·바닥 없음) 앞에서 끊긴다.
    // 다른 적이 있는 칸은 지나간다. cells가 있으면 가까운 칸부터 넣는다. 칸 수를 돌려준다.
    public static int TraceLine(EnemyController enemy, Vector3Int direction, int maxCells, List<Vector3Int> cells)
    {
        Vector3Int cell = enemy.CurrentCell;
        for (int i = 0; i < maxCells; i++)
        {
            cell += direction;
            if (!DungeonCellRules.IsWalkable(cell, enemy.Floor, enemy.Walls))
                return i;

            cells?.Add(cell);
        }

        return maxCells;
    }
}
