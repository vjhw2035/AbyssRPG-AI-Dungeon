using UnityEngine;

// 돌진 (전투 후보, ChargeSettings가 있는 적만):
//   플레이어가 상하좌우 일직선 2~4칸이고 사이가 비어 있으면 예고 후보(점수 = windUpChance)를 넣는다.
//   예고하면 돌진할 직선 칸을 붉게 표시한다(EnemyTelegraph).
//   예고한 다음 턴에는 돌진 후보(점수 1)만 넣는다. 벽·다른 적·최대 칸 수에 막힐 때까지 직선으로 달린다.
//   플레이어에게 부딪히면 그 앞에서 멈춰 한 대 치고, 빗나가면 다음 자기 턴에 허덕인다.
//   폭 3(ChargeSettings.width, Golem2): 가운데 줄 양옆 1칸도 예고·피해 칸. 옆줄의 플레이어도 예고 후보이고,
//   보스가 그 열을 지나갈 때 멈추지 않고 친다. 가운데 줄 앞이 실제 벽이면 wallStaggerTurns만큼 허덕인다.
//   어느 각도(aimAnyAngle, Golem2): 거리 min~max·시야선이면 플레이어 쪽 곧은 선(8방향 걸음)을 긋고 그 선을 달린다.
//   대각 걸음은 옆 두 칸 중 하나라도 막혀 있으면(벽 모서리) 그 앞에서 멈춘다. 일직선이면 지금과 같은 선이 된다.

// 돌진이 멈춘 이유 (EnemyController.ChargeTo가 실제 이동 뒤 정한다. 연출·벽 충돌 허덕임이 쓴다)
public enum ChargeStopReason
{
    MaxCells,   // 최대 칸 수를 다 달렸다
    Wall,       // 가운데 줄 다음 칸이 실제 벽 타일
    Blocked     // 플레이어·다른 적·장애물·바닥 없는 칸
}

public class ChargeRule : ICombatOption
{
    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (!context.IsHostile || !context.IsVisible ||
            !context.Enemy.TryGetSettings(out ChargeSettings settings))
            return;

        EnemyMemory memory = context.Memory;

        // 예고한 다음 턴: 돌진만 한다 (다른 몫이 0이라 난수 없이 결정된다)
        if (memory.PendingWindUp == EnemyWindUp.Charge)
        {
            Vector3Int stop = settings.AimAnyAngle
                ? TracePath(context.Enemy, memory.ChargeAim, PathLength(settings, memory.ChargeAim), settings.SideCells, out bool hitsPlayer)
                : TraceCharge(context.Enemy, memory.WindUpDirection, settings.MaxChargeCells, settings.SideCells, out hitsPlayer);
            candidates.AddSpecial(this, EnemyAction.Charge(stop, hitsPlayer, settings.DamageScale), 1f, "Charge");
            return;
        }

        if (memory.PendingWindUp != EnemyWindUp.None || memory.ChargeCooldownRemaining > 0)
            return;

        Vector3Int direction;
        bool inLine = settings.AimAnyAngle
            ? TryGetAimLine(context, settings.MinTriggerDistance, settings.MaxTriggerDistance, out direction)
            : settings.SideCells > 0
            ? TryGetWideLine(context, settings.MinTriggerDistance, settings.MaxTriggerDistance, settings.SideCells, out direction)
            : TryGetClearLine(context, settings.MinTriggerDistance, settings.MaxTriggerDistance, out direction);
        if (!inLine)
            return;

        // 분노(BossRageSettings)가 있는 적만 배율. 지금 돌진과 분노를 함께 가진 프리팹은 Golem2뿐이다 (골렘 2차 3-1)
        float score = BossRage.Apply(Mathf.Clamp01(settings.WindUpChance + PresentationCombatSettings.RangedTargetBonus(context.Enemy)), context.Enemy);
        candidates.AddSpecial(this, EnemyAction.WindUp(context.Cell + direction), score, "ChargeWindUp");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
        if (!context.Enemy.TryGetSettings(out ChargeSettings settings))
            return;

        EnemyMemory memory = context.Memory;

        if (chosen.Action.Type == EnemyActionType.WindUp)
        {
            EnemyTelegraph.Begin(memory, EnemyWindUp.Charge);
            memory.WindUpDirection = chosen.Action.TargetCell - context.Cell;
            memory.ChargeAim = context.PlayerDelta;
            AddChargeTelegraph(context.Enemy, settings);
            // BeginTurn이 매 턴 1씩 줄이므로 +1: 예고한 턴 T 기준 T+N+1부터 다시 예고할 수 있다
            memory.ChargeCooldownRemaining = settings.CooldownTurns + 1;
        }
        else if (chosen.Action.Type == EnemyActionType.Charge)
        {
            EnemyTelegraph.Clear(memory);

            if (chosen.Action.HitCount == 0)
                memory.StaggerTurnsRemaining = settings.StaggerTurns;
        }
    }

    // 예고 칸: 예고 방향으로 걸을 수 있고 다른 적이 없는 칸을 최대 maxCells칸까지 잇는다.
    // 플레이어 칸도 넣고 그 뒤로도 계속 긋는다 (플레이어가 비키면 벽까지 달리기 때문).
    // sideCells > 0이면 가운데 줄 각 칸의 양옆 sideCells칸 중 걸을 수 있는 칸도 넣는다 (예고와 피해가 같은 칸)
    public static void AddChargeLine(EnemyController enemy, Vector3Int direction, int maxCells, int sideCells = 0)
    {
        Vector3Int side = new Vector3Int(-direction.y, direction.x, 0);
        Vector3Int cell = enemy.CurrentCell;

        for (int i = 0; i < maxCells; i++)
        {
            Vector3Int next = cell + direction;

            if (!DungeonCellRules.IsWalkable(next, enemy.Floor, enemy.Walls))
                return;

            EnemyController other = EnemyController.GetEnemyAtCell(next);
            if (other != null && other != enemy)
                return;

            enemy.Memory.TelegraphCells.Add(next);
            for (int k = 1; k <= sideCells; k++)
            {
                EnemyTelegraph.AddIfWalkable(enemy, next + side * k);
                EnemyTelegraph.AddIfWalkable(enemy, next - side * k);
            }
            cell = next;
        }
    }

    // 예고 칸을 다시 긋는다 (예고할 때, 밀려났을 때). 어느 각도면 조준 선, 아니면 일직선
    public static void AddChargeTelegraph(EnemyController enemy, ChargeSettings settings)
    {
        if (settings.AimAnyAngle)
            AddChargePath(enemy, enemy.Memory.ChargeAim, PathLength(settings, enemy.Memory.ChargeAim), settings.SideCells);
        else
            AddChargeLine(enemy, enemy.Memory.WindUpDirection, settings.MaxChargeCells, settings.SideCells);
    }

    // ── 어느 각도 돌진 ─────────────────────────────────────

    // 조준 선을 몇 칸까지 달리는지. 짧게 멈추기(stopPastTarget)면 예고 때 플레이어 칸의 1칸 뒤까지 (최대 칸보다 길지 않게)
    public static int PathLength(ChargeSettings settings, Vector3Int aim)
    {
        if (!settings.StopPastTarget)
            return settings.MaxChargeCells;
        return Mathf.Min(settings.MaxChargeCells, Mathf.Max(Mathf.Abs(aim.x), Mathf.Abs(aim.y)) + 1);
    }

    // 조준 선의 step번째 칸 (1부터). 긴 축으로 한 칸씩, 짧은 축은 반올림 → 8방향으로 이어진 곧은 선. 플레이어 너머로도 이어진다
    public static Vector3Int PathCell(Vector3Int origin, Vector3Int aim, int step)
    {
        int length = Mathf.Max(Mathf.Abs(aim.x), Mathf.Abs(aim.y));
        if (length == 0)
            return origin;
        return origin + new Vector3Int(
            Mathf.FloorToInt(aim.x * step / (float)length + 0.5f),
            Mathf.FloorToInt(aim.y * step / (float)length + 0.5f), 0);
    }

    // 대각 걸음인데 옆 두 칸 중 하나라도 걸을 수 없으면(벽 모서리) 지나갈 수 없다
    public static bool CutsCorner(EnemyController enemy, Vector3Int from, Vector3Int to)
    {
        Vector3Int step = to - from;
        if (step.x == 0 || step.y == 0)
            return false;
        return !DungeonCellRules.IsWalkable(from + new Vector3Int(step.x, 0, 0), enemy.Floor, enemy.Walls) ||
               !DungeonCellRules.IsWalkable(from + new Vector3Int(0, step.y, 0), enemy.Floor, enemy.Walls);
    }

    // 플레이어가 minDistance~maxDistance칸(8방향 거리)이고 시야선이 있으며, 조준 선의 사이 칸이 비어 있는지
    public static bool TryGetAimLine(in EnemyContext context, int minDistance, int maxDistance, out Vector3Int firstStep)
    {
        firstStep = Vector3Int.zero;
        int distance = context.DistanceToPlayer;
        if (distance < minDistance || distance > maxDistance ||
            !GridVision.HasLineOfSight(context.Cell, context.PlayerCell, context.Enemy.Walls))
            return false;

        Vector3Int aim = context.PlayerDelta;
        Vector3Int cell = context.Cell;
        for (int step = 1; step <= distance; step++)
        {
            Vector3Int next = PathCell(context.Cell, aim, step);
            if (CutsCorner(context.Enemy, cell, next))
                return false;
            if (step < distance && !context.Enemy.CanMoveTo(next))
                return false;
            cell = next;
        }

        firstStep = PathCell(context.Cell, aim, 1) - context.Cell;
        return true;
    }

    // 조준 선 예고 칸: AddChargeLine과 같은 규칙(걸을 수 없는 칸·다른 적·벽 모서리에서 끊김)에 양옆 sideCells칸
    public static void AddChargePath(EnemyController enemy, Vector3Int aim, int maxCells, int sideCells)
    {
        Vector3Int cell = enemy.CurrentCell;
        for (int i = 1; i <= maxCells; i++)
        {
            Vector3Int next = PathCell(enemy.CurrentCell, aim, i);
            if (next == cell || !DungeonCellRules.IsWalkable(next, enemy.Floor, enemy.Walls) || CutsCorner(enemy, cell, next))
                return;

            EnemyController other = EnemyController.GetEnemyAtCell(next);
            if (other != null && other != enemy)
                return;

            AddSideOnce(enemy, next);   // 앞 칸의 주변 칸으로 이미 들어갔을 수 있다
            // 폭 돌진: 가운데 선 각 칸의 주변 sideCells칸(8방향, 폭 3이면 주변 8칸)을 모두 넣어 어느 각도든 꽉 찬 띠로 만든다
            for (int dy = -sideCells; dy <= sideCells; dy++)
            {
                for (int dx = -sideCells; dx <= sideCells; dx++)
                {
                    Vector3Int around = next + new Vector3Int(dx, dy, 0);
                    if (around != next && around != enemy.CurrentCell)
                        AddSideOnce(enemy, around);
                }
            }
            cell = next;
        }
    }

    // 비스듬한 선은 옆칸이 이웃 칸과 겹칠 수 있어 한 번만 넣는다
    private static void AddSideOnce(EnemyController enemy, Vector3Int cell)
    {
        if (!EnemyTelegraph.Contains(enemy.Memory, cell))
            EnemyTelegraph.AddIfWalkable(enemy, cell);
    }

    // 조준 선을 따라 멈출 칸을 찾는다. TraceCharge와 같은 규칙에 벽 모서리 정지를 더한다
    public static Vector3Int TracePath(EnemyController enemy, Vector3Int aim, int maxCells, int sideCells, out bool hitsPlayer)
    {
        hitsPlayer = false;
        Vector3Int cell = enemy.CurrentCell;
        for (int i = 1; i <= maxCells; i++)
        {
            Vector3Int next = PathCell(enemy.CurrentCell, aim, i);
            if (next == cell || CutsCorner(enemy, cell, next))
                return cell;

            if (enemy.Player != null && next == enemy.Player.CurrentCell)
            {
                hitsPlayer = true;
                return cell;
            }

            if (!enemy.CanMoveTo(next))
                return cell;

            cell = next;
            if (sideCells > 0 && enemy.Player != null && IsAround(cell, enemy.Player.CurrentCell, sideCells))
                hitsPlayer = true;
        }

        return cell;
    }

    // 조준 선 폭 돌진의 피해 칸: 가운데 선 칸의 주변 sideCells칸(8방향) 안에 other가 있는지
    public static bool IsAround(Vector3Int cell, Vector3Int other, int sideCells)
    {
        int distance = EnemyController.GridDistance(cell, other);
        return distance >= 1 && distance <= sideCells;
    }

    // 진행 방향(대각 포함)에 수직인 옆 방향
    public static Vector3Int Side(Vector3Int step) => new Vector3Int(-step.y, step.x, 0);

    // 폭 돌진용: 플레이어가 진행 방향으로 minDistance~maxDistance칸이고 옆으로 sideCells칸 이내인지.
    // 가운데 줄 사이 칸이 비어 있어야 하고, 플레이어가 옆줄이면 그 열의 가운데 칸까지 갈 수 있어야 한다.
    public static bool TryGetWideLine(in EnemyContext context, int minDistance, int maxDistance, int sideCells,
        out Vector3Int direction)
    {
        direction = Vector3Int.zero;
        Vector3Int delta = context.PlayerDelta;
        int ax = System.Math.Abs(delta.x);
        int ay = System.Math.Abs(delta.y);
        int forward = System.Math.Max(ax, ay);
        int offset = System.Math.Min(ax, ay);

        if (offset > sideCells || forward == offset || forward < minDistance || forward > maxDistance)
            return false;

        direction = ax > ay ? new Vector3Int(System.Math.Sign(delta.x), 0, 0) : new Vector3Int(0, System.Math.Sign(delta.y), 0);
        int lastStep = offset == 0 ? forward - 1 : forward;

        for (int step = 1; step <= lastStep; step++)
        {
            if (!context.Enemy.CanMoveTo(context.Cell + direction * step))
                return false;
        }

        return true;
    }

    // 플레이어가 상하좌우 일직선으로 minDistance~maxDistance칸이고, 사이 칸이 모두 비어 있는지.
    // 사이 칸 검사는 최대 (maxDistance - 1)번의 CanMoveTo다. 찌르기(ThrustRule)도 같이 쓴다.
    public static bool TryGetClearLine(in EnemyContext context, int minDistance, int maxDistance,
        out Vector3Int direction)
    {
        direction = Vector3Int.zero;
        Vector3Int delta = context.PlayerDelta;

        if (delta.x != 0 && delta.y != 0)
            return false;

        int distance = context.DistanceToPlayer;
        if (distance < minDistance || distance > maxDistance)
            return false;

        direction = new Vector3Int(System.Math.Sign(delta.x), System.Math.Sign(delta.y), 0);

        for (int step = 1; step < distance; step++)
        {
            if (!context.Enemy.CanMoveTo(context.Cell + direction * step))
                return false;
        }

        return true;
    }

    // 현재 칸에서 direction으로 나아가며 멈출 칸을 찾는다.
    // 다음 칸이 플레이어면 그 앞에서 멈추고 친다. 벽·다른 적·바닥 아님이면 그 앞에서 멈춘다.
    public static Vector3Int TraceCharge(EnemyController enemy, Vector3Int direction, int maxCells,
        out bool hitsPlayer)
    {
        return TraceCharge(enemy, direction, maxCells, 0, out hitsPlayer);
    }

    // sideCells > 0이면 지나가는 칸의 옆 sideCells칸에 플레이어가 있어도 맞는다(멈추지 않고 계속 달린다).
    public static Vector3Int TraceCharge(EnemyController enemy, Vector3Int direction, int maxCells, int sideCells,
        out bool hitsPlayer)
    {
        hitsPlayer = false;
        Vector3Int cell = enemy.CurrentCell;

        for (int i = 0; i < maxCells; i++)
        {
            Vector3Int next = cell + direction;

            if (enemy.Player != null && next == enemy.Player.CurrentCell)
            {
                hitsPlayer = true;
                return cell;
            }

            if (!enemy.CanMoveTo(next))
                return cell;

            cell = next;
            if (sideCells > 0 && enemy.Player != null && IsBeside(cell, enemy.Player.CurrentCell, direction, sideCells))
                hitsPlayer = true;
        }

        return cell;
    }

    // other가 cell의 진행 방향 옆(진행 방향에 수직으로 1~sideCells칸, 대각 진행이면 대각 기준)에 있는지
    public static bool IsBeside(Vector3Int cell, Vector3Int other, Vector3Int direction, int sideCells)
    {
        Vector3Int side = Side(direction);
        for (int k = 1; k <= sideCells; k++)
        {
            if (other == cell + side * k || other == cell - side * k)
                return true;
        }
        return false;
    }
}
