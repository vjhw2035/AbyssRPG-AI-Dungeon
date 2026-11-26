using UnityEngine;

// 전투 점수제에서 기본 행동(일반 공격·버티기) 또는 넘김 몫을 최소한 남기는 설정. 이것이 붙은 적만 적용된다(Necromancer).
// 특수 점수 합이 (1 − minBasicShare)를 넘으면 특수 점수를 같은 비율로 줄인다. 특수끼리의 비율은 그대로다.
// CombatChoiceRule이 적마다 첫 결정에서 한 번 찾아 두고, 값은 매 턴 읽는다.
public class CombatBalanceSettings : MonoBehaviour
{
    [Tooltip("기본 행동(또는 넘김)이 최소한 받는 몫. 0이면 기존과 같다")]
    [SerializeField, Range(0f, 0.9f)] private float minBasicShare = 0.3f;

    public float MinBasicShare => minBasicShare;
}
