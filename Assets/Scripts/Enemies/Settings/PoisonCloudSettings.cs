using UnityEngine;

// 독 구름을 쓰는 적(Necromancer)에만 붙이는 설정. PoisonCloudRule이 읽는다.
// 플레이어 주변을 예고하고, 다음 턴에 플레이어가 그 칸 안에 있으면 중독시킨다(EnemyPoisonTracker).
public class PoisonCloudSettings : MonoBehaviour
{
    [Tooltip("조건이 맞을 때 독 구름을 예고할 확률")]
    [SerializeField, Range(0f, 1f)] private float chance = 0.3f;

    [Tooltip("플레이어와의 최대 거리 (8방향, 칸). 시야도 필요하다")]
    [SerializeField, Min(1)] private int range = 5;

    [Tooltip("구름 반경 (1이면 플레이어 중심 3x3)")]
    [SerializeField, Min(0)] private int radius = 1;

    [Tooltip("중독 동안 플레이어 턴 시작마다 받는 피해 (방어 무시)")]
    [SerializeField, Min(1)] private int damagePerTurn = 3;

    [Tooltip("중독이 이어지는 플레이어 턴 수. 다시 맞으면 이 값으로 갱신된다 (중첩 없음)")]
    [SerializeField, Min(1)] private int turns = 4;

    [Tooltip("예고한 턴부터 세는 쿨타임")]
    [SerializeField, Min(0)] private int cooldownTurns = 4;

    [Tooltip("구름 중심을 플레이어 칸에서 네크로맨서 반대쪽으로 이만큼 옮긴다. 상하좌우로 붙어 있으면 옆으로 옮긴다(비어 있는 쪽으로 피할 수 있게). 0이면 플레이어 칸 중심(못 피함)")]
    [SerializeField, Min(0)] private int centerOffset = 1;

    [Header("독가스 바닥 표시 (독 함정과 같은 연출)")]
    [Tooltip("독 구름이 실행될 때 예고 칸마다 깔 반투명 독가스 스프라이트 (Art/AbyssDungeon/Traps/PoisonGasCloud_32px). 비우면 깔지 않는다")]
    [SerializeField] private Sprite gasSprite;

    [Tooltip("독가스 스프라이트 불투명도 (독 함정과 같은 0.72)")]
    [SerializeField, Range(0.1f, 1f)] private float gasOpacity = 0.72f;

    [Tooltip("독가스가 바닥에 남아 있는 라운드 수 (독 함정은 다 퍼진 뒤 3라운드). 표시만 하고 피해는 주지 않는다")]
    [SerializeField, Min(1)] private int gasRounds = 3;

    [Tooltip("중독 피해를 받을 때마다 플레이어 위치에 재생할 이펙트 (선택). 독 함정과 맞추려고 기본은 비워 둔다")]
    [SerializeField] private GameObject tickEffect;

    [Tooltip("예고 때 표시 칸마다 재생할 이펙트 (선택). 비우면 재생하지 않는다")]
    [SerializeField] private GameObject castEffect;

    public float Chance => chance;
    public int Range => range;
    public int Radius => radius;
    public int DamagePerTurn => damagePerTurn;
    public int Turns => turns;
    public int CooldownTurns => cooldownTurns;
    public int CenterOffset => centerOffset;
    public Sprite GasSprite => gasSprite;
    public float GasOpacity => gasOpacity;
    public int GasRounds => gasRounds;
    public GameObject TickEffect => tickEffect;
    public GameObject CastEffect => castEffect;
}
