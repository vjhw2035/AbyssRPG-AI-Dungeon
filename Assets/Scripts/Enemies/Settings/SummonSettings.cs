using System;
using System.Collections.Generic;
using UnityEngine;

// 해골을 소환하는 적(Necromancer)에만 붙이는 설정. SummonRule과 EnemyController.ExecuteSummon이 읽는다.
// 예고 때 주변 칸을 고르고 붉게 표시한 뒤, 다음 턴에 칸마다 가중치 뽑기로 해골을 소환한다.
public class SummonSettings : MonoBehaviour
{
    [Serializable]
    public class Entry
    {
        [Tooltip("소환할 적 프리팹. EntitySpawner에 연결된 것과 같은 프리팹 에셋을 넣는다 (궁수는 그래야 원거리로 설정된다)")]
        public EnemyController prefab;

        [Tooltip("뽑힐 비율 (클수록 자주 나온다)")]
        [Min(0)] public int weight;
    }

    [Tooltip("소환 후보와 가중치. 기본: SkeletonSword 40, SkeletonArcher 30, SkeletonDual 20, SkeletonGeneral 10")]
    [SerializeField] private List<Entry> entries = new();

    [Tooltip("한 번에 소환하는 수 (예고 칸 수)")]
    [SerializeField, Min(1)] private int summonCount = 2;

    [Tooltip("살아 있는 소환물이 이 수 이상이면 소환하지 않는다")]
    [SerializeField, Min(1)] private int maxAliveSummons = 4;

    [Tooltip("조건이 맞을 때 소환을 예고할 확률")]
    [SerializeField, Range(0f, 1f)] private float chance = 0.35f;

    [Tooltip("플레이어와의 8방향 거리가 이 값 이하일 때만 소환을 예고한다")]
    [SerializeField, Min(1)] private int range = 6;

    [Tooltip("예고한 턴부터 세는 쿨타임")]
    [SerializeField, Min(0)] private int cooldownTurns = 6;

    [Tooltip("소환 칸을 찾는 가장 안쪽 고리 (8방향 거리)")]
    [SerializeField, Min(1)] private int minRing = 1;

    [Tooltip("소환 칸을 찾는 가장 바깥 고리 (8방향 거리)")]
    [SerializeField, Min(1)] private int maxRing = 2;

    [Tooltip("예고 때 표시 칸마다 한 번 재생할 이펙트 (Interactions/MagicEffect). 비우면 재생하지 않는다")]
    [SerializeField] private GameObject castEffect;

    [Tooltip("소환할 때 칸마다 한 번 재생할 이펙트 (Interactions/PulseEffect). 비우면 재생하지 않는다")]
    [SerializeField] private GameObject spawnEffect;

    public IReadOnlyList<Entry> Entries => entries;
    public int SummonCount => summonCount;
    public int MaxAliveSummons => maxAliveSummons;
    public float Chance => chance;
    public int Range => range;
    public int CooldownTurns => cooldownTurns;
    public int MinRing => minRing;
    public int MaxRing => maxRing;
    public GameObject CastEffect => castEffect;
    public GameObject SpawnEffect => spawnEffect;

    public int TotalWeight
    {
        get
        {
            int total = 0;
            foreach (Entry entry in entries)
            {
                if (entry.prefab != null)
                    total += entry.weight;
            }
            return total;
        }
    }

    // roll(0 ~ TotalWeight-1)이 떨어지는 구간의 프리팹 (순수 계산). 기본값이면 0~39 Sword, 40~69 Archer, 70~89 Dual, 90~99 General
    public EnemyController PickSummonPrefab(int roll)
    {
        int cumulative = 0;

        foreach (Entry entry in entries)
        {
            if (entry.prefab == null || entry.weight <= 0)
                continue;

            cumulative += entry.weight;
            if (roll < cumulative)
                return entry.prefab;
        }

        return null;
    }
}
