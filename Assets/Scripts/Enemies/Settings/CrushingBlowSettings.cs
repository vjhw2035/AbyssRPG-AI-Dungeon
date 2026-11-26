using UnityEngine;

// 내려찍기를 쓰는 적(SkeletonGeneral)에만 붙이는 설정. CrushingBlowRule이 읽는다.
// 인접하면 확률적으로 기합하고, 다음 턴에 여전히 인접하면 강타한다(아니면 헛스윙).
public class CrushingBlowSettings : MonoBehaviour
{
    [Tooltip("플레이어가 붙어 있을 때 기합(예고)할 확률")]
    [SerializeField, Range(0f, 1f)] private float windUpChance = 0.3f;

    [Tooltip("강타의 공격력 배율")]
    [SerializeField, Range(0.1f, 3f)] private float damageScale = 2f;

    [Tooltip("기합한 턴부터 세는 쿨타임 (이 턴 수가 지나야 다시 기합한다)")]
    [SerializeField, Min(0)] private int cooldownTurns = 4;

    [Tooltip("강타할 때(빗나가도) 예고 중심 칸에 재생할 이펙트 (Weapon/WarriorCrushingBlowFX). 비우면 재생하지 않는다")]
    [SerializeField] private GameObject swingEffect;

    public float WindUpChance => windUpChance;
    public float DamageScale => damageScale;
    public int CooldownTurns => cooldownTurns;
    public GameObject SwingEffect => swingEffect;
}
