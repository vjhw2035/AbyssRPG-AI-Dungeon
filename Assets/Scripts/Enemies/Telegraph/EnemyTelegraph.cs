using UnityEngine;

// 특수 스킬 예고 도우미. 예고를 시작·취소·판정하는 모든 곳이 이것을 쓴다.
//   Begin: 예고 종류를 정하고 칸을 비운다 → 호출한 쪽이 memory.TelegraphCells에 칸을 넣는다
//   Clear: 예고와 칸을 지운다 (실행, 전투 종료, 숨은 턴, 사망)
// 칸이 바뀔 때마다 TelegraphVersion을 올려 EnemyTelegraphView가 다시 그리게 한다.
public static class EnemyTelegraph
{
    public static void Begin(EnemyMemory memory, EnemyWindUp kind)
    {
        memory.PendingWindUp = kind;
        memory.TelegraphCells.Clear();
        memory.TelegraphVersion++;
    }

    public static void Clear(EnemyMemory memory)
    {
        // 이미 비어 있으면 아무것도 하지 않는다 (평상시 매 턴 불려도 표시를 다시 그리지 않음)
        if (memory.PendingWindUp == EnemyWindUp.None && memory.TelegraphCells.Count == 0)
            return;

        memory.PendingWindUp = EnemyWindUp.None;
        memory.TelegraphCells.Clear();
        memory.TelegraphVersion++;
    }

    // 밀려난 몸체를 기준으로 하는 예고만 옮긴다. 지면을 지정한 마법의 칸은 고정한다.
    public static void OnDisplaced(EnemyController enemy, Vector3Int offset)
    {
        EnemyMemory memory = enemy.Memory;
        if (memory.PendingWindUp == EnemyWindUp.Charge && enemy.TryGetSettings(out ChargeSettings charge))
        {
            memory.TelegraphCells.Clear();
            ChargeRule.AddChargeLine(enemy, memory.WindUpDirection, charge.MaxChargeCells);
        }
        else if (memory.PendingWindUp == EnemyWindUp.Thrust || memory.PendingWindUp == EnemyWindUp.CrushingBlow)
        {
            for (int i = memory.TelegraphCells.Count - 1; i >= 0; i--)
            {
                Vector3Int cell = memory.TelegraphCells[i] + offset;
                if (!DungeonCellRules.IsWalkable(cell, enemy.Floor, enemy.Walls) ||
                    !GridVision.HasLineOfSight(enemy.CurrentCell, cell, enemy.Walls))
                    memory.TelegraphCells.RemoveAt(i);
                else memory.TelegraphCells[i] = cell;
            }
        }
        else return;
        memory.TelegraphVersion++;
    }

    // 선형 검색. 대부분 수십 칸 이하이고, 낙석(수백 칸)도 실행 턴에 한 번만 부르므로 충분하다
    public static bool Contains(EnemyMemory memory, Vector3Int cell)
    {
        for (int i = 0; i < memory.TelegraphCells.Count; i++)
        {
            if (memory.TelegraphCells[i] == cell)
                return true;
        }

        return false;
    }

    // 벽이 아닌(걸을 수 있는) 칸만 예고 칸으로 넣는다
    public static void AddIfWalkable(EnemyController enemy, Vector3Int cell)
    {
        if (DungeonCellRules.IsWalkable(cell, enemy.Floor, enemy.Walls))
            enemy.Memory.TelegraphCells.Add(cell);
    }
}
