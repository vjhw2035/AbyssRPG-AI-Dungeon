using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.Tilemaps;
using Object = UnityEngine.Object;

// 적이 자기 턴 도중 죽어도(트랩·독가스) 턴 코루틴이 끝나는지 (_ai_work/design_trap_death_hang.md 5절)
// IEnumerator를 손으로 돌리는 실행기로 확인한다: 중첩 IEnumerator는 스택으로 따라 들어가고, null·WaitForSeconds는 한 단계로 센다.
public class EnemyTurnDeathTests
{
    private const string ArcaneImpactPath = "Assets/Prefabs/Effects/Skills/ArcaneImpact.prefab";
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    private readonly List<Object> created = new();
    private Grid grid;
    private Tilemap floor;
    private Tilemap walls;
    private PlayerController player;

    [SetUp]
    public void SetUp()
    {
        DungeonCellRules.Rebuild(null, null);
        GameObject gridObject = Track(new GameObject("TestGrid"));
        grid = gridObject.AddComponent<Grid>();
        floor = CreateTilemap("Floor", gridObject.transform);
        walls = CreateTilemap("Walls", gridObject.transform);
        Tile tile = ScriptableObject.CreateInstance<Tile>();
        created.Add(tile);
        for (int x = 0; x < 9; x++)
            for (int y = 0; y < 7; y++)
                floor.SetTile(new Vector3Int(x, y, 0), tile);

        player = Track(new GameObject("TestPlayer")).AddComponent<PlayerController>();
        player.Initialize(grid, null, walls, floor);
        UnitStats playerStats = player.gameObject.AddComponent<UnitStats>();
        Fill(playerStats);
    }

    [TearDown]
    public void TearDown()
    {
        EnemyController.AllEnemies.Clear();
        foreach (Object obj in created)
            if (obj != null) Object.DestroyImmediate(obj);
        created.Clear();
        foreach (GameObject leftover in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (leftover.name == "EnemyArrow" || leftover.name.StartsWith("ArcaneImpact")) Object.DestroyImmediate(leftover);
    }

    private GameObject Track(GameObject go) { created.Add(go); return go; }

    private static Tilemap CreateTilemap(string name, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        return go.AddComponent<Tilemap>();
    }

    // EditMode에서는 Awake가 불리지 않으므로 직접 불러 HP를 채운다
    private static void Fill(UnitStats stats)
    {
        typeof(UnitStats).GetMethod("Awake", Private).Invoke(stats, null);
    }

    private EnemyController CreateEnemy(Vector3Int cell, Vector3Int playerCell)
    {
        GameObject go = Track(new GameObject("TestEnemy"));
        Fill(go.AddComponent<UnitStats>());
        EnemyController enemy = go.AddComponent<EnemyController>();
        enemy.Initialize(grid, walls, floor, player);
        typeof(EnemyController).GetField("unitStats", Private).SetValue(enemy, go.GetComponent<UnitStats>());
        enemy.PlaceAtCell(cell);
        enemy.SetAlertState(EnemyAlertState.Hostile);
        player.PlaceAtCell(playerCell);
        EnemyController.AllEnemies.Add(enemy);
        return enemy;
    }

    private static IEnumerator Call(EnemyController enemy, string method, params object[] args)
    {
        foreach (MethodInfo info in typeof(EnemyController).GetMethods(Private))
            if (info.Name == method && info.GetParameters().Length == args.Length)
                return (IEnumerator)info.Invoke(enemy, args);
        throw new MissingMethodException(method);
    }

    // 실행기: 끝날 때까지 돌리고 센 단계 수를 돌려준다. onStep(단계)는 각 단계가 나온 직후 불린다
    private static int Run(IEnumerator routine, int maxSteps, Action<int> onStep = null)
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(routine);
        int steps = 0;
        while (stack.Count > 0)
        {
            IEnumerator top = stack.Peek();
            if (!top.MoveNext())
            {
                stack.Pop();
                continue;
            }
            if (top.Current is IEnumerator nested)
            {
                stack.Push(nested);
                continue;
            }
            Assert.IsFalse(top.Current is Coroutine, "a Coroutine handle means an inner coroutine owned by the enemy");
            steps++;
            if (steps > maxSteps) Assert.Fail($"did not finish within {maxSteps} steps");
            onStep?.Invoke(steps);
        }
        return steps;
    }

    // 1. 이동 중 사망(파괴): 이동 첫 프레임 뒤 파괴 → 5단계 안에 끝나고 예외 없음
    [Test]
    public void DiesWhileMoving_TurnEnds()
    {
        EnemyController enemy = CreateEnemy(new Vector3Int(1, 3, 0), new Vector3Int(6, 3, 0));
        Vector3Int start = enemy.CurrentCell;
        int killedAt = -1;
        int steps = Run(enemy.TakeTurn(), 60, step =>
        {
            if (step != 1) return;
            Assert.AreNotEqual(start, enemy.CurrentCell, "the turn is a move (chase)");
            Object.DestroyImmediate(enemy.gameObject);   // UnitStats.Die → Destroy 와 같은 결과
            killedAt = step;
        });
        Assert.AreEqual(1, killedAt, "killed during the move (first frame of TryMove)");
        Assert.LessOrEqual(steps - killedAt, 5, "ends within 5 steps after death");
    }

    // 2. 공격 대기 중 사망(같은 프레임, 아직 파괴 전): 끝나고 플레이어 피해 없음
    [Test]
    public void DiesWhileAttackWindsUp_NoDamage()
    {
        EnemyController enemy = CreateEnemy(new Vector3Int(3, 3, 0), new Vector3Int(4, 3, 0));
        UnitStats playerStats = player.GetComponent<UnitStats>();
        int before = playerStats.CurrentHealth;
        UnitStats enemyStats = enemy.GetComponent<UnitStats>();

        LogAssert.Expect(LogType.Error, new Regex("Destroy may not be called"));   // 편집 모드에서 Die의 Destroy
        int steps = Run(Call(enemy, "AttackPlayer", 1, 1f, null, null), 10, step =>
        {
            if (step == 1) enemyStats.ApplyCalculatedDamage(enemyStats.MaxHealth);   // attackImpactDelay 대기 중
        });
        Assert.IsTrue(enemy.IsDead);
        Assert.AreEqual(1, steps, "ends right after the impact wait");
        Assert.AreEqual(before, playerStats.CurrentHealth, "dead enemy deals no damage");
    }

    // 3. 화살 비행 중 사망: 끝나고, 화살 선이 남지 않고, 피해 없음
    [Test]
    public void DiesWhileArrowFlies_ArrowRemovedNoDamage()
    {
        EnemyController enemy = CreateEnemy(new Vector3Int(1, 3, 0), new Vector3Int(4, 3, 0));
        enemy.ConfigureCombatStyle(EnemyCombatStyle.Ranged);
        UnitStats playerStats = player.GetComponent<UnitStats>();
        int before = playerStats.CurrentHealth;
        bool sawArrow = false;

        Run(Call(enemy, "ShootPlayer"), 20, step =>
        {
            if (step != 1) return;
            sawArrow = GameObject.Find("EnemyArrow") != null;
            Object.DestroyImmediate(enemy.gameObject);
        });
        Assert.IsTrue(sawArrow, "the arrow was flying");
        Assert.IsNull(GameObject.Find("EnemyArrow"), "arrow line removed");
        Assert.AreEqual(before, playerStats.CurrentHealth, "no damage");
    }

    // 4. 돌진 중간 칸에서 사망: 끝나고 예외 없음
    [Test]
    public void DiesMidCharge_TurnEnds()
    {
        EnemyController enemy = CreateEnemy(new Vector3Int(0, 3, 0), new Vector3Int(8, 5, 0));
        int killedAt = -1;
        int steps = Run(Call(enemy, "ChargeTo", new Vector3Int(6, 3, 0), 0, 1f), 200, step =>
        {
            if (step != 1) return;
            Object.DestroyImmediate(enemy.gameObject);   // 첫 칸으로 달리는 도중
            killedAt = step;
        });
        Assert.GreaterOrEqual(killedAt, 0, "killed during the charge");
        Assert.LessOrEqual(steps - killedAt, 2, "ends right after death");
    }

    // 5. 불덩이가 날아가는 중 Gob5 파괴: 콜백을 불러도 예외 없음, 착지 이펙트 생성. 대기 루프도 끝난다
    [Test]
    public void CasterDestroyedWhileMissileFlies_CallbackSafe()
    {
        EnemyController gob5 = CreateEnemy(new Vector3Int(1, 3, 0), new Vector3Int(5, 3, 0));
        Vector3 landing = new Vector3(5.5f, 3.5f, 0f);
        typeof(EnemyController).GetField("spellMissileInFlight", Private).SetValue(gob5, true);
        typeof(EnemyController).GetField("pendingImpactEffect", Private)
            .SetValue(gob5, AssetDatabase.LoadAssetAtPath<GameObject>(ArcaneImpactPath));
        typeof(EnemyController).GetField("pendingImpactPoint", Private).SetValue(gob5, landing);
        IEnumerator wait = Call(gob5, "WaitForSpellMissile");
        MethodInfo landed = typeof(EnemyController).GetMethod("OnSpellMissileLanded", Private);

        Object.DestroyImmediate(gob5.gameObject);
        Assert.LessOrEqual(Run(wait, 3), 1, "wait loop ends once the caster is gone");
        Assert.DoesNotThrow(() => landed.Invoke(gob5, null));
        Assert.IsFalse(gob5.IsSpellMissileInFlight);
        SkillEffectView impact = Object.FindFirstObjectByType<SkillEffectView>();
        Assert.IsNotNull(impact, "landing effect still spawns");
        Assert.AreEqual(landing, impact.transform.position);
    }

    // 6(일부). 살아 있으면 돌진 공격의 HitEffect가 피해 순간에 1번, 피해도 들어간다
    [Test]
    public void AliveChargeHit_EffectAtImpactAndDamage()
    {
        EnemyController gob4 = CreateEnemy(new Vector3Int(3, 3, 0), new Vector3Int(4, 3, 0));
        ChargeSettings settings = gob4.gameObject.AddComponent<ChargeSettings>();
        var so = new SerializedObject(settings);
        so.FindProperty("hitEffect").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(ArcaneImpactPath);
        so.ApplyModifiedPropertiesWithoutUndo();
        UnitStats playerStats = player.GetComponent<UnitStats>();
        int before = playerStats.CurrentHealth;

        int effectsAtImpactWait = -1;
        int steps = Run(Call(gob4, "ChargeTo", new Vector3Int(3, 3, 0), 1, 1f), 10, step =>
        {
            if (step == 1) effectsAtImpactWait = Object.FindObjectsByType<SkillEffectView>(FindObjectsSortMode.None).Length;
        });
        Assert.AreEqual(0, effectsAtImpactWait, "no effect before the impact delay");
        Assert.AreEqual(1, Object.FindObjectsByType<SkillEffectView>(FindObjectsSortMode.None).Length, "one effect at impact");
        Assert.Less(playerStats.CurrentHealth, before, "damage dealt");
        Assert.AreEqual(2, steps, "impact wait + recovery wait");
    }

    // 7. 코드 검사: 적이 주인인 안쪽 코루틴을 기다리는 곳이 남아 있지 않다
    [Test]
    public void EnemyController_HasNoNestedStartCoroutineWait()
    {
        string code = File.ReadAllText("Assets/Scripts/Enemies/EnemyController.cs");
        Assert.IsFalse(code.Contains("yield return StartCoroutine("), "yield return StartCoroutine( remains");
        Assert.IsFalse(Regex.IsMatch(code, @"Coroutine\s+\w+\s*=\s*StartCoroutine\("), "Coroutine handle remains");
    }
}
