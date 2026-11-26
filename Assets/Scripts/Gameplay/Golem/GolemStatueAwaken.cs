using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

// 골렘 층 보스 분노 때 보스 방 온전한 석상 2개가 골렘이 된다 (골렘 2차 설계 3-2). 골렘 씬에 GolemGateSequence 옆에 하나 둔다.
// Golem2의 GolemAwakenOnRage.Enraged를 듣고 한 번만:
//   석상이 좌우로 흔들리고 가슴에 붉은 빛 + "!!" → 위 칸(Overlays) 비움, 아래 칸(Props)은 빈 받침(막힘 그대로)
//   → 받침 바로 아래 바닥 칸(차 있으면 보스 방 안 가장 가까운 빈 칸)에 골렘이 생겨 뛰어내림 + 돌가루 + 알림.
// 생긴 골렘은 보스 무리에 들어가 바로 플레이어를 안다. 행동은 다음 적 턴부터(TurnManager는 적 목록 복사본을 돈다).
// 그림 연출만 하고 입력·턴은 멈추지 않는다. 석상을 못 찾으면 아무것도 하지 않는다.
public class GolemStatueAwaken : MonoBehaviour
{
    [Header("Links")]
    [SerializeField] private DungeonBuilder dungeonBuilder;
    [SerializeField] private EntitySpawner entitySpawner;

    [Header("Statues (index 0 = Golem1 statue, 1 = Golem3 statue)")]
    [Tooltip("석상 아래 칸 Props 타일 (막힘)")]
    [SerializeField] private TileBase[] statueBlocks = new TileBase[2];
    [Tooltip("깨어날 골렘 (statueBlocks와 같은 순서)")]
    [SerializeField] private EnemyController[] golemPrefabs = new EnemyController[2];
    [Tooltip("깨어난 뒤 아래 칸에 남는 빈 받침 (막힘 유지)")]
    [SerializeField] private TileBase emptyPedestal;

    [Header("Shake and glow")]
    [SerializeField, Min(0f)] private float shakeTime = 0.5f;
    [Tooltip("좌우 흔들림 폭 (월드 단위, 1픽셀 = 0.03125)")]
    [SerializeField, Min(0f)] private float shakeAmplitude = 0.0625f;
    [SerializeField, Min(1f)] private float shakeSpeed = 40f;
    [Tooltip("가슴 핵 자리에 켜는 빛 그림. 비우면 빛 없이 흔들리기만 한다")]
    [SerializeField] private Sprite glowSprite;
    [SerializeField] private Color glowColor = new Color(1f, 0.25f, 0.2f, 0.9f);
    [Tooltip("아래 칸 가운데에서 빛까지 (월드 단위)")]
    [SerializeField] private Vector2 glowOffset = new Vector2(0f, 0.6f);
    [Tooltip("머리 위 \"!!\" (FloatingText 프리팹, 적 머리 위 표시와 같은 것). 비우면 생략")]
    [SerializeField] private FloatingText alertPopup;
    [SerializeField] private string alertText = "!!";
    [SerializeField] private Color alertColor = new Color(1f, 0.25f, 0.2f);
    [Tooltip("받침 칸 가운데에서 \"!!\"까지 (월드 단위). 1.6 = 석상 머리 바로 위")]
    [SerializeField] private float alertHeight = 1.6f;

    [Header("Jump down")]
    [SerializeField, Min(0.05f)] private float hopTime = 0.3f;
    [Tooltip("착지할 때 재생할 돌가루 이펙트. 비우면 생략")]
    [SerializeField] private GameObject dustEffect;
    [SerializeField] private string message = "The statues awaken!";

    private bool played;
    private readonly List<GameObject> temporary = new();

    public bool Played => played;

    private void OnEnable()
    {
        GolemAwakenOnRage.Enraged += OnEnraged;
    }

    private void OnDisable()
    {
        GolemAwakenOnRage.Enraged -= OnEnraged;
        ClearTemporary();
    }

    private void OnEnraged(EnemyController boss)
    {
        if (played || dungeonBuilder == null || dungeonBuilder.CurrentMap == null)
            return;

        List<(Vector3Int cell, int kind)> statues = FindStatues();
        if (statues.Count == 0)
            return;

        played = true;
        StartCoroutine(Play(boss, statues));
    }

    // 보스 방 안 Props에서 온전한 석상 아래 칸을 찾는다 (분노 순간 한 번)
    public List<(Vector3Int cell, int kind)> FindStatues()
    {
        var statues = new List<(Vector3Int, int)>();
        foreach (DungeonRoom room in dungeonBuilder.CurrentMap.Rooms)
        {
            if (room.Type != RoomType.Boss) continue;
            foreach (Vector2Int position in room.Bounds.allPositionsWithin)
            {
                TileBase tile = dungeonBuilder.Props.GetTile((Vector3Int)position);
                for (int kind = 0; kind < statueBlocks.Length; kind++)
                    if (tile != null && tile == statueBlocks[kind]) statues.Add(((Vector3Int)position, kind));
            }
        }
        return statues;
    }

    private IEnumerator Play(EnemyController boss, List<(Vector3Int cell, int kind)> statues)
    {
        foreach (var (cell, _) in statues)
            ShowWarning(cell);

        for (float time = 0f; time < shakeTime; time += Time.deltaTime)
        {
            float x = Mathf.Sin(time * shakeSpeed) * shakeAmplitude;
            foreach (var (cell, _) in statues)
                ShakeStatue(cell, x);
            yield return null;
        }
        ClearTemporary();

        var jumps = new List<(EnemyController golem, Vector3 from, Vector3 to)>();
        foreach (var (cell, kind) in statues)
        {
            ShakeStatue(cell, 0f);
            SetTile(dungeonBuilder.Overlays, cell + Vector3Int.up, null);
            SetTile(dungeonBuilder.Props, cell, emptyPedestal);
            EnemyController golem = Wake(boss, kind, cell);
            if (golem != null)
                jumps.Add((golem, dungeonBuilder.Floor.GetCellCenterWorld(cell), golem.transform.position));
        }
        Abyss.UI.AbyssHUD.Notify(message);
        // EnemyController.Start가 그때 위치로 칸을 다시 정하므로, 제자리에서 Start가 끝난 다음 프레임부터 뛰어내리는 그림을 그린다
        yield return null;
        yield return JumpDown(jumps);
    }

    // 받침 아래 칸(차 있으면 보스 방 안 가장 가까운 빈 칸)에 골렘을 만들고 보스 무리에 넣는다
    public EnemyController Wake(EnemyController boss, int kind, Vector3Int statueCell)
    {
        if (entitySpawner == null || kind >= golemPrefabs.Length || golemPrefabs[kind] == null)
            return null;
        if (!TryFindFreeCell(statueCell + Vector3Int.down, out Vector3Int cell))
            return null;

        EnemyController golem = entitySpawner.SpawnEnemy(golemPrefabs[kind], cell);
        if (golem == null)
            return null;

        golem.SetAlertState(EnemyAlertState.Hostile);
        golem.Memory.AlertShared = true;
        PlayerController player = entitySpawner.CurrentPlayer;
        if (player != null)
        {
            golem.Memory.LastKnownPlayerCell = player.CurrentCell;
            golem.Memory.HasLastKnownPlayerCell = true;
        }

        if (boss != null)
        {
            if (boss.Pack == null)
                boss.JoinPack(new EnemyPack(), boss.CurrentCell);
            golem.JoinPack(boss.Pack, boss.Memory.PatrolOrigin);
        }
        return golem;
    }

    // start부터 걸어서 가까운 빈 칸 (보스 방 안, 플레이어·적이 없는 걸을 수 있는 칸). start가 막힌 칸이면 그 이웃부터 찾는다
    public bool TryFindFreeCell(Vector3Int start, out Vector3Int found)
    {
        found = start;
        RectInt bounds = BossRoomBounds(start);
        var visited = new HashSet<Vector3Int> { start };
        var queue = new Queue<Vector3Int>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            Vector3Int cell = queue.Dequeue();
            if (IsFree(cell))
            {
                found = cell;
                return true;
            }

            foreach (Vector3Int direction in EnemyController.CardinalDirections)
            {
                Vector3Int next = cell + direction;
                if (bounds.Contains((Vector2Int)next) && visited.Add(next) &&
                    DungeonCellRules.IsWalkable(next, dungeonBuilder.Floor, dungeonBuilder.Walls))
                    queue.Enqueue(next);
            }
        }
        return false;
    }

    private bool IsFree(Vector3Int cell)
    {
        PlayerController player = entitySpawner != null ? entitySpawner.CurrentPlayer : null;
        return DungeonCellRules.IsWalkable(cell, dungeonBuilder.Floor, dungeonBuilder.Walls) &&
               EnemyController.GetEnemyAtCell(cell) == null && (player == null || player.CurrentCell != cell);
    }

    private RectInt BossRoomBounds(Vector3Int cell)
    {
        foreach (DungeonRoom room in dungeonBuilder.CurrentMap.Rooms)
            if (room.Type == RoomType.Boss && room.Bounds.Contains((Vector2Int)cell)) return room.Bounds;
        return new RectInt((Vector2Int)cell, Vector2Int.one);
    }

    private void ShowWarning(Vector3Int cell)
    {
        Vector3 bottom = dungeonBuilder.Floor.GetCellCenterWorld(cell);
        if (glowSprite != null)
        {
            var glow = new GameObject("StatueGlow").AddComponent<SpriteRenderer>();
            glow.sprite = glowSprite;
            glow.color = glowColor;
            glow.transform.position = bottom + (Vector3)glowOffset;
            TilemapRenderer overlay = dungeonBuilder.Overlays.GetComponent<TilemapRenderer>();
            if (overlay != null)
            {
                glow.sortingLayerID = overlay.sortingLayerID;
                glow.sortingOrder = overlay.sortingOrder + 1;
            }
            temporary.Add(glow.gameObject);
        }

        if (alertPopup != null)
        {
            FloatingText popup = Instantiate(alertPopup, bottom + Vector3.up * alertHeight, Quaternion.identity);
            popup.ShowPersistent(alertText, alertColor);
            temporary.Add(popup.gameObject);
        }
    }

    private void ClearTemporary()
    {
        foreach (GameObject go in temporary)
            if (go != null) Destroy(go);
        temporary.Clear();
    }

    // 석상 두 칸을 좌우로 x만큼 옮겨 그린다 (칸의 Transform만, 그림·막힘은 그대로)
    private void ShakeStatue(Vector3Int cell, float x)
    {
        Matrix4x4 offset = Matrix4x4.Translate(new Vector3(x, 0f, 0f));
        SetTile(dungeonBuilder.Props, cell, dungeonBuilder.Props.GetTile(cell), offset);
        SetTile(dungeonBuilder.Overlays, cell + Vector3Int.up, dungeonBuilder.Overlays.GetTile(cell + Vector3Int.up), offset);
    }

    private static void SetTile(Tilemap map, Vector3Int cell, TileBase tile) => SetTile(map, cell, tile, Matrix4x4.identity);

    private static void SetTile(Tilemap map, Vector3Int cell, TileBase tile, Matrix4x4 transform)
    {
        if (map == null) return;
        if (tile == null)
        {
            map.SetTile(cell, null);
            return;
        }
        map.SetTile(new TileChangeData { position = cell, tile = tile, color = Color.white, transform = transform }, true);
    }

    // 받침에서 바닥 칸으로 한 번 뛰어내린다 (UnitHop 진행률을 직접 준다)
    // 뛰어내리는 중에 적 턴이 와서 칸을 옮긴 골렘은 놓아준다 (위치·UnitHop은 이동 코루틴이 마무리한다)
    private IEnumerator JumpDown(List<(EnemyController golem, Vector3 from, Vector3 to)> jumps)
    {
        var spawnCells = new Vector3Int[jumps.Count];
        for (int i = 0; i < jumps.Count; i++)
            spawnCells[i] = jumps[i].golem != null ? jumps[i].golem.CurrentCell : default;

        for (float time = 0f; time < hopTime; time += Time.deltaTime)
        {
            float t = time / hopTime;
            for (int i = 0; i < jumps.Count; i++)
            {
                var (golem, from, to) = jumps[i];
                if (!StillOnSpawnCell(golem, spawnCells[i])) continue;
                golem.transform.position = Vector3.Lerp(from, to, t);
                UnitHop hop = golem.GetComponentInChildren<UnitHop>();
                if (hop != null) hop.SetStepProgress(t);
            }
            yield return null;
        }

        for (int i = 0; i < jumps.Count; i++)
        {
            var (golem, _, to) = jumps[i];
            if (golem == null) continue;
            EnemyController.SpawnEffect(dustEffect, to);
            if (golem.CurrentCell != spawnCells[i]) continue;
            golem.transform.position = to;
            UnitHop hop = golem.GetComponentInChildren<UnitHop>();
            if (hop != null) hop.Land();
        }
    }

    private static bool StillOnSpawnCell(EnemyController golem, Vector3Int spawnCell)
    {
        return golem != null && golem.CurrentCell == spawnCell;
    }
}
