using System.Collections.Generic;
using UnityEngine;

// 적이 예고한 공격 칸을 월드에 붉게 표시한다. 플레이어 스킬 범위 표시(SkillRangeOverlay)와 같은 메시 방식이다.
// 적 프리팹에 붙인다. 칸은 EnemyMemory.TelegraphCells를 읽기만 하고, TelegraphVersion이 바뀔 때만 다시 그린다.
public class EnemyTelegraphView : MonoBehaviour
{
    [Tooltip("예고 칸을 읽을 EnemyController. 컴포넌트를 붙이면 같은 오브젝트의 EnemyController가 자동으로 들어간다")]
    [SerializeField] private EnemyController enemy;

    [Tooltip("칸을 그릴 재질 (Assets/Prefabs/Effects/Skills/SkillPreviewUnlit.mat)")]
    [SerializeField] private Material material;

    [Tooltip("예고 칸 색 (반투명 빨강)")]
    [SerializeField] private Color color = new Color(1f, 0.15f, 0.15f, 0.16f);

    [SerializeField] private string sortingLayerName = "World";
    [SerializeField] private int sortingOrder = 2;

    private readonly List<Vector3> vertices = new();
    private readonly List<int> triangles = new();
    private readonly List<Color> colors = new();
    private GameObject root;
    private Mesh mesh;
    private MeshRenderer visual;
    private int drawnVersion = -1;

    public Mesh Mesh => mesh;
    public MeshRenderer Visual => visual;
    public int RebuildCount { get; private set; }

    private void LateUpdate()
    {
        Refresh();
    }

    // 표시를 갱신한다. LateUpdate가 매 프레임 부르고, 메시는 칸이 바뀐 때만 다시 만든다.
    public void Refresh()
    {
        if (enemy == null)
            return;

        EnemyMemory memory = enemy.Memory;
        bool show = enemy.IsRevealed && !enemy.IsDead && !memory.TelegraphHidden &&
                    memory.TelegraphCells.Count > 0 && enemy.MovementGrid != null;

        if (!show)
        {
            if (visual != null)
                visual.enabled = false;
            return;
        }

        EnsureMesh();

        if (drawnVersion != memory.TelegraphVersion)
        {
            Rebuild(enemy.MovementGrid, memory);
            drawnVersion = memory.TelegraphVersion;
        }

        visual.enabled = true;
    }

    // 부모 없이 한 번 만든다. 월드 좌표라 적이 움직여도 칸은 그대로다.
    private void EnsureMesh()
    {
        if (root != null)
            return;

        root = new GameObject("Enemy Telegraph", typeof(MeshFilter), typeof(MeshRenderer));
        mesh = new Mesh { name = "Enemy telegraph tiles" };
        root.GetComponent<MeshFilter>().sharedMesh = mesh;
        visual = root.GetComponent<MeshRenderer>();
        visual.sharedMaterial = material;
        visual.sortingLayerName = sortingLayerName;
        visual.sortingOrder = sortingOrder;
    }

    private void Rebuild(Grid grid, EnemyMemory memory)
    {
        vertices.Clear();
        triangles.Clear();
        colors.Clear();

        for (int i = 0; i < memory.TelegraphCells.Count; i++)
            AddTile(grid, memory.TelegraphCells[i]);

        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        RebuildCount++;
    }

    // SkillRangeOverlay.AddTile과 같은 모양: 칸 중심에서 0.48칸 반경의 사각형
    private void AddTile(Grid grid, Vector3Int cell)
    {
        Vector3 center = grid.GetCellCenterWorld(cell);
        Vector3 right = grid.transform.TransformVector(Vector3.right * grid.cellSize.x * 0.48f);
        Vector3 up = grid.transform.TransformVector(Vector3.up * grid.cellSize.y * 0.48f);
        int first = vertices.Count;

        vertices.Add(center - right - up);
        vertices.Add(center - right + up);
        vertices.Add(center + right + up);
        vertices.Add(center + right - up);

        for (int i = 0; i < 4; i++)
            colors.Add(color);

        triangles.Add(first);
        triangles.Add(first + 1);
        triangles.Add(first + 2);
        triangles.Add(first);
        triangles.Add(first + 2);
        triangles.Add(first + 3);
    }

    private void OnDisable()
    {
        if (visual != null)
            visual.enabled = false;
    }

    private void OnDestroy()
    {
        if (root != null)
            Destroy(root);
        if (mesh != null)
            Destroy(mesh);
    }

    // Inspector에서 컴포넌트를 붙이는 순간 한 번 실행된다
    private void Reset()
    {
        enemy = GetComponent<EnemyController>();
    }
}
