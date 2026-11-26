using UnityEngine;

// 치유 주술을 쓰는 적(Gob5)에만 붙이는 설정. PackHealRule과 EnemyController.ExecutePackHeal이 읽는다.
// 자기나 근처 무리원이 다쳤으면 예고("!!"만, 붉은 칸 없음)하고, 다음 턴에 자기와 반경 안 무리원을 회복한다.
public class PackHealSettings : MonoBehaviour
{
    [Tooltip("조건이 맞을 때 치유를 예고할 확률")]
    [SerializeField, Range(0f, 1f)] private float chance = 0.2f;

    [Tooltip("치유 반경 (8방향, 칸). 자기 자신은 항상 포함")]
    [SerializeField, Min(0)] private int radius = 3;

    [Tooltip("자기 또는 반경 안 무리원 중 HP 비율이 이 값 이하인 대상이 있으면 예고한다")]
    [SerializeField, Range(0f, 1f)] private float triggerHealthRatio = 0.7f;

    [Tooltip("대상마다 회복하는 양 (대상 최대 HP 비율, 최소 1)")]
    [SerializeField, Range(0f, 1f)] private float healRatio = 0.3f;

    [Tooltip("예고한 턴부터 세는 쿨타임")]
    [SerializeField, Min(0)] private int cooldownTurns = 5;

    [Tooltip("예고할 때 시전자 위치에 재생할 이펙트 (Interactions/Buff_AnimEffect). 비우면 재생하지 않는다")]
    [SerializeField] private GameObject castEffect;

    [Tooltip("회복할 때 대상마다 재생할 이펙트 (Interactions/HealEffect). 비우면 재생하지 않는다")]
    [SerializeField] private GameObject healEffect;

    public float Chance => chance;
    public int Radius => radius;
    public float TriggerHealthRatio => triggerHealthRatio;
    public float HealRatio => healRatio;
    public int CooldownTurns => cooldownTurns;
    public GameObject CastEffect => castEffect;
    public GameObject HealEffect => healEffect;
}
