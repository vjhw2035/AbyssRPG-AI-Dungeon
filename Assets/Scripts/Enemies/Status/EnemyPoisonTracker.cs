using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

// 적 스킬이 건 중독 (네크로맨서 독 구름). 상태이상 시스템이 없어서 AI 쪽에서 따로 관리한다.
// EnemyDirector 오브젝트에 실행 중에 붙는다(씬 수정 없음). TurnManager 이벤트를 구독한다.
//   중독: UnitTurnStarted마다 피해(방어 무시)를 주고 남은 턴을 줄인다. 다시 걸리면 턴 수를 갱신한다(중첩 없음).
//   독가스 표시: 독 함정(AbyssSpikeTrapGrid)과 같은 모양으로 바닥에 깔고, RoundCompleted마다 남은 라운드를 줄여 지운다.
// 독 함정의 독과는 별개다(합치지 않음). HUD 알림 형식만 함정과 맞춘다.
public class EnemyPoisonTracker : MonoBehaviour
{
    private struct Poison
    {
        public int Damage;
        public int Turns;
        public GameObject Effect;
    }

    private sealed class GasCloud
    {
        public readonly List<GameObject> Views = new(9);
        public int RoundsLeft;
    }

    private readonly Dictionary<UnitStats, Poison> poisoned = new();
    private readonly List<GasCloud> clouds = new();
    private TurnManager subscribedTurns;

    public static EnemyPoisonTracker Instance
    {
        get
        {
            EnemyDirector director = EnemyDirector.Instance;
            if (!director.TryGetComponent(out EnemyPoisonTracker tracker))
                tracker = director.gameObject.AddComponent<EnemyPoisonTracker>();
            return tracker;
        }
    }

    public int TurnsLeft(UnitStats target)
    {
        return target != null && poisoned.TryGetValue(target, out Poison poison) ? poison.Turns : 0;
    }

    // 지금 바닥에 깔린 독가스 칸 수 (테스트·디버그용)
    public int GasCellCount
    {
        get
        {
            int count = 0;
            foreach (GasCloud cloud in clouds)
                count += cloud.Views.Count;
            return count;
        }
    }

    public void Apply(UnitStats target, int damage, int turns, GameObject effect)
    {
        if (target == null || target.IsDead || turns <= 0)
            return;

        poisoned[target] = new Poison { Damage = damage, Turns = turns, Effect = effect };
        Subscribe();
    }

    // ── 독가스 바닥 표시 ─────────────────────────────────────

    // 칸마다 반투명 독가스 스프라이트를 깐다. 정렬은 독 함정 가스와 같다(바닥 타일맵 + 3).
    public void SpawnGasCloud(IReadOnlyList<Vector3Int> cells, EnemyController caster, Sprite sprite,
        float opacity, int rounds)
    {
        if (sprite == null || rounds <= 0 || cells.Count == 0 || caster.MovementGrid == null)
            return;

        int layer = 0;
        int order = 3;
        if (caster.Floor != null && caster.Floor.TryGetComponent(out TilemapRenderer floorRenderer))
        {
            layer = floorRenderer.sortingLayerID;
            order = floorRenderer.sortingOrder + 3;
        }

        GasCloud cloud = new GasCloud { RoundsLeft = rounds };

        foreach (Vector3Int cell in cells)
        {
            GameObject view = new GameObject($"NecroPoisonGas_{cell.x}_{cell.y}");
            view.transform.SetParent(transform, false);
            view.transform.position = caster.MovementGrid.GetCellCenterWorld(cell);

            SpriteRenderer spriteRenderer = view.AddComponent<SpriteRenderer>();
            spriteRenderer.sprite = sprite;
            spriteRenderer.color = new Color(1f, 1f, 1f, opacity);
            spriteRenderer.sortingLayerID = layer;
            spriteRenderer.sortingOrder = order;
            cloud.Views.Add(view);
        }

        clouds.Add(cloud);
        Subscribe();
    }

    private void OnRoundCompleted()
    {
        for (int i = clouds.Count - 1; i >= 0; i--)
        {
            clouds[i].RoundsLeft--;
            if (clouds[i].RoundsLeft > 0)
                continue;

            foreach (GameObject view in clouds[i].Views)
                DestroyObject(view);
            clouds.RemoveAt(i);
        }
    }

    private static void DestroyObject(GameObject target)
    {
        if (target == null)
            return;

        if (Application.isPlaying)
            Destroy(target);
        else
            DestroyImmediate(target);
    }

    // ── 턴 이벤트 ────────────────────────────────────────────

    // 처음 필요할 때(또는 TurnManager가 바뀌었을 때) 한 번 구독한다
    private void Subscribe()
    {
        TurnManager turns = TurnManager.Instance;
        if (turns == null || turns == subscribedTurns)
            return;

        Unsubscribe();
        subscribedTurns = turns;
        subscribedTurns.UnitTurnStarted += OnUnitTurnStarted;
        subscribedTurns.RoundCompleted += OnRoundCompleted;
    }

    private void Unsubscribe()
    {
        if (subscribedTurns == null)
            return;

        subscribedTurns.UnitTurnStarted -= OnUnitTurnStarted;
        subscribedTurns.RoundCompleted -= OnRoundCompleted;
    }

    private void OnUnitTurnStarted(UnitStats unit, Vector3Int cell)
    {
        if (unit == null || !poisoned.TryGetValue(unit, out Poison poison))
            return;

        if (unit.IsDead)
        {
            poisoned.Remove(unit);
            return;
        }

        int dealt = unit.ApplyCalculatedDamage(poison.Damage);

        if (poison.Effect != null)
            Instantiate(poison.Effect, unit.transform.position, Quaternion.identity);

        poison.Turns--;

        // 독 함정과 같은 형식의 HUD 알림 (플레이어만)
        if (unit.TryGetComponent(out PlayerController _))
            Abyss.UI.AbyssHUD.Notify("Poison: -" + dealt + " HP (" + poison.Turns + " turns left)");

        if (poison.Turns <= 0 || unit.IsDead)
            poisoned.Remove(unit);
        else
            poisoned[unit] = poison;
    }

    private void OnDestroy()
    {
        Unsubscribe();
    }
}
