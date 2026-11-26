using UnityEngine;

// 해골 소환 (전투 후보, SummonSettings가 있는 적만, 예고형):
//   살아 있는 소환물이 최대보다 적고 바로 옆에 빈 칸이 있으면 예고 후보(점수 = chance)를 넣는다.
//   예고하면 주변 고리(1 → 2)에서 빈 칸을 summonCount개 골라 붉게 표시한다.
//   다음 턴에 실행 후보(점수 1)를 넣고, 실제 소환은 EnemyController.ExecuteSummon이 표시 칸을 돌며 한다.
public class SummonRule : ICombatOption
{
    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (!context.IsHostile || !context.IsVisible ||
            !context.Enemy.TryGetSettings(out SummonSettings settings))
            return;

        EnemyMemory memory = context.Memory;

        if (memory.PendingWindUp == EnemyWindUp.Summon)
        {
            candidates.AddSpecial(this, EnemyAction.Summon(), 1f, "Summon");
            return;
        }

        if (memory.PendingWindUp != EnemyWindUp.None || memory.SummonCooldownRemaining > 0 ||
            context.DistanceToPlayer > settings.Range)
            return;

        if (CountAliveSummons(memory) >= settings.MaxAliveSummons || !HasFreeNeighbor(context.Enemy))
            return;

        candidates.AddSpecial(this, EnemyAction.WindUp(context.Cell), settings.Chance, "SummonWindUp");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
        if (!context.Enemy.TryGetSettings(out SummonSettings settings))
            return;

        // 실행(Summon)은 EnemyController.ExecuteSummon이 예고 칸을 쓰고 나서 Clear한다
        if (chosen.Action.Type != EnemyActionType.WindUp)
            return;

        EnemyController enemy = context.Enemy;
        EnemyTelegraph.Begin(context.Memory, EnemyWindUp.Summon);
        CollectSummonCells(enemy, settings);

        if (enemy.MovementGrid != null)
        {
            foreach (Vector3Int cell in context.Memory.TelegraphCells)
                EnemyController.SpawnEffect(settings.CastEffect, enemy.MovementGrid.GetCellCenterWorld(cell));
        }

        // BeginTurn이 매 턴 1씩 줄이므로 +1: 예고한 턴 T 기준 T+N+1부터 다시 예고할 수 있다
        context.Memory.SummonCooldownRemaining = settings.CooldownTurns + 1;
    }

    // 살아 있는 소환물 수. 죽거나 파괴된 소환물은 목록에서 뺀다 (AllEnemies는 훑지 않음)
    public static int CountAliveSummons(EnemyMemory memory)
    {
        for (int i = memory.Summons.Count - 1; i >= 0; i--)
        {
            EnemyController summon = memory.Summons[i];
            if (summon == null || summon.IsDead)
                memory.Summons.RemoveAt(i);
        }

        return memory.Summons.Count;
    }

    // 후보 단계에서는 바로 옆 8칸 중 하나라도 비어 있는지만 본다
    private static bool HasFreeNeighbor(EnemyController enemy)
    {
        for (int x = -1; x <= 1; x++)
        {
            for (int y = -1; y <= 1; y++)
            {
                if ((x != 0 || y != 0) && enemy.CanMoveTo(enemy.CurrentCell + new Vector3Int(x, y, 0)))
                    return true;
            }
        }

        return false;
    }

    // 고리 minRing → maxRing 순서로, 고리마다 위·오른쪽·아래·왼쪽, 대각선, 나머지 칸 순서로 돈다.
    // 걸을 수 있고 적과 플레이어가 없는 칸을 앞에서부터 summonCount개 넣는다.
    public static void CollectSummonCells(EnemyController enemy, SummonSettings settings)
    {
        EnemyMemory memory = enemy.Memory;

        for (int ring = settings.MinRing; ring <= settings.MaxRing; ring++)
        {
            if (TryAddRingCell(enemy, settings, 0, ring) || TryAddRingCell(enemy, settings, ring, 0) ||
                TryAddRingCell(enemy, settings, 0, -ring) || TryAddRingCell(enemy, settings, -ring, 0) ||
                TryAddRingCell(enemy, settings, ring, ring) || TryAddRingCell(enemy, settings, ring, -ring) ||
                TryAddRingCell(enemy, settings, -ring, -ring) || TryAddRingCell(enemy, settings, -ring, ring))
                return;

            for (int x = -ring; x <= ring; x++)
            {
                for (int y = -ring; y <= ring; y++)
                {
                    bool onRing = Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) == ring;
                    bool alreadyChecked = x == 0 || y == 0 || Mathf.Abs(x) == Mathf.Abs(y);

                    if (onRing && !alreadyChecked && TryAddRingCell(enemy, settings, x, y))
                        return;
                }
            }

            if (memory.TelegraphCells.Count >= settings.SummonCount)
                return;
        }
    }

    // 칸을 넣고, 목표 수를 채웠으면 true
    private static bool TryAddRingCell(EnemyController enemy, SummonSettings settings, int x, int y)
    {
        Vector3Int cell = enemy.CurrentCell + new Vector3Int(x, y, 0);

        if (enemy.CanMoveTo(cell))
            enemy.Memory.TelegraphCells.Add(cell);

        return enemy.Memory.TelegraphCells.Count >= settings.SummonCount;
    }
}
