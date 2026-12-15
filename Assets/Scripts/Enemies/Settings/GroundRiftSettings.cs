using UnityEngine;

// 지면 가르기 (Golem4). GroundRiftRule이 읽는다.
// 칼날을 바닥에 꽂아 플레이어 쪽 일직선(상하좌우·대각) length칸을 한 번에 붉게 예고하고,
// 다음 턴부터 가까운 칸부터 cellsPerTurn칸씩 갈라진다. 그동안 Golem4는 제자리에 있다.
public class GroundRiftSettings : MonoBehaviour
{
    [Tooltip("조건이 맞을 때 예고할 확률")]
    [SerializeField, Range(0f, 1f)] private float chance = 0.4f;

    [Tooltip("플레이어와의 최소 거리 (8방향, 칸)")]
    [SerializeField, Min(1)] private int minRange = 2;

    [Tooltip("플레이어와의 최대 거리 (8방향, 칸). 일직선이고 시야도 필요하다")]
    [SerializeField, Min(1)] private int maxRange = 6;

    [Tooltip("예고하는 줄 길이 (Golem4 다음 칸부터, 벽·막힌 칸 앞에서 끊긴다)")]
    [SerializeField, Min(1)] private int length = 6;

    [Tooltip("한 턴에 갈라지는 칸 수 (가까운 칸부터)")]
    [SerializeField, Min(1)] private int cellsPerTurn = 2;

    [Tooltip("갈라진 칸에 서 있으면 받는 피해의 공격력 배율 (한 번 쓸 때 한 번만 맞는다)")]
    [SerializeField, Range(0.1f, 3f)] private float damageScale = 1.5f;

    [Tooltip("마지막 칸이 갈라진 턴부터 세는 쿨타임")]
    [SerializeField, Min(0)] private int cooldownTurns = 5;

    [Tooltip("예고할 때 Golem4 위치 이펙트 (땅 내려치기 계열). 비우면 재생하지 않는다")]
    [SerializeField] private GameObject castEffect;

    [Tooltip("갈라지는 칸마다 재생할 균열 이펙트. 비우면 재생하지 않는다")]
    [SerializeField] private GameObject crackEffect;

    [Header("세 줄 (Golem4)")]
    [Tooltip("켜면 가운데 줄 + 진행 방향에 수직으로 sideLineGap칸 떨어진 양옆 줄 2개가 같은 길이로 함께 갈라진다 (줄 사이는 안전 칸). 끄면 한 줄")]
    [SerializeField] private bool sideLines = false;

    [Tooltip("양옆 줄이 가운데 줄에서 떨어진 칸 수 (대각 진행이면 대각 기준)")]
    [SerializeField, Min(2)] private int sideLineGap = 2;

    public bool SideLines => sideLines;
    public int SideLineGap => sideLineGap;
    public float Chance => chance;
    public int MinRange => minRange;
    public int MaxRange => maxRange;
    public int Length => length;
    public int CellsPerTurn => cellsPerTurn;
    public float DamageScale => damageScale;
    public int CooldownTurns => cooldownTurns;
    public GameObject CastEffect => castEffect;
    public GameObject CrackEffect => crackEffect;
}
