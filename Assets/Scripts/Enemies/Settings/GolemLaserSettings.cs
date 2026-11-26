using UnityEngine;

// 레이저를 쓰는 적(Golem5)에만 붙이는 설정. GolemLaserRule이 읽는다.
// 플레이어가 보이면 그쪽으로 곧은 선(비스듬해도 됨)을 벽 앞까지 예고하고, 다음 턴에 그 안이면 피해를 준다.
public class GolemLaserSettings : MonoBehaviour
{
    [Tooltip("조건이 맞을 때 레이저를 예고할 확률")]
    [SerializeField, Range(0f, 1f)] private float chance = 0.5f;

    [Tooltip("레이저 선의 최대 길이 (칸, 8방향 거리). 플레이어가 이보다 멀면 예고하지 않는다. 벽을 만나면 그 앞에서 멈추고, 다른 적은 지나간다")]
    [SerializeField, Range(1, 30)] private int maxLineCells = 20;

    [Tooltip("레이저 피해의 공격력 배율")]
    [SerializeField, Range(0.1f, 3f)] private float damageScale = 2f;

    [Tooltip("예고한 턴부터 세는 쿨타임")]
    [SerializeField, Min(0)] private int cooldownTurns = 3;

    [Tooltip("예고할 때 시전자 위치에 재생할 이펙트 (Interactions/MagicEffect). 비우면 재생하지 않는다")]
    [SerializeField] private GameObject castEffect;

    [Tooltip("발사할 때 선 칸마다 재생할 1회용 이펙트 (Skills/ArcaneImpact). 비우면 재생하지 않는다")]
    [SerializeField] private GameObject impactEffect;

    public float Chance => chance;
    public int MaxLineCells => maxLineCells;
    public float DamageScale => damageScale;
    public int CooldownTurns => cooldownTurns;
    public GameObject CastEffect => castEffect;
    public GameObject ImpactEffect => impactEffect;
}
