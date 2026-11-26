using UnityEngine;

public enum WallShape
{
    Blank,      // 바닥과 닿지 않은 벽 (어두운 칸)
    Top,        // 위가 바닥 → 윗변 돌 테두리
    Left,       // 왼쪽이 바닥 → 왼변 돌 테두리
    Right,      // 오른쪽이 바닥 → 오른변 돌 테두리
    TopLeft,
    TopRight,
    Face,       // 바로 아래가 바닥 → 돌무늬 앞면
    FaceLeft,   // 앞면 + 왼쪽도 바닥
    FaceRight,  // 앞면 + 오른쪽도 바닥
    FaceSingle, // 앞면 + 좌우 모두 바닥 (1칸 폭 기둥)
    TopSingle,  // 위·좌·우가 바닥 (1칸 폭 기둥 윗면)
    LeftRight   // 좌우가 바닥 (1칸 폭 벽)
}

// 3/4 탑다운 벽 모양 결정. 팀 씬(DungeonScene)의 손 배치 138칸에서 추출한 규칙과 100% 일치한다.
// - 바로 아래가 바닥인 벽은 앞면(Face). 좌우가 바닥이면 측면 테두리가 붙은 끝 타일.
// - 그 외 벽은 바닥과 맞닿은 변에 돌 테두리. 옆 칸이 앞면이어도 테두리를 이어 그린다.
// - 대각선으로만 닿은 바닥은 무시한다.
public static class WallAutoTiler
{
    public static WallShape GetShape(DungeonMap map, Vector2Int cell)
    {
        if (IsFace(map, cell))
        {
            bool floorLeft = map.IsFloor(cell + Vector2Int.left);
            bool floorRight = map.IsFloor(cell + Vector2Int.right);

            if (floorLeft && floorRight)
                return WallShape.FaceSingle;

            if (floorLeft)
                return WallShape.FaceLeft;

            if (floorRight)
                return WallShape.FaceRight;

            return WallShape.Face;
        }

        bool top = map.IsFloor(cell + Vector2Int.up);
        bool left = IsOpen(map, cell + Vector2Int.left);
        bool right = IsOpen(map, cell + Vector2Int.right);

        if (top && left && right)
            return WallShape.TopSingle;

        if (top && left)
            return WallShape.TopLeft;

        if (top && right)
            return WallShape.TopRight;

        if (top)
            return WallShape.Top;

        if (left && right)
            return WallShape.LeftRight;

        if (left)
            return WallShape.Left;

        if (right)
            return WallShape.Right;

        return WallShape.Blank;
    }

    public static bool IsFace(DungeonMap map, Vector2Int cell)
    {
        return IsBlocked(map, cell) && map.IsFloor(cell + Vector2Int.down);
    }

    private static bool IsBlocked(DungeonMap map, Vector2Int cell)
    {
        return map.InBounds(cell) && (map[cell] == CellType.Wall || map[cell] == CellType.Pillar);
    }

    private static bool IsOpen(DungeonMap map, Vector2Int cell)
    {
        return map.IsFloor(cell) || IsFace(map, cell);
    }
}
