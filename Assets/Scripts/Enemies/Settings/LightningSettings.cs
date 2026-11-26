using UnityEngine;

// 번개 직선을 쓰는 적(Gob5)에만 붙이는 설정. LightningRule이 읽는다.
// 플레이어가 일직선(상하좌우·대각)에 있으면 그 방향으로 벽 앞까지 예고하고, 다음 턴에 그 안이면 피해를 준다.
public class LightningSettings : MonoBehaviour
{
    [Tooltip("조건이 맞을 때 번개를 예고할 확률")]
    [SerializeField, Range(0f, 1f)] private float chance = 0.25f;

    [Tooltip("예고를 시작할 수 있는 플레이어와의 최대 거리 (일직선, 칸). 사이 칸이 모두 걸을 수 있어야 한다")]
    [SerializeField, Min(1)] private int maxTriggerDistance = 6;

    [Tooltip("번개 선의 최대 길이 (칸). 벽을 만나면 그 앞에서 멈춘다. 다른 적은 관통한다")]
    [SerializeField, Range(1, 8)] private int maxLineCells = 8;

    [Tooltip("번개 피해의 공격력 배율")]
    [SerializeField, Range(0.1f, 3f)] private float damageScale = 1.5f;

    [Tooltip("예고한 턴부터 세는 쿨타임")]
    [SerializeField, Min(0)] private int cooldownTurns = 4;

    [Tooltip("예고할 때 시전자 위치에 재생할 이펙트 (Interactions/MagicEffect). 비우면 재생하지 않는다")]
    [SerializeField] private GameObject castEffect;

    [Tooltip("실행할 때 표시 칸마다 재생할 1회용 이펙트. 비우면 재생하지 않는다")]
    [SerializeField] private GameObject impactEffect;

    public float Chance => chance;
    public int MaxTriggerDistance => maxTriggerDistance;
    public int MaxLineCells => maxLineCells;
    public float DamageScale => damageScale;
    public int CooldownTurns => cooldownTurns;
    public GameObject CastEffect => castEffect;
    public GameObject ImpactEffect => impactEffect;
}
