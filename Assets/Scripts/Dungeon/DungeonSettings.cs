using UnityEngine;

// 생성기 에셋의 인스펙터에 묶음으로 표시되는 설정값들.

public enum DungeonDifficulty
{
    Easy,
    Medium,
    Hard
}

[System.Serializable]
public class PostProcessSettings
{
    [Tooltip("폭 1칸짜리 통로를 2칸으로 넓힌다")]
    public bool widenNarrowPassages;

    [Tooltip("한쪽만 이어진 막다른 길을 끝까지 메운다")]
    public bool removeDeadEnds = true;

    [Header("Pillars")]
    [Tooltip("방마다 기둥이 생길 확률")]
    [Range(0f, 1f)] public float pillarRoomChance = 0.4f;

    [Tooltip("기둥이 생기는 방에서 바닥 칸당 기둥 수. 예: 0.03 = 100칸짜리 방에 약 3개")]
    [Range(0.005f, 0.1f)] public float pillarDensity = 0.03f;

    [Tooltip("기둥마다 1칸 폭이 될 확률. 나머지는 2칸 폭")]
    [Range(0f, 1f)] public float singlePillarChance = 0.3f;

    [Tooltip("기둥의 최대 높이. 폭과 상관없이 기둥마다 2 ~ 이 값 사이에서 랜덤 (맨 아랫줄이 앞면)")]
    [Range(2, 3)] public int maxPillarHeight = 3;
}

[System.Serializable]
public class PopulationSettings
{
    [Min(0)] public int minEnemiesPerRoom = 1;
    [Min(0)] public int maxEnemiesPerRoom = 3;

    [Tooltip("시작 위치에서 이 거리(이동 칸 수) 안에는 적을 두지 않는다")]
    [Min(1)] public int safeRadius = 6;
}
