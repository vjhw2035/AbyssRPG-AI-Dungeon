using System.Collections.Generic;
using UnityEngine;

public enum EnemyInvestigatePhase
{
    GoToTarget,
    LookAround,
    ReturnHome
}

// 예고 중인 특수 스킬. 예고한 다음 자기 턴에 실행한다. 새 값은 맨 뒤에 추가한다.
public enum EnemyWindUp
{
    None,
    Charge,
    CrushingBlow,
    Thrust,
    Summon,
    PoisonCloud,
    LifeDrain,
    Fireball,
    Lightning,
    PackHeal,
    FireBarrage,
    TailSweep,
    VenomSpit,
    FlameBreath,
    WingDive,
    Inferno,
    GolemLaser,
    Rockfall,
    GroundRift,
    HeavyPunch
}

// 적 한 마리가 턴을 넘어 기억하는 상태. 인식(EnemyPerception)과 규칙(IEnemyRule)이 함께 읽고 쓴다.
public class EnemyMemory
{
    // 순찰 기준점 (스폰 위치)
    public Vector3Int PatrolOrigin;

    // 플레이어를 마지막으로 "실제로 본" 위치. 시야를 잃은 뒤 플레이어의 진짜 위치를 몰래 따라가지 않기 위해 이것만 쓴다.
    public bool HasLastKnownPlayerCell;
    public Vector3Int LastKnownPlayerCell;
    public bool ReachedLastKnownArea;
    public int SearchTurnsRemaining;

    // 원거리 적의 후퇴 제한
    public int RetreatCooldownRemaining;
    public int RetreatsUsedThisEncounter;

    // 방어 자세 (GuardSettings가 있는 적). 자기 다음 턴 시작에 풀리고, 푼 뒤 쿨다운 동안은 다시 방어하지 않는다.
    public bool IsGuarding;
    public int GuardCooldownRemaining;

    // 예고형 공격 (돌진, 내려찍기)과 찌르기. 쿨다운은 EnemyPerception.BeginTurn에서 1씩 줄인다.
    public EnemyWindUp PendingWindUp;
    public Vector3Int WindUpDirection;      // 돌진 방향 (상하좌우 단위 벡터)
    public int ChargeCooldownRemaining;
    public int CrushingBlowCooldownRemaining;
    public int ThrustCooldownRemaining;
    public int StaggerTurnsRemaining;       // 허덕임: 남은 자기 턴 동안 아무것도 하지 않는다

    // 예고 칸: 이번 예고의 표시·판정 칸. 재사용하고, 바꾸는 것은 EnemyTelegraph(Begin/Clear)로만 한다.
    public readonly List<Vector3Int> TelegraphCells = new(9);
    public int TelegraphVersion;            // 칸이 바뀔 때마다 1 올린다. EnemyTelegraphView가 다시 그릴지 판단한다

    // 네크로맨서 스킬 쿨다운과 소환물 (살아 있는 수는 이 목록만 센다)
    public int SummonCooldownRemaining;
    public int PoisonCloudCooldownRemaining;
    public int LifeDrainCooldownRemaining;
    public readonly List<EnemyController> Summons = new(4);

    // Gob5(고블린 보스) 스킬 쿨다운
    public int FireballCooldownRemaining;
    public int LightningCooldownRemaining;
    public int PackHealCooldownRemaining;

    // 4층 보스방 우두머리 스킬
    public int StoneSkinCooldownRemaining;
    public int FireBarrageCooldownRemaining;
    public int FireBarrageVolleysLeft;      // 화염 폭격이 앞으로 몇 번 더 떨어지는지

    // 4층 리자드·드래곤 전용 스킬 쿨다운
    public int TailSweepCooldownRemaining;
    public int VenomSpitCooldownRemaining;
    public int FlameBreathCooldownRemaining;
    public int WingDiveCooldownRemaining;

    // 4층 드래곤 보스 지옥불 파동: 쿨다운, 중심 칸, 지금 몇 번째 겹인지, 이번 시전에 플레이어가 이미 맞았는지
    public int InfernoCooldownRemaining;
    public Vector3Int InfernoCenter;
    public int InfernoStep;
    public bool InfernoPlayerHit;

    // 3층 골렘 스킬 쿨다운 (Golem5 레이저, Golem2 보스 낙석)
    public int GolemLaserCooldownRemaining;
    public int RockfallCooldownRemaining;

    // Golem4 지면 가르기: 쿨다운, 이번 턴까지 갈라진 칸 수, 방향(8방향 단위), 이번 시전에 플레이어가 이미 맞았는지
    public int GroundRiftCooldownRemaining;
    public int GroundRiftStep;
    public Vector3Int GroundRiftDirection;
    public bool GroundRiftPlayerHit;
    // 세 줄 지면 가르기: TelegraphCells 각 칸이 줄에서 몇 번째 칸인지 (1부터). 한 줄이면 비어 있다
    public readonly System.Collections.Generic.List<int> GroundRiftCellSteps = new();

    // 어느 각도 돌진(ChargeSettings.aimAnyAngle): 예고할 때 플레이어까지의 칸 차이. 돌진 선은 매번 이것으로 다시 긋는다
    public Vector3Int ChargeAim;

    // Golem2 강펀치: 쿨다운, 단계(0 예고 턴, 1 기 모은 턴), 착탄점 ◎, 반대(오른쪽) 주먹인지
    public int HeavyPunchCooldownRemaining;
    public int HeavyPunchStage;
    public Vector3Int HeavyPunchTarget;
    public bool HeavyPunchLeftFist;

    // 칸은 정해졌지만 아직 빨간 칸을 그리지 않는 예고 (강펀치 1턴째). 자동 이동도 이 칸에서 멈추지 않는다
    public bool TelegraphHidden;

    // 조사 (소음, 동료의 알림, 시야 가장자리 의심)
    public Vector3Int InvestigateTarget;
    public EnemyInvestigateReason InvestigateReason;
    public EnemyInvestigatePhase InvestigatePhase;
    public int InvestigateTurnsRemaining;
    public int BlockedReturnTurns;

    // 이번 교전에서 발견 알림을 이미 보냈거나 받았는지. 알림이 연쇄되는 것을 막는다.
    public bool AlertShared;
}
