using UnityEngine;
using UnityEngine.Tilemaps;

// 벽 모양(WallShape)별 타일 묶음.
[System.Serializable]
public class WallTileGroup
{
    public TileBase blank;
    public TileBase top;
    public TileBase left;
    public TileBase right;
    public TileBase topLeft;
    public TileBase topRight;
    public TileBase face;
    public TileBase faceLeft;
    public TileBase faceRight;

    [Header("1칸 폭 (비워두면 비슷한 모양으로 대체)")]
    public TileBase faceSingle;
    public TileBase topSingle;
    public TileBase leftRight;

    public TileBase Get(WallShape shape)
    {
        return shape switch
        {
            WallShape.Top => top,
            WallShape.Left => left,
            WallShape.Right => right,
            WallShape.TopLeft => topLeft,
            WallShape.TopRight => topRight,
            WallShape.Face => face,
            WallShape.FaceLeft => faceLeft,
            WallShape.FaceRight => faceRight,
            WallShape.FaceSingle => faceSingle,
            WallShape.TopSingle => topSingle,
            WallShape.LeftRight => leftRight,
            _ => blank
        };
    }
}

// CellType / WallShape → 실제 타일 매핑. 층/테마별 타일셋은 이 에셋만 교체한다.
[CreateAssetMenu(menuName = "Dungeon/Tile Set", fileName = "DungeonTileSet")]
public class DungeonTileSet : ScriptableObject
{
    [SerializeField] private TileBase floor;
    [SerializeField] private WallTileGroup wall = new();

    [Tooltip("비워둔 칸은 wall 그룹의 같은 모양 타일을 사용")]
    [SerializeField] private WallTileGroup pillar = new();

    [Tooltip("맵 안의 빈 공간을 wall.blank로 채운다")]
    [SerializeField] private bool fillEmptySpace = true;

    public TileBase Floor => floor;
    public bool FillEmptySpace => fillEmptySpace;

    // 찾는 순서: (기둥이면) pillar 그룹 → wall 그룹 → 대체 모양으로 다시 → wall.blank
    public TileBase GetWall(CellType type, WallShape shape)
    {
        while (true)
        {
            TileBase tile = type == CellType.Pillar ? pillar.Get(shape) : null;

            if (tile == null)
                tile = wall.Get(shape);

            if (tile != null)
                return tile;

            // 1칸 폭 기둥의 윗부분(앞면 위 칸들)은 전용 타일이 없으면 어두운 빈 칸으로 그린다
            if (type == CellType.Pillar && (shape == WallShape.TopSingle || shape == WallShape.LeftRight))
                return wall.blank;

            WallShape fallback = Fallback(shape);

            if (fallback == shape)
                return wall.blank;

            shape = fallback;
        }
    }

    private static WallShape Fallback(WallShape shape)
    {
        return shape switch
        {
            WallShape.FaceSingle => WallShape.Face,
            WallShape.TopSingle => WallShape.TopLeft,
            WallShape.LeftRight => WallShape.Left,
            _ => shape
        };
    }
}
