using UnityEngine;

// 전투 점수의 상황 배율 수치. 몬스터들이 같은 에셋을 참조하고, 점수는 몬스터마다 자기 상황으로 따로 계산한다.
//   특수 점수 = min(maxSpecialScore, 기본 확률 × 자기HP배율 × 플레이어HP배율 × 동료배율)
// 대상: Guard(방어), Retreat(후퇴). 성격이 다른 몬스터가 생기면 에셋을 복사해서 그 프리팹에만 연결한다.
[CreateAssetMenu(menuName = "Enemies/Combat Situation Tuning", fileName = "CombatSituationTuning")]
public class CombatSituationTuning : ScriptableObject
{
    [Header("자기 체력")]
    [Tooltip("자기 HP 비율이 이 값 이하이면 배율을 적용한다")]
    [SerializeField, Range(0f, 1f)] private float lowSelfHealthRatio = 0.3f;
    [Tooltip("자기 HP가 낮을 때 방어·후퇴 점수에 곱하는 값")]
    [SerializeField, Min(0f)] private float lowSelfHealthMultiplier = 2f;

    [Header("플레이어 체력")]
    [Tooltip("플레이어 HP 비율이 이 값 이하이면 배율을 적용한다")]
    [SerializeField, Range(0f, 1f)] private float lowPlayerHealthRatio = 0.3f;
    [Tooltip("플레이어 HP가 낮을 때 곱하는 값 (1보다 작으면 마무리하러 들어간다)")]
    [SerializeField, Min(0f)] private float lowPlayerHealthMultiplier = 0.5f;

    [Header("주변 무리 동료")]
    [Tooltip("동료를 세는 반경 (8방향 거리, 칸). 살아 있는 같은 무리원만, 자기는 빼고 센다")]
    [SerializeField, Min(0)] private int allyCountRadius = 3;
    [Tooltip("주변 동료가 0마리일 때 곱하는 값")]
    [SerializeField, Min(0f)] private float aloneMultiplier = 1.5f;
    [Tooltip("주변 동료가 이 수 이상이면 crowdedMultiplier를 곱한다")]
    [SerializeField, Min(0)] private int crowdedAllyCount = 3;
    [Tooltip("주변 동료가 많을 때 곱하는 값 (큰 무리일수록 대담하게 싸운다)")]
    [SerializeField, Min(0f)] private float crowdedMultiplier = 0.7f;

    [Header("상한")]
    [Tooltip("상황을 곱한 특수 점수의 최대값. 기본 행동이 항상 (1 - 이 값) 이상 남는다")]
    [SerializeField, Range(0f, 1f)] private float maxSpecialScore = 0.8f;

    public float LowSelfHealthRatio => lowSelfHealthRatio;
    public float LowSelfHealthMultiplier => lowSelfHealthMultiplier;
    public float LowPlayerHealthRatio => lowPlayerHealthRatio;
    public float LowPlayerHealthMultiplier => lowPlayerHealthMultiplier;
    public int AllyCountRadius => allyCountRadius;
    public float AloneMultiplier => aloneMultiplier;
    public int CrowdedAllyCount => crowdedAllyCount;
    public float CrowdedMultiplier => crowdedMultiplier;
    public float MaxSpecialScore => maxSpecialScore;

    // 상황 배율 (순수 계산). nearbyAllyCount가 -1이면 무리가 없는 적이라 동료 배율은 1이다.
    public float Multiplier(float selfHealthRatio, float playerHealthRatio, int nearbyAllyCount)
    {
        float multiplier = 1f;

        if (selfHealthRatio <= lowSelfHealthRatio)
            multiplier *= lowSelfHealthMultiplier;

        if (playerHealthRatio <= lowPlayerHealthRatio)
            multiplier *= lowPlayerHealthMultiplier;

        if (nearbyAllyCount == 0)
            multiplier *= aloneMultiplier;
        else if (nearbyAllyCount > 0 && nearbyAllyCount >= crowdedAllyCount)
            multiplier *= crowdedMultiplier;

        return multiplier;
    }

    // 기본 확률에 이번 턴의 상황 배율을 곱하고 상한을 적용한다
    public float Apply(float baseChance, in EnemyContext context)
    {
        float score = baseChance * Multiplier(context.SelfHealthRatio, context.PlayerHealthRatio, context.NearbyAllyCount);
        return Mathf.Min(maxSpecialScore, score);
    }
}
