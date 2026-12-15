using UnityEngine;

// 찌르기 (전투 후보, ThrustSettings가 있는 적만, 예고형):
//   플레이어가 상하좌우 일직선으로 정확히 distance칸이고 사이가 비어 있으면 예고 후보(점수 = chance)를 넣는다.
//   예고하면 사이 칸과 플레이어 칸을 붉게 표시한다. 나머지 몫은 넘김 → 포위·추적.
//   다음 턴에 플레이어가 표시 칸 안에 있으면 찌르고(사이 칸으로 다가와도 맞음), 아니면 헛찌른다.
public class ThrustRule : ICombatOption
{
    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (!context.IsHostile || !context.IsVisible ||
            !context.Enemy.TryGetSettings(out ThrustSettings settings))
            return;

        EnemyMemory memory = context.Memory;

        // 예고한 다음 턴: 찌르기 또는 헛찌르기 (다른 몫이 0이라 난수 없이 결정된다)
        if (memory.PendingWindUp == EnemyWindUp.Thrust)
        {
            if (EnemyTelegraph.Contains(memory, context.PlayerCell))
                candidates.AddSpecial(this, EnemyAction.MeleeAttack(1, settings.DamageScale, specialMelee: true), 1f, "Thrust");
            else
                candidates.AddSpecial(this, EnemyAction.Wait(), 1f, "Whiff");
            return;
        }

        if (memory.PendingWindUp != EnemyWindUp.None || memory.ThrustCooldownRemaining > 0)
            return;

        if (!ChargeRule.TryGetClearLine(context, settings.Distance, settings.Distance, out _))
            return;

        candidates.AddSpecial(this, EnemyAction.WindUp(context.PlayerCell), settings.Chance, "ThrustWindUp");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
        if (!context.Enemy.TryGetSettings(out ThrustSettings settings))
            return;

        EnemyMemory memory = context.Memory;

        if (chosen.Action.Type == EnemyActionType.WindUp)
        {
            // 예고 칸: 적에서 플레이어까지의 직선 (사이 칸 + 플레이어 칸)
            EnemyTelegraph.Begin(memory, EnemyWindUp.Thrust);
            Vector3Int delta = chosen.Action.TargetCell - context.Cell;
            Vector3Int direction = new Vector3Int(System.Math.Sign(delta.x), System.Math.Sign(delta.y), 0);

            for (int step = 1; step <= settings.Distance; step++)
                memory.TelegraphCells.Add(context.Cell + direction * step);

            // BeginTurn이 매 턴 1씩 줄이므로 +1: 예고한 턴 T 기준 T+N+1부터 다시 예고할 수 있다
            memory.ThrustCooldownRemaining = settings.CooldownTurns + 1;
            return;
        }

        // 실행 턴: 맞든 빗나가든 장군 위치에서 찌르는 방향으로 swingOffset만큼 떨어진 곳에 이펙트를 재생한다.
        // 방향은 예고 첫 칸(장군 바로 옆 칸)에서 구한다. 칸을 지우기 전에.
        if (memory.TelegraphCells.Count > 0)
        {
            Vector3 direction = (Vector3)(memory.TelegraphCells[0] - context.Cell);
            Vector3 at = context.Enemy.transform.position + direction * settings.SwingOffset;
            EnemyController.SpawnEffect(settings.SwingEffect, at - direction, at, Color.white);
        }

        EnemyTelegraph.Clear(memory);

        if (chosen.Action.Type == EnemyActionType.Wait)
            Debug.Log($"{context.Enemy.name} whiffs", context.Enemy);
    }
}
