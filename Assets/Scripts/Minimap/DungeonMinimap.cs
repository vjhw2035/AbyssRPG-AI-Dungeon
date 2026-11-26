using System;
using System.Collections.Generic;
using Abyss.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

// 던전 미니맵. 안개 타일맵(FogOfWar)의 칸 알파를 읽어 가본 칸만 그린다 (FogOfWar는 고치지 않는다).
//   알파 1 = 안 가봄(숨김), 0.65 = 가봤지만 시야 밖(어둡게), 0 = 지금 보임(밝게). 판정 경계는 0.99 / 0.01.
// FogOfWar.VisibilityRevision이 바뀐 프레임에만(이동·제자리 시야 변화) 바뀔 수 있는 칸을 다시 읽고,
// 바뀐 것이 있을 때만 텍스처를 Apply한다.
// 작은 지도(오른쪽 위)와 큰 지도(가운데)가 같은 텍스처를 쓰고 M 키로 바꾼다. 보기 전용이라 입력·턴을 막지 않는다.
public class DungeonMinimap : MonoBehaviour
{
    public enum CellState : byte { Hidden, Explored, Visible }
    public enum CellKind : byte { None, Floor, Wall, BossFloor }

    [Header("References")]
    [Tooltip("비었거나 꺼져 있으면 '안개 없음 모드': floor·walls 칸을 모두 보이게 그린다 (Town)")]
    [SerializeField] private FogOfWar fogOfWar;
    [SerializeField] private Tilemap fogTilemap;
    [Tooltip("FogOfWar가 쓰는 것과 같은 바닥·벽 타일맵 (던전은 DungeonBuilder의 Floor·Walls)")]
    [SerializeField] private Tilemap floor;
    [SerializeField] private Tilemap walls;
    [Tooltip("선택: 보스 방 표시에만 쓴다. 비우면 보스 방 표시를 하지 않는다")]
    [SerializeField] private DungeonBuilder dungeonBuilder;
    [SerializeField] private RawImage smallImage;
    [SerializeField] private RawImage largeImage;
    [SerializeField] private GameObject smallRoot;
    [SerializeField] private GameObject largeRoot;

    [Header("Drawing")]
    [Tooltip("한 칸을 몇 픽셀로 그릴지")]
    [SerializeField, Min(1)] private int pixelsPerCell = 3;
    [Tooltip("안개가 바뀌면 플레이어 주변에서 다시 읽는 최소 반경(칸). 실제 시야가 더 넓으면 시야만큼 읽는다")]
    [SerializeField, Min(1)] private int scanRadius = 8;
    [Tooltip("가봤지만 지금 안 보이는 칸의 밝기 (보이는 색에 곱함)")]
    [SerializeField, Range(0f, 1f)] private float exploredBrightness = 0.55f;
    [SerializeField] private Key toggleKey = Key.M;

    [Header("Colors")]
    [SerializeField] private Color32 floorColor = new(150, 150, 140, 255);
    [SerializeField] private Color32 wallColor = new(60, 62, 72, 255);
    [SerializeField] private Color32 bossFloorColor = new(150, 60, 55, 255);
    [SerializeField] private Color32 playerColor = new(255, 230, 80, 255);
    [SerializeField] private Color32 enemyColor = new(230, 60, 60, 255);
    [SerializeField] private Color32 portalColor = new(90, 200, 255, 255);
    [Tooltip("퀘스트 NPC와 그 밖의 NPC")]
    [SerializeField] private Color32 questNpcColor = new(90, 220, 120, 255);
    [Tooltip("상인 NPC (ShopkeeperNpc)")]
    [SerializeField] private Color32 shopNpcColor = new(255, 150, 50, 255);

    // 안개 알파 판정 경계 (FogOfWar 색 규칙 1 / 0.65 / 0에 맞춘 값)
    public const float HiddenAlpha = 0.99f;
    public const float VisibleAlpha = 0.01f;

    private static readonly Color32 Clear = new(0, 0, 0, 0);

    // NPC 검색: 준비 때 한 번, 비어 있으면 첫 3번 다시 그릴 때까지 다시 찾는다
    private const int NpcRetries = 3;

    private PlayerController player;
    private bool ready;
    private bool lastHasFog;
    private readonly List<Vector3Int> npcCells = new();
    private readonly List<Color32> npcColors = new();
    private int npcSearches;
    private BoundsInt bounds;
    private Texture2D texture;
    private Color32[] terrain;
    private Color32[] display;
    private CellState[] states;
    private CellKind[] kinds;

    private RectInt[] bossRooms = Array.Empty<RectInt>();
    private bool[] bossSeen = Array.Empty<bool>();

    private readonly List<Vector3Int> portalCells = new();
    private int portalHash;

    private Vector3Int lastPlayerCell;
    // 안개를 마지막으로 읽었을 때. 플레이어 칸은 안개보다 한 프레임 먼저 바뀔 수 있어 lastPlayerCell과 따로 둔다
    private Vector3Int lastFogReadCell;
    private int lastVisibilityRevision;
    private int lastVisionRange;
    private RectInt visibleArea;   // 밝게 읽은 칸을 모두 감싸는 사각형. 다음에 어두워질 수 있는 칸은 이 안에만 있다
    private bool lastRevealAll;
    private int lastEnemyHash;
    private bool showLarge;
    private Canvas canvas;
    private int baseSortingOrder;

    public Texture2D Texture => texture;
    public bool IsReady => ready;
    public bool ShowsLarge => showLarge;
    public int RedrawCount { get; private set; }   // 테스트·측정용: Apply한 횟수

    private void LateUpdate()
    {
        HandleToggle();
        UpdateSorting();
        Tick();
    }

    // 한 프레임 처리. 바뀐 것이 없으면 아무것도 그리지 않는다 (LateUpdate가 부르고, 테스트도 직접 부른다)
    public void Tick()
    {
        if (player == null)
        {
            player = FindFirstObjectByType<PlayerController>();
            if (player == null) return;
        }

        if (!ready && !TryInitialize()) return;

        Vector3Int cell = player.CurrentCell;
        bool hasFog = HasFog;
        bool revealAll = hasFog && fogOfWar.DebugRevealAll;
        bool dirty = false;

        if (revealAll != lastRevealAll || hasFog != lastHasFog)
        {
            // F8 전환이나 안개 켜기·끄기(FogOfWar 오브젝트 켜고 끔) → 전체 다시 읽기
            lastRevealAll = revealAll;
            lastHasFog = hasFog;
            ScanAll();
            if (hasFog) RememberFogRead(cell, fogOfWar.EffectiveVisionRange());
            dirty = true;
        }
        else if (hasFog && fogOfWar.VisibilityRevision != lastVisibilityRevision)
        {
            dirty = ReadChangedFog(cell);
        }

        if (cell != lastPlayerCell)
        {
            lastPlayerCell = cell;
            RefreshPortals();
            dirty = true;   // 플레이어 점이 옮겨 간다 (안개 없음 모드에서는 표시물만 다시 그린다)
        }

        int enemyHash = VisibleEnemyHash(EnemyController.AllEnemies);
        if (enemyHash != lastEnemyHash)
        {
            lastEnemyHash = enemyHash;
            dirty = true;
        }

        if (dirty) Redraw();
    }

    // ── 준비 ─────────────────────────────────────────────

    // 안개를 읽는 모드인지 (FogOfWar가 없거나 꺼져 있으면 안개 없음 모드)
    private bool HasFog => fogOfWar != null && fogOfWar.isActiveAndEnabled && fogTilemap != null;

    private bool TryInitialize()
    {
        if (floor == null || walls == null) return false;
        bool hasFog = HasFog;
        // 안개 있는 씬은 FogOfWar.Start가 안개를 깐 뒤부터 동작한다
        if (hasFog && !fogTilemap.HasTile(player.CurrentCell)) return false;

        bounds = UnionBounds(floor.cellBounds, walls.cellBounds);
        if (bounds.size.x <= 0 || bounds.size.y <= 0) return false;

        int cells = bounds.size.x * bounds.size.y;
        int width = bounds.size.x * pixelsPerCell;
        int height = bounds.size.y * pixelsPerCell;
        texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            name = "DungeonMinimap"
        };
        terrain = new Color32[width * height];
        display = new Color32[width * height];
        states = new CellState[cells];
        kinds = new CellKind[cells];
        ReadKinds();
        ReadBossRooms();
        AttachTexture(smallImage);
        AttachTexture(largeImage);

        ready = true;
        lastPlayerCell = player.CurrentCell;
        lastHasFog = hasFog;
        lastRevealAll = hasFog && fogOfWar.DebugRevealAll;
        lastEnemyHash = VisibleEnemyHash(EnemyController.AllEnemies);
        FindNpcs();
        ScanAll();
        if (hasFog) RememberFogRead(lastPlayerCell, fogOfWar.EffectiveVisionRange());
        RefreshPortals();
        Redraw();
        return true;
    }

    // NPC 칸과 색을 모은다. NPC 칸에는 Walls에 보이지 않는 blocker가 깔리므로 지형은 바닥으로 바꾼다
    private void FindNpcs()
    {
        npcSearches++;
        NpcBase[] npcs = FindObjectsByType<NpcBase>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        npcCells.Clear();
        npcColors.Clear();
        for (int i = 0; i < npcs.Length; i++)
        {
            Vector3Int cell = walls.layoutGrid.WorldToCell(npcs[i].transform.position);
            npcCells.Add(cell);
            npcColors.Add(npcs[i] is ShopkeeperNpc ? shopNpcColor : questNpcColor);
            if (!bounds.Contains(cell)) continue;
            int index = (cell.y - bounds.yMin) * bounds.size.x + (cell.x - bounds.xMin);
            kinds[index] = CellKind.Floor;
            PaintCell(cell.x, cell.y, index);
        }
    }

    private void AttachTexture(RawImage image)
    {
        if (image == null) return;
        image.texture = texture;
        image.raycastTarget = false;
        if (image.TryGetComponent(out AspectRatioFitter fitter))
            fitter.aspectRatio = bounds.size.x / (float)bounds.size.y;
    }

    // 칸 종류는 던전이 만들어진 뒤 바뀌지 않으므로 처음에 한 번 읽는다 (벽 우선)
    private void ReadKinds()
    {
        for (int y = 0; y < bounds.size.y; y++)
            for (int x = 0; x < bounds.size.x; x++)
            {
                Vector3Int cell = new(bounds.xMin + x, bounds.yMin + y, 0);
                kinds[y * bounds.size.x + x] = walls.HasTile(cell) ? CellKind.Wall
                    : floor.HasTile(cell) ? CellKind.Floor : CellKind.None;
            }
    }

    private void ReadBossRooms()
    {
        if (dungeonBuilder == null) return;   // 선택 참조 (Town 등)
        DungeonMap map = dungeonBuilder.CurrentMap;
        if (map == null) return;   // 손으로 만든 맵

        var rooms = new List<RectInt>();
        foreach (DungeonRoom room in map.Rooms)
            if (room.Type == RoomType.Boss) rooms.Add(room.Bounds);
        bossRooms = rooms.ToArray();
        bossSeen = new bool[bossRooms.Length];
    }

    // ── 안개 읽기 ─────────────────────────────────────────

    // 안개가 바뀐 프레임에만 부른다. EffectiveVisionRange는 할당이 있어 매 프레임 부르지 않는다.
    // 새로 밝아진 칸은 이전·지금 플레이어 칸 주변에, 어두워진 칸은 visibleArea 안에 있다.
    private bool ReadChangedFog(Vector3Int cell)
    {
        int range = fogOfWar.EffectiveVisionRange();
        int radius = Mathf.Max(scanRadius, Mathf.Max(lastVisionRange, range));

        bool changed;
        if (NeedsFullScan(lastFogReadCell, cell, radius)) changed = ScanAll();
        else
        {
            RectInt area = UnionRect(ScanRect(lastPlayerCell, radius), ScanRect(cell, radius));
            changed = ScanRect(UnionRect(area, visibleArea));
        }

        RememberFogRead(cell, range);
        return changed;
    }

    private void RememberFogRead(Vector3Int cell, int visionRange)
    {
        lastFogReadCell = cell;
        lastVisionRange = visionRange;
        lastVisibilityRevision = fogOfWar.VisibilityRevision;
    }

    private bool ScanAll()
    {
        return ScanRect(new RectInt(bounds.xMin, bounds.yMin, bounds.size.x, bounds.size.y));
    }

    // 상태가 바뀐 칸이 있으면 true. rect는 지난 visibleArea를 항상 포함하므로 visibleArea를 새로 구한다
    private bool ScanRect(RectInt rect)
    {
        bool revealAll = lastRevealAll;
        bool hasFog = lastHasFog;
        bool changed = false;
        int visibleXMin = int.MaxValue, visibleYMin = int.MaxValue;
        int visibleXMax = int.MinValue, visibleYMax = int.MinValue;
        int xMin = Mathf.Max(rect.xMin, bounds.xMin), xMax = Mathf.Min(rect.xMax, bounds.xMax);
        int yMin = Mathf.Max(rect.yMin, bounds.yMin), yMax = Mathf.Min(rect.yMax, bounds.yMax);
        for (int y = yMin; y < yMax; y++)
            for (int x = xMin; x < xMax; x++)
            {
                Vector3Int cell = new(x, y, 0);
                CellState state;
                if (!hasFog)
                {
                    // 안개 없음 모드: 지도 칸(바닥·벽)은 모두 보인다
                    int index = (y - bounds.yMin) * bounds.size.x + (x - bounds.xMin);
                    state = kinds[index] != CellKind.None ? CellState.Visible : CellState.Hidden;
                }
                else
                {
                    bool hasTile = fogTilemap.HasTile(cell);
                    float alpha = hasTile ? fogTilemap.GetColor(cell).a : 1f;
                    state = StateFromFog(hasTile, alpha, revealAll);
                }

                if (SetState(x, y, state)) changed = true;
                if (state != CellState.Visible) continue;

                visibleXMin = Mathf.Min(visibleXMin, x);
                visibleYMin = Mathf.Min(visibleYMin, y);
                visibleXMax = Mathf.Max(visibleXMax, x + 1);
                visibleYMax = Mathf.Max(visibleYMax, y + 1);
            }

        visibleArea = visibleXMin < visibleXMax
            ? new RectInt(visibleXMin, visibleYMin, visibleXMax - visibleXMin, visibleYMax - visibleYMin)
            : default;
        return changed;
    }

    private bool SetState(int x, int y, CellState state)
    {
        int index = (y - bounds.yMin) * bounds.size.x + (x - bounds.xMin);
        if (states[index] == state) return false;
        states[index] = state;
        PaintCell(x, y, index);

        if (state == CellState.Hidden) return true;
        for (int i = 0; i < bossRooms.Length; i++)
        {
            if (bossSeen[i] || !bossRooms[i].Contains(new Vector2Int(x, y))) continue;
            bossSeen[i] = true;
            RepaintRoom(bossRooms[i]);   // 처음 본 순간 방 전체(가본 바닥만) 색을 보스 색으로 바꾼다
        }
        return true;
    }

    private void RepaintRoom(RectInt room)
    {
        for (int y = Mathf.Max(room.yMin, bounds.yMin); y < Mathf.Min(room.yMax, bounds.yMax); y++)
            for (int x = Mathf.Max(room.xMin, bounds.xMin); x < Mathf.Min(room.xMax, bounds.xMax); x++)
                PaintCell(x, y, (y - bounds.yMin) * bounds.size.x + (x - bounds.xMin));
    }

    private void PaintCell(int x, int y, int index)
    {
        CellKind kind = kinds[index];
        if (kind == CellKind.Floor && IsInSeenBossRoom(x, y)) kind = CellKind.BossFloor;
        FillBlock(terrain, x, y, CellColor(states[index], kind));
    }

    private bool IsInSeenBossRoom(int x, int y)
    {
        for (int i = 0; i < bossRooms.Length; i++)
            if (bossSeen[i] && bossRooms[i].Contains(new Vector2Int(x, y))) return true;
        return false;
    }

    // ── 표시물 ───────────────────────────────────────────

    // 활성 포털 칸을 다시 모은다(플레이어가 움직일 때만). 목록이 바뀌었으면 true
    private bool RefreshPortals()
    {
        ScenePortal[] portals = FindObjectsByType<ScenePortal>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        portalCells.Clear();
        int hash = 17;
        for (int i = 0; i < portals.Length; i++)
        {
            Vector3Int cell = floor.WorldToCell(portals[i].transform.position);
            portalCells.Add(cell);
            hash = unchecked(hash * 31 + CellHash(cell));
        }
        hash = unchecked(hash * 31 + portalCells.Count);
        bool changed = hash != portalHash;
        portalHash = hash;
        return changed;
    }

    private void Redraw()
    {
        Array.Copy(terrain, display, terrain.Length);

        for (int i = 0; i < portalCells.Count; i++)
        {
            Vector3Int cell = portalCells[i];
            if (IsShown(cell)) FillBlock(display, cell.x, cell.y, portalColor);
        }

        // NPC가 미니맵보다 늦게 생길 수 있어 비어 있으면 첫 몇 번 다시 찾는다
        if (npcCells.Count == 0 && npcSearches <= NpcRetries) FindNpcs();
        for (int i = 0; i < npcCells.Count; i++)
        {
            Vector3Int cell = npcCells[i];
            if (IsShown(cell)) FillBlock(display, cell.x, cell.y, npcColors[i]);
        }

        List<EnemyController> enemies = EnemyController.AllEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyController enemy = enemies[i];
            if (IsShownEnemy(enemy)) FillBlock(display, enemy.CurrentCell.x, enemy.CurrentCell.y, enemyColor);
        }

        // 플레이어는 마지막에 그려 항상 위에 보이게 한다
        FillBlock(display, player.CurrentCell.x, player.CurrentCell.y, playerColor);

        texture.SetPixels32(display);
        texture.Apply(false);
        RedrawCount++;
    }

    // 가본 칸(또는 F8)이면 표시물을 그린다
    private bool IsShown(Vector3Int cell)
    {
        if (!bounds.Contains(cell)) return false;
        int index = (cell.y - bounds.yMin) * bounds.size.x + (cell.x - bounds.xMin);
        return states[index] != CellState.Hidden;
    }

    public static bool IsShownEnemy(EnemyController enemy)
    {
        return enemy != null && !enemy.IsDead && enemy.IsRevealed;
    }

    // 보이는 적의 칸으로 만든 해시. 같으면 다시 그리지 않는다 (for 인덱스 루프, 할당 없음)
    public static int VisibleEnemyHash(List<EnemyController> enemies)
    {
        int hash = 17, count = 0;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyController enemy = enemies[i];
            if (!IsShownEnemy(enemy)) continue;
            hash = unchecked(hash * 31 + CellHash(enemy.CurrentCell));
            count++;
        }
        return unchecked(hash * 31 + count);
    }

    private static int CellHash(Vector3Int cell) => unchecked(cell.x * 73856093 ^ cell.y * 19349663);

    // ── 그리기 도우미 ─────────────────────────────────────

    private void FillBlock(Color32[] pixels, int cellX, int cellY, Color32 color)
    {
        if (cellX < bounds.xMin || cellY < bounds.yMin || cellX >= bounds.xMax || cellY >= bounds.yMax) return;
        Vector2Int origin = CellToPixel(new Vector3Int(cellX, cellY, 0), bounds.min, pixelsPerCell);
        int width = bounds.size.x * pixelsPerCell;
        for (int py = 0; py < pixelsPerCell; py++)
        {
            int row = (origin.y + py) * width + origin.x;
            for (int px = 0; px < pixelsPerCell; px++)
                pixels[row + px] = color;
        }
    }

    public Color32 CellColor(CellState state, CellKind kind)
    {
        if (state == CellState.Hidden || kind == CellKind.None) return Clear;
        Color32 color = kind == CellKind.Wall ? wallColor : kind == CellKind.BossFloor ? bossFloorColor : floorColor;
        return state == CellState.Visible ? color : Darken(color, exploredBrightness);
    }

    public static Color32 Darken(Color32 color, float brightness)
    {
        return new Color32((byte)Mathf.RoundToInt(color.r * brightness), (byte)Mathf.RoundToInt(color.g * brightness),
            (byte)Mathf.RoundToInt(color.b * brightness), color.a);
    }

    // ── 순수 판정 (테스트 가능) ────────────────────────────

    // 안개 칸 → 상태. 타일 없음 = 지도 밖(숨김). F8이면 타일 있는 칸은 최소 "가봄"
    public static CellState StateFromFog(bool hasTile, float alpha, bool revealAll)
    {
        if (!hasTile) return CellState.Hidden;
        if (alpha <= VisibleAlpha) return CellState.Visible;
        if (revealAll || alpha < HiddenAlpha) return CellState.Explored;
        return CellState.Hidden;
    }

    // 이 칸 주변 반경 radius의 사각형 (양 끝 포함)
    public static RectInt ScanRect(Vector3Int center, int radius)
    {
        return new RectInt(center.x - radius, center.y - radius, radius * 2 + 1, radius * 2 + 1);
    }

    // 한 번에 radius 이상 움직였으면(순간이동·씬 시작) 전체를 다시 읽는다
    public static bool NeedsFullScan(Vector3Int previous, Vector3Int current, int radius)
    {
        return Mathf.Abs(current.x - previous.x) >= radius || Mathf.Abs(current.y - previous.y) >= radius;
    }

    // 칸 → 텍스처 픽셀 블록의 왼쪽 아래
    public static Vector2Int CellToPixel(Vector3Int cell, Vector3Int origin, int pixelsPerCell)
    {
        return new Vector2Int((cell.x - origin.x) * pixelsPerCell, (cell.y - origin.y) * pixelsPerCell);
    }

    public static BoundsInt UnionBounds(BoundsInt a, BoundsInt b)
    {
        if (a.size.x <= 0 || a.size.y <= 0) return b;
        if (b.size.x <= 0 || b.size.y <= 0) return a;
        Vector3Int min = Vector3Int.Min(a.min, b.min);
        Vector3Int max = Vector3Int.Max(a.max, b.max);
        return new BoundsInt(min.x, min.y, 0, max.x - min.x, max.y - min.y, 1);
    }

    private static RectInt UnionRect(RectInt a, RectInt b)
    {
        if (b.width <= 0 || b.height <= 0) return a;
        Vector2Int min = Vector2Int.Min(a.min, b.min);
        Vector2Int max = Vector2Int.Max(a.max, b.max);
        return new RectInt(min, max - min);
    }

    // ── M 키 ─────────────────────────────────────────────

    private void HandleToggle()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || !keyboard[toggleKey].wasPressedThisFrame) return;
        GameSfx.PlayUi(showLarge ? SfxId.WindowClose : SfxId.WindowOpen);
        SetLarge(!showLarge);
    }

    public void SetLarge(bool large)
    {
        showLarge = large;
        if (largeRoot != null) largeRoot.SetActive(large);
        if (smallRoot != null) smallRoot.SetActive(!large);
    }

    // ── 그리기 순서 ───────────────────────────────────────

    // HUD(20) 바로 위. 안내(25)·대화와 상점(30)·화면 전환(1000)은 큰 지도보다 위에 남는다
    public const int LargeSortingOrder = 21;

    // 큰 지도만 HUD 앞으로. HUD 창(메뉴·인벤토리 등)과 게임 오버는 지도가 가리지 않게 원래 순서로 돌린다
    private void UpdateSorting()
    {
        if (canvas == null)
        {
            if (!TryGetComponent(out canvas)) return;
            baseSortingOrder = canvas.sortingOrder;
        }
        bool uiOnTop = showLarge && (AbyssHUD.HasOpenWindow ||
            (TurnManager.Instance != null && TurnManager.Instance.CurrentState == TurnState.GameOver));
        int order = SortingOrderFor(showLarge, uiOnTop, baseSortingOrder);
        if (canvas.sortingOrder != order) canvas.sortingOrder = order;
    }

    public static int SortingOrderFor(bool large, bool uiOnTop, int baseOrder)
    {
        return large && !uiOnTop ? LargeSortingOrder : baseOrder;
    }

    // 테스트·측정용: 칸 상태 읽기
    public CellState StateAt(Vector3Int cell)
    {
        if (!ready || !bounds.Contains(cell)) return CellState.Hidden;
        return states[(cell.y - bounds.yMin) * bounds.size.x + (cell.x - bounds.xMin)];
    }

    private void OnDestroy()
    {
        if (texture == null) return;
        if (Application.isPlaying) Destroy(texture);
        else DestroyImmediate(texture);
    }
}
