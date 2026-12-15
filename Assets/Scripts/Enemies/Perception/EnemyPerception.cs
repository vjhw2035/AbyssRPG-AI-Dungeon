using UnityEngine;

public enum EnemyInvestigateReason
{
    Noise,
    AllyAlert,
    Suspicion,
    LostSuspect
}

// 적의 인식: 플레이어를 보는지 판단하고, 그에 따라 경계 상태(Unaware / Hostile / Searching)를 바꾼다.
// 행동은 정하지 않는다. 행동은 EnemyBrain의 규칙들이 정한다.
public static class EnemyPerception
{
    private static bool IsBlindedBySmoke(EnemyController enemy) =>
        !enemy.IsBoss && SmokeScreen.Contains(enemy.CurrentCell, enemy.Walls);

    // Shared by creation, movement, detection and pack alerts. Blind units keep cooldowns but lose target memory.
    public static bool ReleaseSmokeAggro(EnemyController enemy)
    {
        if (enemy == null || !IsBlindedBySmoke(enemy)) return false;
        var memory=enemy.Memory;
        if (memory.PendingWindUp == EnemyWindUp.WingDive) return false;
        memory.HasLastKnownPlayerCell=false;memory.ReachedLastKnownArea=false;
        memory.SearchTurnsRemaining=0;memory.InvestigateTurnsRemaining=0;memory.AlertShared=false;
        EnemyTelegraph.Clear(memory);enemy.SetAlertState(EnemyAlertState.Unaware);
        return true;
    }

    // 인식 범위(직선거리) 안이고 벽에 시야가 막히지 않으면 보인다.
    public static bool CanSeePlayer(EnemyController enemy)
    {
        if (enemy == null || enemy.IsPassiveTrainingTarget) return false;

        PlayerController player = enemy.Player;

        if (player == null || enemy.Walls == null || IsBlindedBySmoke(enemy))
            return false;

        Vector3Int delta = player.CurrentCell - enemy.CurrentCell;
        delta.z = 0;

        return delta.sqrMagnitude <= enemy.DetectionRange * enemy.DetectionRange &&
               GridVision.HasLineOfSight(enemy.CurrentCell, player.CurrentCell, enemy.Walls);
    }

    // 턴 시작 시 상태 갱신. 행동 규칙을 고르기 전에 한 번 호출한다.
    public static void BeginTurn(EnemyController enemy)
    {
        PresentationCombatSettings.BeginTurn(enemy);
        if (enemy.Memory.PendingWindUp != EnemyWindUp.WingDive) UpdateDetection(enemy);

        EnemyMemory memory = enemy.Memory;

        if (memory.RetreatCooldownRemaining > 0)
            memory.RetreatCooldownRemaining--;

        if (memory.GuardCooldownRemaining > 0)
            memory.GuardCooldownRemaining--;

        if (memory.ChargeCooldownRemaining > 0)
            memory.ChargeCooldownRemaining--;

        if (memory.CrushingBlowCooldownRemaining > 0)
            memory.CrushingBlowCooldownRemaining--;

        if (memory.ThrustCooldownRemaining > 0)
            memory.ThrustCooldownRemaining--;

        if (memory.SummonCooldownRemaining > 0)
            memory.SummonCooldownRemaining--;

        if (memory.PoisonCloudCooldownRemaining > 0)
            memory.PoisonCloudCooldownRemaining--;

        if (memory.LifeDrainCooldownRemaining > 0)
            memory.LifeDrainCooldownRemaining--;

        if (memory.FireballCooldownRemaining > 0)
            memory.FireballCooldownRemaining--;

        if (memory.LightningCooldownRemaining > 0)
            memory.LightningCooldownRemaining--;

        if (memory.PackHealCooldownRemaining > 0)
            memory.PackHealCooldownRemaining--;

        if (memory.StoneSkinCooldownRemaining > 0)
            memory.StoneSkinCooldownRemaining--;

        if (memory.FireBarrageCooldownRemaining > 0)
            memory.FireBarrageCooldownRemaining--;

        if (memory.TailSweepCooldownRemaining > 0)
            memory.TailSweepCooldownRemaining--;

        if (memory.VenomSpitCooldownRemaining > 0)
            memory.VenomSpitCooldownRemaining--;

        if (memory.FlameBreathCooldownRemaining > 0)
            memory.FlameBreathCooldownRemaining--;

        if (memory.WingDiveCooldownRemaining > 0)
            memory.WingDiveCooldownRemaining--;

        if (memory.InfernoCooldownRemaining > 0)
            memory.InfernoCooldownRemaining--;

        if (memory.GolemLaserCooldownRemaining > 0)
            memory.GolemLaserCooldownRemaining--;

        if (memory.RockfallCooldownRemaining > 0)
            memory.RockfallCooldownRemaining--;

        if (memory.GroundRiftCooldownRemaining > 0)
            memory.GroundRiftCooldownRemaining--;

        if (memory.HeavyPunchCooldownRemaining > 0)
            memory.HeavyPunchCooldownRemaining--;

        // 시야를 잃으면 마지막으로 본 위치를 수색한다 (실제 위치를 몰래 따라가지 않음)
        // 무리는 한 마리라도 보고 있으면 함께 추적한다
        if (memory.PendingWindUp != EnemyWindUp.WingDive && enemy.AlertState == EnemyAlertState.Hostile && !CanSeePlayer(enemy) &&
            (enemy.Pack == null || !enemy.Pack.AnyMemberSeesPlayer()))
            BeginSearching(enemy);

        // 전투가 끝나면 예고를 취소한다 (쿨다운은 유지)
        if (enemy.AlertState != EnemyAlertState.Hostile && memory.PendingWindUp != EnemyWindUp.WingDive)
            EnemyTelegraph.Clear(memory);
    }

    // 플레이어를 보면 Hostile로 전환하고 전투 모드를 시작한다.
    public static void UpdateDetection(EnemyController enemy)
    {
        if (enemy == null || enemy.IsPassiveTrainingTarget) return;

        if(ReleaseSmokeAggro(enemy))return;
        PlayerController player = enemy.Player;

        if (player == null || enemy.Walls == null)
            return;

        if (!CanSeePlayer(enemy))
        {
            if (IsPlayerAtVisionEdge(enemy))
                BeginInvestigating(enemy, player.CurrentCell, EnemyInvestigateReason.Suspicion);
            else if (enemy.AlertState == EnemyAlertState.Investigating &&
                     enemy.Memory.InvestigateReason == EnemyInvestigateReason.Suspicion)
                enemy.Memory.InvestigateReason = EnemyInvestigateReason.LostSuspect; // 의심하던 플레이어를 놓쳤다. 그 위치만 조사한다

            return;
        }

        EnemyMemory memory = enemy.Memory;

        memory.LastKnownPlayerCell = player.CurrentCell;
        memory.HasLastKnownPlayerCell = true;
        memory.ReachedLastKnownArea = false;
        enemy.Pack?.ShareLastKnownPlayerCell(player.CurrentCell);

        if (enemy.AlertState == EnemyAlertState.Hostile)
            return;

        // 새 교전마다 후퇴 횟수를 새로 준다. Searching 중 재발견은 쓴 횟수를 되돌리지 않는다.
        if (enemy.CombatStyle == EnemyCombatStyle.Ranged &&
            enemy.AlertState != EnemyAlertState.Searching)
        {
            memory.RetreatsUsedThisEncounter = 0;
            memory.RetreatCooldownRemaining = 0;
        }

        enemy.SetAlertState(EnemyAlertState.Hostile);
        // 탐험 중 발견되면 자동 이동을 멈춘다. 전투 중 재발견(수색→적대)은 멈추지 않는다: 전투 자동 이동은 PlayerController가 자기 조건으로 멈춘다
        if (TurnManager.Instance == null || !TurnManager.Instance.IsInCombat)
            player.CancelAutoMovement();

        if (TurnManager.Instance != null)
            TurnManager.Instance.EnterCombat();

        Debug.Log($"{enemy.name} detected Player ({enemy.CombatStyle})");

        // 무리는 함께 전투에 들어간다. 이들은 다시 알리지 않는다.
        if (enemy.Pack != null)
        {
            foreach (EnemyController member in enemy.Pack.Members)
                JoinPackCombat(member);
        }

        // 스스로 발견한 적만 주변에 알린다. 알림을 받은 적은 다시 퍼뜨리지 않는다.
        if (!memory.AlertShared)
        {
            memory.AlertShared = true;
            EnemyDirector.Instance.ReportPlayerSpotted(enemy, player.CurrentCell);
        }
    }

    private static void JoinPackCombat(EnemyController member)
    {
        if (member == null || member.IsDead || ReleaseSmokeAggro(member) || member.IsHostile)
            return;

        EnemyMemory memory = member.Memory;

        if (member.CombatStyle == EnemyCombatStyle.Ranged &&
            member.AlertState != EnemyAlertState.Searching)
        {
            memory.RetreatsUsedThisEncounter = 0;
            memory.RetreatCooldownRemaining = 0;
        }

        memory.AlertShared = true;
        member.SetAlertState(EnemyAlertState.Hostile);
    }

    // 인식 범위 바로 바깥에서 플레이어가 보이는지 (전투 중이거나 수색 중이면 의심하지 않는다)
    private static bool IsPlayerAtVisionEdge(EnemyController enemy)
    {
        if (!enemy.CanInvestigate ||
            enemy.AlertState == EnemyAlertState.Hostile ||
            enemy.AlertState == EnemyAlertState.Searching)
            return false;

        Vector3Int delta = enemy.Player.CurrentCell - enemy.CurrentCell;
        delta.z = 0;
        int edge = enemy.DetectionRange + enemy.SuspicionExtraRange;

        return delta.sqrMagnitude <= edge * edge &&
               GridVision.HasLineOfSight(enemy.CurrentCell, enemy.Player.CurrentCell, enemy.Walls);
    }

    // 조사 위치를 받는다. 조사 중이면 새 위치로 바꾼다.
    public static void BeginInvestigating(EnemyController enemy, Vector3Int target, EnemyInvestigateReason reason)
    {
        if (enemy == null || enemy.IsPassiveTrainingTarget) return;

        if(ReleaseSmokeAggro(enemy))return;
        EnemyMemory memory = enemy.Memory;

        enemy.SetAlertState(EnemyAlertState.Investigating);
        memory.InvestigateTarget = target;
        memory.InvestigateReason = reason;
        memory.InvestigatePhase = EnemyInvestigatePhase.GoToTarget;
        memory.InvestigateTurnsRemaining = EnemyDirector.Instance.InvestigateTurns;
    }

    public static void FinishInvestigating(EnemyController enemy)
    {
        enemy.SetAlertState(EnemyAlertState.Unaware);
        enemy.Memory.AlertShared = false;
    }

    public static void BeginSearching(EnemyController enemy)
    {
        EnemyMemory memory = enemy.Memory;

        if (!memory.HasLastKnownPlayerCell)
        {
            enemy.SetAlertState(EnemyAlertState.Unaware);
            return;
        }

        if (enemy.AlertState == EnemyAlertState.Searching)
            return;

        enemy.SetAlertState(EnemyAlertState.Searching);
        memory.ReachedLastKnownArea = false;
        memory.SearchTurnsRemaining = Random.Range(
            Mathf.Min(enemy.MinSearchTurns, enemy.MaxSearchTurns),
            Mathf.Max(enemy.MinSearchTurns, enemy.MaxSearchTurns) + 1);

        Debug.Log($"{enemy.name}: searching last seen position {memory.LastKnownPlayerCell}");
    }

    public static void FinishSearching(EnemyController enemy)
    {
        EnemyMemory memory = enemy.Memory;

        enemy.SetAlertState(EnemyAlertState.Unaware);
        memory.HasLastKnownPlayerCell = false;
        memory.ReachedLastKnownArea = false;
        memory.SearchTurnsRemaining = 0;
        memory.RetreatsUsedThisEncounter = 0;
        memory.RetreatCooldownRemaining = 0;
        memory.AlertShared = false;

        // 수색하다 순찰 범위를 벗어났을 수 있으므로 원래 자리로 돌아간다
        if (enemy.CanReturnHome)
        {
            enemy.SetAlertState(EnemyAlertState.Investigating);
            memory.InvestigateReason = EnemyInvestigateReason.LostSuspect;
            memory.InvestigatePhase = EnemyInvestigatePhase.ReturnHome;
            memory.BlockedReturnTurns = 0;
        }

        Debug.Log($"{enemy.name}: search finished, returning to patrol");
    }
}
