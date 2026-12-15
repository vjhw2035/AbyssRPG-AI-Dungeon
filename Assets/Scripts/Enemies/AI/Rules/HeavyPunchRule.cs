using System.Collections.Generic;
using UnityEngine;

// 강펀치 (전투 후보, HeavyPunchSettings가 있는 적만, 예고형, Golem2 보스). 3턴에 걸친다:
//   예고 턴: 4방향 × 좌우 주먹 8가지 중 플레이어가 착탄점 ◎ 주변 3×3(◎ 포함 9칸, 20칸 안) 안에 드는 것이 있으면
//            예고 후보(점수 = chance, 분노 배율). 보스 인접 8칸은 항상 어느 하나의 3×3 안이다.
//            여러 개면 플레이어가 착탄점 ◎에 가장 가까운 것, 같으면 정면이 플레이어 쪽인 것. 방향·주먹·◎·20칸을 이때 고정하고
//            빨간 칸은 숨긴다(◎ 표시만, TelegraphHidden).
//   기 모으기 턴: 아무것도 하지 않고 빨간 칸 20칸을 드러낸다.
//   실행 턴: 플레이어가 20칸 안이면 일반 강타(공격력 × damageScale), 아니면 헛침. 다른 적은 맞지 않는다.
//   진행 중에는 점수 10의 후보만 넣어 다른 행동이 끼지 않는다. 보스 자기 턴에만 단계가 넘어간다(얼음·기절이면 늦어짐).
//   쿨타임은 예고할 때 cooldownTurns + 1 (예고 턴 기준, 다른 예고 기술과 같은 +1 규칙).
public class HeavyPunchRule : ICombatOption
{
    // 정면이 위·오른주먹 기준 (옆, 앞) 칸. 옆 +는 주먹 쪽. ◎ = (1, 2). 인계 문서 도식과 예고 PNG 0번 프레임 모양
    public static readonly Vector2Int[] Pattern =
    {
        new(0, 4), new(1, 4), new(2, 4),
        new(-1, 3), new(0, 3), new(1, 3), new(2, 3), new(3, 3),
        new(-1, 2), new(0, 2), new(1, 2), new(2, 2), new(3, 2),
        new(-1, 1), new(0, 1), new(1, 1), new(2, 1), new(3, 1),
        new(1, 0), new(2, 0)
    };

    public static readonly Vector2Int Target = new(1, 2);

    private static readonly Vector3Int[] Facings = { Vector3Int.up, Vector3Int.right, Vector3Int.down, Vector3Int.left };
    private readonly List<Vector3Int> scratch = new List<Vector3Int>(Pattern.Length);

    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (!context.IsHostile || !context.Enemy.TryGetSettings(out HeavyPunchSettings settings))
            return;

        EnemyMemory memory = context.Memory;

        if (memory.PendingWindUp == EnemyWindUp.HeavyPunch)
        {
            if (memory.HeavyPunchStage == 0)
                candidates.AddSpecial(this, EnemyAction.WindUp(memory.HeavyPunchTarget), 10f, "HeavyPunchCharge");
            else
                candidates.AddSpecial(this, EnemyAction.HeavyPunch(memory.HeavyPunchTarget,
                    EnemyTelegraph.Contains(memory, context.PlayerCell), settings.DamageScale), 10f, "HeavyPunch");
            return;
        }

        if (!context.IsVisible || memory.PendingWindUp != EnemyWindUp.None || memory.HeavyPunchCooldownRemaining > 0 ||
            !TryChoose(context.Enemy, context.PlayerCell, scratch, out Vector3Int facing, out bool leftFist))
            return;

        float score = BossRage.Apply(settings.Chance, context.Enemy);
        candidates.AddSpecial(this, EnemyAction.WindUp(TargetCell(context.Cell, facing, leftFist)), score, "HeavyPunchWindUp");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
        if (!context.Enemy.TryGetSettings(out HeavyPunchSettings settings))
            return;

        EnemyController enemy = context.Enemy;
        EnemyMemory memory = context.Memory;

        if (chosen.Action.Type == EnemyActionType.HeavyPunch)
        {
            EnemyTelegraph.Clear(memory);
            return;
        }

        if (chosen.Action.Type != EnemyActionType.WindUp)
            return;

        // 기 모으기 턴: 숨겨 둔 20칸을 드러낸다
        if (memory.PendingWindUp == EnemyWindUp.HeavyPunch)
        {
            memory.HeavyPunchStage = 1;
            memory.TelegraphHidden = false;
            memory.TelegraphVersion++;
            return;
        }

        if (!TryChoose(enemy, context.PlayerCell, scratch, out Vector3Int facing, out bool leftFist))
            return;

        EnemyTelegraph.Begin(memory, EnemyWindUp.HeavyPunch);
        memory.TelegraphCells.AddRange(scratch);
        memory.TelegraphHidden = true;
        memory.HeavyPunchStage = 0;
        memory.HeavyPunchLeftFist = leftFist;
        memory.HeavyPunchTarget = TargetCell(context.Cell, facing, leftFist);
        memory.HeavyPunchCooldownRemaining = settings.CooldownTurns + 1;
        GameSfx.PlayFrom(SfxId.Telegraph, enemy);
    }

    // 8가지 중 플레이어가 ◎ 주변 3×3 안(피해 칸이기도 함)에 드는 것을 고른다. cells에 고른 것의 피해 칸(걸을 수 있는 칸만)을 채운다
    public static bool TryChoose(EnemyController enemy, Vector3Int playerCell, List<Vector3Int> cells,
        out Vector3Int facing, out bool leftFist)
    {
        facing = Vector3Int.zero;
        leftFist = false;
        int bestDistance = int.MaxValue;
        int bestToward = int.MinValue;
        Vector3Int delta = playerCell - enemy.CurrentCell;

        foreach (Vector3Int f in Facings)
        {
            for (int fist = 0; fist < 2; fist++)
            {
                bool left = fist == 1;
                if (EnemyController.GridDistance(playerCell, TargetCell(enemy.CurrentCell, f, left)) > 1 ||
                    !Covers(enemy, f, left, playerCell))
                    continue;

                Vector3Int toTarget = playerCell - TargetCell(enemy.CurrentCell, f, left);
                int distance = toTarget.x * toTarget.x + toTarget.y * toTarget.y;
                int toward = f.x * delta.x + f.y * delta.y;
                if (distance > bestDistance || (distance == bestDistance && toward <= bestToward))
                    continue;

                bestDistance = distance;
                bestToward = toward;
                facing = f;
                leftFist = left;
            }
        }

        if (facing == Vector3Int.zero)
            return false;

        cells.Clear();
        AddCells(enemy, facing, leftFist, cells);
        return true;
    }

    // 피해 칸: 패턴을 방향·주먹에 맞춰 돌리고, 벽·걸을 수 없는 칸은 뺀다
    public static void AddCells(EnemyController enemy, Vector3Int facing, bool leftFist, List<Vector3Int> cells)
    {
        foreach (Vector2Int offset in Pattern)
        {
            Vector3Int cell = Rotate(enemy.CurrentCell, facing, leftFist, offset);
            if (DungeonCellRules.IsWalkable(cell, enemy.Floor, enemy.Walls))
                cells.Add(cell);
        }
    }

    public static Vector3Int TargetCell(Vector3Int origin, Vector3Int facing, bool leftFist) =>
        Rotate(origin, facing, leftFist, Target);

    // (옆, 앞) → 칸. 오른쪽 = 정면을 시계 방향으로 돌린 쪽. 왼주먹이면 옆을 뒤집는다
    public static Vector3Int Rotate(Vector3Int origin, Vector3Int facing, bool leftFist, Vector2Int offset)
    {
        Vector3Int right = new Vector3Int(facing.y, -facing.x, 0);
        int side = leftFist ? -offset.x : offset.x;
        return origin + right * side + facing * offset.y;
    }

    private static bool Covers(EnemyController enemy, Vector3Int facing, bool leftFist, Vector3Int cell)
    {
        foreach (Vector2Int offset in Pattern)
        {
            if (Rotate(enemy.CurrentCell, facing, leftFist, offset) == cell)
                return DungeonCellRules.IsWalkable(cell, enemy.Floor, enemy.Walls);
        }

        return false;
    }
}
