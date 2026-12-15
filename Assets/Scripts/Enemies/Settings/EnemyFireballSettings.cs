using UnityEngine;

// 화염구를 쓰는 적(Gob5)에만 붙이는 설정. FireballRule이 읽는다. (Core의 플레이어 스킬 FireballSettings와 이름이 겹치지 않게 Enemy를 붙였다)
// 플레이어 칸과 상하좌우 칸을 예고하고, 다음 턴에 그 안이면 공격력 × damageScale 피해를 준다.
public class EnemyFireballSettings : MonoBehaviour
{
    // 떨어지는 범위. Cross = 플레이어 칸 + 상하좌우 (Gob5 화염구, 기본),
    // SquareAhead = 플레이어보다 시전자 쪽으로 한 칸 앞을 가운데로 한 3x3 (Golem1 바위, 시전자 칸 제외). 시전자 반대쪽으로 물러나면 피한다
    public enum AreaShape { Cross, SquareAhead }

    [Tooltip("떨어지는 범위: Cross = 십자 5칸, SquareAhead = 플레이어 한 칸 앞 3x3")]
    [SerializeField] private AreaShape area = AreaShape.Cross;

    [Tooltip("조건이 맞을 때 화염구를 예고할 확률")]
    [SerializeField, Range(0f, 1f)] private float chance = 0.3f;

    [Tooltip("플레이어와의 최소 거리 (8방향, 칸)")]
    [SerializeField, Min(1)] private int minRange = 2;

    [Tooltip("플레이어와의 최대 거리 (8방향, 칸). 시야도 필요하다")]
    [SerializeField, Min(1)] private int maxRange = 5;

    [Tooltip("화염구 피해의 공격력 배율")]
    [SerializeField, Range(0.1f, 3f)] private float damageScale = 1.3f;

    [Tooltip("예고한 턴부터 세는 쿨타임")]
    [SerializeField, Min(0)] private int cooldownTurns = 3;

    [Tooltip("예고할 때 시전자 위치에 재생할 이펙트 (Interactions/MagicEffect). 비우면 재생하지 않는다")]
    [SerializeField] private GameObject castEffect;

    [Tooltip("실행 턴에 Gob5에서 예고 중심 칸으로 날아가는 불덩이 (Skills/FireballMissile, FireballMissileView). 비우면 날리지 않고 바로 착지 이펙트")]
    [SerializeField] private GameObject missileEffect;

    [Tooltip("착지 때 예고 중심 칸에 재생 (Skills/ArcaneImpact). 비우면 재생하지 않는다")]
    [SerializeField] private GameObject impactEffect;

    [Tooltip("SquareAhead에서 켜면 3×3 가운데가 '예고할 때의 플레이어 칸'이 된다 (Golem1). 끄면 지금처럼 플레이어보다 시전자 쪽 한 칸 앞")]
    [SerializeField] private bool centerOnPlayer = false;

    public AreaShape Area => area;
    public bool CenterOnPlayer => centerOnPlayer;
    public float Chance => chance;
    public int MinRange => minRange;
    public int MaxRange => maxRange;
    public float DamageScale => damageScale;
    public int CooldownTurns => cooldownTurns;
    public GameObject CastEffect => castEffect;
    public GameObject MissileEffect => missileEffect;
    public GameObject ImpactEffect => impactEffect;
}
