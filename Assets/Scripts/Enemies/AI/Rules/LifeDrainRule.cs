using UnityEngine;

// 생명력 흡수 (전투 후보, LifeDrainSettings가 있는 적만, 예고형):
//   플레이어가 range 안이고 보이면 예고 후보(점수 = chance)를 넣는다. 예고하면 플레이어 칸을 붉게 표시한다(1칸 움직이면 피함).
//   다음 턴에 플레이어가 그 칸 안이면 흡수(EnemyController.ExecuteLifeDrain), 아니면 헛친다.
public class LifeDrainRule : ICombatOption
{
    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (!context.IsHostile || !context.IsVisible ||
            !context.Enemy.TryGetSettings(out LifeDrainSettings settings))
            return;

        EnemyMemory memory = context.Memory;

        if (memory.PendingWindUp == EnemyWindUp.LifeDrain)
        {
            if (EnemyTelegraph.Contains(memory, context.PlayerCell))
                candidates.AddSpecial(this, EnemyAction.LifeDrain(settings.DamageScale), 1f, "LifeDrain");
            else
                candidates.AddSpecial(this, EnemyAction.Wait(), 1f, "Whiff");
            return;
        }

        if (memory.PendingWindUp != EnemyWindUp.None || memory.LifeDrainCooldownRemaining > 0 ||
            context.DistanceToPlayer > settings.Range ||
            !GridVision.HasLineOfSight(context.Cell, context.PlayerCell, context.Enemy.Walls))
            return;

        candidates.AddSpecial(this, EnemyAction.WindUp(context.PlayerCell), settings.Chance, "DrainWindUp");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
        if (!context.Enemy.TryGetSettings(out LifeDrainSettings settings))
            return;

        EnemyMemory memory = context.Memory;

        if (chosen.Action.Type == EnemyActionType.WindUp)
        {
            EnemyTelegraph.Begin(memory, EnemyWindUp.LifeDrain);
            EnemyTelegraph.AddIfWalkable(context.Enemy, chosen.Action.TargetCell);

            // BeginTurn이 매 턴 1씩 줄이므로 +1: 예고한 턴 T 기준 T+N+1부터 다시 예고할 수 있다
            memory.LifeDrainCooldownRemaining = settings.CooldownTurns + 1;
            return;
        }

        EnemyTelegraph.Clear(memory);

        if (chosen.Action.Type == EnemyActionType.Wait)
            Debug.Log($"{context.Enemy.name} whiffs", context.Enemy);
    }
}
