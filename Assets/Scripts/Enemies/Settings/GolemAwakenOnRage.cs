using System;
using UnityEngine;

// Golem2(골렘 층 보스)에만 붙인다. 자기 HP 비율이 BossRageSettings.HealthRatio 이하로 처음 내려간 순간 Enraged를 한 번 낸다.
// 살아 있을 때만 낸다 (50% 위에서 한 번에 죽으면 내지 않음). 회복으로 다시 올라갔다 내려와도 두 번째는 없다.
// 씬의 GolemStatueAwaken이 듣고 보스 방 석상을 깨운다 (StoneSkinStatus.Started → DesertBossArena와 같은 방식).
[RequireComponent(typeof(UnitStats))]
public class GolemAwakenOnRage : MonoBehaviour
{
    public static event Action<EnemyController> Enraged;

    private UnitStats stats;
    private bool fired;

    public bool Fired => fired;

    private void OnEnable()
    {
        stats = GetComponent<UnitStats>();
        stats.HealthChanged += OnHealthChanged;
    }

    private void OnDisable()
    {
        if (stats != null)
            stats.HealthChanged -= OnHealthChanged;
    }

    // 분노 기준은 BossRageSettings와 같다. 설정이 없으면 0.5
    public void OnHealthChanged(int current, int max)
    {
        if (fired || current <= 0 || max <= 0)
            return;

        float ratio = TryGetComponent(out BossRageSettings rage) ? rage.HealthRatio : 0.5f;
        if ((float)current / max > ratio)
            return;

        fired = true;
        Enraged?.Invoke(GetComponent<EnemyController>());
    }
}
