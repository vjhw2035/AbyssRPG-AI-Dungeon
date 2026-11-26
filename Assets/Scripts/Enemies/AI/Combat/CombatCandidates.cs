using System.Collections;
using System.Collections.Generic;

// 한 턴의 전투 후보 목록. 매 턴 Clear해서 재사용한다 (턴마다 새 리스트를 만들지 않음).
// 기본 후보는 한 턴에 하나만 들어간다. 먼저 넣은 규칙이 이긴다.
public class CombatCandidates : IReadOnlyList<CombatCandidate>
{
    private readonly List<CombatCandidate> items = new(8);

    public int Count => items.Count;
    public int Capacity => items.Capacity;
    public bool HasBasic { get; private set; }

    public CombatCandidate this[int index] => items[index];

    public void Clear()
    {
        items.Clear();
        HasBasic = false;
    }

    // 점수가 0 이하인 특수 후보는 넣지 않는다
    public void AddSpecial(ICombatOption owner, EnemyAction action, float score, string label)
    {
        if (score <= 0f)
            return;

        items.Add(new CombatCandidate(action, score, false, owner, label));
    }

    public void TryAddBasic(ICombatOption owner, EnemyAction action, string label)
    {
        if (HasBasic)
            return;

        items.Add(new CombatCandidate(action, 0f, true, owner, label));
        HasBasic = true;
    }

    public IEnumerator<CombatCandidate> GetEnumerator() => items.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
