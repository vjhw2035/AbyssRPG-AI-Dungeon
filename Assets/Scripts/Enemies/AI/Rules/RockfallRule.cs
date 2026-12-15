using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// 낙석 (전투 후보, RockfallSettings가 있는 적만, 예고형, Golem2 보스):
//   플레이어가 보이고 useDistance 안이면 예고 후보를 넣는다. 돌진을 예고한 뒤 lockAfterChargeTurns 동안은 넣지 않는다
//   (ChargeRule은 고치지 않고, 같은 적의 ChargeCooldownRemaining으로 지난 턴 수를 센다).
//   예고하면 시전자 기준 radius 안의 걸을 수 있는 바닥 중 coverage 비율을 무작위로 붉게 표시한다.
//   이때 플레이어가 다음 턴에 갈 수 있는 칸(제자리 + 상하좌우의 빈 바닥) 중 한 곳은 반드시 뺀다. 기절 중이면 제자리를 뺀다.
//   다음 턴에 플레이어가 그 칸 안이면 마법 피해(EnemyController.ExecuteSpellHit), 아니면 헛친다. 플레이어만 맞는다.
//   떨어질 때: 화면 안·시야 안 예고 칸 전부(상한 maxImpactEffects)에 칸마다 0 ~ maxImpactDelay초 늦춰 이펙트를 내고,
//   첫 돌에 화면을 흔든다(CameraFollow.Shake). 이펙트는 보이기만 하고 피해 판정과 관계없다.
//   보스 연출(RockfallSettings.bossMotion, Golem2): 모든 착지와 피해를 impactLead초 늦추고, 그동안 BossSkillMotion이
//   발구르기(흔들기는 내려찍는 순간)·공중 낙석·굵은 바위(착지 칸 몇 곳, 착지 시각에 맞춰 낙하)를 재생한다. 판정은 같다.
public class RockfallRule : ICombatOption
{
    // 턴마다 새로 만들지 않고 재사용한다 (적의 턴은 한 마리씩 진행). 반경 15까지 늘지 않는 크기
    private static readonly List<Vector3Int> Area = new(31 * 31);
    private static readonly List<Vector3Int> SafeChoices = new(5);
    // 떨어지는 이펙트 목록 (예고 칸 목록은 바로 지워지므로 복사해 둔다). 늦춤 순서로 정렬
    private static readonly List<Vector3Int> VisibleCells = new(31 * 31);
    private static readonly List<Impact> Impacts = new(64);
    private static readonly List<Vector3> ChunkPoints = new(8);
    private static readonly List<float> ChunkDelays = new(8);
    private static readonly System.Comparison<Impact> ByDelay = (a, b) => a.delay.CompareTo(b.delay);
    private static EnemyController impactRunner;
    private static Coroutine impactRoutine;

    private struct Impact
    {
        public Vector3 point;
        public float delay;
    }

    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (!context.IsHostile || !context.IsVisible ||
            !context.Enemy.TryGetSettings(out RockfallSettings settings))
            return;

        EnemyMemory memory = context.Memory;

        if (memory.PendingWindUp == EnemyWindUp.Rockfall)
        {
            if (EnemyTelegraph.Contains(memory, context.PlayerCell))
                candidates.AddSpecial(this, EnemyAction.SpellHit(settings.DamageScale, AbyssEnemyAbility.Rockfall), 1f, "Rockfall");
            else
                candidates.AddSpecial(this, EnemyAction.Wait(), 1f, "RockfallMiss");
            return;
        }

        if (memory.PendingWindUp != EnemyWindUp.None || memory.RockfallCooldownRemaining > 0 ||
            context.DistanceToPlayer < 1 || context.DistanceToPlayer > settings.UseDistance ||
            IsLockedByCharge(context.Enemy, settings) ||
            !GridVision.HasLineOfSight(context.Cell, context.PlayerCell, context.Enemy.Walls))
            return;

        // 분노(BossRageSettings, Golem2)면 배율 (골렘 2차 3-1)
        float score = BossRage.Apply(settings.Chance, context.Enemy);
        candidates.AddSpecial(this, EnemyAction.WindUp(context.PlayerCell), score, "RockfallWindUp");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
        if (!context.Enemy.TryGetSettings(out RockfallSettings settings))
            return;

        EnemyController enemy = context.Enemy;
        EnemyMemory memory = context.Memory;

        if (chosen.Action.Type == EnemyActionType.WindUp)
        {
            EnemyTelegraph.Begin(memory, EnemyWindUp.Rockfall);
            MarkArea(enemy, settings, context.PlayerCell, IsStunned(enemy.Player));
            EnemyController.SpawnEffect(settings.CastEffect, enemy.transform.position, enemy.transform.position, Color.white);

            // BeginTurn이 매 턴 1씩 줄이므로 +1: 예고한 턴 T 기준 T+N+1부터 다시 예고할 수 있다
            memory.RockfallCooldownRemaining = settings.CooldownTurns + 1;
            return;
        }

        bool hit = chosen.Action.Type == EnemyActionType.SpellHit;
        if (hit) PresentationCombatSettings.MarkRockfall(enemy);
        // 피해도 첫 착지와 같은 순간으로 늦춘다 (보스 연출을 켠 적만)
        enemy.SpellHitLeadTime = hit && settings.BossMotion ? settings.ImpactLead : 0f;
        PlayImpacts(enemy, settings, hit);
        EnemyTelegraph.Clear(memory);

        if (chosen.Action.Type == EnemyActionType.Wait)
            Debug.Log($"{enemy.name} rockfall misses", enemy);
    }

    // 돌진을 예고한 턴 T 기준 T+1 ~ T+lock 동안 잠근다 (쿨타임과 같은 셈). 돌진 설정이 없으면 잠그지 않는다.
    public static bool IsLockedByCharge(EnemyController enemy, RockfallSettings settings)
    {
        int remaining = enemy.Memory.ChargeCooldownRemaining;
        if (remaining <= 0 || !enemy.TryGetSettings(out ChargeSettings charge))
            return false;

        int turnsSinceWindUp = charge.CooldownTurns + 1 - remaining;
        return turnsSinceWindUp <= settings.LockAfterChargeTurns;
    }

    // 예고 칸을 memory.TelegraphCells에 넣는다. 안전 칸을 돌려준다.
    public static Vector3Int MarkArea(EnemyController enemy, RockfallSettings settings, Vector3Int playerCell, bool playerStunned)
    {
        Vector3Int center = enemy.CurrentCell;
        int radius = settings.Radius;

        Area.Clear();
        for (int dy = -radius; dy <= radius; dy++)
        {
            for (int dx = -radius; dx <= radius; dx++)
            {
                Vector3Int cell = center + new Vector3Int(dx, dy, 0);
                if (cell != center && DungeonCellRules.IsWalkable(cell, enemy.Floor, enemy.Walls))
                    Area.Add(cell);
            }
        }

        int count = Mathf.FloorToInt(Area.Count * settings.Coverage + 0.5f);
        Vector3Int safe = PickSafeCell(enemy, playerCell, playerStunned);
        int safeIndex = Area.IndexOf(safe);
        if (safeIndex >= 0)
        {
            Area[safeIndex] = Area[Area.Count - 1];
            Area.RemoveAt(Area.Count - 1);
        }

        // 부분 피셔–예이츠: 앞에서부터 count칸을 무작위로 고른다
        count = Mathf.Min(count, Area.Count);
        List<Vector3Int> cells = enemy.Memory.TelegraphCells;
        for (int i = 0; i < count; i++)
        {
            int pick = Random.Range(i, Area.Count);
            (Area[i], Area[pick]) = (Area[pick], Area[i]);
            cells.Add(Area[i]);
        }

        return safe;
    }

    // 플레이어가 다음 턴에 설 수 있는 칸 중 하나. 기절 중이면 움직일 수 없으므로 제자리다.
    private static Vector3Int PickSafeCell(EnemyController enemy, Vector3Int playerCell, bool playerStunned)
    {
        if (playerStunned)
            return playerCell;

        SafeChoices.Clear();
        SafeChoices.Add(playerCell);
        foreach (Vector3Int direction in EnemyController.CardinalDirectionArray)
        {
            Vector3Int next = playerCell + direction;
            if (DungeonCellRules.IsWalkable(next, enemy.Floor, enemy.Walls) && EnemyController.GetEnemyAtCell(next) == null)
                SafeChoices.Add(next);
        }

        return SafeChoices[Random.Range(0, SafeChoices.Count)];
    }

    private static bool IsStunned(PlayerController player)
    {
        return player != null && player.TryGetComponent(out StunnedStatus stunned) && stunned.TurnsLeft > 0;
    }

    // 이번 낙석의 착지 시각(초, 정렬됨)과 굵은 바위 착지 위치·시각. 테스트·연출이 읽는다
    public static IReadOnlyList<Vector3> ChunkLandingPoints => ChunkPoints;
    public static IReadOnlyList<float> ChunkLandingDelays => ChunkDelays;
    public static float ImpactDelayAt(int index) => Impacts[index].delay;
    public static int ImpactCount => Impacts.Count;

    // 이펙트 목록을 만들고 코루틴 하나(시전자에서 시작)로 늦춰 재생한다. 맞았으면 플레이어 칸에 바로 하나.
    // 보스 연출이 켜져 있으면 모든 착지를 impactLead만큼 늦추고 BossSkillMotion에 발구르기·바위를 맡긴다
    private static void PlayImpacts(EnemyController enemy, RockfallSettings settings, bool hitPlayer)
    {
        if (!BuildImpacts(enemy, settings, hitPlayer))
            return;

        bool motionShakes = false;
        if (settings.BossMotion && enemy.TryGetSettings(out BossSkillMotion motion))
            motionShakes = motion.PlayRockfall(ChunkPoints, ChunkDelays, settings.ShakeDistance, settings.ShakeDuration);

        if (Impacts.Count == 0)
            return;
        if (impactRunner != null && impactRoutine != null)
            impactRunner.StopCoroutine(impactRoutine);
        impactRunner = enemy;
        impactRoutine = enemy.StartCoroutine(PlayDelayed(settings, !motionShakes));
    }

    // 착지 목록(Impacts)과 굵은 바위 목록을 만든다. 만들 것이 없으면 false
    public static bool BuildImpacts(EnemyController enemy, RockfallSettings settings, bool hitPlayer)
    {
        Impacts.Clear();
        ChunkPoints.Clear();
        ChunkDelays.Clear();
        List<Vector3Int> cells = enemy.Memory.TelegraphCells;
        if (enemy.MovementGrid == null || settings.ImpactEffect == null || cells.Count == 0)
            return false;

        float lead = settings.BossMotion ? settings.ImpactLead : 0f;
        if (hitPlayer && enemy.Player != null)
            Impacts.Add(new Impact { point = enemy.MovementGrid.GetCellCenterWorld(enemy.Player.CurrentCell), delay = lead });

        Camera view = enemy.Player != null ? enemy.Player.MovementCamera : null;
        PickImpactCells(cells, enemy.MovementGrid, view, Object.FindAnyObjectByType<FogOfWar>(), settings.MaxImpactEffects, VisibleCells);
        int chunkStep = settings.ChunkCount > 0 ? Mathf.Max(1, VisibleCells.Count / settings.ChunkCount) : 0;
        for (int i = 0; i < VisibleCells.Count; i++)
        {
            var impact = new Impact
            {
                point = enemy.MovementGrid.GetCellCenterWorld(VisibleCells[i]),
                delay = lead + Random.Range(0f, settings.MaxImpactDelay)
            };
            Impacts.Add(impact);

            // 굵은 바위: 보이는 예고 칸 중 고르게 몇 곳만 (안전 칸은 예고 칸이 아니라 자연히 빠진다)
            if (settings.BossMotion && chunkStep > 0 && i % chunkStep == 0 && ChunkPoints.Count < settings.ChunkCount)
            {
                ChunkPoints.Add(impact.point);
                ChunkDelays.Add(impact.delay);
            }
        }

        Impacts.Sort(ByDelay);
        return true;
    }

    // 예고 칸 중 카메라 화면 안이면서 안개로 보이는 칸(F8 전체 보기면 모두)만 result에 넣는다.
    // max칸을 넘으면 고르게 흩어 max칸만 남긴다. 카메라가 없으면 화면 조건을, 안개가 없거나 꺼져 있으면 시야 조건을 보지 않는다.
    public static void PickImpactCells(List<Vector3Int> telegraph, Grid grid, Camera view, FogOfWar fog, int max, List<Vector3Int> result)
    {
        result.Clear();
        bool useFog = fog != null && fog.isActiveAndEnabled && !fog.DebugRevealAll;
        foreach (Vector3Int cell in telegraph)
        {
            if (useFog && !fog.IsCellVisible(cell))
                continue;
            if (view != null)
            {
                Vector3 viewport = view.WorldToViewportPoint(grid.GetCellCenterWorld(cell));
                if (viewport.x < 0f || viewport.x > 1f || viewport.y < 0f || viewport.y > 1f)
                    continue;
            }
            result.Add(cell);
        }

        int count = result.Count;
        if (count <= max)
            return;
        if (max <= 0)
        {
            result.Clear();
            return;
        }

        // 고르게 흩어 앞쪽 max칸에 모은다. 읽는 자리(i * count / max + offset)는 i보다 작지 않아 아직 덮어쓰지 않은 칸이다
        int offset = Random.Range(0, count / max);
        for (int i = 0; i < max; i++)
            result[i] = result[i * count / max + offset];
        result.RemoveRange(max, count - max);
    }

    private static IEnumerator PlayDelayed(RockfallSettings settings, bool shakeOnFirst)
    {
        float startTime = Time.time;
        int next = 0;
        while (next < Impacts.Count)
        {
            float elapsed = Time.time - startTime;
            while (next < Impacts.Count && Impacts[next].delay <= elapsed)
            {
                Vector3 point = Impacts[next].point;
                EnemyController.SpawnEffect(settings.ImpactEffect, point, point, Color.white);
                if (next == 0 && shakeOnFirst)
                    Shake(settings);
                next++;
            }
            if (next < Impacts.Count)
                yield return null;
        }
        impactRoutine = null;
    }

    private static void Shake(RockfallSettings settings)
    {
        CameraFollow follow = Object.FindAnyObjectByType<CameraFollow>();
        if (follow != null)
            follow.Shake(settings.ShakeDistance, settings.ShakeDuration);
    }
}
