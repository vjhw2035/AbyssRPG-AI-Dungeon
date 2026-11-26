using System.Collections;
using UnityEngine;
using UnityEngine.Tilemaps;

// 골렘 층 보스 처치 연출 (설계 8-3). 골렘 씬에 하나 둔다.
// 보스가 쓰러져 포탈이 켜지면(PortalOpenedRelay) 포탈을 잠시 끄고
//   마력 수정이 보스 칸 → 룬 원 가운데로 날아감 → 룬 원 점등 + 룬핵 점멸 → 석문 반쯤 열림 → 열림 → 계단 칸에 포탈(4층 사막행).
// 포탈 빛은 연출이 끝나 계단 칸에 켜질 때 처음 보인다 (보스가 쓰러진 칸에서 켜지는 순간에도 그림은 숨긴다).
// 그림 연출만 한다. 입력·턴·전투는 멈추지 않는다.
// 보스 방에 닫힌 석문을 못 찾으면(지금은 보스 방 4개 모두 석문이 있다. 안전장치) 아무것도 바꾸지 않고, 포탈은 보스가 죽은 칸에 그대로 열린다.
public class GolemGateSequence : MonoBehaviour
{
    [Header("Links")]
    [SerializeField] private DungeonBuilder dungeonBuilder;
    [SerializeField] private PortalOpenedRelay portal;

    [Header("Gate tiles (3x3, row-major: row 0 eave = WallOverlays, row 1 body = Walls, row 2 stairs = GroundDecor)")]
    [SerializeField] private TileBase[] closedGate = new TileBase[9];
    [SerializeField] private TileBase[] halfOpenGate = new TileBase[9];
    [SerializeField] private TileBase[] openGate = new TileBase[9];

    [Header("Rune circle tiles (top-left, top-right, bottom-left, bottom-right) on GroundDecor")]
    [SerializeField] private TileBase[] runeOff = new TileBase[4];
    [SerializeField] private TileBase[] runeOn = new TileBase[4];

    [Header("Effects (scene children, renderer off until used)")]
    [SerializeField] private SpriteRenderer crystal;
    [SerializeField] private Sprite[] crystalFrames;
    [SerializeField] private SpriteRenderer runeCore;
    [SerializeField] private Sprite[] runeCoreFrames;

    [Header("Timing (seconds)")]
    [SerializeField, Min(0.05f)] private float flightTime = 0.8f;
    [SerializeField, Min(0.02f)] private float crystalFrameTime = 0.1f;
    [SerializeField, Min(0.02f)] private float blinkInterval = 0.15f;
    [SerializeField, Min(0f)] private float halfOpenTime = 0.3f;

    [Header("Messages (DungeonEntityPlacer message is left empty in this scene)")]
    [SerializeField] private string openedMessage = "The stairs to Floor 4 are open.";
    [Tooltip("Boss room without a gate: the portal opens where the boss fell")]
    [SerializeField] private string noGateMessage = "The stairs to Floor 4 are open.";

    [Header("Exits")]
    [Tooltip("석문 계단의 포탈(위 Portal)은 4층으로 간다. 보스가 쓰러진 칸에는 이 마을 포탈을 따로 연다 (비우면 열지 않는다)")]
    [SerializeField] private ScenePortal townPortalPrefab;
    [SerializeField] private EntitySpawner entitySpawner;
    [SerializeField] private string townScene = "Town";
    [SerializeField] private string townSpawnId = "Start";

    [Header("Signs above the exits")]
    [SerializeField] private ExitSign sign = new ExitSign();
    [SerializeField] private string stairsSignText = "Floor 4 Stairs";
    [SerializeField] private string townSignText = "To Town";

    private bool played;

    public bool Played => played;

    private void OnEnable()
    {
        if (portal != null) portal.Opened += OnPortalOpened;
    }

    private void OnDisable()
    {
        if (portal != null) portal.Opened -= OnPortalOpened;
    }

    private void OnPortalOpened(PortalOpenedRelay opened)
    {
        // 연출 끝에 포탈을 다시 켜면 또 불리므로 한 번만 처리한다
        if (played) return;
        played = true;

        if (!TryFindGate(out Vector3Int gateBody) || dungeonBuilder == null)
        {
            sign.Place(opened.transform, stairsSignText);
            Abyss.UI.AbyssHUD.Notify(noGateMessage);
            return;
        }
        // 켜진 이 프레임에도 보스 칸에 빛이 그려지지 않게 그림부터 숨긴다
        SetPortalVisible(false);
        StartCoroutine(Play(gateBody, opened.transform.position));
    }

    // 보스 방 안 Walls에서 닫힌 석문 몸체 가운데 칸을 찾는다 (보스가 죽은 순간 한 번)
    private bool TryFindGate(out Vector3Int body)
    {
        body = default;
        if (dungeonBuilder == null || dungeonBuilder.CurrentMap == null || closedGate[4] == null) return false;
        foreach (DungeonRoom room in dungeonBuilder.CurrentMap.Rooms)
        {
            if (room.Type != RoomType.Boss) continue;
            foreach (Vector2Int position in room.Bounds.allPositionsWithin)
            {
                if (dungeonBuilder.Walls.GetTile((Vector3Int)position) != closedGate[4]) continue;
                body = (Vector3Int)position;
                return true;
            }
        }
        return false;
    }

    private bool TryFindRune(out Vector3Int bottomLeft)
    {
        bottomLeft = default;
        if (runeOff[2] == null) return false;
        foreach (DungeonRoom room in dungeonBuilder.CurrentMap.Rooms)
        {
            if (room.Type != RoomType.Boss) continue;
            foreach (Vector2Int position in room.Bounds.allPositionsWithin)
            {
                if (dungeonBuilder.GroundDecor.GetTile((Vector3Int)position) != runeOff[2]) continue;
                bottomLeft = (Vector3Int)position;
                return true;
            }
        }
        return false;
    }

    private IEnumerator Play(Vector3Int gateBody, Vector3 bossPosition)
    {
        // 켜지는 중에는 끌 수 없으므로 다음 프레임에 끈다
        yield return null;
        portal.gameObject.SetActive(false);

        if (TryFindRune(out Vector3Int rune))
        {
            Vector3 runeCenter = (dungeonBuilder.Floor.GetCellCenterWorld(rune) +
                                  dungeonBuilder.Floor.GetCellCenterWorld(rune + new Vector3Int(1, 1, 0))) * 0.5f;
            // 15칸 보스 방에서는 룬 원 그림이 반 칸 옮겨져 있다 (칸 Transform). 수정 목표·룬핵도 같이 옮긴다
            runeCenter += dungeonBuilder.GroundDecor.GetTransformMatrix(rune).GetPosition();
            yield return FlyCrystal(bossPosition, runeCenter);
            SetRune(rune, runeOn);
            if (runeCore != null && runeCoreFrames != null && runeCoreFrames.Length > 0)
            {
                runeCore.transform.position = runeCenter;
                runeCore.enabled = true;
                StartCoroutine(Blink());
            }
        }

        SetGate(gateBody, halfOpenGate);
        yield return new WaitForSeconds(halfOpenTime);
        SetGate(gateBody, openGate);

        Vector3Int stairs = gateBody + Vector3Int.down;
        portal.transform.position = dungeonBuilder.Floor.GetCellCenterWorld(stairs);
        SetPortalVisible(true);
        portal.gameObject.SetActive(true);
        sign.Place(portal.transform, stairsSignText);
        OpenTownPortal(bossPosition);
        Abyss.UI.AbyssHUD.Notify(openedMessage);
    }

    private void SetPortalVisible(bool visible)
    {
        foreach (SpriteRenderer renderer in portal.GetComponentsInChildren<SpriteRenderer>(true))
            renderer.enabled = visible;
    }

    // 보스가 쓰러진 칸에 마을로 돌아가는 포탈을 연다 (석문 계단과 떨어져 있어 헷갈리지 않는다)
    private void OpenTownPortal(Vector3 bossPosition)
    {
        if (townPortalPrefab == null) return;
        Vector3 position = dungeonBuilder.Floor.GetCellCenterWorld(dungeonBuilder.Floor.WorldToCell(bossPosition));
        ScenePortal town = Instantiate(townPortalPrefab, position, Quaternion.identity);
        town.name = "Portal_ReturnToTown_AfterGolem";
        town.Configure(entitySpawner, townScene, townSpawnId);
        sign.Place(town.transform, townSignText);
    }

    private IEnumerator FlyCrystal(Vector3 from, Vector3 to)
    {
        if (crystal == null) yield break;
        crystal.enabled = true;
        for (float time = 0f; time < flightTime; time += Time.deltaTime)
        {
            float t = time / flightTime;
            crystal.transform.position = Vector3.Lerp(from, to, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.5f;
            if (crystalFrames != null && crystalFrames.Length > 0)
                crystal.sprite = crystalFrames[(int)(time / crystalFrameTime) % crystalFrames.Length];
            yield return null;
        }
        crystal.enabled = false;
    }

    private IEnumerator Blink()
    {
        for (int frame = 0; ; frame++)
        {
            runeCore.sprite = runeCoreFrames[frame % runeCoreFrames.Length];
            yield return new WaitForSeconds(blinkInterval);
        }
    }

    private void SetGate(Vector3Int body, TileBase[] tiles)
    {
        for (int column = 0; column < 3; column++)
        {
            var top = new Vector3Int(body.x - 1 + column, body.y, 0);
            Swap(dungeonBuilder.WallOverlays, top, tiles[column]);
            Swap(dungeonBuilder.Walls, top, tiles[3 + column]);
            Swap(dungeonBuilder.GroundDecor, top + Vector3Int.down, tiles[6 + column]);
        }
    }

    private void SetRune(Vector3Int bottomLeft, TileBase[] tiles)
    {
        Swap(dungeonBuilder.GroundDecor, bottomLeft + Vector3Int.up, tiles[0]);
        Swap(dungeonBuilder.GroundDecor, bottomLeft + new Vector3Int(1, 1, 0), tiles[1]);
        Swap(dungeonBuilder.GroundDecor, bottomLeft, tiles[2]);
        Swap(dungeonBuilder.GroundDecor, bottomLeft + Vector3Int.right, tiles[3]);
    }

    // 그림만 바꾸고 칸의 Transform(처마 +1칸)과 색은 그대로 둔다
    private static void Swap(Tilemap map, Vector3Int cell, TileBase tile)
    {
        if (map == null || tile == null || !map.HasTile(cell)) return;
        map.SetTile(new TileChangeData
        {
            position = cell,
            tile = tile,
            color = map.GetColor(cell),
            transform = map.GetTransformMatrix(cell),
        }, true);
    }
}
