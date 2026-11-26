using UnityEngine;

// 생명력 흡수를 쓰는 적(Necromancer)에만 붙이는 설정. LifeDrainRule과 EnemyController.ExecuteLifeDrain이 읽는다.
// 플레이어 칸과 상하좌우 칸을 예고하고, 다음 턴에 그 안이면 피해를 주고 실제로 들어간 피해만큼 회복한다.
public class LifeDrainSettings : MonoBehaviour
{
    [Tooltip("조건이 맞을 때 흡수를 예고할 확률")]
    [SerializeField, Range(0f, 1f)] private float chance = 0.25f;

    [Tooltip("플레이어와의 최대 거리 (8방향, 칸). 시야도 필요하다")]
    [SerializeField, Min(1)] private int range = 4;

    [Tooltip("흡수 피해의 공격력 배율")]
    [SerializeField, Range(0.1f, 3f)] private float damageScale = 1.2f;

    [Tooltip("실제로 들어간 피해 중 회복하는 비율")]
    [SerializeField, Range(0f, 2f)] private float healRatio = 1f;

    [Tooltip("예고한 턴부터 세는 쿨타임")]
    [SerializeField, Min(0)] private int cooldownTurns = 3;

    [Tooltip("흡수할 때 네크로맨서 위치에 재생할 이펙트 (Interactions/HealEffect). 비우면 재생하지 않는다")]
    [SerializeField] private GameObject healEffect;

    [Tooltip("흡수가 맞을 때 플레이어 위치에 재생 (Debuffs/Hp_DownEffect). 비우면 재생하지 않는다")]
    [SerializeField] private GameObject hitEffect;

    public float Chance => chance;
    public int Range => range;
    public float DamageScale => damageScale;
    public float HealRatio => healRatio;
    public int CooldownTurns => cooldownTurns;
    public GameObject HealEffect => healEffect;
    public GameObject HitEffect => hitEffect;
}
