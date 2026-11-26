using UnityEngine;

// 방어 자세를 쓰는 적(Gob3)에만 붙이는 설정. GuardRule이 읽고, EnemyController가 방패를 잠깐 장착한다.
// 주의: EquipmentManager가 붙어 있으면 전투 방어력은 UnitStats.defense 대신 장비 armor 합계를 쓴다.
//       평소 방어력은 EquipmentManager의 Body 장비(GoblinHide)로 맞춘다.
public class GuardSettings : MonoBehaviour
{
    [Tooltip("플레이어가 붙어 있을 때 공격 대신 방어 자세를 취할 확률")]
    [SerializeField, Range(0f, 1f)] private float guardChance = 0.3f;

    [Tooltip("방어 자세를 푼 뒤 다시 방어하지 않는 턴 수")]
    [SerializeField, Min(0)] private int guardCooldownTurns = 2;

    [Tooltip("방어 중에만 OffHand에 장착하는 방패. 막기 확률과 피해 감소는 CombatSystem이 이 방패로 계산한다.\n" +
             "이 적의 UnitStats.defense를 바꾸면 EquipmentManager Body 장비(GoblinHide)의 armor도 같이 바꿔야 평소 방어력이 맞는다")]
    [SerializeField] private EquipmentItemData guardShield;

    [Tooltip("방어 중에 켤 표시 오브젝트 (선택). 비워두면 표시하지 않는다")]
    [SerializeField] private GameObject guardIndicator;

    [Tooltip("방어 자세를 시작할 때 한 번 재생 (Buffs/Def_UpEffect). 비우면 재생하지 않는다")]
    [SerializeField] private GameObject guardEffect;

    public float GuardChance => guardChance;
    public int GuardCooldownTurns => guardCooldownTurns;
    public EquipmentItemData GuardShield => guardShield;
    public GameObject GuardIndicator => guardIndicator;
    public GameObject GuardEffect => guardEffect;
}
