using UnityEngine;

// 모든 생성 알고리즘의 베이스. 에셋으로 만들어 DungeonBuilder에서 교체/튜닝한다.
// 새 알고리즘은 상속 후 GetMapSize와 Build(레이아웃)만 구현. 난수는 반드시 전달된 rng만 사용해야 시드 재현이 된다.
public abstract class DungeonGenerator : ScriptableObject
{
    [SerializeField] private PostProcessSettings postProcess = new();
    [SerializeField] private PopulationSettings population = new();

    public DungeonMap Generate(int seed)
    {
        return Generate(seed, DungeonDifficulty.Medium);
    }

    public DungeonMap Generate(int seed, DungeonDifficulty difficulty)
    {
        Vector2Int size = GetMapSize(difficulty);
        DungeonMap map = new(size.x, size.y, seed);
        System.Random rng = new(seed);

        Build(map, rng, difficulty);                        // 1. 레이아웃: 바닥 파기 (+ 시작/보스 방을 직접 정할 수도 있음)
        DungeonPostProcessor.Apply(map, postProcess, rng);  // 2. 다듬기 + 기둥
        map.GenerateWalls();                                // 3. 바닥 외곽 벽
        DungeonPopulator.Populate(map, population, rng);    // 4. 방 역할, 시작 위치, 스폰 위치

        return map;
    }

    protected abstract Vector2Int GetMapSize(DungeonDifficulty difficulty);

    protected abstract void Build(DungeonMap map, System.Random rng, DungeonDifficulty difficulty);
}
