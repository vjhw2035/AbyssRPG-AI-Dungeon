using System.Collections.Generic;
using UnityEngine;

// 함께 행동하는 적 무리. 플레이어 위치는 무리 안에서만 공유하고, 포위할 칸을 나눠 갖는다.
public class EnemyPack
{
    private const int MaxSlotRing = 3;

    private readonly List<EnemyController> members = new();

    public IReadOnlyList<EnemyController> Members => members;

    public void Add(EnemyController enemy)
    {
        members.Add(enemy);
    }

    public bool AnyMemberSeesPlayer()
    {
        foreach (EnemyController member in members)
        {
            if (IsAlive(member) && EnemyPerception.CanSeePlayer(member))
                return true;
        }

        return false;
    }

    // enemy 주변 radius칸(8방향 거리) 안에 있는 살아 있는 무리원 수. 자기 자신은 세지 않는다.
    // 무리원 목록만 훑는다 (AllEnemies는 쓰지 않음).
    public int CountAliveNear(EnemyController enemy, int radius)
    {
        int count = 0;

        for (int i = 0; i < members.Count; i++)
        {
            EnemyController member = members[i];

            if (member == enemy || !IsAlive(member))
                continue;

            if (EnemyController.GridDistance(member.CurrentCell, enemy.CurrentCell) <= radius)
                count++;
        }

        return count;
    }

    public void ShareLastKnownPlayerCell(Vector3Int cell)
    {
        foreach (EnemyController member in members)
        {
            if (!IsAlive(member))
                continue;

            if(EnemyPerception.ReleaseSmokeAggro(member))continue;
            member.Memory.LastKnownPlayerCell = cell;
            member.Memory.HasLastKnownPlayerCell = true;
            member.Memory.ReachedLastKnownArea = false;
        }
    }

    // center 주변에서 이 적이 맡을 칸. 안쪽 고리부터 무리원 수만큼 칸을 고르고, 겹치지 않게 나눈다.
    // center에 가까운 적이 안쪽 칸을 먼저 맡아야 복도에서 앞의 적이 멈춰 길을 막지 않는다.
    public bool TryGetSlot(EnemyController enemy, Vector3Int center, out Vector3Int slot)
    {
        slot = enemy.CurrentCell;

        // 매번 새로 만들지 않고 재사용한다 (적의 턴은 한 마리씩 진행, 겹쳐 불리지 않음). 순서와 결과는 기존과 같다.
        List<EnemyController> sharers = Sharers;
        List<EnemyController> waiting = Waiting;
        sharers.Clear();
        waiting.Clear();

        foreach (EnemyController member in members)
        {
            if (IsAlive(member) && member.AlertState == enemy.AlertState &&
                (!member.IsHostile || member.CombatStyle == enemy.CombatStyle))
            {
                sharers.Add(member);
            }
        }

        List<Vector3Int> slots = CollectSlots(enemy, center, sharers.Count);

        // 가장 안쪽 칸에 이미 서 있는 적은 그 칸을 유지한다
        foreach (EnemyController member in sharers)
        {
            if (Ring(center, member.CurrentCell) != 1 || !slots.Remove(member.CurrentCell))
                waiting.Add(member);
            else if (member == enemy)
                return true;
        }

        WaitingOrder.Center = center;
        waiting.Sort(WaitingOrder);

        foreach (EnemyController member in waiting)
        {
            if (slots.Count == 0)
                return false;

            Vector3Int nearest = slots[0];
            foreach (Vector3Int cell in slots)
            {
                int ringOrder = Ring(center, cell).CompareTo(Ring(center, nearest));

                if (ringOrder < 0 || (ringOrder == 0 &&
                    WalkDistance(member.CurrentCell, cell) < WalkDistance(member.CurrentCell, nearest)))
                {
                    nearest = cell;
                }
            }

            slots.Remove(nearest);

            if (member == enemy)
            {
                slot = nearest;
                return true;
            }
        }

        return false;
    }

    private static readonly List<EnemyController> Sharers = new(8);
    private static readonly List<EnemyController> Waiting = new(8);
    private static readonly List<Vector3Int> Slots = new(48);
    private static readonly CenterDistanceComparer WaitingOrder = new();

    // center까지 걷는 거리(맨해튼)가 가까운 순서. 람다 대신 재사용 비교자를 써서 호출마다 할당하지 않는다.
    private sealed class CenterDistanceComparer : IComparer<EnemyController>
    {
        public Vector3Int Center;

        public int Compare(EnemyController a, EnemyController b)
        {
            return WalkDistance(a.CurrentCell, Center).CompareTo(WalkDistance(b.CurrentCell, Center));
        }
    }

    private List<Vector3Int> CollectSlots(EnemyController enemy, Vector3Int center, int needed)
    {
        List<Vector3Int> slots = Slots;
        slots.Clear();

        for (int ring = 1; ring <= MaxSlotRing && slots.Count < needed; ring++)
        {
            for (int x = -ring; x <= ring; x++)
            {
                for (int y = -ring; y <= ring; y++)
                {
                    if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) != ring)
                        continue;

                    Vector3Int cell = center + new Vector3Int(x, y, 0);
                    if (IsValidSlot(enemy, center, cell))
                        slots.Add(cell);
                }
            }
        }

        return slots;
    }

    // 벽 너머로 돌아가지 않도록 center에서 보이는 칸만 쓴다
    private bool IsValidSlot(EnemyController enemy, Vector3Int center, Vector3Int cell)
    {
        if (!DungeonCellRules.IsWalkable(cell, enemy.Floor, enemy.Walls) ||
            !GridVision.HasLineOfSight(center, cell, enemy.Walls))
            return false;

        if (enemy.Player != null && cell == enemy.Player.CurrentCell)
            return false;

        EnemyController occupant = EnemyController.GetEnemyAtCell(cell);
        return occupant == null || members.Contains(occupant);
    }

    private static int Ring(Vector3Int center, Vector3Int cell)
    {
        return Mathf.Max(Mathf.Abs(cell.x - center.x), Mathf.Abs(cell.y - center.y));
    }

    private static int WalkDistance(Vector3Int a, Vector3Int b)
    {
        return Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y);
    }

    private static bool IsAlive(EnemyController member)
    {
        return member != null && !member.IsDead;
    }
}
