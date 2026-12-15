using UnityEngine;

// 강펀치를 쓰는 적(Golem2 보스)에만 붙이는 설정. HeavyPunchRule이 읽는다.
// 예고 턴(착탄점만 표시) → 기 모으는 턴(20칸 빨간 표시, 아무것도 안 함) → 실행 턴(20칸 안이면 일반 강타).
public class HeavyPunchSettings : MonoBehaviour
{
    [Tooltip("조건이 맞을 때 강펀치를 예고할 확률 (분노면 BossRage 배율)")]
    [SerializeField, Range(0f, 1f)] private float chance = 0.4f;

    [Tooltip("맞았을 때 공격력 배율 (마법이 아닌 일반 강타, 방어력 적용)")]
    [SerializeField, Range(0.1f, 5f)] private float damageScale = 2.5f;

    [Tooltip("예고한 턴부터 세는 쿨타임 (이 턴 수가 지나야 다시 예고한다)")]
    [SerializeField, Min(0)] private int cooldownTurns = 5;

    public float Chance => chance;
    public float DamageScale => damageScale;
    public int CooldownTurns => cooldownTurns;
}
