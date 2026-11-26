using System.Collections;
using UnityEngine;

// 돌진에 맞아 기절한 플레이어의 턴을 넘긴다. 남은 턴은 StunnedStatus 하나만 본다.
// 해제 패시브가 항상 먼저다: 넘김 예약을 저장하지 않고, 넘기는 순간의 TurnsLeft로만 판단한다.
// 실행 순서를 앞당긴 이유: 턴이 돌아온 뒤 입력·HUD·EventSystem보다 먼저 넘겨야 행동이 새지 않는다.
[DefaultExecutionOrder(-10000)]
public sealed class PlayerStunHandler : MonoBehaviour
{
    private TurnManager turns;
    private StunnedStatus status;
    private PlayerController player;
    private UnitStats stats;
    private SpriteRenderer icon;
    private float pause;

    private bool IsStunned => status != null && status.TurnsLeft > 0 && stats != null && !stats.IsDead;

    public static void Apply(UnitStats target, ChargeSettings settings)
    {
        if (target == null || settings == null || settings.StunTurns <= 0 || target.IsDead) return;
        if (!target.TryGetComponent(out PlayerController controller)) return;

        StunnedStatus.Apply(target, settings.StunTurns);
        if (!target.TryGetComponent(out StunnedStatus stunned)) return;
        if (!target.TryGetComponent(out PlayerStunHandler handler))
            handler = target.gameObject.AddComponent<PlayerStunHandler>();
        handler.Begin(target, controller, stunned, settings);
    }

    // 표시 수치는 값으로 복사한다. 돌진한 적이 죽어 파괴돼도 그대로 동작한다.
    private void Begin(UnitStats target, PlayerController controller, StunnedStatus stunned, ChargeSettings settings)
    {
        stats = target;
        player = controller;
        status = stunned;
        pause = settings.StunPause;

        if (enabled) Subscribe();
        player.CancelAutoMovement();
        SetUpIcon(settings.StunIcon, settings.StunIconHeight, settings.StunIconScale);
        RefreshIcon();
    }

    private void OnEnable() => Subscribe();

    private void OnDisable()
    {
        Unsubscribe();
        HideIcon();
    }

    private void OnDestroy()
    {
        Unsubscribe();
        HideIcon();
    }

    private void Subscribe()
    {
        TurnManager current = TurnManager.Instance;
        if (current == turns) return;
        Unsubscribe();
        if (current == null) return;
        turns = current;
        turns.BeforePlayerTurn += BeforePlayerTurn;
    }

    private void Unsubscribe()
    {
        if (turns != null) turns.BeforePlayerTurn -= BeforePlayerTurn;
        turns = null;
    }

    // 플레이어 턴 직전: 입력이 막혀 있는 동안 기절을 보여 준다. 넘기는 것은 턴이 돌아온 뒤 TrySkipTurn이 한다.
    private IEnumerator BeforePlayerTurn()
    {
        if (!IsStunned) yield break;
        player.CancelAutoMovement();
        Abyss.UI.AbyssHUD.Notify("Stunned!");
        yield return new WaitForSeconds(pause);
    }

    // SkipTurn()은 쓰지 않는다: 일부러 쉰 턴으로 처리되어 마나 회복과 알림이 나온다.
    public bool TrySkipTurn()
    {
        if (turns == null || !IsStunned || !turns.CanPlayerAct) return false;
        status.ConsumeTurn();
        player.CancelAutoMovement();
        turns.EndPlayerTurn();
        return true;
    }

    // Update: 턴이 돌아온 다음 프레임의 입력보다 먼저 / LateUpdate: 코루틴이 턴을 돌려준 같은 프레임
    private void Update() => TrySkipTurn();

    private void LateUpdate()
    {
        TrySkipTurn();
        RefreshIcon();
    }

    private void SetUpIcon(Sprite sprite, float height, float scale)
    {
        if (icon == null)
        {
            if (sprite == null) return;
            GameObject view = new GameObject("Stunned Icon");
            view.transform.SetParent(transform, false);
            icon = view.AddComponent<SpriteRenderer>();
            icon.enabled = false;
            icon.sortingLayerName = "Effects";
            icon.sortingOrder = 220;
        }

        icon.sprite = sprite;
        icon.transform.localPosition = Vector3.up * height;
        icon.transform.localScale = Vector3.one * scale;
    }

    private void RefreshIcon()
    {
        if (icon == null) return;
        bool show = enabled && status != null && status.ShowIcon && stats != null && !stats.IsDead;
        if (icon.enabled != show) icon.enabled = show;
    }

    private void HideIcon()
    {
        if (icon != null) icon.enabled = false;
    }
}
