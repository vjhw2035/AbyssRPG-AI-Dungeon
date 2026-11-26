using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

// Paint DungeonMap onto scene Tilemaps without scaling preset tiles.
// Only Props and OpaqueProps affect collision; WallOverlays remains visual-only.
public static class DungeonTilemapPainter
{
    private static void CopyTile(Tilemap sourceMap, Tilemap destinationMap,
        Vector3Int sourceCell, Vector3Int targetCell)
    {
        if (sourceMap == null || destinationMap == null) return;
        TileBase tile = sourceMap.GetTile(sourceCell);
        if (tile == null) return;

        TileChangeData change = new TileChangeData
        {
            position = targetCell,
            tile = tile,
            color = sourceMap.GetColor(sourceCell),
            transform = sourceMap.GetTransformMatrix(sourceCell)
        };
        destinationMap.SetTile(change, true);
    }

    private static Tilemap FindTilemap(RoomPreset preset, Tilemap bound,
        string primaryName, string legacyName = null)
    {
        if (bound != null) return bound;
        Transform child = preset.transform.Find(primaryName);
        if (child == null && !string.IsNullOrEmpty(legacyName))
            child = preset.transform.Find(legacyName);
        return child != null ? child.GetComponent<Tilemap>() : null;
    }

    private static void PaintRoomPresets(DungeonMap map, Tilemap floor,
        Tilemap walls, Tilemap groundDecor, Tilemap wallOverlays,
        Tilemap overlays, Tilemap props, Tilemap opaqueProps)
    {
        if (floor == null || walls == null) return;
        bool warnedDecorations = false;
        bool warnedProps = false;
        bool warnedOpaqueProps = false;
        bool warnedMid = false;
        bool warnedTop = false;

        foreach (RoomPresetPlacement placement in map.PresetRooms)
        {
            RoomPreset preset = placement.Preset;
            if (preset == null || preset.data == null) continue;

            Vector2Int size = preset.data.roomSize;
            Vector3Int origin = preset.SourceOrigin;
            Tilemap top = FindTilemap(preset, preset.overlays, "Overlays", "DecorationsTop");
            Tilemap mid = FindTilemap(preset, preset.wallOverlays, "WallOverlays");

            for (int y = 0; y < size.y; y++)
            {
                for (int x = 0; x < size.x; x++)
                {
                    Vector3Int src = origin + new Vector3Int(x, y, 0);
                    Vector3Int dst = src + placement.Offset;
                    CopyTile(preset.floor, floor, src, dst);
                    CopyTile(preset.walls, walls, src, dst);

                    if (preset.props != null && preset.props.HasTile(src))
                    {
                        if (props != null) CopyTile(preset.props, props, src, dst);
                        else if (!warnedProps)
                        {
                            Debug.LogWarning("Assign Props Tilemap on DungeonBuilder.");
                            warnedProps = true;
                        }
                    }

                    if (preset.opaqueProps != null && preset.opaqueProps.HasTile(src))
                    {
                        if (opaqueProps != null) CopyTile(preset.opaqueProps, opaqueProps, src, dst);
                        else if (!warnedOpaqueProps)
                        {
                            Debug.LogWarning("Assign OpaqueProps Tilemap on DungeonBuilder.");
                            warnedOpaqueProps = true;
                        }
                    }

                    if (preset.groundDecor != null && preset.groundDecor.HasTile(src))
                    {
                        if (groundDecor != null) CopyTile(preset.groundDecor, groundDecor, src, dst);
                        else if (!warnedDecorations)
                        {
                            Debug.LogWarning("Assign GroundDecor Tilemap on DungeonBuilder.");
                            warnedDecorations = true;
                        }
                    }

                    if (mid != null && mid.HasTile(src))
                    {
                        if (wallOverlays != null) CopyTile(mid, wallOverlays, src, dst);
                        else if (!warnedMid)
                        {
                            Debug.LogWarning("Assign WallOverlays Tilemap on DungeonBuilder.");
                            warnedMid = true;
                        }
                    }

                    if (top != null && top.HasTile(src))
                    {
                        if (overlays != null) CopyTile(top, overlays, src, dst);
                        else if (!warnedTop)
                        {
                            Debug.LogWarning("Assign Overlays Tilemap on DungeonBuilder.");
                            warnedTop = true;
                        }
                    }
                }
            }
        }
    }

    public static void Paint(DungeonMap map, DungeonTileSet tileSet,
        Tilemap floor, Tilemap walls)
    {
        Paint(map, tileSet, floor, walls, null, null);
    }

    public static void Paint(DungeonMap map, DungeonTileSet tileSet,
        Tilemap floor, Tilemap walls, Tilemap decorations)
    {
        Paint(map, tileSet, floor, walls, decorations, null);
    }

    public static void Paint(DungeonMap map, DungeonTileSet tileSet,
        Tilemap floor, Tilemap walls, Tilemap decorations, Tilemap decorationsTop)
    {
        Paint(map, tileSet, floor, walls, decorations, null, decorationsTop);
    }

    public static void Paint(DungeonMap map, DungeonTileSet tileSet,
        Tilemap floor, Tilemap walls, Tilemap groundDecor, Tilemap props, Tilemap overlays)
    {
        Paint(map, tileSet, floor, walls, groundDecor, props, null, overlays);
    }

    // Keep the original overload for existing callers and scenes.
    public static void Paint(DungeonMap map, DungeonTileSet tileSet,
        Tilemap floor, Tilemap walls, Tilemap groundDecor, Tilemap props,
        Tilemap opaqueProps, Tilemap overlays)
    {
        Paint(map, tileSet, floor, walls, groundDecor, props, opaqueProps, null, overlays);
    }

    // Additive overload with a separate midground wall-decor layer.
    public static void Paint(DungeonMap map, DungeonTileSet tileSet,
        Tilemap floor, Tilemap walls, Tilemap groundDecor, Tilemap props,
        Tilemap opaqueProps, Tilemap wallOverlays, Tilemap overlays)
    {
        Clear(floor, walls, groundDecor, props, opaqueProps, wallOverlays, overlays);

        List<Vector3Int> floorCells = new();
        List<TileBase> floorTiles = new();
        List<Vector3Int> wallCells = new();
        List<TileBase> wallTiles = new();

        for (int y = 0; y < map.Height; y++)
        {
            for (int x = 0; x < map.Width; x++)
            {
                Vector2Int cell = new(x, y);
                CellType type = map[cell];

                if (type == CellType.Floor)
                {
                    floorCells.Add((Vector3Int)cell);
                    floorTiles.Add(tileSet.Floor);
                }
                else if (type != CellType.Empty || tileSet.FillEmptySpace)
                {
                    wallCells.Add((Vector3Int)cell);
                    wallTiles.Add(tileSet.GetWall(type, WallAutoTiler.GetShape(map, cell)));
                }
            }
        }

        if (floor != null)
            floor.SetTiles(floorCells.ToArray(), floorTiles.ToArray());
        if (walls != null)
            walls.SetTiles(wallCells.ToArray(), wallTiles.ToArray());

        PaintRoomPresets(map, floor, walls, groundDecor, wallOverlays, overlays, props, opaqueProps);
    }

    public static void Clear(params Tilemap[] tilemaps)
    {
        foreach (Tilemap tilemap in tilemaps)
            if (tilemap != null) tilemap.ClearAllTiles();
    }
}
