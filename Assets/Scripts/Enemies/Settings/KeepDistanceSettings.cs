using UnityEngine;

// 거리를 유지하는 적(Necromancer)에만 붙이는 설정. KeepDistanceRule이 읽는다.
// 가까우면 확률적으로 물러나고, 적당한 거리면 다가가지 않고 그 자리에서 버틴다(스킬 사용).
public class KeepDistanceSettings : MonoBehaviour
{
    [Tooltip("플레이어가 이 거리 이하(8방향)이면 물러나기 후보를 넣는다")]
    [SerializeField, Min(1)] private int retreatWithin = 2;

    [Tooltip("물러나기 점수 합 (물러날 칸 수로 나눈다)")]
    [SerializeField, Range(0f, 1f)] private float retreatChance = 0.6f;

    [Tooltip("이 거리 이상이면 버틴다 (다가가지 않음)")]
    [SerializeField, Min(1)] private int holdMin = 2;

    [Tooltip("이 거리 이하이면 버틴다. 더 멀면 다가간다")]
    [SerializeField, Min(1)] private int holdMax = 5;

    public int RetreatWithin => retreatWithin;
    public float RetreatChance => retreatChance;
    public int HoldMin => holdMin;
    public int HoldMax => holdMax;
}
