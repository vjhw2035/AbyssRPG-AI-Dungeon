using UnityEngine;

// 규칙이 판단에 쓰는 이번 턴의 상황.
// 여러 규칙이 함께 읽는 값(거리, 인접, 사선)은 만들 때 한 번만 계산해 둔다.
public readonly struct EnemyContext
{
    public EnemyController Enemy { get; }

    // 플레이어 화면에 보이는 적인지. 안 보이는 적은 기습 공격을 하지 않는다.
    public bool IsVisible { get; }

    // 플레이어 칸 - 적 칸
    public Vector3Int PlayerDelta { get; }

    // 8방향 거리 (대각선도 1칸). 공격 사거리 판정에 쓴다.
    public int DistanceToPlayer { get; }

    // 플레이어가 주변 8칸 안에 있는지
    public bool IsAdjacentToPlayer { get; }

    // 플레이어가 상하좌우로 붙어 있는지
    public bool IsCrossAdjacent { get; }

    // 지금 칸에서 플레이어를 쏠 수 있는지. Hostile이고 원거리이고 사거리 안일 때만 계산한다 (아니면 false).
    public bool HasClearShot { get; }

    // 전투 점수의 상황 값. Hostile이고 SituationTuning이 연결된 적만 계산하고, 아니면 기본값(1, 1, -1)이다.
    public float SelfHealthRatio { get; }
    public float PlayerHealthRatio { get; }
    public int NearbyAllyCount { get; }   // 주변의 살아 있는 무리원 수. 무리가 없으면 -1

    public EnemyContext(EnemyController enemy, bool isVisible)
    {
        Enemy = enemy;
        IsVisible = isVisible;

        SelfHealthRatio = 1f;
        PlayerHealthRatio = 1f;
        NearbyAllyCount = -1;

        CombatSituationTuning tuning = enemy.SituationTuning;
        if (enemy.IsHostile && tuning != null)
        {
            SelfHealthRatio = enemy.HealthRatio;

            UnitStats playerStats = enemy.PlayerStats;
            if (playerStats != null && playerStats.MaxHealth > 0)
                PlayerHealthRatio = (float)playerStats.CurrentHealth / playerStats.MaxHealth;

            if (enemy.Pack != null)
                NearbyAllyCount = enemy.Pack.CountAliveNear(enemy, tuning.AllyCountRadius);
        }

        PlayerController player = enemy.Player;
        if (player == null)
        {
            PlayerDelta = Vector3Int.zero;
            DistanceToPlayer = 0;
            IsAdjacentToPlayer = false;
            IsCrossAdjacent = false;
            HasClearShot = false;
            return;
        }

        Vector3Int delta = player.CurrentCell - enemy.CurrentCell;
        int dx = Mathf.Abs(delta.x);
        int dy = Mathf.Abs(delta.y);

        PlayerDelta = delta;
        DistanceToPlayer = Mathf.Max(dx, dy);
        IsAdjacentToPlayer = dx <= 1 && dy <= 1 && (dx != 0 || dy != 0);
        IsCrossAdjacent = dx + dy == 1;
        HasClearShot = enemy.IsHostile &&
                       enemy.CombatStyle == EnemyCombatStyle.Ranged &&
                       DistanceToPlayer <= enemy.RangedAttackRange &&
                       enemy.HasClearShot(enemy.CurrentCell, player.CurrentCell);
    }

    public EnemyMemory Memory => Enemy.Memory;
    public PlayerController Player => Enemy.Player;
    public Vector3Int Cell => Enemy.CurrentCell;
    public Vector3Int PlayerCell => Enemy.Player.CurrentCell;
    public bool IsHostile => Enemy.IsHostile;
    public bool CanSeePlayer => EnemyPerception.CanSeePlayer(Enemy);
}
