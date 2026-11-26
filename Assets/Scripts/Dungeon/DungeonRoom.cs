using UnityEngine;

public enum RoomType
{
    Normal,
    Start,   // 플레이어 시작 방. 적이 배치되지 않는다
    Boss,    // 보스가 배치된다
    Branch   // 잘못된 길: 메인 경로에서 갈라져 막다른 곳에서 끝나는 갈래의 방. 적은 일반 방과 같이 배치된다
}

public enum SpawnType
{
    Enemy,
    Boss
}

public class DungeonRoom
{
    public RectInt Bounds { get; }
    public RoomType Type { get; set; } = RoomType.Normal;

    // 시작 방(0)부터 보스 방까지 메인 경로상의 순번. 경로에 없는 방은 -1
    public int PathIndex { get; set; } = -1;

    // 잘못된 길 번호(0부터). 잘못된 길이 아닌 방은 -1
    public int BranchId { get; set; } = -1;

    public Vector2Int Center => new(
        Bounds.x + Bounds.width / 2,
        Bounds.y + Bounds.height / 2
    );

    public DungeonRoom(RectInt bounds)
    {
        Bounds = bounds;
    }
}

public readonly struct SpawnPoint
{
    public Vector2Int Cell { get; }
    public SpawnType Type { get; }

    public SpawnPoint(Vector2Int cell, SpawnType type)
    {
        Cell = cell;
        Type = type;
    }
}
