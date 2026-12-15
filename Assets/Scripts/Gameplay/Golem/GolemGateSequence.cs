using System.Collections;
using UnityEngine;
using UnityEngine.Tilemaps;

// 골렘 층 보스 처치 연출 (설계 8-3). 골렘 씬에 하나 둔다.
// 보스가 쓰러져 포탈이 켜지면(PortalOpenedRelay) 포탈을 잠시 끄고
//   마력 수정이 보스 칸 → 룬 원 가운데로 날아감 → 룬 원 점등 + 룬핵 점멸 → 석문 반쯤 열림 → 열림 → 계단 칸에 포탈(4층 사막행).
// 포탈 빛은 연출이 끝나 계단 칸에 켜질 때 처음 보인다 (보스가 쓰러진 칸에서 켜지는 순간에도 그림은 숨긴다).
// 그림 연출만 한다. 입력·턴·전투는 멈추지 않는다.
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
    [Tooltip("Boss room without a gate: the portal opens on a safe cell")]
    [SerializeField] private string noGateMessage = "The stairs to Floor 4 are open.";

    [Header("Exits")]
    [Tooltip("석문 계단의 포탈(위 Portal)은 4층으로 간다. 마을 포탈을 따로 연다 (비우면 열지 않는다)")]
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

        if (dungeonBuilder == null || dungeonBuilder.Floor == null || entitySpawner == null)
        {
            Debug.LogWarning("[Golem exits] Missing builder or spawner; retaining existing passage.", this);
            sign?.Place(opened.transform, stairsSignText);
            Abyss.UI.AbyssHUD.Notify(noGateMessage);
            return;
        }

        // Disable interaction immediately, before the first animation frame.
        ScenePortal passage = opened.GetComponent<ScenePortal>();
        if (passage != null) passage.enabled = false;
        SetPortalVisible(false);

        Vector3 bossPosition = opened.transform.position;
        if (!TryFindGate(out Vector3Int gateBody))
        {
            StartCoroutine(OpenWithoutGate(bossPosition));
            return;
        }
        StartCoroutine(Play(gateBody, bossPosition));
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
        Vector3Int deathCell = dungeonBuilder.Floor.WorldToCell(bossPosition);
        ScenePortal passage = portal.GetComponent<ScenePortal>();
        // Preserve the authored staircase unless it overlaps the boss death cell
        // or uncollected loot. In that exceptional case place the passage on a
        // safe reachable cell, so a full inventory cannot block progression.
        while (portal != null)
        {
            PlayerController player = entitySpawner.CurrentPlayer;
            if (player == null || ScenePortal.IsPlayerOnCell(player, stairs))
            {
                yield return null;
                continue;
            }

            Vector3Int selected = stairs;
            if (stairs == deathCell || HasGroundLoot(stairs))
            {
                // Prefer two independently reachable exits in the exceptional layout.
                if (townPortalPrefab != null && BossExitCellSearch.TryFindPair(dungeonBuilder,
                    player, passage, deathCell, out Vector3Int safeStairs, out Vector3Int safeTown))
                {
                    ActivateStairs(safeStairs);
                    SpawnTown(safeTown, deathCell);
                    Debug.Log($"[Golem exits] Staircase fallback: authored={stairs}, safe={safeStairs}", this);
                    Abyss.UI.AbyssHUD.Notify(openedMessage);
                    yield break;
                }
                if (!BossExitCellSearch.TryFindSingle(dungeonBuilder, player, passage, deathCell, out selected))
                {
                    yield return new WaitForSecondsRealtime(0.5f);
                    continue;
                }
                Debug.Log($"[Golem exits] Staircase fallback: authored={stairs}, safe={selected}", this);
            }

            ActivateStairs(selected);
            StartCoroutine(OpenTownPortal(bossPosition));
            Abyss.UI.AbyssHUD.Notify(openedMessage);
            yield break;
        }
    }

    private bool HasGroundLoot(Vector3Int cell)
    {
        foreach (GroundItemPickup item in FindObjectsByType<GroundItemPickup>(
            FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (item.gameObject.scene == gameObject.scene &&
                dungeonBuilder.Floor.WorldToCell(item.transform.position) == cell)
                return true;
        }
        return false;
    }

    // Gate-less fallback must also avoid the death cell and the player.
    private IEnumerator OpenWithoutGate(Vector3 bossPosition)
    {
        yield return null;
        portal.gameObject.SetActive(false);
        Vector3Int deathCell = dungeonBuilder.Floor.WorldToCell(bossPosition);
        ScenePortal passage = portal.GetComponent<ScenePortal>();
        while (portal != null)
        {
            PlayerController player = entitySpawner.CurrentPlayer;
            if (player != null && BossExitCellSearch.TryFindSingle(dungeonBuilder,
                player, passage, deathCell, out Vector3Int stairs))
            {
                ActivateStairs(stairs);
                StartCoroutine(OpenTownPortal(bossPosition));
                Abyss.UI.AbyssHUD.Notify(noGateMessage);
                yield break;
            }
            yield return new WaitForSecondsRealtime(0.5f);
        }
    }

    private void ActivateStairs(Vector3Int stairs)
    {
        portal.transform.position = dungeonBuilder.Floor.GetCellCenterWorld(stairs);
        SetPortalVisible(true);
        ScenePortal passage = portal.GetComponent<ScenePortal>();
        if (passage != null) passage.enabled = true;
        portal.gameObject.SetActive(true);
        sign?.Place(portal.transform, stairsSignText);
    }

    private void SetPortalVisible(bool visible)
    {
        foreach (SpriteRenderer renderer in portal.GetComponentsInChildren<SpriteRenderer>(true))
            renderer.enabled = visible;
    }

    // Use the existing safe cell search rather than spawning on the boss cell.
    private IEnumerator OpenTownPortal(Vector3 bossPosition)
    {
        if (townPortalPrefab == null)
        {
            Debug.LogError("[Golem exits] Town Portal Prefab is missing. Run Install Floor 3-4 Portal Fixes.", this);
            yield break;
        }
        Vector3Int deathCell = dungeonBuilder.Floor.WorldToCell(bossPosition);
        bool warned = false;
        while (townPortalPrefab != null)
        {
            PlayerController player = entitySpawner.CurrentPlayer;
            if (player != null && BossExitCellSearch.TryFindSingle(dungeonBuilder,
                player, null, deathCell, out Vector3Int townCell))
            {
                SpawnTown(townCell, deathCell);
                yield break;
            }
            if (!warned)
            {
                Debug.LogWarning("[Golem exits] No safe Town exit cell yet; retrying.", this);
                warned = true;
            }
            yield return new WaitForSecondsRealtime(0.5f);
        }
    }

    private void SpawnTown(Vector3Int townCell, Vector3Int deathCell)
    {
        Vector3 position = dungeonBuilder.Floor.GetCellCenterWorld(townCell);
        ScenePortal town = Instantiate(townPortalPrefab, position, Quaternion.identity);
        town.name = "Portal_ReturnToTown_AfterGolem";
        town.Configure(entitySpawner, townScene, townSpawnId);
        town.enabled = true;
        town.gameObject.SetActive(true);
        sign?.Place(town.transform, townSignText);
        Debug.Log($"[Golem exits] death={deathCell}, town={townCell} -> {townScene}/{townSpawnId}", this);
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
