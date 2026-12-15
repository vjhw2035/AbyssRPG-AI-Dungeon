using UnityEngine;

// 돌진하는 적(Gob4, 3층 리자드·드래곤)에 붙이는 설정. ChargeRule이 읽는다.
// 여러 적이 같이 쓰므로 기절은 코드 기본값이 0(없음)이고, 쓰는 프리팹(Gob4)에서만 켠다.
// 일직선 2~4칸에서 확률적으로 예고하고(돌진할 직선 칸을 붉게 표시), 다음 턴에 벽·적·최대 칸 수에 막힐 때까지 직선으로 달린다.
public class ChargeSettings : MonoBehaviour
{
    [Tooltip("조건이 맞을 때 돌진을 예고할 확률")]
    [SerializeField, Range(0f, 1f)] private float windUpChance = 0.5f;

    [Tooltip("예고를 시작하는 플레이어와의 최소 거리 (상하좌우 일직선, 칸)")]
    [SerializeField, Min(2)] private int minTriggerDistance = 2;

    [Tooltip("예고를 시작하는 플레이어와의 최대 거리 (상하좌우 일직선, 칸)")]
    [SerializeField, Min(2)] private int maxTriggerDistance = 4;

    [Tooltip("돌진으로 최대 몇 칸까지 달리는지")]
    [SerializeField, Min(1)] private int maxChargeCells = 6;

    [Tooltip("돌진이 플레이어에게 부딪혔을 때 공격력 배율")]
    [SerializeField, Range(0.1f, 3f)] private float damageScale = 1f;

    [Tooltip("예고한 턴부터 세는 쿨타임 (이 턴 수가 지나야 다시 예고한다)")]
    [SerializeField, Min(0)] private int cooldownTurns = 4;

    [Tooltip("돌진이 빗나갔을 때 아무것도 못 하는 자기 턴 수")]
    [SerializeField, Min(0)] private int staggerTurns = 1;

    [Tooltip("돌진 피해 폭 (1 또는 3칸). 3이면 가운데 줄 양옆 1칸도 예고·피해 칸이다. 보스는 가운데 줄로 달린다")]
    [SerializeField, Range(1, 3)] private int width = 1;

    [Tooltip("켜면 상하좌우 일직선이 아니어도 거리·시야선이 맞으면 플레이어 쪽 곧은 선(대각 걸음 포함)으로 돌진한다. 끄면 지금처럼 일직선만")]
    [SerializeField] private bool aimAnyAngle = false;

    [Tooltip("켜면(어느 각도 돌진만) 예고할 때 플레이어가 있던 칸의 1칸 뒤까지만 달린다 (최대 칸 수보다 짧으면). 예고·피해 띠도 그 길이까지")]
    [SerializeField] private bool stopPastTarget = false;

    [Tooltip("가운데 줄 앞 칸이 실제 벽 타일이라 멈췄을 때 아무것도 못 하는 자기 턴 수 (플레이어 반격 기회). 0이면 없음")]
    [SerializeField, Min(0)] private int wallStaggerTurns = 0;

    [Tooltip("돌진이 빗나가 허덕이기 시작할 때 적 위치에 한 번 재생할 이펙트 (Prefabs/Effects/Debuffs/ParalyzeEffect). 비우면 재생하지 않는다")]
    [SerializeField] private GameObject staggerEffect;

    [Tooltip("돌진이 플레이어에게 부딪힐 때 플레이어 위치에 재생 (Skills/Weapon/HeavyImpact). 비우면 재생하지 않는다")]
    [SerializeField] private GameObject hitEffect;

    [Header("기절")]
    [Tooltip("돌진에 맞아 HP가 깎인 플레이어가 잃는 턴 수. 0이면 기절 없음")]
    [SerializeField, Min(0)] private int stunTurns = 0;

    [Tooltip("기절한 동안 플레이어 머리 위 그림 (Skills_Icons(32x32)/WarriorRework/WarriorStunStatus). 비우면 그림 없음")]
    [SerializeField] private Sprite stunIcon;

    [Tooltip("기절로 넘어가는 턴에 멈춰서 보여 주는 시간(초)")]
    [SerializeField, Min(0f)] private float stunPause = 0.6f;

    [Tooltip("플레이어 기준 그림 높이 (체력바 1.19보다 위)")]
    [SerializeField] private float stunIconHeight = 1.5f;

    [Tooltip("그림 크기")]
    [SerializeField, Min(0.1f)] private float stunIconScale = 0.7f;

    public float WindUpChance => windUpChance;
    public int MinTriggerDistance => minTriggerDistance;
    public int MaxTriggerDistance => maxTriggerDistance;
    public int MaxChargeCells => maxChargeCells;
    public float DamageScale => damageScale;
    public int CooldownTurns => cooldownTurns;
    public int StaggerTurns => staggerTurns;
    // 가운데 줄에서 옆으로 몇 칸까지 예고·피해 칸인지 (폭 1 → 0, 폭 3 → 1)
    public int SideCells => (width - 1) / 2;
    public int WallStaggerTurns => wallStaggerTurns;
    public bool AimAnyAngle => aimAnyAngle;
    public bool StopPastTarget => stopPastTarget;
    public GameObject StaggerEffect => staggerEffect;
    public GameObject HitEffect => hitEffect;
    public int StunTurns => stunTurns;
    public Sprite StunIcon => stunIcon;
    public float StunPause => stunPause;
    public float StunIconHeight => stunIconHeight;
    public float StunIconScale => stunIconScale;
}
