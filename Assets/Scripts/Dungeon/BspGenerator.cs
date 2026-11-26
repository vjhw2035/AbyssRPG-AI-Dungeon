using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// BSP(Binary Space Partitioning) 방+복도 생성기.
// 맵을 재귀적으로 둘로 쪼개고, 더 못 쪼개는 조각마다 방을 하나 만든 뒤, 쪼갰던 역순으로 형제끼리 복도로 잇는다.
// 트리 구조로 연결하므로 모든 방이 반드시 이어진다. 난이도와 무관하게 아래 설정값으로만 생성한다.
[CreateAssetMenu(menuName = "Dungeon/Generators/BSP Rooms", fileName = "BspGenerator")]
public class BspGenerator : DungeonGenerator
{
    [Header("Map Size")]
    [SerializeField, Min(8)] private int width = 64;
    [SerializeField, Min(8)] private int height = 64;

    [Header("Rooms")]
    [Tooltip("분할 조각의 최소 크기. 작을수록 방이 많고 작아진다")]
    [SerializeField, Min(6)] private int minLeafSize = 12;
    [SerializeField, Min(3)] private int minRoomSize = 5;
    [Tooltip("방과 조각 경계 사이 여백. 이웃 방끼리 붙지 않게 한다")]
    [SerializeField, Min(1)] private int roomPadding = 1;
    [Tooltip("조각 안에서 방이 차지하는 최소 비율. 클수록 방 사이 간격(=복도 길이)이 짧아진다")]
    [SerializeField, Range(0.3f, 1f)] private float minRoomFill = 0.7f;

    [Header("Corridors")]
    [SerializeField, Range(1, 3)] private int corridorWidth = 1;
    [Tooltip("방마다 근처 방과 복도를 하나 더 이을 확률. 순환 경로가 생겨 덜 일자형이 된다")]
    [SerializeField, Range(0f, 1f)] private float extraConnectionChance = 0.2f;
    [Tooltip("추가 연결 복도의 최대 길이(방 밖 칸 수). 이보다 길면 잇지 않는다")]
    [SerializeField, Min(1)] private int maxExtraCorridorLength = 6;

    private void OnValidate()
    {
        minLeafSize = Mathf.Max(minLeafSize, minRoomSize + roomPadding * 2);
    }

    protected override Vector2Int GetMapSize(DungeonDifficulty difficulty)
    {
        return new Vector2Int(width, height);
    }

    protected override void Build(DungeonMap map, System.Random rng, DungeonDifficulty difficulty)
    {
        RectInt root = new(1, 1, map.Width - 2, map.Height - 2);

        SplitAndConnect(map, root, rng);
        AddExtraConnections(map, rng);
    }

    // 영역 하나를 처리하고, 그 안에 만들어진 방 목록을 돌려준다.
    private List<DungeonRoom> SplitAndConnect(DungeonMap map, RectInt area, System.Random rng)
    {
        if (!TrySplit(area, rng, out RectInt first, out RectInt second))
            return new List<DungeonRoom> { CreateRoom(map, area, rng) };

        List<DungeonRoom> firstRooms = SplitAndConnect(map, first, rng);
        List<DungeonRoom> secondRooms = SplitAndConnect(map, second, rng);

        ConnectClosest(map, firstRooms, secondRooms, rng);

        firstRooms.AddRange(secondRooms);
        return firstRooms;
    }

    private bool TrySplit(RectInt area, System.Random rng, out RectInt first, out RectInt second)
    {
        first = second = default;

        bool canSplitX = area.width >= minLeafSize * 2;
        bool canSplitY = area.height >= minLeafSize * 2;

        if (!canSplitX && !canSplitY)
            return false;

        // 긴 쪽을 자른다. 정사각형이면 랜덤
        bool splitX = canSplitX &&
            (!canSplitY || area.width > area.height || (area.width == area.height && rng.Next(2) == 0));

        if (splitX)
        {
            int cut = rng.Next(minLeafSize, area.width - minLeafSize + 1);
            first = new RectInt(area.x, area.y, cut, area.height);
            second = new RectInt(area.x + cut, area.y, area.width - cut, area.height);
        }
        else
        {
            int cut = rng.Next(minLeafSize, area.height - minLeafSize + 1);
            first = new RectInt(area.x, area.y, area.width, cut);
            second = new RectInt(area.x, area.y + cut, area.width, area.height - cut);
        }

        return true;
    }

    private DungeonRoom CreateRoom(DungeonMap map, RectInt area, System.Random rng)
    {
        int maxWidth = Mathf.Max(1, area.width - roomPadding * 2);
        int maxHeight = Mathf.Max(1, area.height - roomPadding * 2);

        int width = rng.Next(MinRoomLength(maxWidth), maxWidth + 1);
        int height = rng.Next(MinRoomLength(maxHeight), maxHeight + 1);

        int x = area.x + roomPadding + rng.Next(0, maxWidth - width + 1);
        int y = area.y + roomPadding + rng.Next(0, maxHeight - height + 1);

        DungeonRoom room = new(new RectInt(x, y, width, height));

        map.Fill(room.Bounds, CellType.Floor);
        map.Rooms.Add(room);

        return room;
    }

    private int MinRoomLength(int max)
    {
        int byFill = Mathf.CeilToInt(max * minRoomFill);
        return Mathf.Min(Mathf.Max(minRoomSize, byFill), max);
    }

    // 두 방 그룹에서 서로 가장 가까운(사각형 사이 간격 기준) 한 쌍을 골라 복도로 잇는다.
    private void ConnectClosest(DungeonMap map, List<DungeonRoom> a, List<DungeonRoom> b, System.Random rng)
    {
        DungeonRoom bestA = a[0];
        DungeonRoom bestB = b[0];
        int bestGap = int.MaxValue;

        foreach (DungeonRoom roomA in a)
        {
            foreach (DungeonRoom roomB in b)
            {
                int gap = DungeonCorridors.Gap(roomA.Bounds, roomB.Bounds);

                if (gap < bestGap)
                {
                    bestGap = gap;
                    bestA = roomA;
                    bestB = roomB;
                }
            }
        }

        DungeonCorridors.Carve(map, DungeonCorridors.Plan(bestA, bestB, corridorWidth, rng), corridorWidth);
    }

    // 순환 경로용 추가 복도. 가까운 방 3개 중 하나와 잇되, 너무 길면 포기한다.
    private void AddExtraConnections(DungeonMap map, System.Random rng)
    {
        List<DungeonRoom> rooms = map.Rooms;

        foreach (DungeonRoom room in rooms)
        {
            if (rooms.Count < 3 || rng.NextDouble() >= extraConnectionChance)
                continue;

            List<DungeonRoom> nearest = rooms
                .Where(other => other != room)
                .OrderBy(other => DungeonCorridors.Gap(room.Bounds, other.Bounds))
                .Take(3)
                .ToList();

            List<Vector2Int> path = DungeonCorridors.Plan(room, nearest[rng.Next(nearest.Count)], corridorWidth, rng);

            if (DungeonCorridors.LengthOutsideRooms(map, path) <= maxExtraCorridorLength)
                DungeonCorridors.Carve(map, path, corridorWidth);
        }
    }
}
