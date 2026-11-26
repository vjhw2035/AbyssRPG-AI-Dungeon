using UnityEngine;

// 독 구름 (전투 후보, PoisonCloudSettings가 있는 적만, 예고형):
//   플레이어가 range 안이고 보이면 예고 후보(점수 = chance)를 넣는다. 예고하면 플레이어 칸에서 네크로맨서 반대쪽으로
//   centerOffset칸 옮긴 칸 중심 3x3(벽 제외)을 붉게 표시한다 → 네크로맨서 쪽으로 1칸 움직이면 피할 수 있다.
//   상하좌우로 붙어 있으면(네크로맨서 쪽 칸이 자기 칸이라) 옆 축으로 밀고, 반대 옆 칸으로 움직이면 피한다.
//   다음 턴에 플레이어가 그 칸 안이면 중독시킨다(EnemyPoisonTracker), 아니면 헛친다. 행동 자체는 Wait다.
//   실행 턴에는 독 함정처럼 예고 칸에 독가스를 깔고 HUD 알림을 띄운다(표시만, 피해 규칙은 그대로).
public class PoisonCloudRule : ICombatOption
{
    private const string HitLabel = "PoisonCloud";

    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (!context.IsHostile || !context.IsVisible ||
            !context.Enemy.TryGetSettings(out PoisonCloudSettings settings))
            return;

        EnemyMemory memory = context.Memory;

        if (memory.PendingWindUp == EnemyWindUp.PoisonCloud)
        {
            bool hit = EnemyTelegraph.Contains(memory, context.PlayerCell);
            candidates.AddSpecial(this, EnemyAction.Wait(), 1f, hit ? HitLabel : "Whiff");
            return;
        }

        if (memory.PendingWindUp != EnemyWindUp.None || memory.PoisonCloudCooldownRemaining > 0 ||
            context.DistanceToPlayer > settings.Range ||
            !GridVision.HasLineOfSight(context.Cell, context.PlayerCell, context.Enemy.Walls))
            return;

        candidates.AddSpecial(this, EnemyAction.WindUp(context.PlayerCell), settings.Chance, "PoisonWindUp");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
        if (!context.Enemy.TryGetSettings(out PoisonCloudSettings settings))
            return;

        EnemyController enemy = context.Enemy;
        EnemyMemory memory = context.Memory;

        if (chosen.Action.Type == EnemyActionType.WindUp)
        {
            EnemyTelegraph.Begin(memory, EnemyWindUp.PoisonCloud);
            Vector3Int center = CloudCenter(enemy, chosen.Action.TargetCell, settings.CenterOffset);

            for (int x = -settings.Radius; x <= settings.Radius; x++)
            {
                for (int y = -settings.Radius; y <= settings.Radius; y++)
                    EnemyTelegraph.AddIfWalkable(enemy, center + new Vector3Int(x, y, 0));
            }

            if (enemy.MovementGrid != null)
            {
                foreach (Vector3Int cell in memory.TelegraphCells)
                    EnemyController.SpawnEffect(settings.CastEffect, enemy.MovementGrid.GetCellCenterWorld(cell));
            }

            // BeginTurn이 매 턴 1씩 줄이므로 +1: 예고한 턴 T 기준 T+N+1부터 다시 예고할 수 있다
            memory.PoisonCloudCooldownRemaining = settings.CooldownTurns + 1;
            return;
        }

        // 실행 턴: 예고 칸에 독가스를 깐다 (맞든 빗나가든 구름은 생긴다, 표시만)
        GameSfx.PlayFrom(SfxId.PoisonCloud, enemy);
        if (settings.GasSprite != null)
            EnemyPoisonTracker.Instance.SpawnGasCloud(memory.TelegraphCells, enemy, settings.GasSprite,
                settings.GasOpacity, settings.GasRounds);
        EnemyTelegraph.Clear(memory);

        if (chosen.Label == HitLabel)
        {
            if (enemy.PlayerStats != null)
            {
                EnemyPoisonTracker.Instance.Apply(enemy.PlayerStats, settings.DamagePerTurn, settings.Turns, settings.TickEffect);
                // 독 함정과 같은 "Poison gas!" 알림. 독 구름은 맞는 순간 피해가 없어서 중독 턴 수를 보여 준다
                Abyss.UI.AbyssHUD.Notify("Poison gas! (poisoned " + settings.Turns + " turns)");
            }
            Debug.Log($"{enemy.name} poisons the player", enemy);
        }
        else
        {
            Debug.Log($"{enemy.name} whiffs", enemy);
        }
    }

    // 예고 때 쓰는 구름 중심. 상하좌우 인접이면 옆 축으로 밀고(SideShift), 그 밖에는 시전자 반대쪽으로 민다
    public static Vector3Int CloudCenter(EnemyController caster, Vector3Int playerCell, int offset)
    {
        Vector3Int delta = playerCell - caster.CurrentCell;
        if (offset > 0 && Mathf.Abs(delta.x) + Mathf.Abs(delta.y) == 1)
            return playerCell + SideShift(caster, playerCell, delta) * offset;

        return CloudCenter(caster.CurrentCell, playerCell, offset);
    }

    // 상하좌우 인접일 때 미는 옆 방향. 피할 칸(플레이어 − 방향)이 걸을 수 있고 적이 없는 쪽을 고른다.
    // 둘 다 되면 + 먼저(x축 인접이면 +y, y축이면 +x), 둘 다 막히면 + (못 피함). 칸 검사 최대 2번, 할당 없음
    private static Vector3Int SideShift(EnemyController caster, Vector3Int playerCell, Vector3Int delta)
    {
        Vector3Int perp = delta.x != 0 ? Vector3Int.up : Vector3Int.right;

        if (IsDodgeCell(caster, playerCell - perp))
            return perp;
        if (IsDodgeCell(caster, playerCell + perp))
            return -perp;
        return perp;
    }

    private static bool IsDodgeCell(EnemyController caster, Vector3Int cell)
    {
        return DungeonCellRules.IsWalkable(cell, caster.Floor, caster.Walls) && EnemyController.GetEnemyAtCell(cell) == null;
    }

    // 구름 중심 = 플레이어 칸 + 시전자 반대 방향(우세 축, 대각 동률은 x축) × offset. offset 0이면 플레이어 칸
    public static Vector3Int CloudCenter(Vector3Int casterCell, Vector3Int playerCell, int offset)
    {
        Vector3Int delta = playerCell - casterCell;
        Vector3Int away = Mathf.Abs(delta.x) >= Mathf.Abs(delta.y)
            ? new Vector3Int(System.Math.Sign(delta.x), 0, 0)
            : new Vector3Int(0, System.Math.Sign(delta.y), 0);
        return playerCell + away * offset;
    }
}
