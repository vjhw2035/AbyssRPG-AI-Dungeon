using UnityEngine;

// 쌍검 적(SkeletonDual)에만 붙이는 설정. DualStrikeRule이 읽는다.
public class DualStrikeSettings : MonoBehaviour
{
    [Tooltip("타격 한 번의 공격력 배율 (공격력 x 배율)")]
    [SerializeField, Range(0.1f, 1f)] private float damageScale = 0.7f;

    [Tooltip("플레이어가 상하좌우에 있을 때 때리는 횟수")]
    [SerializeField, Min(1)] private int crossHits = 2;

    [Tooltip("플레이어가 대각선에 있을 때 공격 대신 플레이어의 상하좌우 칸으로 옮길 확률")]
    [SerializeField, Range(0f, 1f)] private float moveToCrossChance = 0.3f;

    public float DamageScale => damageScale;
    public int CrossHits => crossHits;
    public float MoveToCrossChance => moveToCrossChance;
}
