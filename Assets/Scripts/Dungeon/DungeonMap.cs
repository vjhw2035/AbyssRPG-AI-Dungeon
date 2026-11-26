using System.Collections.Generic;
using UnityEngine;

public enum CellType : byte
{
    Empty,
    Floor,
    Wall,
    Pillar
}

// Logical dungeon map; never infer LOS from IsFloor (movement is not vision).
public class DungeonMap
{
    public static readonly Vector2Int[] Directions4 =
        { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };
    public static readonly Vector2Int[] Directions8 =
        { new(-1, -1), new(0, -1), new(1, -1),
          new(-1,  0),             new(1,  0),
          new(-1,  1), new(0,  1), new(1,  1) };

    private readonly CellType[] cells;
    private readonly bool[] propBlocksMovement;
    private readonly bool[] propBlocksVision;

    public int Width { get; }
    public int Height { get; }
    public int Seed { get; }
    public Vector2Int StartPosition { get; set; }
    public List<DungeonRoom> Rooms { get; } = new();
    public List<RoomPresetPlacement> PresetRooms { get; } = new();
    public List<SpawnPoint> SpawnPoints { get; } = new();

    public DungeonMap(int width, int height, int seed)
    {
        Width = width;
        Height = height;
        Seed = seed;
        cells = new CellType[width * height];
        propBlocksMovement = new bool[cells.Length];
        propBlocksVision = new bool[cells.Length];
    }

    public CellType this[int x, int y]
    {
        get => cells[y * Width + x];
        set
        {
            int index = y * Width + x;
            cells[index] = value;
            // A subsequent carve/rewrite must never retain stale collision flags.
            propBlocksMovement[index] = false;
            propBlocksVision[index] = false;
        }
    }

    public CellType this[Vector2Int cell]
    {
        get => this[cell.x, cell.y];
        set => this[cell.x, cell.y] = value;
    }

    public bool InBounds(Vector2Int cell) =>
        cell.x >= 0 && cell.y >= 0 && cell.x < Width && cell.y < Height;

    public bool IsInterior(Vector2Int cell) =>
        cell.x > 0 && cell.y > 0 && cell.x < Width - 1 && cell.y < Height - 1;

    public void AddPropBlocking(Vector2Int cell, bool blockMovement, bool blockVision)
    {
        if (!InBounds(cell) || this[cell] != CellType.Floor) return;
        int index = cell.y * Width + cell.x;
        propBlocksMovement[index] |= blockMovement;
        propBlocksVision[index] |= blockVision;
    }

    // Existing generators/spawning/tests use IsFloor to mean a WALKABLE floor.
    public bool IsFloor(Vector2Int cell) =>
        InBounds(cell) && this[cell] == CellType.Floor &&
        !propBlocksMovement[cell.y * Width + cell.x];

    public bool BlocksMovement(Vector2Int cell) =>
        !InBounds(cell) || this[cell] != CellType.Floor ||
        propBlocksMovement[cell.y * Width + cell.x];

    public bool BlocksVision(Vector2Int cell) =>
        !InBounds(cell) || this[cell] == CellType.Wall ||
        this[cell] == CellType.Pillar || propBlocksVision[cell.y * Width + cell.x];

    public int CountNeighbors(Vector2Int cell, CellType type, Vector2Int[] directions)
    {
        int count = 0;
        foreach (Vector2Int direction in directions)
        {
            Vector2Int neighbor = cell + direction;
            if (InBounds(neighbor) && this[neighbor] == type) count++;
        }
        return count;
    }

    public void Fill(RectInt rect, CellType type)
    {
        foreach (Vector2Int cell in rect.allPositionsWithin)
            if (InBounds(cell)) this[cell] = type;
    }

    public void GenerateWalls()
    {
        foreach (Vector2Int cell in CellsOf(CellType.Floor))
            foreach (Vector2Int direction in Directions8)
            {
                Vector2Int neighbor = cell + direction;
                if (InBounds(neighbor) && this[neighbor] == CellType.Empty)
                    this[neighbor] = CellType.Wall;
            }
    }

    public List<Vector2Int> CellsOf(CellType type)
    {
        List<Vector2Int> result = new();
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                if (this[x, y] == type) result.Add(new Vector2Int(x, y));
        return result;
    }

    public int[,] GetDistances(Vector2Int start)
    {
        int[,] distances = new int[Width, Height];
        for (int x = 0; x < Width; x++)
            for (int y = 0; y < Height; y++) distances[x, y] = -1;
        if (!IsFloor(start)) return distances;

        Queue<Vector2Int> queue = new();
        distances[start.x, start.y] = 0;
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            Vector2Int current = queue.Dequeue();
            foreach (Vector2Int direction in Directions4)
            {
                Vector2Int next = current + direction;
                if (!IsFloor(next) || distances[next.x, next.y] >= 0) continue;
                distances[next.x, next.y] = distances[current.x, current.y] + 1;
                queue.Enqueue(next);
            }
        }
        return distances;
    }
}
