using UnityEngine;

// 치유 주술 (전투 후보, PackHealSettings가 있는 적만, 예고형, Gob5):
//   자기 또는 반경 안 살아 있는 무리원 중 HP가 triggerHealthRatio 이하인 대상이 있으면 예고 후보를 넣는다.
//   예고는 칸 없이 머리 위 "!!"만 띄운다(공격이 아님). 다음 턴에 플레이어 위치와 관계없이
//   자기와 반경 안 무리원을 회복한다(EnemyController.ExecutePackHeal).
public class PackHealRule : ICombatOption
{
    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (!context.IsHostile || !context.IsVisible ||
            !context.Enemy.TryGetSettings(out PackHealSettings settings))
            return;

        EnemyMemory memory = context.Memory;

        if (memory.PendingWindUp == EnemyWindUp.PackHeal)
        {
            candidates.AddSpecial(this, EnemyAction.PackHeal(), 1f, "PackHeal");
            return;
        }

        if (memory.PendingWindUp != EnemyWindUp.None || memory.PackHealCooldownRemaining > 0 ||
            !NeedsHeal(context.Enemy, settings))
            return;

        float score = BossRage.Apply(settings.Chance, context.Enemy);
        candidates.AddSpecial(this, EnemyAction.WindUp(context.Cell), score, "HealWindUp");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
        if (!context.Enemy.TryGetSettings(out PackHealSettings settings))
            return;

        EnemyController enemy = context.Enemy;
        EnemyMemory memory = context.Memory;

        if (chosen.Action.Type == EnemyActionType.WindUp)
        {
            EnemyTelegraph.Begin(memory, EnemyWindUp.PackHeal);   // 칸 없음 → 붉은 표시 없이 "!!"만
            EnemyController.SpawnEffect(settings.CastEffect, enemy.transform.position);

            // BeginTurn이 매 턴 1씩 줄이므로 +1: 예고한 턴 T 기준 T+N+1부터 다시 예고할 수 있다
            memory.PackHealCooldownRemaining = settings.CooldownTurns + 1;
            return;
        }

        EnemyTelegraph.Clear(memory);
    }

    // 자기 HP가 기준 이하이거나, 반경 안 살아 있는 무리원 중 기준 이하가 하나라도 있으면 참.
    // Members는 IReadOnlyList라 foreach하면 열거자가 할당되므로 for 인덱스로 돈다.
    public static bool NeedsHeal(EnemyController enemy, PackHealSettings settings)
    {
        if (enemy.HealthRatio <= settings.TriggerHealthRatio)
            return true;

        if (enemy.Pack == null)
            return false;

        var members = enemy.Pack.Members;
        for (int i = 0; i < members.Count; i++)
        {
            EnemyController member = members[i];
            if (IsAllyInRange(enemy, member, settings.Radius) && member.HealthRatio <= settings.TriggerHealthRatio)
                return true;
        }

        return false;
    }

    // 자기 자신이 아니고 살아 있으며 반경(8방향) 안에 있는 무리원인지
    public static bool IsAllyInRange(EnemyController enemy, EnemyController member, int radius)
    {
        return member != null && member != enemy && !member.IsDead &&
               EnemyController.GridDistance(member.CurrentCell, enemy.CurrentCell) <= radius;
    }
}
