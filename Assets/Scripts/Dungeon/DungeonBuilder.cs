using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.Serialization;

// Scene entry point: generate the map, then paint the scene Tilemaps.
// WallOverlays is an optional, nonblocking midground layer: over Walls, under Characters.
public class DungeonBuilder : MonoBehaviour
{
    [Header("Generation")]
    [SerializeField] private DungeonGenerator generator;
    [SerializeField] private DungeonTileSet tileSet;
    [Tooltip("Used by generators with difficulty presets, such as Grid Path. BSP ignores this setting.")]
    [SerializeField] private DungeonDifficulty difficulty = DungeonDifficulty.Medium;

    [Header("Map References")]
    [SerializeField] private Tilemap floor;
    [SerializeField] private Tilemap walls;
    [Tooltip("A separate scene Tilemap for non-blocking Room Preset decorations.")]
    [FormerlySerializedAs("decorations")]
    [SerializeField] private Tilemap groundDecor;
    [Tooltip("Scene Tilemap for physical Props (carts, crystals, towers).")]
    [SerializeField] private Tilemap props;
    [Tooltip("Ordinary opaque obstacles: block movement and vision (no PropTile needed).")]
    [SerializeField] private Tilemap opaqueProps;
    [Tooltip("Nonblocking wall details: above Walls, below Characters. Optional for old scenes.")]
    [SerializeField] private Tilemap wallOverlays;
    [FormerlySerializedAs("decorationsTop")]
    [SerializeField] private Tilemap overlays;

    [Header("Seed")]
    [SerializeField] private int seed;
    [SerializeField] private bool randomizeSeed = true;
    [SerializeField] private bool generateOnAwake;

    public DungeonMap CurrentMap { get; private set; }

    public DungeonDifficulty Difficulty
    {
        get => difficulty;
        set => difficulty = value;
    }

    public Tilemap Floor => floor;
    public Tilemap Walls => walls;
    public Tilemap Decorations => groundDecor;
    public Tilemap DecorationsTop => overlays;
    public Tilemap GroundDecor => groundDecor;
    public Tilemap Props => props;
    public Tilemap OpaqueProps => opaqueProps;
    public Tilemap WallOverlays => wallOverlays;
    public Tilemap Overlays => overlays;

    public Vector3Int StartCell => CurrentMap == null
        ? Vector3Int.zero
        : (Vector3Int)CurrentMap.StartPosition;

    private void Awake()
    {
        if (generateOnAwake)
            Build();
    }

    public void Build()
    {
        if (generator == null || tileSet == null)
        {
            Debug.LogWarning($"{name}: Generator / TileSet is not assigned.", this);
            return;
        }

        if (randomizeSeed)
            seed = System.Environment.TickCount;

        CurrentMap = generator.Generate(seed, difficulty);
        DungeonTilemapPainter.Paint(CurrentMap, tileSet, floor, walls,
            groundDecor, props, opaqueProps, wallOverlays, overlays);
        DungeonCellRules.Rebuild(props, opaqueProps);

        int presetCount = CurrentMap.PresetRooms.Count;
        Debug.Log(
            $"Dungeon built ({difficulty}, seed {seed}, " +
            $"{CurrentMap.Width}x{CurrentMap.Height}, " +
            $"rooms {CurrentMap.Rooms.Count}, " +
            $"spawns {CurrentMap.SpawnPoints.Count})", this);

        Debug.Log($"ROOM PRESETS USED: {presetCount}", this);
        foreach (RoomPresetPlacement placement in CurrentMap.PresetRooms)
            Debug.Log($"PRESET: {placement.Preset.data.roomName} " +
                      $"at {placement.Room.Bounds.position}", this);
    }

    public void Clear()
    {
        CurrentMap = null;
        DungeonTilemapPainter.Clear(floor, walls, groundDecor, props,
            opaqueProps, wallOverlays, overlays);
        DungeonCellRules.Rebuild(null, null);
    }

    private void OnDrawGizmosSelected()
    {
        if (CurrentMap == null || floor == null)
            return;

        foreach (DungeonRoom room in CurrentMap.Rooms)
        {
            Gizmos.color = room.Type switch
            {
                RoomType.Start => Color.green,
                RoomType.Boss => Color.red,
                RoomType.Branch => Color.yellow,
                _ => new Color(1f, 1f, 1f, 0.4f)
            };

            Vector3 min = floor.CellToWorld((Vector3Int)room.Bounds.min);
            Vector3 max = floor.CellToWorld((Vector3Int)room.Bounds.max);
            Gizmos.DrawWireCube((min + max) / 2f, max - min);
        }

        DrawCell(CurrentMap.StartPosition, Color.green);
        foreach (SpawnPoint spawn in CurrentMap.SpawnPoints)
            DrawCell(spawn.Cell, spawn.Type == SpawnType.Boss ? Color.magenta : Color.red);
    }

    private void DrawCell(Vector2Int cell, Color color)
    {
        Gizmos.color = color;
        Gizmos.DrawSphere(floor.GetCellCenterWorld((Vector3Int)cell), 0.3f);
    }
}
