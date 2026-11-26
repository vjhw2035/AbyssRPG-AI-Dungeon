using UnityEngine;
using UnityEngine.Tilemaps;

// 보스 처치 후 열리는 탈출 지점의 뼈대. 아직 던전 생성·게임 흐름 어디에도 연결되어 있지 않다.
// 사용 예정 흐름: 보스 사망 → Open(보스가 있던 칸) → 플레이어가 그 칸에 도착 → TryEscape(플레이어 칸)
public class DungeonExit : MonoBehaviour
{
    [SerializeField] private Tilemap floor;
    [SerializeField] private TileBase exitTile;

    public bool IsOpen { get; private set; }
    public Vector3Int Cell { get; private set; }

    public void Open(Vector3Int cell)
    {
        Cell = cell;
        IsOpen = true;

        if (floor != null && exitTile != null)
            floor.SetTile(cell, exitTile);
    }

    public bool TryEscape(Vector3Int playerCell)
    {
        if (!IsOpen || playerCell != Cell)
            return false;

        Debug.Log("Escaped from dungeon");
        return true;
    }
}
