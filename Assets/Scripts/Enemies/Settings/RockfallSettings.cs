using UnityEngine;

// 낙석을 쓰는 적(Golem2 보스)에만 붙이는 설정. RockfallRule이 읽는다.
// 가까우면 지면을 내려쳐 주변 바닥 대부분을 예고하고, 다음 턴에 플레이어가 그 안이면 피해를 준다.
// 플레이어가 다음 턴에 갈 수 있는 칸 중 최소 한 곳은 항상 예고에서 뺀다.
public class RockfallSettings : MonoBehaviour
{
    [Tooltip("조건이 맞을 때 낙석을 예고할 확률")]
    [SerializeField, Range(0f, 1f)] private float chance = 0.5f;

    [Tooltip("예고를 시작할 수 있는 플레이어와의 최대 거리 (8방향, 칸)")]
    [SerializeField, Min(1)] private int useDistance = 3;

    [Tooltip("낙석 범위: 시전자 기준 이 거리(8방향, 칸) 안의 걸을 수 있는 바닥")]
    [SerializeField, Range(1, 15)] private int radius = 10;

    [Tooltip("범위 안 바닥 중 예고할 비율 (반올림). 안전 칸 하나는 이 비율과 관계없이 뺀다")]
    [SerializeField, Range(0f, 1f)] private float coverage = 0.7f;

    [Tooltip("낙석 피해의 공격력 배율")]
    [SerializeField, Range(0.1f, 3f)] private float damageScale = 1.6f;

    [Tooltip("예고한 턴부터 세는 쿨타임")]
    [SerializeField, Min(0)] private int cooldownTurns = 5;

    [Tooltip("돌진을 예고한 뒤 이 턴 수 동안은 낙석을 예고하지 않는다 (같은 적의 ChargeSettings 쿨타임으로 센다. 그 쿨타임보다 길면 쿨타임이 끝날 때 풀린다)")]
    [SerializeField, Min(0)] private int lockAfterChargeTurns = 3;

    [Tooltip("떨어질 때 착지 이펙트를 재생할 최대 칸 수. 화면 안·시야 안 예고 칸에만 낸다 (플레이어가 맞으면 그 칸은 따로 하나 더)")]
    [SerializeField, Min(0)] private int maxImpactEffects = 60;

    [Tooltip("칸마다 착지 이펙트를 0 ~ 이 초만큼 무작위로 늦춘다 (한꺼번에 터지지 않게)")]
    [SerializeField, Min(0f)] private float maxImpactDelay = 0.4f;

    [Tooltip("첫 돌이 떨어질 때 화면 흔들기 거리 (CameraFollow.Shake). 0이면 흔들지 않는다")]
    [SerializeField, Min(0f)] private float shakeDistance = 0.12f;

    [Tooltip("화면 흔들기 시간 (초)")]
    [SerializeField, Min(0f)] private float shakeDuration = 0.3f;

    [Tooltip("예고할 때 시전자 위치에 재생할 이펙트 (Skills/Weapon/WarriorEarthsplitterImpactPolishedFX). 비우면 재생하지 않는다")]
    [SerializeField] private GameObject castEffect;

    [Tooltip("떨어질 때 칸마다 재생할 1회용 이펙트 (Skills/MeteorImpact). 비우면 재생하지 않는다")]
    [SerializeField] private GameObject impactEffect;

    [Header("보스 연출 (Golem2만 켬, BossSkillMotion 필요)")]
    [Tooltip("켜면 발구르기·공중 낙석·굵은 바위 연출을 하고, 모든 착지와 피해를 impactLead초 늦춘다. 끄면 지금 연출·시각 그대로")]
    [SerializeField] private bool bossMotion = false;

    [Tooltip("실행 시작부터 첫 착지(와 피해)까지 시간(초). 발구르기와 바위 낙하에 쓰는 선행 시간")]
    [SerializeField, Min(0f)] private float impactLead = 0.4f;

    [Tooltip("굵은 바위를 떨어뜨릴 예고 칸 수 (화면에 보이는 칸 중 고르게)")]
    [SerializeField, Min(0)] private int chunkCount = 4;

    public bool BossMotion => bossMotion;
    public float ImpactLead => impactLead;
    public int ChunkCount => chunkCount;
    public float Chance => chance;
    public int UseDistance => useDistance;
    public int Radius => radius;
    public float Coverage => coverage;
    public float DamageScale => damageScale;
    public int CooldownTurns => cooldownTurns;
    public int LockAfterChargeTurns => lockAfterChargeTurns;
    public int MaxImpactEffects => maxImpactEffects;
    public float MaxImpactDelay => maxImpactDelay;
    public float ShakeDistance => shakeDistance;
    public float ShakeDuration => shakeDuration;
    public GameObject CastEffect => castEffect;
    public GameObject ImpactEffect => impactEffect;
}
