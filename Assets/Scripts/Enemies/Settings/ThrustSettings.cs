using UnityEngine;

// 찌르기를 쓰는 적(SkeletonGeneral)에만 붙이는 설정. ThrustRule이 읽는다.
// 플레이어가 상하좌우 일직선으로 정확히 distance칸이고 사이가 비어 있으면, 확률적으로 그 자리에서 찌른다.
public class ThrustSettings : MonoBehaviour
{
    [Tooltip("조건이 맞을 때 다가가는 대신 찌를 확률")]
    [SerializeField, Range(0f, 1f)] private float chance = 0.5f;

    [Tooltip("찌를 수 있는 플레이어와의 거리 (상하좌우 일직선, 칸)")]
    [SerializeField, Min(2)] private int distance = 2;

    [Tooltip("찌르기의 공격력 배율")]
    [SerializeField, Range(0.1f, 3f)] private float damageScale = 1.4f;

    [Tooltip("찌른 턴부터 세는 쿨타임 (이 턴 수가 지나야 다시 찌른다)")]
    [SerializeField, Min(0)] private int cooldownTurns = 2;

    [Tooltip("찌를 때(빗나가도) 재생할 이펙트 (Weapon/WarriorThrustFX). 비우면 재생하지 않는다")]
    [SerializeField] private GameObject swingEffect;

    [Tooltip("장군 위치에서 찌르는 방향으로 이만큼 떨어진 곳에 재생한다 (월드 단위, 플레이어 Strike와 같은 1.3)")]
    [SerializeField, Min(0f)] private float swingOffset = 1.3f;

    public float Chance => chance;
    public int Distance => distance;
    public float DamageScale => damageScale;
    public int CooldownTurns => cooldownTurns;
    public GameObject SwingEffect => swingEffect;
    public float SwingOffset => swingOffset;
}
