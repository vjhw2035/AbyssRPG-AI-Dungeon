using UnityEngine;

// 보스(Gob5)에만 붙이는 분노 설정. 자기 HP가 낮으면 특수 스킬 예고 점수를 올린다(BossRage.Apply).
public class BossRageSettings : MonoBehaviour
{
    [Tooltip("자기 HP 비율이 이 값 이하이면 분노")]
    [SerializeField, Range(0f, 1f)] private float healthRatio = 0.5f;

    [Tooltip("분노 중 특수 스킬 예고 점수 배율 (합이 1을 넘으면 특수 후보끼리 비율로 나뉜다)")]
    [SerializeField, Min(1f)] private float chanceMultiplier = 1.5f;

    public float HealthRatio => healthRatio;
    public float ChanceMultiplier => chanceMultiplier;
}

// 예고 점수에 분노 배율을 곱한다. 설정이 없거나 HP가 기준보다 높으면 그대로 돌려준다. 실행 점수(1)에는 쓰지 않는다.
public static class BossRage
{
    public static float Apply(float chance, EnemyController enemy)
    {
        if (enemy.TryGetSettings(out BossRageSettings settings) && enemy.HealthRatio <= settings.HealthRatio)
            return chance * settings.ChanceMultiplier;

        return chance;
    }
}
