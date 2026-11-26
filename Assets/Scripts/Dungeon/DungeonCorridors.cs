using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// 방과 방을 잇는 복도 계획·파기. 여러 생성기가 함께 쓴다.
public static class DungeonCorridors
{
    // 복도 중심선 경로. 두 방이 가로/세로로 겹치면 겹친 구간에서 일직선, 아니면 중심끼리 ㄱ자.
    public static List<Vector2Int> Plan(DungeonRoom a, DungeonRoom b, int width, System.Random rng)
    {
        List<Vector2Int> path = new();

        if (TryPickShared(a.Bounds.xMin, a.Bounds.xMax, b.Bounds.xMin, b.Bounds.xMax, width, rng, out int x))
        {
            AddLine(path, new Vector2Int(x, a.Center.y), new Vector2Int(x, b.Center.y));
        }
        else if (TryPickShared(a.Bounds.yMin, a.Bounds.yMax, b.Bounds.yMin, b.Bounds.yMax, width, rng, out int y))
        {
            AddLine(path, new Vector2Int(a.Center.x, y), new Vector2Int(b.Center.x, y));
        }
        else
        {
            Vector2Int corner = rng.Next(2) == 0
                ? new Vector2Int(b.Center.x, a.Center.y)
                : new Vector2Int(a.Center.x, b.Center.y);

            AddLine(path, a.Center, corner);
            AddLine(path, corner, b.Center);
        }

        return path;
    }

    public static void Carve(DungeonMap map, List<Vector2Int> path, int width)
    {
        int offset = (width - 1) / 2;

        foreach (Vector2Int center in path)
        {
            for (int dx = 0; dx < width; dx++)
            {
                for (int dy = 0; dy < width; dy++)
                {
                    Vector2Int cell = new(center.x + dx - offset, center.y + dy - offset);

                    if (map.IsInterior(cell))
                        map[cell] = CellType.Floor;
                }
            }
        }
    }

    public static int LengthOutsideRooms(DungeonMap map, List<Vector2Int> path)
    {
        return path.Count(cell => !map.Rooms.Any(room => room.Bounds.Contains(cell)));
    }

    // 두 사각형 사이의 가로+세로 빈 칸 수. 겹치거나 맞닿으면 0.
    public static int Gap(RectInt a, RectInt b)
    {
        int gapX = Mathf.Max(0, Mathf.Max(a.xMin, b.xMin) - Mathf.Min(a.xMax, b.xMax));
        int gapY = Mathf.Max(0, Mathf.Max(a.yMin, b.yMin) - Mathf.Min(a.yMax, b.yMax));
        return gapX + gapY;
    }

    // 두 구간 [aMin, aMax), [bMin, bMax)이 복도 폭 이상 겹치면 그 안에서 복도 중심 좌표를 고른다.
    private static bool TryPickShared(int aMin, int aMax, int bMin, int bMax, int width, System.Random rng, out int value)
    {
        int offset = (width - 1) / 2;
        int low = Mathf.Max(aMin, bMin) + offset;
        int high = Mathf.Min(aMax, bMax) - width + offset;

        value = 0;

        if (high < low)
            return false;

        value = rng.Next(low, high + 1);
        return true;
    }

    private static void AddLine(List<Vector2Int> path, Vector2Int from, Vector2Int to)
    {
        Vector2Int step = new(System.Math.Sign(to.x - from.x), System.Math.Sign(to.y - from.y));
        Vector2Int current = from;

        while (true)
        {
            path.Add(current);

            if (current == to)
                break;

            current += step;
        }
    }
}
