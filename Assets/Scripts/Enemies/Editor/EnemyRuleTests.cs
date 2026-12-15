using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.TestTools;
using Unity.Profiling;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// 몬스터 전용 규칙(Guard, DualStrike) EditMode 테스트.
// 7x7 바닥 위에 플레이어와 적을 놓고, 설정 컴포넌트의 확률을 0 또는 1로 고정해서 판단을 검사한다.
public class EnemyRuleTests
{
    private const string ShieldPath = "Assets/GameData/Equipment/Enemy/GoblinGuardShield.asset";
    private const string HidePath = "Assets/GameData/Equipment/Enemy/GoblinHide.asset";
    private const string Gob3RuleSetPath = "Assets/Data/Enemies/RuleSets/Gob3RuleSet.asset";
    private const string DualRuleSetPath = "Assets/Data/Enemies/RuleSets/SkeletonDualRuleSet.asset";
    private const string Gob3PrefabPath = "Assets/Prefabs/Enemies/Goblins/Gob3.prefab";
    private const string DualPrefabPath = "Assets/Prefabs/Enemies/Skeletons/SkeletonDual.prefab";

    private static readonly Vector3Int Center = new(3, 3, 0);

    private readonly List<Object> created = new();
    private Grid grid;
    private Tilemap floor;
    private Tilemap walls;
    private Tile tile;
    private PlayerController player;

    [SetUp]
    public void SetUp()
    {
        DungeonCellRules.Rebuild(null, null);

        GameObject gridObject = Track(new GameObject("TestGrid"));
        grid = gridObject.AddComponent<Grid>();
        floor = CreateTilemap("Floor", gridObject.transform);
        walls = CreateTilemap("Walls", gridObject.transform);

        tile = ScriptableObject.CreateInstance<Tile>();
        created.Add(tile);

        for (int x = 0; x < 7; x++)
            for (int y = 0; y < 7; y++)
                floor.SetTile(new Vector3Int(x, y, 0), tile);

        player = Track(new GameObject("TestPlayer")).AddComponent<PlayerController>();
        player.Initialize(grid, null, walls, floor);
    }

    [TearDown]
    public void TearDown()
    {
        EnemyController.AllEnemies.Clear();

        foreach (Object obj in created)
        {
            if (obj != null)
                Object.DestroyImmediate(obj);
        }

        created.Clear();
    }

    // ── 준비 도우미 ─────────────────────────────────────────

    private GameObject Track(GameObject go)
    {
        created.Add(go);
        return go;
    }

    private Tilemap CreateTilemap(string name, Transform parent)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent);
        return go.AddComponent<Tilemap>();
    }

    private EnemyController CreateEnemy(Vector3Int cell, Vector3Int playerCell)
    {
        GameObject go = Track(new GameObject("TestEnemy"));
        go.AddComponent<UnitStats>();
        EnemyController enemy = go.AddComponent<EnemyController>();
        enemy.Initialize(grid, walls, floor, player);
        enemy.PlaceAtCell(cell);
        enemy.SetAlertState(EnemyAlertState.Hostile);
        player.PlaceAtCell(playerCell);
        return enemy;
    }

    private EnemyController CreateGuardEnemy(Vector3Int playerCell, float guardChance)
    {
        EnemyController enemy = CreateEnemy(Center, playerCell);

        GuardSettings settings = enemy.gameObject.AddComponent<GuardSettings>();
        SetFloat(settings, "guardChance", guardChance);
        SetObject(settings, "guardShield", AssetDatabase.LoadAssetAtPath<EquipmentItemData>(ShieldPath));

        EquipmentManager equipment = enemy.gameObject.AddComponent<EquipmentManager>();
        equipment.Equip(AssetDatabase.LoadAssetAtPath<EquipmentItemData>(HidePath), EquipmentSlot.Body);
        return enemy;
    }

    private EnemyController CreateDualEnemy(Vector3Int playerCell, float moveChance)
    {
        EnemyController enemy = CreateEnemy(Center, playerCell);
        DualStrikeSettings settings = enemy.gameObject.AddComponent<DualStrikeSettings>();
        SetFloat(settings, "moveToCrossChance", moveChance);
        return enemy;
    }

    private static void SetFloat(Object target, string field, float value)
    {
        SerializedObject so = new SerializedObject(target);
        so.FindProperty(field).floatValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetObject(Object target, string field, Object value)
    {
        SerializedObject so = new SerializedObject(target);
        so.FindProperty(field).objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static bool Decide(IEnemyRule rule, EnemyController enemy, out EnemyAction action)
    {
        return rule.TryDecide(new EnemyContext(enemy, isVisible: true), out action);
    }

    // ── 1~6. Guard ─────────────────────────────────────────

    [Test]
    public void Guard_AdjacentHostileChanceOne_ChoosesGuard()
    {
        EnemyController enemy = CreateGuardEnemy(Center + Vector3Int.right, 1f);

        Assert.IsTrue(Decide(new GuardRule(), enemy, out EnemyAction action));
        Assert.AreEqual(EnemyActionType.Guard, action.Type);
    }

    [Test]
    public void Guard_NotChosen_WhenConditionsFail()
    {
        GuardRule rule = new GuardRule();

        EnemyController zeroChance = CreateGuardEnemy(Center + Vector3Int.right, 0f);
        Assert.IsFalse(Decide(rule, zeroChance, out _), "guardChance=0");

        EnemyController cooldown = CreateGuardEnemy(Center + Vector3Int.right, 1f);
        cooldown.Memory.GuardCooldownRemaining = 1;
        Assert.IsFalse(Decide(rule, cooldown, out _), "cooldown > 0");

        EnemyController guarding = CreateGuardEnemy(Center + Vector3Int.right, 1f);
        guarding.Memory.IsGuarding = true;
        Assert.IsFalse(Decide(rule, guarding, out _), "IsGuarding");

        EnemyController far = CreateGuardEnemy(Center + new Vector3Int(2, 0, 0), 1f);
        Assert.IsFalse(Decide(rule, far, out _), "not adjacent");

        EnemyController noSettings = CreateEnemy(Center, Center + Vector3Int.right);
        Assert.IsFalse(Decide(rule, noSettings, out _), "no GuardSettings");

        EnemyController notHostile = CreateGuardEnemy(Center + Vector3Int.right, 1f);
        notHostile.SetAlertState(EnemyAlertState.Unaware);
        Assert.IsFalse(Decide(rule, notHostile, out _), "not hostile");
    }

    [Test]
    public void Guard_BeginAndEnd_EquipsAndRemovesShield()
    {
        EnemyController enemy = CreateGuardEnemy(Center + Vector3Int.right, 1f);
        EquipmentManager equipment = enemy.GetComponent<EquipmentManager>();
        EquipmentItemData shield = AssetDatabase.LoadAssetAtPath<EquipmentItemData>(ShieldPath);

        enemy.BeginGuard();
        Assert.IsTrue(enemy.Memory.IsGuarding);
        Assert.AreEqual(shield, equipment.OffHand);
        Assert.IsTrue(equipment.CanBlock());
        Assert.IsTrue(equipment.HasShield());

        enemy.EndGuard();
        Assert.IsFalse(enemy.Memory.IsGuarding);
        Assert.IsNull(equipment.OffHand);
        Assert.AreEqual(enemy.GetComponent<GuardSettings>().GuardCooldownTurns, enemy.Memory.GuardCooldownRemaining);
    }

    [Test]
    public void Guard_WhileGuarding_EveryHitIsBlocked()
    {
        EnemyController enemy = CreateGuardEnemy(Center + Vector3Int.right, 1f);
        UnitStats attacker = Track(new GameObject("TestAttacker")).AddComponent<UnitStats>();
        UnitStats defender = enemy.GetComponent<UnitStats>();

        enemy.BeginGuard();

        int hits = 0;
        for (int i = 0; i < 200; i++)
        {
            CombatResult result = CombatSystem.ResolveAttack(attacker, defender);
            if (!result.hit)
                continue;

            hits++;
            Assert.IsTrue(result.blocked, $"hit #{hits} was not blocked");
        }

        Assert.Greater(hits, 0);
    }

    [Test]
    public void Guard_Gob3Prefab_NormalArmorMatchesDefense()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Gob3PrefabPath);
        EquipmentManager equipment = prefab.GetComponent<EquipmentManager>();
        UnitStats stats = prefab.GetComponent<UnitStats>();

        Assert.IsNotNull(equipment);
        Assert.IsNull(equipment.OffHand);
        Assert.AreEqual(stats.Defense, equipment.GetTotalArmor(), 0.001f);
    }

    [Test]
    public void Guard_BeginTurn_ReducesCooldownByOne()
    {
        // 플레이어를 멀리 두어 인식 변화 없이 쿨다운만 확인한다
        EnemyController enemy = CreateGuardEnemy(new Vector3Int(40, 40, 0), 1f);
        enemy.SetAlertState(EnemyAlertState.Unaware);
        enemy.Memory.GuardCooldownRemaining = 2;

        EnemyPerception.BeginTurn(enemy);

        Assert.AreEqual(1, enemy.Memory.GuardCooldownRemaining);
    }

    // ── 7~10. DualStrike ───────────────────────────────────

    [Test]
    public void DualStrike_Cross_HitsTwiceAtSeventyPercent()
    {
        foreach (Vector3Int direction in EnemyController.CardinalDirections)
        {
            EnemyController enemy = CreateDualEnemy(Center + direction, 1f);

            Assert.IsTrue(Decide(new DualStrikeRule(), enemy, out EnemyAction action), $"{direction}");
            Assert.AreEqual(EnemyActionType.MeleeAttack, action.Type, $"{direction}");
            Assert.AreEqual(2, action.HitCount, $"{direction}");
            Assert.AreEqual(0.7f, action.DamageScale, 0.0001f, $"{direction}");

            Object.DestroyImmediate(enemy.gameObject);
        }
    }

    [Test]
    public void DualStrike_DiagonalMoveChanceZero_HitsOnce()
    {
        EnemyController enemy = CreateDualEnemy(Center + new Vector3Int(1, 1, 0), 0f);

        Assert.IsTrue(Decide(new DualStrikeRule(), enemy, out EnemyAction action));
        Assert.AreEqual(EnemyActionType.MeleeAttack, action.Type);
        Assert.AreEqual(1, action.HitCount);
        Assert.AreEqual(0.7f, action.DamageScale, 0.0001f);
    }

    [Test]
    public void DualStrike_DiagonalMoveChanceOne_MovesToCrossCell()
    {
        Vector3Int playerCell = Center + new Vector3Int(1, -1, 0);
        EnemyController enemy = CreateDualEnemy(playerCell, 1f);

        Assert.IsTrue(Decide(new DualStrikeRule(), enemy, out EnemyAction action));
        Assert.AreEqual(EnemyActionType.Move, action.Type);

        Vector3Int target = action.TargetCell;
        Assert.IsTrue(target == Center + new Vector3Int(1, 0, 0) || target == Center + new Vector3Int(0, -1, 0),
            $"unexpected target {target}");

        Vector3Int toPlayer = playerCell - target;
        Assert.AreEqual(1, Mathf.Abs(toPlayer.x) + Mathf.Abs(toPlayer.y), "target must be cardinal to player");
    }

    [Test]
    public void DualStrike_DiagonalCrossCellsBlocked_HitsOnce()
    {
        Vector3Int playerCell = Center + new Vector3Int(1, 1, 0);
        EnemyController enemy = CreateDualEnemy(playerCell, 1f);

        // 한 칸은 벽, 한 칸은 다른 적
        walls.SetTile(Center + new Vector3Int(1, 0, 0), tile);
        EnemyController blocker = CreateEnemy(Center + new Vector3Int(0, 1, 0), playerCell);
        EnemyController.AllEnemies.Add(blocker);
        EnemyController.AllEnemies.Add(enemy);

        Assert.IsTrue(Decide(new DualStrikeRule(), enemy, out EnemyAction action));
        Assert.AreEqual(EnemyActionType.MeleeAttack, action.Type);
        Assert.AreEqual(1, action.HitCount);
    }

    // ── 11~12. 기존 동작과 에셋 ────────────────────────────

    [Test]
    public void ExistingBehaviour_Unchanged()
    {
        EnemyAction melee = EnemyAction.MeleeAttack();
        Assert.AreEqual(1, melee.HitCount);
        Assert.AreEqual(1f, melee.DamageScale);

        Assert.AreEqual(10, (int)EnemyRuleId.Guard);
        Assert.AreEqual(11, (int)EnemyRuleId.DualStrike);
        Assert.AreEqual(9, (int)EnemyRuleId.Surround);

        CollectionAssert.AreEqual(new[]
        {
            EnemyRuleId.Search, EnemyRuleId.Investigate, EnemyRuleId.Patrol, EnemyRuleId.HoldWhenHidden,
            EnemyRuleId.MeleeAttack, EnemyRuleId.Surround, EnemyRuleId.Chase
        }, EnemyRules.DefaultMelee);

        CollectionAssert.AreEqual(new[]
        {
            EnemyRuleId.Search, EnemyRuleId.Investigate, EnemyRuleId.Patrol, EnemyRuleId.HoldWhenHidden,
            EnemyRuleId.Retreat, EnemyRuleId.Shoot, EnemyRuleId.Reposition, EnemyRuleId.Chase
        }, EnemyRules.DefaultRanged);

        // 설정 컴포넌트가 없는 일반 근접 적은 기본 규칙에서 1회 100% 공격을 고른다
        EnemyController enemy = CreateEnemy(Center, Center + Vector3Int.up);
        EnemyAction decided = EnemyRules.CreateBrain(null, EnemyCombatStyle.Melee)
            .Decide(new EnemyContext(enemy, isVisible: true));
        Assert.AreEqual(EnemyActionType.MeleeAttack, decided.Type);
        Assert.AreEqual(1, decided.HitCount);
        Assert.AreEqual(1f, decided.DamageScale);
    }

    [Test]
    public void RuleSetAssets_OrderAndPrefabReferences()
    {
        EnemyRuleSet gobRules = AssetDatabase.LoadAssetAtPath<EnemyRuleSet>(Gob3RuleSetPath);
        EnemyRuleSet dualRules = AssetDatabase.LoadAssetAtPath<EnemyRuleSet>(DualRuleSetPath);
        Assert.IsNotNull(gobRules);
        Assert.IsNotNull(dualRules);

        CollectionAssert.AreEqual(new[]
        {
            EnemyRuleId.Search, EnemyRuleId.Investigate, EnemyRuleId.Patrol, EnemyRuleId.HoldWhenHidden,
            EnemyRuleId.Guard, EnemyRuleId.MeleeAttack, EnemyRuleId.Surround, EnemyRuleId.Chase
        }, gobRules.Rules);

        CollectionAssert.AreEqual(new[]
        {
            EnemyRuleId.Search, EnemyRuleId.Investigate, EnemyRuleId.Patrol, EnemyRuleId.HoldWhenHidden,
            EnemyRuleId.DualStrike, EnemyRuleId.MeleeAttack, EnemyRuleId.Surround, EnemyRuleId.Chase
        }, dualRules.Rules);

        GameObject gob3 = AssetDatabase.LoadAssetAtPath<GameObject>(Gob3PrefabPath);
        Assert.AreEqual(gobRules, RuleSetOf(gob3));
        GuardSettings guard = gob3.GetComponent<GuardSettings>();
        Assert.IsNotNull(guard);
        Assert.AreEqual(AssetDatabase.LoadAssetAtPath<EquipmentItemData>(ShieldPath), guard.GuardShield);
        Assert.AreEqual(AssetDatabase.LoadAssetAtPath<EquipmentItemData>(HidePath),
            gob3.GetComponent<EquipmentManager>().Body);

        GameObject dual = AssetDatabase.LoadAssetAtPath<GameObject>(DualPrefabPath);
        Assert.AreEqual(dualRules, RuleSetOf(dual));
        Assert.IsNotNull(dual.GetComponent<DualStrikeSettings>());
    }

    private static Object RuleSetOf(GameObject prefab)
    {
        SerializedObject so = new SerializedObject(prefab.GetComponent<EnemyController>());
        return so.FindProperty("ruleSet").objectReferenceValue;
    }

    // ══ 전투 점수제 (CombatChoiceRule) ═════════════════════

    private const int Trials = 2000;
    private const float Tolerance = 0.03f;

    private EnemyController CreateRangedEnemy(Vector3Int cell, Vector3Int playerCell)
    {
        EnemyController enemy = CreateEnemy(cell, playerCell);
        enemy.ConfigureCombatStyle(EnemyCombatStyle.Ranged);
        return enemy;
    }

    private static CombatCandidates Candidates(params float[] specialScores)
    {
        CombatCandidates candidates = new CombatCandidates();
        foreach (float score in specialScores)
            candidates.AddSpecial(null, EnemyAction.Guard(), score, "Special");
        return candidates;
    }

    private static EnemyAction DecideWith(EnemyBrain brain, EnemyController enemy)
    {
        return brain.Decide(new EnemyContext(enemy, isVisible: true));
    }

    private static string[] RuleNames(EnemyBrain brain)
    {
        FieldInfo field = typeof(EnemyBrain).GetField("rules", BindingFlags.NonPublic | BindingFlags.Instance);
        IReadOnlyList<IEnemyRule> rules = (IReadOnlyList<IEnemyRule>)field.GetValue(brain);
        string[] names = new string[rules.Count];
        for (int i = 0; i < rules.Count; i++)
            names[i] = rules[i].GetType().Name;
        return names;
    }

    private static string[] OptionNames(EnemyBrain brain)
    {
        FieldInfo field = typeof(EnemyBrain).GetField("rules", BindingFlags.NonPublic | BindingFlags.Instance);
        foreach (IEnemyRule rule in (IReadOnlyList<IEnemyRule>)field.GetValue(brain))
        {
            if (rule is CombatChoiceRule choice)
            {
                string[] names = new string[choice.Options.Count];
                for (int i = 0; i < names.Length; i++)
                    names[i] = choice.Options[i].GetType().Name;
                return names;
            }
        }
        return new string[0];
    }

    // 후보 규칙이 불렸는지 세는 가짜 규칙
    private class SpyOption : ICombatOption
    {
        public int Calls;
        public bool TryDecide(in EnemyContext context, out EnemyAction action) =>
            CombatChoiceRule.DecideSingle(this, context, out action);
        public void AddCandidates(in EnemyContext context, CombatCandidates candidates) => Calls++;
        public void OnChosen(in EnemyContext context, in CombatCandidate chosen) { }
    }

    // 1. 경계: 특수 0.3 + 기본 0.7 → 기존 Random.value < 0.3 판정과 같다
    [Test]
    public void Combat_Pick_BoundaryMatchesOldChanceCheck()
    {
        CombatCandidates candidates = Candidates(0.3f);
        candidates.TryAddBasic(null, EnemyAction.MeleeAttack(), "Attack");

        foreach (float roll in new[] { 0f, 0.29f, 0.30f, 0.31f, 0.99f })
        {
            int expected = roll < 0.3f ? 0 : 1;
            Assert.AreEqual(expected, CombatChoiceRule.Pick(candidates, false, 0f, roll), $"roll {roll}");
        }
    }

    // 2. 기본 후보가 없으면 남은 몫은 넘김(-1)
    [Test]
    public void Combat_Pick_PassWhenNoBasic()
    {
        CombatCandidates candidates = Candidates(0.35f);
        float rest = CombatChoiceRule.RestWeight(candidates);

        Assert.AreEqual(0.65f, rest, 0.0001f);
        Assert.AreEqual(0, CombatChoiceRule.Pick(candidates, true, rest, 0.34f));
        Assert.AreEqual(-1, CombatChoiceRule.Pick(candidates, true, rest, 0.35f));
    }

    // 3. 선택지가 하나면 roll과 상관없이 그것을 고른다
    [Test]
    public void Combat_Pick_SingleChoiceIgnoresRoll()
    {
        CombatCandidates basicOnly = new CombatCandidates();
        basicOnly.TryAddBasic(null, EnemyAction.MeleeAttack(), "Attack");

        CombatCandidates specialOnly = Candidates(1f);
        CombatCandidates empty = new CombatCandidates();

        foreach (float roll in new[] { 0f, 0.5f, 0.999f, 1f })
        {
            Assert.AreEqual(0, CombatChoiceRule.Pick(basicOnly, false, 0f, roll), $"basic, roll {roll}");
            Assert.AreEqual(0, CombatChoiceRule.Pick(specialOnly, true, 0f, roll), $"special, roll {roll}");
            Assert.AreEqual(-1, CombatChoiceRule.Pick(empty, true, 1f, roll), $"pass, roll {roll}");
        }

        Assert.AreEqual(1, CombatChoiceRule.CountChoices(basicOnly, false, 0f));
        Assert.AreEqual(1, CombatChoiceRule.CountChoices(specialOnly, true, 0f));
        Assert.AreEqual(1, CombatChoiceRule.CountChoices(empty, true, 1f));
    }

    // 4. 특수 합이 1보다 크면 기본 몫은 0이고 특수끼리 비율로 나뉜다
    [Test]
    public void Combat_Pick_SpecialSumOverOne()
    {
        CombatCandidates candidates = Candidates(0.8f, 0.8f);
        candidates.TryAddBasic(null, EnemyAction.MeleeAttack(), "Attack");

        Assert.AreEqual(0f, CombatChoiceRule.RestWeight(candidates));
        Assert.AreEqual(2, CombatChoiceRule.CountChoices(candidates, false, 0f));
        Assert.AreEqual(0, CombatChoiceRule.Pick(candidates, false, 0f, 0.49f));
        Assert.AreEqual(1, CombatChoiceRule.Pick(candidates, false, 0f, 0.5f));
        Assert.AreEqual(1, CombatChoiceRule.Pick(candidates, false, 0f, 1f));
    }

    // 5. 두뇌 안에서 전투 후보 규칙이 첫 자리에 CombatChoice 하나로 묶인다
    [Test]
    public void Combat_Brain_GroupsCombatOptions()
    {
        EnemyBrain gob3 = EnemyRules.CreateBrain(AssetDatabase.LoadAssetAtPath<EnemyRuleSet>(Gob3RuleSetPath),
            EnemyCombatStyle.Melee);
        CollectionAssert.AreEqual(new[]
        {
            "SearchRule", "InvestigateRule", "PatrolRule", "HoldWhenHiddenRule",
            "CombatChoiceRule", "SurroundRule", "ChaseRule"
        }, RuleNames(gob3));
        CollectionAssert.AreEqual(new[] { "GuardRule", "MeleeAttackRule" }, OptionNames(gob3));

        EnemyBrain dual = EnemyRules.CreateBrain(AssetDatabase.LoadAssetAtPath<EnemyRuleSet>(DualRuleSetPath),
            EnemyCombatStyle.Melee);
        CollectionAssert.AreEqual(new[] { "DualStrikeRule", "MeleeAttackRule" }, OptionNames(dual));

        EnemyBrain melee = EnemyRules.CreateBrain(null, EnemyCombatStyle.Melee);
        CollectionAssert.AreEqual(new[]
        {
            "SearchRule", "InvestigateRule", "PatrolRule", "HoldWhenHiddenRule",
            "CombatChoiceRule", "SurroundRule", "ChaseRule"
        }, RuleNames(melee));
        CollectionAssert.AreEqual(new[] { "MeleeAttackRule" }, OptionNames(melee));

        EnemyBrain ranged = EnemyRules.CreateBrain(null, EnemyCombatStyle.Ranged);
        CollectionAssert.AreEqual(new[]
        {
            "SearchRule", "InvestigateRule", "PatrolRule", "HoldWhenHiddenRule",
            "CombatChoiceRule", "ChaseRule"
        }, RuleNames(ranged));
        CollectionAssert.AreEqual(new[] { "RetreatRule", "ShootRule", "RepositionRule" }, OptionNames(ranged));
    }

    // 6. Gob3 분포: 방어 0.3 ± 0.03
    [Test]
    public void Combat_Gob3_GuardRatio()
    {
        EnemyController enemy = CreateGuardEnemy(Center + Vector3Int.right, 0.3f);
        EnemyBrain brain = EnemyRules.CreateBrain(AssetDatabase.LoadAssetAtPath<EnemyRuleSet>(Gob3RuleSetPath),
            EnemyCombatStyle.Melee);

        Random.InitState(1234);
        int guards = 0;

        for (int i = 0; i < Trials; i++)
        {
            enemy.Memory.IsGuarding = false;
            enemy.Memory.GuardCooldownRemaining = 0;

            EnemyAction action = DecideWith(brain, enemy);
            if (action.Type == EnemyActionType.Guard)
                guards++;
            else
                Assert.AreEqual(EnemyActionType.MeleeAttack, action.Type);
        }

        Assert.AreEqual(0.3f, guards / (float)Trials, Tolerance);
    }

    // 7. Dual 대각 분포: 이동 0.3 (두 칸 각 0.15), 나머지 1회 공격
    [Test]
    public void Combat_DualDiagonal_MoveRatio()
    {
        EnemyController enemy = CreateDualEnemy(Center + new Vector3Int(1, 1, 0), 0.3f);
        EnemyBrain brain = EnemyRules.CreateBrain(AssetDatabase.LoadAssetAtPath<EnemyRuleSet>(DualRuleSetPath),
            EnemyCombatStyle.Melee);
        Vector3Int horizontal = Center + new Vector3Int(1, 0, 0);
        Vector3Int vertical = Center + new Vector3Int(0, 1, 0);

        Random.InitState(1234);
        int toHorizontal = 0;
        int toVertical = 0;

        for (int i = 0; i < Trials; i++)
        {
            EnemyAction action = DecideWith(brain, enemy);

            if (action.Type == EnemyActionType.Move && action.TargetCell == horizontal)
                toHorizontal++;
            else if (action.Type == EnemyActionType.Move && action.TargetCell == vertical)
                toVertical++;
            else
            {
                Assert.AreEqual(EnemyActionType.MeleeAttack, action.Type);
                Assert.AreEqual(1, action.HitCount);
            }
        }

        Assert.AreEqual(0.3f, (toHorizontal + toVertical) / (float)Trials, Tolerance);
        Assert.AreEqual(0.15f, toHorizontal / (float)Trials, Tolerance);
        Assert.AreEqual(0.15f, toVertical / (float)Trials, Tolerance);
    }

    // 8. Dual 십자 / 대각 막힘: 난수를 쓰지 않는다
    [Test]
    public void Combat_DualCrossAndBlocked_NoRandom()
    {
        EnemyBrain brain = EnemyRules.CreateBrain(AssetDatabase.LoadAssetAtPath<EnemyRuleSet>(DualRuleSetPath),
            EnemyCombatStyle.Melee);

        EnemyController cross = CreateDualEnemy(Center + Vector3Int.up, 0.3f);
        Random.State before = Random.state;
        EnemyAction crossAction = DecideWith(brain, cross);
        Assert.IsTrue(before.Equals(Random.state), "cross used random");
        Assert.AreEqual(EnemyActionType.MeleeAttack, crossAction.Type);
        Assert.AreEqual(2, crossAction.HitCount);
        Object.DestroyImmediate(cross.gameObject);

        Vector3Int playerCell = Center + new Vector3Int(1, 1, 0);
        EnemyController diagonal = CreateDualEnemy(playerCell, 0.3f);
        walls.SetTile(Center + new Vector3Int(1, 0, 0), tile);
        walls.SetTile(Center + new Vector3Int(0, 1, 0), tile);

        before = Random.state;
        EnemyAction blockedAction = DecideWith(brain, diagonal);
        Assert.IsTrue(before.Equals(Random.state), "blocked diagonal used random");
        Assert.AreEqual(EnemyActionType.MeleeAttack, blockedAction.Type);
        Assert.AreEqual(1, blockedAction.HitCount);
    }

    // 9. 원거리 인접: 후퇴 0.35 ± 0.03, 나머지 사격. 후퇴를 고를 때만 쿨다운/횟수가 바뀐다
    [Test]
    public void Combat_RangedAdjacent_RetreatRatioAndState()
    {
        EnemyController enemy = CreateRangedEnemy(Center, Center + Vector3Int.right);
        EnemyBrain brain = EnemyRules.CreateBrain(null, EnemyCombatStyle.Ranged);

        Random.InitState(1234);
        int retreats = 0;

        for (int i = 0; i < Trials; i++)
        {
            enemy.Memory.RetreatCooldownRemaining = 0;
            enemy.Memory.RetreatsUsedThisEncounter = 0;

            EnemyAction action = DecideWith(brain, enemy);

            if (action.Type == EnemyActionType.Move)
            {
                retreats++;
                Assert.AreEqual(Center + Vector3Int.left, action.TargetCell);
                Assert.AreEqual(enemy.RetreatCooldownTurns, enemy.Memory.RetreatCooldownRemaining);
                Assert.AreEqual(1, enemy.Memory.RetreatsUsedThisEncounter);
            }
            else
            {
                Assert.AreEqual(EnemyActionType.RangedAttack, action.Type);
                Assert.AreEqual(0, enemy.Memory.RetreatCooldownRemaining);
                Assert.AreEqual(0, enemy.Memory.RetreatsUsedThisEncounter);
            }
        }

        Assert.AreEqual(0.35f, retreats / (float)Trials, Tolerance);

        // 물러날 칸이 없으면 항상 사격, 난수 불변
        walls.SetTile(Center + Vector3Int.left, tile);
        enemy.Memory.RetreatCooldownRemaining = 0;
        enemy.Memory.RetreatsUsedThisEncounter = 0;
        Random.State before = Random.state;
        Assert.AreEqual(EnemyActionType.RangedAttack, DecideWith(brain, enemy).Type);
        Assert.IsTrue(before.Equals(Random.state), "no retreat cell used random");
    }

    // 10. 원거리 사선 막힘 → 사선 확보(이동 또는 대기). 사거리 밖 → CombatChoice 넘김 → Chase 이동
    [Test]
    public void Combat_RangedBlockedAndOutOfRange()
    {
        EnemyBrain brain = EnemyRules.CreateBrain(null, EnemyCombatStyle.Ranged);

        EnemyController shooter = CreateRangedEnemy(new Vector3Int(0, 3, 0), new Vector3Int(3, 3, 0));
        EnemyController ally = CreateEnemy(new Vector3Int(1, 3, 0), new Vector3Int(3, 3, 0));
        EnemyController.AllEnemies.Add(shooter);
        EnemyController.AllEnemies.Add(ally);

        Assert.IsFalse(new EnemyContext(shooter, true).HasClearShot);
        EnemyAction blocked = DecideWith(brain, shooter);
        Assert.IsTrue(blocked.Type == EnemyActionType.Move || blocked.Type == EnemyActionType.Wait,
            $"unexpected {blocked}");

        EnemyController.AllEnemies.Clear();
        EnemyController far = CreateRangedEnemy(new Vector3Int(0, 0, 0), new Vector3Int(6, 6, 0));
        EnemyController.AllEnemies.Add(far);

        CombatChoiceRule choice = new CombatChoiceRule(new ICombatOption[]
        {
            new RetreatRule(), new ShootRule(), new RepositionRule()
        });
        Assert.IsFalse(choice.TryDecide(new EnemyContext(far, true), out _));
        Assert.AreEqual(EnemyActionType.Move, DecideWith(brain, far).Type);
    }

    // 11. Hostile이 아니면 후보 규칙을 부르지 않는다
    [Test]
    public void Combat_NotHostile_SkipsOptions()
    {
        EnemyController enemy = CreateEnemy(Center, Center + Vector3Int.right);
        enemy.SetAlertState(EnemyAlertState.Unaware);
        SpyOption spy = new SpyOption();
        CombatChoiceRule choice = new CombatChoiceRule(new ICombatOption[] { spy });

        Assert.IsFalse(choice.TryDecide(new EnemyContext(enemy, true), out _));
        Assert.AreEqual(0, spy.Calls);
    }

    // 12. 로그 토글: 꺼지면 [Combat] 로그 없음, 켜면 한 줄
    [Test]
    public void Combat_LogToggle()
    {
        EnemyController enemy = CreateGuardEnemy(Center + Vector3Int.right, 0.3f);
        CombatChoiceRule choice = new CombatChoiceRule(new ICombatOption[] { new GuardRule(), new MeleeAttackRule() });

        int combatLogs = 0;
        void Count(string message, string stack, LogType type)
        {
            if (message.StartsWith("[Combat]"))
                combatLogs++;
        }

        Application.logMessageReceived += Count;
        try
        {
            choice.TryDecide(new EnemyContext(enemy, true), out _);
            Assert.AreEqual(0, combatLogs, "log off");

            SerializedObject so = new SerializedObject(enemy);
            so.FindProperty("logCombatScores").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();

            LogAssert.Expect(LogType.Log,
                new Regex(@"^\[Combat\] TestEnemy: Guard 0\.30 \| Attack 0\.70 → (Guard|Attack) \(roll \d\.\d\d\)$"));
            choice.TryDecide(new EnemyContext(enemy, true), out _);
            Assert.AreEqual(1, combatLogs, "log on");
        }
        finally
        {
            Application.logMessageReceived -= Count;
        }
    }

    // 13. 할당: 같은 상황으로 결정을 반복해도 할당이 없다 (design_alloc_fix.md 3·6절 기준).
    //   측정: ProfilerRecorder "GC Allocated In Frame"(바이트)와 "GC Allocation In Frame Count"(횟수)
    //   비교: 빈 프레임과 결정 프레임을 번갈아 12번씩 재서 중앙값의 차이 ≤ 16 KB (결정 4,000번, 1회당 4 B 미만)
    //   양성 대조: Combat_AllocationMeasureDetectsAllocation
    //   에디터 프레임 잡음 때문에 평소 실행에서는 빼고(Explicit) 이름을 지정해서 실행한다.
    //   상태가 바뀌어 다른 길로 새지 않도록 결정마다 같은 상태로 되돌린다(메모리 필드 대입만, 할당 없음).

    [UnityTest, Explicit("할당 측정: 이름을 지정해서 실행"), Category("Perf")]
    public IEnumerator Combat_NoAllocationPerDecision()
    {
        EnemyController enemy = CreateGuardEnemy(Center + Vector3Int.right, 0.3f);
        CombatChoiceRule choice = new CombatChoiceRule(new ICombatOption[] { new GuardRule(), new MeleeAttackRule() });
        int capacity = CombatChoiceRule.Shared.Capacity;

        yield return AssertNoAllocation("Guard + MeleeAttack", choice, enemy, () =>
        {
            enemy.Memory.IsGuarding = false;
            enemy.Memory.GuardCooldownRemaining = 0;
        });

        Assert.AreEqual(capacity, CombatChoiceRule.Shared.Capacity);
    }

    [UnityTest, Explicit("할당 측정: 이름을 지정해서 실행"), Category("Perf")]
    public IEnumerator Alloc_DualStrikeDiagonal()
    {
        EnemyController enemy = CreateDualEnemy(Center + new Vector3Int(1, 1, 0), 0.3f);
        CombatChoiceRule choice = new CombatChoiceRule(new ICombatOption[] { new DualStrikeRule(), new MeleeAttackRule() });
        yield return AssertNoAllocation("DualStrike (대각)", choice, enemy, null);
    }

    [UnityTest, Explicit("할당 측정: 이름을 지정해서 실행"), Category("Perf")]
    public IEnumerator Alloc_RangedRetreat()
    {
        EnemyController enemy = CreateRangedEnemy(Center, Center + Vector3Int.right);
        CombatChoiceRule choice = new CombatChoiceRule(new ICombatOption[] { new RetreatRule(), new ShootRule(), new RepositionRule() });
        yield return AssertNoAllocation("Retreat + Shoot + Reposition (원거리 인접)", choice, enemy, () =>
        {
            enemy.Memory.RetreatCooldownRemaining = 0;
            enemy.Memory.RetreatsUsedThisEncounter = 0;
        });
    }

    [UnityTest, Explicit("할당 측정: 이름을 지정해서 실행"), Category("Perf")]
    public IEnumerator Alloc_ChargeExecution()
    {
        EnemyController enemy = CreateChargeEnemy(ChargeStart + new Vector3Int(3, 0, 0), 1f);
        CombatChoiceRule choice = new CombatChoiceRule(new ICombatOption[] { new ChargeRule(), new MeleeAttackRule() });
        yield return AssertNoAllocation("Charge 예고 다음 턴(돌진 실행)", choice, enemy, () =>
        {
            enemy.Memory.PendingWindUp = EnemyWindUp.Charge;
            enemy.Memory.WindUpDirection = Vector3Int.right;
        });
    }

    [UnityTest, Explicit("할당 측정: 이름을 지정해서 실행"), Category("Perf")]
    public IEnumerator Alloc_NecromancerSkills()
    {
        EnemyController enemy = CreateNecro(Center + new Vector3Int(2, 0, 0));
        enemy.gameObject.AddComponent<SummonSettings>();
        enemy.gameObject.AddComponent<PoisonCloudSettings>();
        enemy.gameObject.AddComponent<LifeDrainSettings>();
        enemy.gameObject.AddComponent<KeepDistanceSettings>();
        CombatChoiceRule choice = new CombatChoiceRule(new ICombatOption[]
        {
            new SummonRule(), new PoisonCloudRule(), new LifeDrainRule(), new KeepDistanceRule(), new MeleeAttackRule()
        });
        EnemyMemory memory = enemy.Memory;
        yield return AssertNoAllocation("Necromancer (Summon/PoisonCloud/LifeDrain/KeepDistance 예고 선택)", choice, enemy, () =>
        {
            EnemyTelegraph.Clear(memory);
            memory.SummonCooldownRemaining = 0;
            memory.PoisonCloudCooldownRemaining = 0;
            memory.LifeDrainCooldownRemaining = 0;
        });
    }

    // 측정 방법이 실제 할당을 잡는지 확인한다 (프레임마다 32 바이트 배열을 4000개 만들면 128 KB 넘게 더 잡혀야 한다)
    [UnityTest, Explicit("측정 방법 확인: 이름을 지정해서 실행"), Category("Perf")]
    public IEnumerator Combat_AllocationMeasureDetectsAllocation()
    {
        object[] sink = new object[DecisionsPerFrame];
        void Allocate()
        {
            for (int i = 0; i < DecisionsPerFrame; i++)
                sink[i] = new byte[32];
        }

        FrameAllocation result = new FrameAllocation();
        yield return MeasureFrameAllocation(Allocate, result);
        GC.KeepAlive(sink);
        Debug.Log($"ALLOC_RESULT 양성 대조(32 B x {DecisionsPerFrame}): {result}");

        Assert.Greater(result.ExtraBytes, DecisionsPerFrame * 32.0 / 2,
            $"the recorder must see deliberate allocations ({result})");
    }

    private const int DecisionsPerFrame = 4000;
    private const int MeasuredFrames = 12;
    // 결정 4000번에 16 KB 이하 (결정 하나에 4 바이트 미만). 에디터 자체의 프레임 잡음을 흡수한다
    private const double AllocationTolerancePerFrame = 16 * 1024;

    private IEnumerator AssertNoAllocation(string scenario, CombatChoiceRule choice, EnemyController enemy, Action resetState)
    {
        void Decide()
        {
            for (int i = 0; i < DecisionsPerFrame; i++)
            {
                resetState?.Invoke();
                choice.TryDecide(new EnemyContext(enemy, true), out _);
            }
        }

        // 첫 호출(캐시 채우기, JIT)은 측정 밖에서
        Decide();

        FrameAllocation result = new FrameAllocation();
        yield return MeasureFrameAllocation(Decide, result);
        Debug.Log($"ALLOC_RESULT {scenario}: {result}");

        Assert.LessOrEqual(result.ExtraBytes, AllocationTolerancePerFrame,
            $"{scenario}: {DecisionsPerFrame} decisions per frame allocated more than an empty frame ({result})");
    }

    private sealed class FrameAllocation
    {
        public double EmptyMedianBytes;
        public double WorkMedianBytes;
        public double EmptyMedianCount;
        public double WorkMedianCount;
        public double ExtraBytes => WorkMedianBytes - EmptyMedianBytes;
        public double ExtraCount => WorkMedianCount - EmptyMedianCount;

        public override string ToString()
        {
            return $"빈 프레임 중앙값 {EmptyMedianBytes:0} B/{EmptyMedianCount:0}회, 측정 프레임 중앙값 {WorkMedianBytes:0} B/{WorkMedianCount:0}회, " +
                   $"차이 {ExtraBytes:0} B/{ExtraCount:0}회";
        }
    }

    // 빈 프레임과 work를 실행한 프레임을 번갈아 MeasuredFrames번씩 재서 중앙값을 비교한다 (에디터 잡음에 강하도록 평균 대신 중앙값)
    private static IEnumerator MeasureFrameAllocation(Action work, FrameAllocation result)
    {
        using ProfilerRecorder bytes = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
        using ProfilerRecorder count = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocation In Frame Count");
        // 에디터를 켠 직후의 다른 작업 할당이 섞이지 않도록 조용해질 때까지 기다린다
        yield return PerfBenchmarks.WaitForQuietEditor(count, new PerfBenchmarks.QuietWait());

        long[] emptyBytes = new long[MeasuredFrames];
        long[] workBytes = new long[MeasuredFrames];
        long[] emptyCount = new long[MeasuredFrames];
        long[] workCount = new long[MeasuredFrames];

        for (int i = 0; i < MeasuredFrames; i++)
        {
            yield return null;               // 빈 프레임
            emptyBytes[i] = bytes.LastValue;
            emptyCount[i] = count.LastValue;

            work();
            yield return null;               // work를 실행한 프레임
            workBytes[i] = bytes.LastValue;
            workCount[i] = count.LastValue;
        }

        result.EmptyMedianBytes = Median(emptyBytes);
        result.WorkMedianBytes = Median(workBytes);
        result.EmptyMedianCount = Median(emptyCount);
        result.WorkMedianCount = Median(workCount);
    }

    private static double Median(long[] values)
    {
        Array.Sort(values);
        int middle = values.Length / 2;
        return values.Length % 2 == 1 ? values[middle] : (values[middle - 1] + values[middle]) / 2.0;
    }

    // ══ 2단계: 상황 요소 (CombatSituationTuning) ═══════════

    private const string TuningPath = "Assets/Data/Enemies/CombatTuning/DefaultCombatSituation.asset";

    private static CombatSituationTuning Tuning => AssetDatabase.LoadAssetAtPath<CombatSituationTuning>(TuningPath);

    // EditMode에서는 Awake가 불리지 않으므로 직접 불러 HP를 채운 뒤 비율에 맞게 깎는다
    private static void SetHealth(UnitStats stats, float ratio)
    {
        typeof(UnitStats).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(stats, null);
        int damage = stats.MaxHealth - Mathf.RoundToInt(stats.MaxHealth * ratio);
        if (damage > 0)
            stats.ApplyCalculatedDamage(damage);
    }

    private EnemyController CreateTunedGuardEnemy(float selfHealth)
    {
        EnemyController enemy = CreateGuardEnemy(Center + Vector3Int.right, 0.3f);
        SetObject(enemy, "situationTuning", Tuning);
        SetHealth(enemy.GetComponent<UnitStats>(), selfHealth);
        return enemy;
    }

    // 무리를 만들고 enemy 주변(반경 3 안)에 살아 있는 동료를 allyCount마리 둔다
    private void JoinPackWithAllies(EnemyController enemy, int allyCount)
    {
        Vector3Int[] allyCells = { new(1, 1, 0), new(5, 5, 0), new(1, 5, 0), new(5, 1, 0) };
        EnemyPack pack = new EnemyPack();
        enemy.JoinPack(pack, enemy.CurrentCell);

        for (int i = 0; i < allyCount; i++)
        {
            EnemyController ally = CreateEnemy(allyCells[i], player.CurrentCell);
            SetHealth(ally.GetComponent<UnitStats>(), 1f);
            ally.JoinPack(pack, allyCells[i]);
        }
    }

    private static float GuardRatio(EnemyController enemy)
    {
        EnemyBrain brain = EnemyRules.CreateBrain(AssetDatabase.LoadAssetAtPath<EnemyRuleSet>(Gob3RuleSetPath),
            EnemyCombatStyle.Melee);
        Random.InitState(1234);
        int guards = 0;

        for (int i = 0; i < Trials; i++)
        {
            enemy.Memory.IsGuarding = false;
            enemy.Memory.GuardCooldownRemaining = 0;

            if (DecideWith(brain, enemy).Type == EnemyActionType.Guard)
                guards++;
        }

        return guards / (float)Trials;
    }

    private static float GuardScore(EnemyController enemy)
    {
        CombatCandidates candidates = new CombatCandidates();
        new GuardRule().AddCandidates(new EnemyContext(enemy, true), candidates);
        return candidates.Count > 0 ? candidates[0].Score : 0f;
    }

    // 1. 순수 계산 표 (설계 15-1)
    [Test]
    public void Situation_TuningTable()
    {
        CombatSituationTuning tuning = Tuning;
        Assert.IsNotNull(tuning);

        // 자기HP, 플레이어HP, 동료, 배율, Guard, Retreat
        float[,] rows =
        {
            { 1.0f, 1.0f, 1, 1.0f, 0.30f, 0.35f },
            { 0.3f, 1.0f, 1, 2.0f, 0.60f, 0.70f },
            { 0.31f, 1.0f, 1, 1.0f, 0.30f, 0.35f },
            { 1.0f, 0.3f, 1, 0.5f, 0.15f, 0.175f },
            { 1.0f, 1.0f, 0, 1.5f, 0.45f, 0.525f },
            { 1.0f, 1.0f, 3, 0.7f, 0.21f, 0.245f },
            { 0.2f, 1.0f, 0, 3.0f, 0.80f, 0.80f },
            { 1.0f, 1.0f, -1, 1.0f, 0.30f, 0.35f }
        };

        for (int i = 0; i < rows.GetLength(0); i++)
        {
            float multiplier = tuning.Multiplier(rows[i, 0], rows[i, 1], (int)rows[i, 2]);
            Assert.AreEqual(rows[i, 3], multiplier, 0.0001f, $"row {i} multiplier");
            Assert.AreEqual(rows[i, 4], Mathf.Min(tuning.MaxSpecialScore, 0.3f * multiplier), 0.0001f, $"row {i} guard");
            Assert.AreEqual(rows[i, 5], Mathf.Min(tuning.MaxSpecialScore, 0.35f * multiplier), 0.0001f, $"row {i} retreat");
        }
    }

    // 2. 튜닝이 없으면 HP가 낮아도 1단계 점수 그대로
    [Test]
    public void Situation_NoTuning_SameAsPhaseOne()
    {
        EnemyController enemy = CreateGuardEnemy(Center + Vector3Int.right, 0.3f);
        SetHealth(enemy.GetComponent<UnitStats>(), 0.1f);

        Assert.IsNull(enemy.SituationTuning);
        Assert.AreEqual(0.3f, GuardScore(enemy), 0.0001f);
    }

    // 3. CountAliveNear: 자기, 죽은 무리원, 파괴된 무리원, 반경 밖은 세지 않는다
    [Test]
    public void Situation_CountAliveNear()
    {
        EnemyController enemy = CreateEnemy(Center, Center + Vector3Int.right);
        SetHealth(enemy.GetComponent<UnitStats>(), 1f);
        EnemyPack pack = new EnemyPack();
        enemy.JoinPack(pack, Center);

        EnemyController near = CreateEnemy(new Vector3Int(1, 1, 0), player.CurrentCell);
        SetHealth(near.GetComponent<UnitStats>(), 1f);
        near.JoinPack(pack, near.CurrentCell);

        EnemyController dead = CreateEnemy(new Vector3Int(5, 5, 0), player.CurrentCell);
        dead.JoinPack(pack, dead.CurrentCell);   // Awake 전이라 HP 0 → IsDead

        EnemyController destroyed = CreateEnemy(new Vector3Int(1, 5, 0), player.CurrentCell);
        SetHealth(destroyed.GetComponent<UnitStats>(), 1f);
        destroyed.JoinPack(pack, destroyed.CurrentCell);
        Object.DestroyImmediate(destroyed.gameObject);

        EnemyController far = CreateEnemy(new Vector3Int(3, 7, 0), player.CurrentCell);
        SetHealth(far.GetComponent<UnitStats>(), 1f);
        far.PlaceAtCell(new Vector3Int(7, 7, 0));
        far.JoinPack(pack, far.CurrentCell);

        Assert.IsTrue(dead.IsDead);
        Assert.AreEqual(1, pack.CountAliveNear(enemy, 3));
        Assert.AreEqual(2, pack.CountAliveNear(enemy, 4));
    }

    // 4. Hostile이 아니거나 튜닝이 없으면 상황 값은 기본값(1, 1, -1)
    [Test]
    public void Situation_ContextDefaults()
    {
        EnemyController tuned = CreateTunedGuardEnemy(0.25f);
        JoinPackWithAllies(tuned, 1);

        EnemyContext hostile = new EnemyContext(tuned, true);
        Assert.AreEqual(0.25f, hostile.SelfHealthRatio, 0.0001f);
        Assert.AreEqual(1, hostile.NearbyAllyCount);

        tuned.SetAlertState(EnemyAlertState.Unaware);
        AssertDefaults(new EnemyContext(tuned, true), "not hostile");

        EnemyController untuned = CreateEnemy(Center, Center + Vector3Int.right);
        SetHealth(untuned.GetComponent<UnitStats>(), 0.25f);
        AssertDefaults(new EnemyContext(untuned, true), "no tuning");
    }

    private static void AssertDefaults(EnemyContext context, string message)
    {
        Assert.AreEqual(1f, context.SelfHealthRatio, message);
        Assert.AreEqual(1f, context.PlayerHealthRatio, message);
        Assert.AreEqual(-1, context.NearbyAllyCount, message);
    }

    // 5. 자기 HP 25%, 동료 1마리 → 방어 0.6
    [Test]
    public void Situation_LowSelfHealth_GuardRatio()
    {
        EnemyController enemy = CreateTunedGuardEnemy(0.25f);
        JoinPackWithAllies(enemy, 1);

        Assert.AreEqual(0.6f, GuardRatio(enemy), Tolerance);
    }

    // 6. 원거리 HP 25%, 무리 없음 → 후퇴 0.7
    [Test]
    public void Situation_RangedLowHealth_RetreatRatio()
    {
        EnemyController enemy = CreateRangedEnemy(Center, Center + Vector3Int.right);
        SetObject(enemy, "situationTuning", Tuning);
        SetHealth(enemy.GetComponent<UnitStats>(), 0.25f);
        EnemyBrain brain = EnemyRules.CreateBrain(null, EnemyCombatStyle.Ranged);

        Random.InitState(1234);
        int retreats = 0;

        for (int i = 0; i < Trials; i++)
        {
            enemy.Memory.RetreatCooldownRemaining = 0;
            enemy.Memory.RetreatsUsedThisEncounter = 0;

            if (DecideWith(brain, enemy).Type == EnemyActionType.Move)
                retreats++;
        }

        Assert.AreEqual(0.7f, retreats / (float)Trials, Tolerance);
    }

    // 7. 플레이어 HP 25% → 방어 0.15
    [Test]
    public void Situation_LowPlayerHealth_GuardRatio()
    {
        EnemyController enemy = CreateTunedGuardEnemy(1f);
        JoinPackWithAllies(enemy, 1);
        SetHealth(player.gameObject.AddComponent<UnitStats>(), 0.25f);

        Assert.AreEqual(0.15f, GuardRatio(enemy), Tolerance);
    }

    // 8. 동료 3마리 이상 → 방어 0.21
    [Test]
    public void Situation_Crowded_GuardRatio()
    {
        EnemyController enemy = CreateTunedGuardEnemy(1f);
        JoinPackWithAllies(enemy, 4);

        Assert.AreEqual(4, new EnemyContext(enemy, true).NearbyAllyCount);
        Assert.AreEqual(0.21f, GuardRatio(enemy), Tolerance);
    }

    // 9. 상한: 혼자 + HP 낮음 → 방어 0.8, 공격 0.2
    [Test]
    public void Situation_Cap_GuardRatio()
    {
        EnemyController enemy = CreateTunedGuardEnemy(0.2f);
        JoinPackWithAllies(enemy, 0);

        Assert.AreEqual(0.8f, GuardScore(enemy), 0.0001f);
        float guard = GuardRatio(enemy);
        Assert.AreEqual(0.8f, guard, Tolerance);
        Assert.AreEqual(0.2f, 1f - guard, Tolerance);
    }

    // 10. 로그: 튜닝이 있으면 상황 값이 붙고, 없으면 붙지 않는다
    [Test]
    public void Situation_LogSuffix()
    {
        CombatChoiceRule choice = new CombatChoiceRule(new ICombatOption[] { new GuardRule(), new MeleeAttackRule() });

        EnemyController tuned = CreateTunedGuardEnemy(0.25f);
        JoinPackWithAllies(tuned, 1);
        SetBool(tuned, "logCombatScores", true);

        LogAssert.Expect(LogType.Log, new Regex(
            @"^\[Combat\] TestEnemy: Guard 0\.60 \| Attack 0\.40 → (Guard|Attack) \(roll \d\.\d\d\) \[hp 0\.25, player 1\.00, allies 1 → ×2\.00\]$"));
        choice.TryDecide(new EnemyContext(tuned, true), out _);
        tuned.SetAlertState(EnemyAlertState.Unaware);

        EnemyController untuned = CreateGuardEnemy(Center + Vector3Int.right, 0.3f);
        SetBool(untuned, "logCombatScores", true);

        LogAssert.Expect(LogType.Log, new Regex(@"^\[Combat\] TestEnemy: Guard 0\.30 \| Attack 0\.70 → (Guard|Attack) \(roll \d\.\d\d\)$"));
        choice.TryDecide(new EnemyContext(untuned, true), out _);
    }

    private static void SetBool(Object target, string field, bool value)
    {
        SerializedObject so = new SerializedObject(target);
        so.FindProperty(field).boolValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // 11. 프리팹 참조: Gob2, Gob3, SkeletonArcher만 DefaultCombatSituation
    [Test]
    public void Situation_PrefabReferences()
    {
        CombatSituationTuning tuning = Tuning;
        string[] tuned = { "Gob2", "Gob3", "SkeletonArcher" };
        int checkedCount = 0;

        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Enemies" }))
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            EnemyController controller = prefab.GetComponent<EnemyController>();
            if (controller == null)
                continue;

            checkedCount++;
            CombatSituationTuning expected = Array.IndexOf(tuned, prefab.name) >= 0 ? tuning : null;
            Assert.IsTrue(controller.SituationTuning == expected, prefab.name);
        }

        Assert.GreaterOrEqual(checkedCount, 3);
    }

    // ══ Gob4 돌진 / SkeletonGeneral 내려찍기·찌르기 ═════════

    private const string Gob4RuleSetPath = "Assets/Data/Enemies/RuleSets/Gob4RuleSet.asset";
    private const string GeneralRuleSetPath = "Assets/Data/Enemies/RuleSets/SkeletonGeneralRuleSet.asset";
    private const string Gob4PrefabPath = "Assets/Prefabs/Enemies/Goblins/Gob4.prefab";
    private const string GeneralPrefabPath = "Assets/Prefabs/Enemies/Skeletons/SkeletonGeneral.prefab";

    private static readonly Vector3Int ChargeStart = new(1, 3, 0);

    private EnemyController CreateChargeEnemy(Vector3Int playerCell, float windUpChance)
    {
        EnemyController enemy = CreateEnemy(ChargeStart, playerCell);
        SetFloat(enemy.gameObject.AddComponent<ChargeSettings>(), "windUpChance", windUpChance);
        return enemy;
    }

    private EnemyController CreateGeneral(Vector3Int playerCell, float windUpChance, float thrustChance)
    {
        EnemyController enemy = CreateEnemy(Center, playerCell);
        SetFloat(enemy.gameObject.AddComponent<CrushingBlowSettings>(), "windUpChance", windUpChance);
        SetFloat(enemy.gameObject.AddComponent<ThrustSettings>(), "chance", thrustChance);
        return enemy;
    }

    private static CombatCandidates Collect(ICombatOption rule, EnemyController enemy, bool visible = true)
    {
        CombatCandidates candidates = new CombatCandidates();
        rule.AddCandidates(new EnemyContext(enemy, visible), candidates);
        return candidates;
    }

    private static EnemyBrain BrainOf(string ruleSetPath)
    {
        return EnemyRules.CreateBrain(AssetDatabase.LoadAssetAtPath<EnemyRuleSet>(ruleSetPath), EnemyCombatStyle.Melee);
    }

    // 1. 돌진 예고 조건
    [Test]
    public void Charge_WindUpCandidateConditions()
    {
        ChargeRule rule = new ChargeRule();

        foreach (int distance in new[] { 2, 3, 4 })
        {
            EnemyController enemy = CreateChargeEnemy(ChargeStart + new Vector3Int(distance, 0, 0), 0.4f);
            CombatCandidates candidates = Collect(rule, enemy);
            Assert.AreEqual(1, candidates.Count, $"distance {distance}");
            Assert.AreEqual("ChargeWindUp", candidates[0].Label);
            Assert.AreEqual(0.4f, candidates[0].Score, 0.0001f);
            Assert.AreEqual(0.6f, CombatChoiceRule.RestWeight(candidates), 0.0001f);
            Object.DestroyImmediate(enemy.gameObject);
        }

        AssertNoChargeCandidate(ChargeStart + new Vector3Int(2, 2, 0), "diagonal");
        AssertNoChargeCandidate(ChargeStart + new Vector3Int(1, 0, 0), "1 cell");
        AssertNoChargeCandidate(ChargeStart + new Vector3Int(5, 0, 0), "5 cells");

        EnemyController hidden = CreateChargeEnemy(ChargeStart + new Vector3Int(2, 0, 0), 0.4f);
        Assert.AreEqual(0, Collect(rule, hidden, visible: false).Count, "not visible");

        hidden.Memory.ChargeCooldownRemaining = 1;
        Assert.AreEqual(0, Collect(rule, hidden).Count, "cooldown");
        hidden.Memory.ChargeCooldownRemaining = 0;

        hidden.SetAlertState(EnemyAlertState.Unaware);
        Assert.AreEqual(0, Collect(rule, hidden).Count, "not hostile");
        hidden.SetAlertState(EnemyAlertState.Hostile);

        walls.SetTile(ChargeStart + Vector3Int.right, tile);
        Assert.AreEqual(0, Collect(rule, hidden).Count, "blocked line");
    }

    private void AssertNoChargeCandidate(Vector3Int playerCell, string message)
    {
        EnemyController enemy = CreateChargeEnemy(playerCell, 0.4f);
        Assert.AreEqual(0, Collect(new ChargeRule(), enemy).Count, message);
        Object.DestroyImmediate(enemy.gameObject);
    }

    // 2. 확률 1이면 예고하고 방향을 기억한다. 0이면 넘김
    [Test]
    public void Charge_WindUpChoiceStoresDirection()
    {
        EnemyController enemy = CreateChargeEnemy(ChargeStart + new Vector3Int(2, 0, 0), 1f);

        Assert.IsTrue(Decide(new ChargeRule(), enemy, out EnemyAction action));
        Assert.AreEqual(EnemyActionType.WindUp, action.Type);
        Assert.AreEqual(EnemyWindUp.Charge, enemy.Memory.PendingWindUp);
        Assert.AreEqual(Vector3Int.right, enemy.Memory.WindUpDirection);

        EnemyController zero = CreateChargeEnemy(ChargeStart + new Vector3Int(2, 0, 0), 0f);
        Assert.IsFalse(Decide(new ChargeRule(), zero, out _));
        Assert.AreEqual(EnemyWindUp.None, zero.Memory.PendingWindUp);
    }

    // 3. 예고 다음 턴, 플레이어가 그대로면 앞 칸에서 멈추고 친다 (난수 없음)
    [Test]
    public void Charge_HitsPlayerInPlace()
    {
        EnemyController enemy = CreateChargeEnemy(ChargeStart + new Vector3Int(3, 0, 0), 1f);
        enemy.Memory.PendingWindUp = EnemyWindUp.Charge;
        enemy.Memory.WindUpDirection = Vector3Int.right;

        Random.State before = Random.state;
        EnemyAction action = DecideWith(BrainOf(Gob4RuleSetPath), enemy);

        Assert.IsTrue(before.Equals(Random.state), "charge used random");
        Assert.AreEqual(EnemyActionType.Charge, action.Type);
        Assert.AreEqual(ChargeStart + new Vector3Int(2, 0, 0), action.TargetCell);
        Assert.AreEqual(1, action.HitCount);
        Assert.AreEqual(1f, action.DamageScale, 0.0001f);
        Assert.AreEqual(EnemyWindUp.None, enemy.Memory.PendingWindUp);
        Assert.AreEqual(0, enemy.Memory.StaggerTurnsRemaining);
    }

    // 4. 플레이어가 비켜 서면 벽 앞까지 달리고, 다음 자기 턴은 허덕인다
    [Test]
    public void Charge_MissesRunsToWallAndStaggers()
    {
        EnemyController enemy = CreateChargeEnemy(ChargeStart + new Vector3Int(3, 1, 0), 1f);
        enemy.Memory.PendingWindUp = EnemyWindUp.Charge;
        enemy.Memory.WindUpDirection = Vector3Int.right;

        Assert.IsTrue(Decide(new ChargeRule(), enemy, out EnemyAction action));
        Assert.AreEqual(EnemyActionType.Charge, action.Type);
        Assert.AreEqual(new Vector3Int(6, 3, 0), action.TargetCell, "last floor cell before the edge");
        Assert.AreEqual(0, action.HitCount);
        Assert.AreEqual(1, enemy.Memory.StaggerTurnsRemaining);

        SetHealth(enemy.GetComponent<UnitStats>(), 1f);   // 살아 있어야 턴을 진행한다
        Vector3Int cellBefore = enemy.CurrentCell;
        LogAssert.Expect(LogType.Log, "TestEnemy is staggered");
        enemy.TakeHiddenTurn();

        Assert.AreEqual(0, enemy.Memory.StaggerTurnsRemaining);
        Assert.AreEqual(cellBefore, enemy.CurrentCell, "staggered turn must not move");
    }

    // 4-1. 최대 칸 수에서 멈춘다
    [Test]
    public void Charge_StopsAtMaxCells()
    {
        EnemyController enemy = CreateChargeEnemy(new Vector3Int(0, 6, 0), 1f);
        enemy.PlaceAtCell(new Vector3Int(0, 3, 0));

        Vector3Int stop = ChargeRule.TraceCharge(enemy, Vector3Int.right, 2, out bool hits);
        Assert.AreEqual(new Vector3Int(2, 3, 0), stop);
        Assert.IsFalse(hits);
    }

    // 5. 경로 중간에 다른 적이 있으면 그 앞에서 멈추고 빗나간다
    [Test]
    public void Charge_StopsBeforeOtherEnemy()
    {
        EnemyController enemy = CreateChargeEnemy(ChargeStart + new Vector3Int(3, 0, 0), 1f);
        EnemyController blocker = CreateEnemy(ChargeStart + new Vector3Int(2, 0, 0), ChargeStart + new Vector3Int(3, 0, 0));
        EnemyController.AllEnemies.Add(enemy);
        EnemyController.AllEnemies.Add(blocker);
        enemy.Memory.PendingWindUp = EnemyWindUp.Charge;
        enemy.Memory.WindUpDirection = Vector3Int.right;

        Assert.IsTrue(Decide(new ChargeRule(), enemy, out EnemyAction action));
        Assert.AreEqual(ChargeStart + Vector3Int.right, action.TargetCell);
        Assert.AreEqual(0, action.HitCount);
    }

    // 6. 쿨타임: T 예고 → T+1 돌진 → T+2~T+4 후보 없음 → T+5 후보
    [Test]
    public void Charge_CooldownTimeline()
    {
        EnemyController enemy = CreateChargeEnemy(ChargeStart + new Vector3Int(2, 0, 0), 1f);
        ChargeRule rule = new ChargeRule();

        Assert.IsTrue(Decide(rule, enemy, out EnemyAction windUp), "T");
        Assert.AreEqual(EnemyActionType.WindUp, windUp.Type);

        EnemyPerception.BeginTurn(enemy);
        Assert.IsTrue(Decide(rule, enemy, out EnemyAction charge), "T+1");
        Assert.AreEqual(EnemyActionType.Charge, charge.Type);

        for (int turn = 2; turn <= 4; turn++)
        {
            EnemyPerception.BeginTurn(enemy);
            Assert.AreEqual(0, Collect(rule, enemy).Count, $"T+{turn}");
        }

        EnemyPerception.BeginTurn(enemy);
        Assert.AreEqual(1, Collect(rule, enemy).Count, "T+5");
    }

    // 7. 전투가 끝나거나 숨은 턴이면 예고가 취소된다 (쿨다운은 유지)
    [Test]
    public void Charge_WindUpCancelled()
    {
        EnemyController enemy = CreateChargeEnemy(new Vector3Int(40, 40, 0), 1f);
        enemy.SetAlertState(EnemyAlertState.Unaware);
        enemy.Memory.PendingWindUp = EnemyWindUp.Charge;
        enemy.Memory.ChargeCooldownRemaining = 4;

        EnemyPerception.BeginTurn(enemy);
        Assert.AreEqual(EnemyWindUp.None, enemy.Memory.PendingWindUp, "not hostile");
        Assert.AreEqual(3, enemy.Memory.ChargeCooldownRemaining);

        EnemyController hidden = CreateChargeEnemy(ChargeStart + new Vector3Int(2, 0, 0), 1f);
        SetHealth(hidden.GetComponent<UnitStats>(), 1f);   // 살아 있어야 턴을 진행한다
        hidden.Memory.PendingWindUp = EnemyWindUp.Charge;
        hidden.TakeHiddenTurn();
        Assert.AreEqual(EnemyWindUp.None, hidden.Memory.PendingWindUp, "hidden turn");
    }

    // 8. General 인접: 기합 0.3 + 공격 0.7
    [Test]
    public void General_BlowWindUpRatio()
    {
        EnemyController enemy = CreateGeneral(Center + Vector3Int.right, 0.3f, 0.5f);

        CombatCandidates candidates = Collect(new CrushingBlowRule(), enemy);
        new MeleeAttackRule().AddCandidates(new EnemyContext(enemy, true), candidates);
        Assert.AreEqual("BlowWindUp", candidates[0].Label);
        Assert.AreEqual(0.3f, candidates[0].Score, 0.0001f);
        Assert.AreEqual(0.7f, CombatChoiceRule.RestWeight(candidates), 0.0001f);

        EnemyBrain brain = BrainOf(GeneralRuleSetPath);
        Random.InitState(1234);
        int windUps = 0;

        for (int i = 0; i < Trials; i++)
        {
            enemy.Memory.PendingWindUp = EnemyWindUp.None;
            enemy.Memory.CrushingBlowCooldownRemaining = 0;

            EnemyAction action = DecideWith(brain, enemy);
            if (action.Type == EnemyActionType.WindUp)
                windUps++;
            else
                Assert.AreEqual(EnemyActionType.MeleeAttack, action.Type);
        }

        Assert.AreEqual(0.3f, windUps / (float)Trials, Tolerance);
    }

    // 9. 기합 다음 턴: 인접이면 강타(2.0), 아니면 헛스윙. 난수 없음, 예고 풀림
    [Test]
    public void General_BlowExecutesOrWhiffs()
    {
        EnemyBrain brain = BrainOf(GeneralRuleSetPath);

        EnemyController adjacent = CreateGeneral(Center + Vector3Int.right, 0.3f, 0.5f);
        EnemyTelegraph.Begin(adjacent.Memory, EnemyWindUp.CrushingBlow);
        CrushingBlowRule.AddBlowCells(adjacent, Center + Vector3Int.right);
        Random.State before = Random.state;
        EnemyAction blow = DecideWith(brain, adjacent);
        Assert.IsTrue(before.Equals(Random.state), "blow used random");
        Assert.AreEqual(EnemyActionType.MeleeAttack, blow.Type);
        Assert.AreEqual(1, blow.HitCount);
        Assert.AreEqual(2f, blow.DamageScale, 0.0001f);
        Assert.AreEqual(EnemyWindUp.None, adjacent.Memory.PendingWindUp);
        Object.DestroyImmediate(adjacent.gameObject);

        EnemyController away = CreateGeneral(Center + new Vector3Int(2, 0, 0), 0.3f, 1f);
        away.Memory.PendingWindUp = EnemyWindUp.CrushingBlow;
        LogAssert.Expect(LogType.Log, "TestEnemy whiffs");
        before = Random.state;
        EnemyAction whiff = DecideWith(brain, away);
        Assert.IsTrue(before.Equals(Random.state), "whiff used random");
        Assert.AreEqual(EnemyActionType.Wait, whiff.Type);
        Assert.AreEqual(EnemyWindUp.None, away.Memory.PendingWindUp);
    }

    // 10. 기합 중에는 찌르기 후보가 없다
    [Test]
    public void General_NoThrustWhileWindingUp()
    {
        EnemyController enemy = CreateGeneral(Center + new Vector3Int(2, 0, 0), 0.3f, 1f);
        Assert.AreEqual(1, Collect(new ThrustRule(), enemy).Count, "baseline");

        enemy.Memory.PendingWindUp = EnemyWindUp.CrushingBlow;
        Assert.AreEqual(0, Collect(new ThrustRule(), enemy).Count);
    }

    // 11. 찌르기 조건
    [Test]
    public void General_ThrustConditions()
    {
        ThrustRule rule = new ThrustRule();
        EnemyController enemy = CreateGeneral(Center + new Vector3Int(0, 2, 0), 0.3f, 0.5f);

        CombatCandidates candidates = Collect(rule, enemy);
        Assert.AreEqual(1, candidates.Count);
        Assert.AreEqual("ThrustWindUp", candidates[0].Label);
        Assert.AreEqual(0.5f, candidates[0].Score, 0.0001f);
        Assert.AreEqual(0.5f, CombatChoiceRule.RestWeight(candidates), 0.0001f);

        // 예고형: 확률 1이면 예고하고, 다음 턴 실행은 MeleeAttack(1, 1.4)
        SetFloat(enemy.GetComponent<ThrustSettings>(), "chance", 1f);
        Assert.IsTrue(Decide(rule, enemy, out EnemyAction windUp));
        Assert.AreEqual(EnemyActionType.WindUp, windUp.Type);
        Assert.IsTrue(Decide(rule, enemy, out EnemyAction thrust));
        Assert.AreEqual(EnemyActionType.MeleeAttack, thrust.Type);
        Assert.AreEqual(1, thrust.HitCount);
        Assert.AreEqual(1.4f, thrust.DamageScale, 0.0001f);

        enemy.Memory.ThrustCooldownRemaining = 1;
        Assert.AreEqual(0, Collect(rule, enemy).Count, "cooldown");
        enemy.Memory.ThrustCooldownRemaining = 0;

        player.PlaceAtCell(Center + new Vector3Int(2, 2, 0));
        Assert.AreEqual(0, Collect(rule, enemy).Count, "diagonal");

        player.PlaceAtCell(Center + new Vector3Int(3, 0, 0));
        Assert.AreEqual(0, Collect(rule, enemy).Count, "3 cells");

        player.PlaceAtCell(Center + new Vector3Int(2, 0, 0));
        walls.SetTile(Center + Vector3Int.right, tile);
        Assert.AreEqual(0, Collect(rule, enemy).Count, "wall between");

        player.PlaceAtCell(Center + new Vector3Int(-2, 0, 0));
        EnemyController blocker = CreateEnemy(Center + Vector3Int.left, Center + new Vector3Int(-2, 0, 0));
        EnemyController.AllEnemies.Add(enemy);
        EnemyController.AllEnemies.Add(blocker);
        Assert.AreEqual(0, Collect(rule, enemy).Count, "enemy between");
    }

    // 12. 찌르기 쿨타임 (예고형): T 예고 → T+1 실행 → T+2 후보 없음 → T+3 예고 후보
    [Test]
    public void General_ThrustCooldownTimeline()
    {
        EnemyController enemy = CreateGeneral(Center + new Vector3Int(2, 0, 0), 0.3f, 1f);
        ThrustRule rule = new ThrustRule();

        Assert.IsTrue(Decide(rule, enemy, out EnemyAction windUp), "T");
        Assert.AreEqual(EnemyActionType.WindUp, windUp.Type);

        EnemyPerception.BeginTurn(enemy);
        Assert.IsTrue(Decide(rule, enemy, out EnemyAction thrust), "T+1");
        Assert.AreEqual(EnemyActionType.MeleeAttack, thrust.Type);

        EnemyPerception.BeginTurn(enemy);
        Assert.AreEqual(0, Collect(rule, enemy).Count, "T+2");

        EnemyPerception.BeginTurn(enemy);
        Assert.AreEqual(1, Collect(rule, enemy).Count, "T+3");
    }

    // 13. 두뇌 묶음
    [Test]
    public void Gob4General_BrainGrouping()
    {
        EnemyBrain gob4 = BrainOf(Gob4RuleSetPath);
        CollectionAssert.AreEqual(new[]
        {
            "SearchRule", "InvestigateRule", "PatrolRule", "HoldWhenHiddenRule",
            "CombatChoiceRule", "SurroundRule", "ChaseRule"
        }, RuleNames(gob4));
        CollectionAssert.AreEqual(new[] { "ChargeRule", "MeleeAttackRule" }, OptionNames(gob4));

        EnemyBrain general = BrainOf(GeneralRuleSetPath);
        CollectionAssert.AreEqual(new[]
        {
            "SearchRule", "InvestigateRule", "PatrolRule", "HoldWhenHiddenRule",
            "CombatChoiceRule", "SurroundRule", "ChaseRule"
        }, RuleNames(general));
        CollectionAssert.AreEqual(new[] { "CrushingBlowRule", "ThrustRule", "MeleeAttackRule" }, OptionNames(general));

        Assert.AreEqual(12, (int)EnemyRuleId.Charge);
        Assert.AreEqual(13, (int)EnemyRuleId.CrushingBlow);
        Assert.AreEqual(14, (int)EnemyRuleId.Thrust);
    }

    // 14. 프리팹 참조와 설정 값
    [Test]
    public void Gob4General_PrefabReferences()
    {
        GameObject gob4 = AssetDatabase.LoadAssetAtPath<GameObject>(Gob4PrefabPath);
        Assert.AreEqual(AssetDatabase.LoadAssetAtPath<EnemyRuleSet>(Gob4RuleSetPath), RuleSetOf(gob4));
        ChargeSettings charge = gob4.GetComponent<ChargeSettings>();
        Assert.IsNotNull(charge);
        Assert.AreEqual(0.5f, charge.WindUpChance, 0.0001f);
        Assert.AreEqual(2, charge.MinTriggerDistance);
        Assert.AreEqual(4, charge.MaxTriggerDistance);
        Assert.AreEqual(6, charge.MaxChargeCells);
        Assert.AreEqual(1.3f, charge.DamageScale, 0.0001f);   // Core cs:377 (전 1)
        Assert.AreEqual(4, charge.CooldownTurns);
        Assert.AreEqual(1, charge.StaggerTurns);

        GameObject general = AssetDatabase.LoadAssetAtPath<GameObject>(GeneralPrefabPath);
        Assert.AreEqual(AssetDatabase.LoadAssetAtPath<EnemyRuleSet>(GeneralRuleSetPath), RuleSetOf(general));
        CrushingBlowSettings blow = general.GetComponent<CrushingBlowSettings>();
        Assert.IsNotNull(blow);
        Assert.AreEqual(0.3f, blow.WindUpChance, 0.0001f);
        Assert.AreEqual(1.65f, blow.DamageScale, 0.0001f);   // Core cs:377 (전 2)
        Assert.AreEqual(4, blow.CooldownTurns);
        ThrustSettings thrust = general.GetComponent<ThrustSettings>();
        Assert.IsNotNull(thrust);
        Assert.AreEqual(0.5f, thrust.Chance, 0.0001f);
        Assert.AreEqual(2, thrust.Distance);
        Assert.AreEqual(1.25f, thrust.DamageScale, 0.0001f);   // Core cs:377 (전 1.4)
        Assert.AreEqual(2, thrust.CooldownTurns);
    }

    // 14-1. 예고 표시: 예고 중인 Hostile은 빨간 "!!", 그 밖에는 기존 표시
    [Test]
    public void AlertIcon_ShowsWindUpMark()
    {
        EnemyController enemy = CreateChargeEnemy(ChargeStart + new Vector3Int(2, 0, 0), 1f);
        EnemyAlertIcon icon = enemy.gameObject.AddComponent<EnemyAlertIcon>();
        SetObject(icon, "enemy", enemy);
        MethodInfo tryGetMark = typeof(EnemyAlertIcon).GetMethod("TryGetMark", BindingFlags.NonPublic | BindingFlags.Instance);

        (bool shown, string text, Color color) Mark()
        {
            object[] args = { null, null };
            bool result = (bool)tryGetMark.Invoke(icon, args);
            return (result, (string)args[0], (Color)args[1]);
        }

        var hostile = Mark();
        Assert.IsTrue(hostile.shown);
        Assert.AreEqual("!", hostile.text);

        enemy.Memory.PendingWindUp = EnemyWindUp.Charge;
        var windUp = Mark();
        Assert.AreEqual("!!", windUp.text);
        Assert.AreEqual(new Color(1f, 0.25f, 0.2f), windUp.color);

        enemy.SetAlertState(EnemyAlertState.Searching);
        Assert.AreEqual("?", Mark().text);

        enemy.SetAlertState(EnemyAlertState.Investigating);
        enemy.Memory.InvestigateReason = EnemyInvestigateReason.Suspicion;
        var suspicion = Mark();
        Assert.AreEqual("!", suspicion.text);
        Assert.AreEqual(Color.white, suspicion.color);
    }

    // 15. 로그
    [Test]
    public void Gob4General_LogLines()
    {
        EnemyController gob4 = CreateChargeEnemy(ChargeStart + new Vector3Int(2, 0, 0), 0.4f);
        SetBool(gob4, "logCombatScores", true);
        LogAssert.Expect(LogType.Log, new Regex(@"ChargeWindUp 0\.40 \| \(pass 0\.60\)"));
        Decide(new ChargeRule(), gob4, out _);

        gob4.Memory.PendingWindUp = EnemyWindUp.Charge;
        gob4.Memory.WindUpDirection = Vector3Int.right;
        LogAssert.Expect(LogType.Log, new Regex(@"Charge 1\.00 (\| \(pass 0\.00\) )?→ Charge \(no roll\)"));
        Decide(new ChargeRule(), gob4, out _);
        Object.DestroyImmediate(gob4.gameObject);

        EnemyController general = CreateGeneral(Center + Vector3Int.right, 0.3f, 0.5f);
        SetBool(general, "logCombatScores", true);
        EnemyTelegraph.Begin(general.Memory, EnemyWindUp.CrushingBlow);
        CrushingBlowRule.AddBlowCells(general, Center + Vector3Int.right);
        LogAssert.Expect(LogType.Log, new Regex(@"CrushingBlow 1\.00 (\| \(pass 0\.00\) )?→ CrushingBlow \(no roll\)"));
        Decide(new CrushingBlowRule(), general, out _);

        player.PlaceAtCell(Center + new Vector3Int(2, 0, 0));
        general.Memory.PendingWindUp = EnemyWindUp.CrushingBlow;
        LogAssert.Expect(LogType.Log, new Regex(@"Whiff 1\.00 (\| \(pass 0\.00\) )?→ Whiff \(no roll\)"));
        LogAssert.Expect(LogType.Log, "TestEnemy whiffs");
        Decide(new CrushingBlowRule(), general, out _);

        LogAssert.Expect(LogType.Log, new Regex(@"ThrustWindUp 0\.50 \| \(pass 0\.50\)"));
        Decide(new ThrustRule(), general, out _);
    }

    // ══ 예고 칸 표시 + Gob4·General 조정 + Necromancer ══════════

    private const string NecroRuleSetPath = "Assets/Data/Enemies/RuleSets/NecromancerRuleSet.asset";
    private const string NecroPrefabPath = "Assets/Prefabs/Enemies/Skeletons/Necromancer.prefab";
    private const string TelegraphMaterialGuid = "62ed243280bda2441a3187f18061bca7";

    private static void InvokePrivate(object target, string method)
    {
        target.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(target, null);
    }

    private static void RaiseEvent(object owner, string eventField, params object[] args)
    {
        Delegate handler = (Delegate)owner.GetType()
            .GetField(eventField, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(owner);
        handler?.DynamicInvoke(args);
    }

    private EnemyController CreateNecro(Vector3Int playerCell)
    {
        EnemyController enemy = CreateEnemy(Center, playerCell);
        SetHealth(enemy.GetComponent<UnitStats>(), 1f);
        return enemy;
    }

    private static void SetSummonEntries(SummonSettings settings, params (EnemyController prefab, int weight)[] entries)
    {
        SerializedObject so = new SerializedObject(settings);
        SerializedProperty list = so.FindProperty("entries");
        list.ClearArray();
        foreach ((EnemyController prefab, int weight) in entries)
        {
            list.InsertArrayElementAtIndex(list.arraySize);
            SerializedProperty entry = list.GetArrayElementAtIndex(list.arraySize - 1);
            entry.FindPropertyRelative("prefab").objectReferenceValue = prefab;
            entry.FindPropertyRelative("weight").intValue = weight;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static string[] Labels(CombatCandidates candidates)
    {
        string[] labels = new string[candidates.Count];
        for (int i = 0; i < candidates.Count; i++)
            labels[i] = candidates[i].Label;
        return labels;
    }

    // 1. Begin / Clear / Contains
    [Test]
    public void Telegraph_BeginClearContains()
    {
        EnemyMemory memory = new EnemyMemory();
        int version = memory.TelegraphVersion;

        EnemyTelegraph.Begin(memory, EnemyWindUp.Thrust);
        memory.TelegraphCells.Add(new Vector3Int(1, 2, 0));
        Assert.AreEqual(version + 1, memory.TelegraphVersion);
        Assert.AreEqual(EnemyWindUp.Thrust, memory.PendingWindUp);
        Assert.IsTrue(EnemyTelegraph.Contains(memory, new Vector3Int(1, 2, 0)));
        Assert.IsFalse(EnemyTelegraph.Contains(memory, new Vector3Int(2, 2, 0)));

        EnemyTelegraph.Clear(memory);
        Assert.AreEqual(version + 2, memory.TelegraphVersion);
        Assert.AreEqual(EnemyWindUp.None, memory.PendingWindUp);
        Assert.AreEqual(0, memory.TelegraphCells.Count);

        EnemyTelegraph.Clear(memory);
        Assert.AreEqual(version + 2, memory.TelegraphVersion, "clearing an empty telegraph must not redraw");
    }

    // 2. 숨은 턴, 전투 종료, 사망이면 예고와 칸이 지워진다
    [Test]
    public void Telegraph_ClearedOnHiddenTurnHostileEndAndDeath()
    {
        EnemyController hidden = CreateNecro(Center + new Vector3Int(2, 0, 0));
        EnemyTelegraph.Begin(hidden.Memory, EnemyWindUp.Charge);
        hidden.Memory.TelegraphCells.Add(Center + Vector3Int.right);
        hidden.TakeHiddenTurn();
        Assert.AreEqual(EnemyWindUp.None, hidden.Memory.PendingWindUp, "hidden");
        Assert.AreEqual(0, hidden.Memory.TelegraphCells.Count, "hidden");

        EnemyController calm = CreateNecro(new Vector3Int(40, 40, 0));
        calm.SetAlertState(EnemyAlertState.Unaware);
        EnemyTelegraph.Begin(calm.Memory, EnemyWindUp.PoisonCloud);
        calm.Memory.TelegraphCells.Add(Center);
        EnemyPerception.BeginTurn(calm);
        Assert.AreEqual(0, calm.Memory.TelegraphCells.Count, "not hostile");

        EnemyController dying = CreateNecro(Center + new Vector3Int(2, 0, 0));
        InvokePrivate(dying, "Start");   // UnitStats.Died 구독
        EnemyTelegraph.Begin(dying.Memory, EnemyWindUp.LifeDrain);
        dying.Memory.TelegraphCells.Add(Center);
        RaiseEvent(dying.GetComponent<UnitStats>(), "Died");
        Assert.AreEqual(EnemyWindUp.None, dying.Memory.PendingWindUp, "death");
        Assert.AreEqual(0, dying.Memory.TelegraphCells.Count, "death");
    }

    // 3. 표시: 칸 수 × 4 정점, 숨김 조건, 같은 Version이면 다시 만들지 않음
    [Test]
    public void TelegraphView_DrawsCellsOnlyWhenNeeded()
    {
        EnemyController enemy = CreateNecro(Center + new Vector3Int(3, 0, 0));
        enemy.gameObject.AddComponent<SpriteRenderer>();
        EnemyTelegraphView view = enemy.gameObject.AddComponent<EnemyTelegraphView>();
        SetObject(view, "enemy", enemy);

        EnemyTelegraph.Begin(enemy.Memory, EnemyWindUp.Charge);
        for (int x = 4; x <= 6; x++)
            enemy.Memory.TelegraphCells.Add(new Vector3Int(x, 3, 0));

        view.Refresh();
        created.Add(view.Visual.gameObject);
        created.Add(view.Mesh);
        Assert.IsTrue(view.Visual.enabled);
        Assert.AreEqual(12, view.Mesh.vertexCount);
        Assert.AreEqual(1, view.RebuildCount);

        view.Refresh();
        Assert.AreEqual(1, view.RebuildCount, "same version must not rebuild");

        EnemyTelegraph.Clear(enemy.Memory);
        view.Refresh();
        Assert.IsFalse(view.Visual.enabled, "no cells");

        EnemyTelegraph.Begin(enemy.Memory, EnemyWindUp.Charge);
        enemy.Memory.TelegraphCells.Add(new Vector3Int(4, 3, 0));
        enemy.SetFogVisible(false);
        view.Refresh();
        Assert.IsFalse(view.Visual.enabled, "hidden by fog");
    }

    // 4. 머리 위 표시 우선순위: 허덕임 "@" > 예고 "!!" > "!"
    [Test]
    public void AlertIcon_StaggerHasPriority()
    {
        EnemyController enemy = CreateChargeEnemy(ChargeStart + new Vector3Int(2, 0, 0), 1f);
        EnemyAlertIcon icon = enemy.gameObject.AddComponent<EnemyAlertIcon>();
        SetObject(icon, "enemy", enemy);
        MethodInfo tryGetMark = typeof(EnemyAlertIcon).GetMethod("TryGetMark", BindingFlags.NonPublic | BindingFlags.Instance);

        (string text, Color color) Mark()
        {
            object[] args = { null, null };
            tryGetMark.Invoke(icon, args);
            return ((string)args[0], (Color)args[1]);
        }

        Assert.AreEqual("!", Mark().text);

        enemy.Memory.PendingWindUp = EnemyWindUp.Charge;
        Assert.AreEqual("!!", Mark().text);

        enemy.Memory.StaggerTurnsRemaining = 1;
        var stagger = Mark();
        Assert.AreEqual("@", stagger.text);
        Assert.AreEqual(new Color(1f, 0.9f, 0.2f), stagger.color);
    }

    // 5. Gob4: 일직선 4칸도 예고, 5칸은 아님, 기본 점수 0.5
    [Test]
    public void Charge_TriggersUpToFourCells()
    {
        EnemyController enemy = CreateEnemy(ChargeStart, ChargeStart + new Vector3Int(4, 0, 0));
        enemy.gameObject.AddComponent<ChargeSettings>();   // 기본값 그대로

        CombatCandidates candidates = Collect(new ChargeRule(), enemy);
        Assert.AreEqual(1, candidates.Count);
        Assert.AreEqual(0.5f, candidates[0].Score, 0.0001f);

        player.PlaceAtCell(ChargeStart + new Vector3Int(5, 0, 0));
        Assert.AreEqual(0, Collect(new ChargeRule(), enemy).Count, "5 cells");
    }

    // 6. 돌진 예고 칸: 플레이어 칸을 지나 바닥 끝까지, 다른 적 앞에서 끊김, 최대 칸 수
    [Test]
    public void Charge_TelegraphLine()
    {
        EnemyController enemy = CreateChargeEnemy(ChargeStart + new Vector3Int(2, 0, 0), 1f);
        Assert.IsTrue(Decide(new ChargeRule(), enemy, out _));
        CollectionAssert.AreEqual(new[]
        {
            new Vector3Int(2, 3, 0), new Vector3Int(3, 3, 0), new Vector3Int(4, 3, 0),
            new Vector3Int(5, 3, 0), new Vector3Int(6, 3, 0)
        }, enemy.Memory.TelegraphCells);

        EnemyController blocked = CreateChargeEnemy(ChargeStart + new Vector3Int(2, 0, 0), 1f);
        EnemyController other = CreateEnemy(new Vector3Int(5, 3, 0), ChargeStart + new Vector3Int(2, 0, 0));
        EnemyController.AllEnemies.Add(blocked);
        EnemyController.AllEnemies.Add(other);
        Assert.IsTrue(Decide(new ChargeRule(), blocked, out _));
        CollectionAssert.AreEqual(new[]
        {
            new Vector3Int(2, 3, 0), new Vector3Int(3, 3, 0), new Vector3Int(4, 3, 0)
        }, blocked.Memory.TelegraphCells);

        EnemyController.AllEnemies.Clear();
        EnemyController shortCharge = CreateChargeEnemy(ChargeStart + new Vector3Int(2, 0, 0), 1f);
        SerializedObject so = new SerializedObject(shortCharge.GetComponent<ChargeSettings>());
        so.FindProperty("maxChargeCells").intValue = 2;
        so.ApplyModifiedPropertiesWithoutUndo();
        Assert.IsTrue(Decide(new ChargeRule(), shortCharge, out _));
        Assert.AreEqual(2, shortCharge.Memory.TelegraphCells.Count);
    }

    // 7. 빗나간 돌진 → 허덕임 1, staggerEffect는 연결되어 있으면 1개 생성, 비어 있으면 오류 없음
    [Test]
    public void Charge_StaggerEffect()
    {
        EnemyController enemy = CreateChargeEnemy(ChargeStart + new Vector3Int(3, 1, 0), 1f);
        EnemyTelegraph.Begin(enemy.Memory, EnemyWindUp.Charge);
        enemy.Memory.WindUpDirection = Vector3Int.right;
        Assert.IsTrue(Decide(new ChargeRule(), enemy, out EnemyAction charge));
        Assert.AreEqual(0, charge.HitCount);
        Assert.AreEqual(1, enemy.Memory.StaggerTurnsRemaining);
        Assert.AreEqual(0, enemy.Memory.TelegraphCells.Count);

        Assert.IsNull(enemy.PlayStaggerEffect(), "empty effect");

        GameObject effectPrefab = Track(new GameObject("TestStaggerEffect"));
        SetObject(enemy.GetComponent<ChargeSettings>(), "staggerEffect", effectPrefab);
        GameObject spawned = enemy.PlayStaggerEffect();
        Assert.IsNotNull(spawned);
        Track(spawned);
    }

    // 8. 찌르기 예고: 칸 [사이, 플레이어]. 그 칸이나 사이 칸이면 MeleeAttack(1, 1.4), 벗어나면 Whiff. 난수 없음
    [Test]
    public void Thrust_TelegraphAndExecute()
    {
        EnemyController enemy = CreateGeneral(Center + new Vector3Int(0, 2, 0), 0.3f, 1f);
        ThrustRule rule = new ThrustRule();

        Assert.IsTrue(Decide(rule, enemy, out EnemyAction windUp));
        Assert.AreEqual(EnemyActionType.WindUp, windUp.Type);
        CollectionAssert.AreEqual(new[] { Center + Vector3Int.up, Center + new Vector3Int(0, 2, 0) },
            enemy.Memory.TelegraphCells);

        foreach (Vector3Int playerCell in new[] { Center + new Vector3Int(0, 2, 0), Center + Vector3Int.up })
        {
            EnemyTelegraph.Begin(enemy.Memory, EnemyWindUp.Thrust);
            enemy.Memory.TelegraphCells.Add(Center + Vector3Int.up);
            enemy.Memory.TelegraphCells.Add(Center + new Vector3Int(0, 2, 0));
            player.PlaceAtCell(playerCell);

            Random.State before = Random.state;
            Assert.IsTrue(Decide(rule, enemy, out EnemyAction thrust));
            Assert.IsTrue(before.Equals(Random.state), $"random used at {playerCell}");
            Assert.AreEqual(EnemyActionType.MeleeAttack, thrust.Type, $"{playerCell}");
            Assert.AreEqual(1.4f, thrust.DamageScale, 0.0001f);
        }

        EnemyTelegraph.Begin(enemy.Memory, EnemyWindUp.Thrust);
        enemy.Memory.TelegraphCells.Add(Center + Vector3Int.up);
        player.PlaceAtCell(Center + new Vector3Int(1, 2, 0));
        LogAssert.Expect(LogType.Log, "TestEnemy whiffs");
        Random.State beforeWhiff = Random.state;
        Assert.IsTrue(Decide(rule, enemy, out EnemyAction whiff));
        Assert.IsTrue(beforeWhiff.Equals(Random.state));
        Assert.AreEqual(EnemyActionType.Wait, whiff.Type);
        Assert.AreEqual(0, enemy.Memory.TelegraphCells.Count);
    }

    // 9. 내려찍기 칸: 상하좌우는 P와 수직 양옆, 대각선은 P와 ㄱ자 2칸. 벽 칸은 빠진다
    [Test]
    public void CrushingBlow_TelegraphCells()
    {
        EnemyController enemy = CreateGeneral(Center + Vector3Int.right, 1f, 0f);

        for (int x = -1; x <= 1; x++)
        {
            for (int y = -1; y <= 1; y++)
            {
                if (x == 0 && y == 0)
                    continue;

                Vector3Int d = new Vector3Int(x, y, 0);
                Vector3Int p = Center + d;
                Vector3Int[] expected = x == 0 || y == 0
                    ? new[] { p, p + new Vector3Int(y, x, 0), p - new Vector3Int(y, x, 0) }
                    : new[] { p, Center + new Vector3Int(x, 0, 0), Center + new Vector3Int(0, y, 0) };

                EnemyTelegraph.Begin(enemy.Memory, EnemyWindUp.CrushingBlow);
                CrushingBlowRule.AddBlowCells(enemy, p);
                CollectionAssert.AreEquivalent(expected, enemy.Memory.TelegraphCells, $"direction {d}");
            }
        }

        walls.SetTile(new Vector3Int(4, 4, 0), tile);
        EnemyTelegraph.Begin(enemy.Memory, EnemyWindUp.CrushingBlow);
        CrushingBlowRule.AddBlowCells(enemy, Center + Vector3Int.right);
        CollectionAssert.AreEquivalent(new[] { new Vector3Int(4, 3, 0), new Vector3Int(4, 2, 0) },
            enemy.Memory.TelegraphCells, "wall cell excluded");
    }

    // 10. 내려찍기 실행: 표시 칸 안이면 2.0배, 밖이면(인접이어도) Whiff
    [Test]
    public void CrushingBlow_ExecutesOnTelegraphCells()
    {
        EnemyController enemy = CreateGeneral(Center + Vector3Int.right, 1f, 0f);
        CrushingBlowRule rule = new CrushingBlowRule();
        Assert.IsTrue(Decide(rule, enemy, out EnemyAction windUp));
        Assert.AreEqual(EnemyActionType.WindUp, windUp.Type);
        Assert.AreEqual(3, enemy.Memory.TelegraphCells.Count);

        player.PlaceAtCell(new Vector3Int(4, 4, 0));
        Assert.IsTrue(Decide(rule, enemy, out EnemyAction blow));
        Assert.AreEqual(EnemyActionType.MeleeAttack, blow.Type);
        Assert.AreEqual(2f, blow.DamageScale, 0.0001f);

        EnemyTelegraph.Begin(enemy.Memory, EnemyWindUp.CrushingBlow);
        CrushingBlowRule.AddBlowCells(enemy, Center + Vector3Int.right);
        player.PlaceAtCell(Center + Vector3Int.left);   // 인접하지만 표시 칸 밖
        LogAssert.Expect(LogType.Log, "TestEnemy whiffs");
        Assert.IsTrue(Decide(rule, enemy, out EnemyAction whiff));
        Assert.AreEqual(EnemyActionType.Wait, whiff.Type);
    }

    // 11. 쿨타임 의미 유지: 내려찍기 T 기합 → T+1 실행 → T+2~T+4 없음 → T+5 후보
    [Test]
    public void CrushingBlow_CooldownTimeline()
    {
        EnemyController enemy = CreateGeneral(Center + Vector3Int.right, 1f, 0f);
        CrushingBlowRule rule = new CrushingBlowRule();

        Assert.IsTrue(Decide(rule, enemy, out _), "T");
        EnemyPerception.BeginTurn(enemy);
        Assert.IsTrue(Decide(rule, enemy, out EnemyAction blow), "T+1");
        Assert.AreEqual(EnemyActionType.MeleeAttack, blow.Type);

        for (int turn = 2; turn <= 4; turn++)
        {
            EnemyPerception.BeginTurn(enemy);
            Assert.AreEqual(0, Collect(rule, enemy).Count, $"T+{turn}");
        }

        EnemyPerception.BeginTurn(enemy);
        Assert.AreEqual(1, Collect(rule, enemy).Count, "T+5");
    }

    // 12. 소환 예고 칸: 고리 1부터 빈 칸 2개 (플레이어·적 칸 제외), 빈 칸이 없으면 후보 없음
    [Test]
    public void Summon_TelegraphCells()
    {
        EnemyController necro = CreateNecro(Center + Vector3Int.up);
        SetFloat(necro.gameObject.AddComponent<SummonSettings>(), "chance", 1f);
        EnemyController blocker = CreateEnemy(Center + Vector3Int.right, Center + Vector3Int.up);
        EnemyController.AllEnemies.Add(necro);
        EnemyController.AllEnemies.Add(blocker);

        Assert.IsTrue(Decide(new SummonRule(), necro, out EnemyAction windUp));
        Assert.AreEqual(EnemyActionType.WindUp, windUp.Type);
        CollectionAssert.AreEqual(new[] { Center + Vector3Int.down, Center + Vector3Int.left },
            necro.Memory.TelegraphCells);

        EnemyController.AllEnemies.Clear();
        EnemyController boxed = CreateNecro(new Vector3Int(6, 6, 0));
        SetFloat(boxed.gameObject.AddComponent<SummonSettings>(), "chance", 1f);
        for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
                if (x != 0 || y != 0)
                    walls.SetTile(Center + new Vector3Int(x, y, 0), tile);

        Assert.AreEqual(0, Collect(new SummonRule(), boxed).Count, "no free cell");
    }

    // 13. 소환 실행: 실제 EntitySpawner로 2마리 Hostile. 살아 있는 소환물 4이면 후보 없음, 죽으면 다시 후보
    [Test]
    public void Summon_ExecuteWithEntitySpawner()
    {
        EntitySpawner spawner = Track(new GameObject("TestSpawner")).AddComponent<EntitySpawner>();
        spawner.ConfigureMap(grid, walls, floor);
        SetObject(spawner, "playerPrefab", player);
        spawner.SpawnPlayer(new Vector3Int(3, 6, 0));

        EnemyController template = CreateEnemy(new Vector3Int(20, 20, 0), new Vector3Int(3, 6, 0));
        template.SetAlertState(EnemyAlertState.Unaware);
        EnemyController necro = CreateNecro(new Vector3Int(3, 6, 0));
        SummonSettings settings = necro.gameObject.AddComponent<SummonSettings>();
        SetFloat(settings, "chance", 1f);
        SetSummonEntries(settings, (template, 1));

        Assert.IsTrue(Decide(new SummonRule(), necro, out EnemyAction windUp));
        Assert.AreEqual(EnemyActionType.WindUp, windUp.Type);
        Assert.IsTrue(Decide(new SummonRule(), necro, out EnemyAction summonAction));
        Assert.AreEqual(EnemyActionType.Summon, summonAction.Type);

        necro.ExecuteSummon();
        foreach (EnemyController summon in necro.Memory.Summons)
            Track(summon.gameObject);

        Assert.AreEqual(2, necro.Memory.Summons.Count);
        foreach (EnemyController summon in necro.Memory.Summons)
        {
            Assert.IsTrue(summon.IsHostile);
            Assert.IsTrue(summon.Memory.AlertShared);
            SetHealth(summon.GetComponent<UnitStats>(), 1f);
        }
        Assert.AreEqual(0, necro.Memory.TelegraphCells.Count);

        for (int i = 0; i < 2; i++)
        {
            EnemyController extra = CreateEnemy(new Vector3Int(0, i, 0), player.CurrentCell);
            SetHealth(extra.GetComponent<UnitStats>(), 1f);
            necro.Memory.Summons.Add(extra);
        }

        necro.Memory.SummonCooldownRemaining = 0;
        Assert.AreEqual(0, Collect(new SummonRule(), necro).Count, "4 alive");

        Object.DestroyImmediate(necro.Memory.Summons[0].gameObject);
        Assert.AreEqual(1, Collect(new SummonRule(), necro).Count, "one died");
    }

    // 14. 소환 가중치: 경계와 분포 (40/30/20/10)
    [Test]
    public void Summon_WeightedPick()
    {
        EnemyController necro = CreateNecro(Center + new Vector3Int(3, 0, 0));
        SummonSettings settings = necro.gameObject.AddComponent<SummonSettings>();
        EnemyController sword = CreateEnemy(new Vector3Int(20, 0, 0), player.CurrentCell);
        EnemyController archer = CreateEnemy(new Vector3Int(21, 0, 0), player.CurrentCell);
        EnemyController dual = CreateEnemy(new Vector3Int(22, 0, 0), player.CurrentCell);
        EnemyController general = CreateEnemy(new Vector3Int(23, 0, 0), player.CurrentCell);
        SetSummonEntries(settings, (sword, 40), (archer, 30), (dual, 20), (general, 10));

        Assert.AreEqual(100, settings.TotalWeight);
        Assert.AreEqual(sword, settings.PickSummonPrefab(0));
        Assert.AreEqual(sword, settings.PickSummonPrefab(39));
        Assert.AreEqual(archer, settings.PickSummonPrefab(40));
        Assert.AreEqual(archer, settings.PickSummonPrefab(69));
        Assert.AreEqual(dual, settings.PickSummonPrefab(70));
        Assert.AreEqual(dual, settings.PickSummonPrefab(89));
        Assert.AreEqual(general, settings.PickSummonPrefab(90));
        Assert.AreEqual(general, settings.PickSummonPrefab(99));

        Random.InitState(1234);
        Dictionary<EnemyController, int> counts = new() { { sword, 0 }, { archer, 0 }, { dual, 0 }, { general, 0 } };
        const int picks = 4000;
        for (int i = 0; i < picks; i++)
            counts[settings.PickSummonPrefab(Random.Range(0, settings.TotalWeight))]++;

        Assert.AreEqual(0.4f, counts[sword] / (float)picks, Tolerance);
        Assert.AreEqual(0.3f, counts[archer] / (float)picks, Tolerance);
        Assert.AreEqual(0.2f, counts[dual] / (float)picks, Tolerance);
        Assert.AreEqual(0.1f, counts[general] / (float)picks, Tolerance);
    }

    // 15. 독: 칸 안이면 중독, 플레이어 턴 시작 4번 3씩, 5번째는 없음, 갱신은 중첩 없음, 대상이 죽으면 지움
    [Test]
    public void Poison_AppliesTicksAndRefreshes()
    {
        TurnManager turns = Track(new GameObject("TestTurnManager")).AddComponent<TurnManager>();
        PropertyInfo instance = typeof(TurnManager).GetProperty("Instance");
        instance.SetValue(null, turns);

        try
        {
            UnitStats playerStats = player.gameObject.AddComponent<UnitStats>();
            SetHealth(playerStats, 1f);
            int startHealth = playerStats.CurrentHealth;

            EnemyController necro = CreateNecro(Center + new Vector3Int(2, 0, 0));
            PoisonCloudSettings settings = necro.gameObject.AddComponent<PoisonCloudSettings>();
            SetFloat(settings, "chance", 1f);
            PoisonCloudRule rule = new PoisonCloudRule();

            Assert.IsTrue(Decide(rule, necro, out EnemyAction windUp));
            Assert.AreEqual(EnemyActionType.WindUp, windUp.Type);
            Assert.AreEqual(6, necro.Memory.TelegraphCells.Count);   // 중심 (6,3) 3x3 중 바닥 안 6칸 (중심 이동 전: 9)
            Assert.IsTrue(Decide(rule, necro, out _));

            EnemyPoisonTracker tracker = EnemyPoisonTracker.Instance;
            Track(EnemyDirector.Instance.gameObject);
            Assert.AreEqual(4, tracker.TurnsLeft(playerStats));

            for (int i = 1; i <= 5; i++)
            {
                RaiseEvent(turns, "UnitTurnStarted", playerStats, player.CurrentCell);
                int expected = startHealth - 3 * Mathf.Min(i, 4);
                Assert.AreEqual(expected, playerStats.CurrentHealth, $"tick {i}");
            }

            tracker.Apply(playerStats, 3, 4, null);
            RaiseEvent(turns, "UnitTurnStarted", playerStats, player.CurrentCell);
            tracker.Apply(playerStats, 3, 4, null);
            Assert.AreEqual(4, tracker.TurnsLeft(playerStats), "refreshed, not stacked");
            int beforeTick = playerStats.CurrentHealth;
            RaiseEvent(turns, "UnitTurnStarted", playerStats, player.CurrentCell);
            Assert.AreEqual(beforeTick - 3, playerStats.CurrentHealth, "single stack");

            UnitStats victim = Track(new GameObject("TestVictim")).AddComponent<UnitStats>();
            SetHealth(victim, 0.02f);
            tracker.Apply(victim, 3, 4, null);
            LogAssert.Expect(LogType.Error, new Regex("Destroy may not be called"));
            RaiseEvent(turns, "UnitTurnStarted", victim, Vector3Int.zero);
            Assert.AreEqual(0, tracker.TurnsLeft(victim), "dead target removed");
        }
        finally
        {
            instance.SetValue(null, null);
        }
    }

    // 16. 흡수: 들어간 피해만큼 회복, 최대 HP를 넘지 않음, 칸 밖이면 Whiff
    [Test]
    public void LifeDrain_HealsByDealtDamage()
    {
        UnitStats playerStats = player.gameObject.AddComponent<UnitStats>();
        SetHealth(playerStats, 1f);

        EnemyController necro = CreateNecro(Center + new Vector3Int(2, 0, 0));
        LifeDrainSettings settings = necro.gameObject.AddComponent<LifeDrainSettings>();
        SetFloat(settings, "chance", 1f);
        LifeDrainRule rule = new LifeDrainRule();
        UnitStats necroStats = necro.GetComponent<UnitStats>();
        necroStats.ApplyCalculatedDamage(50);

        Assert.IsTrue(Decide(rule, necro, out EnemyAction windUp));
        Assert.AreEqual(EnemyActionType.WindUp, windUp.Type);
        Assert.AreEqual(1, necro.Memory.TelegraphCells.Count);   // 플레이어 칸 1칸 (전: 십자 5칸)
        Assert.IsTrue(Decide(rule, necro, out EnemyAction drain));
        Assert.AreEqual(EnemyActionType.LifeDrain, drain.Type);
        Assert.AreEqual(1.2f, drain.DamageScale, 0.0001f);

        int playerBefore = playerStats.CurrentHealth;
        int healed = necro.ExecuteLifeDrain(drain.DamageScale);
        int dealt = playerBefore - playerStats.CurrentHealth;
        Assert.Greater(dealt, 0);
        Assert.AreEqual(dealt, healed);
        Assert.AreEqual(50 + dealt, necroStats.CurrentHealth);

        necroStats.Heal(necroStats.MaxHealth);
        necroStats.ApplyCalculatedDamage(2);
        int capped = necro.ExecuteLifeDrain(1.2f);
        Assert.AreEqual(2, capped, "heal is capped at max HP");
        Assert.AreEqual(necroStats.MaxHealth, necroStats.CurrentHealth);

        EnemyTelegraph.Begin(necro.Memory, EnemyWindUp.LifeDrain);
        necro.Memory.TelegraphCells.Add(Center);
        LogAssert.Expect(LogType.Log, "TestEnemy whiffs");
        Assert.IsTrue(Decide(rule, necro, out EnemyAction whiff));
        Assert.AreEqual(EnemyActionType.Wait, whiff.Type);
    }

    // 17. 거리 유지: 1~2 StepBack(합 0.6), 2~5 Hold 기본, 6 이상 후보 없음, 인접은 Melee 기본 + StepBack
    [Test]
    public void KeepDistance_Candidates()
    {
        EnemyController necro = CreateNecro(Center + new Vector3Int(2, 0, 0));
        necro.gameObject.AddComponent<KeepDistanceSettings>();

        CombatCandidates Gather()
        {
            CombatCandidates candidates = Collect(new KeepDistanceRule(), necro);
            new MeleeAttackRule().AddCandidates(new EnemyContext(necro, true), candidates);
            return candidates;
        }

        CombatCandidates two = Gather();
        CollectionAssert.AreEqual(new[] { "StepBack", "Hold" }, Labels(two), "distance 2");
        Assert.AreEqual(0.4f, CombatChoiceRule.RestWeight(two), 0.0001f);

        player.PlaceAtCell(Center + Vector3Int.right);
        CollectionAssert.AreEqual(new[] { "StepBack", "Attack" }, Labels(Gather()), "adjacent");

        player.PlaceAtCell(Center + new Vector3Int(3, 0, 0));
        CollectionAssert.AreEqual(new[] { "Hold" }, Labels(Gather()), "distance 3");

        necro.PlaceAtCell(new Vector3Int(0, 3, 0));
        player.PlaceAtCell(new Vector3Int(5, 3, 0));
        CollectionAssert.AreEqual(new[] { "Hold" }, Labels(Gather()), "distance 5");

        player.PlaceAtCell(new Vector3Int(6, 3, 0));
        Assert.AreEqual(0, Gather().Count, "distance 6");
    }

    // 18. 예고 중에는 실행 후보 하나만, 난수 없음
    [Test]
    public void Necro_PendingSkillOnlyAndNoRandom()
    {
        EnemyController necro = CreateNecro(Center + new Vector3Int(2, 0, 0));
        necro.gameObject.AddComponent<SummonSettings>();
        necro.gameObject.AddComponent<PoisonCloudSettings>();
        necro.gameObject.AddComponent<LifeDrainSettings>();
        necro.gameObject.AddComponent<KeepDistanceSettings>();
        EnemyTelegraph.Begin(necro.Memory, EnemyWindUp.PoisonCloud);
        necro.Memory.TelegraphCells.Add(Center + new Vector3Int(2, 0, 0));

        Random.State before = Random.state;
        EnemyAction action = DecideWith(BrainOf(NecroRuleSetPath), necro);
        Assert.IsTrue(before.Equals(Random.state));
        Assert.AreEqual(EnemyActionType.Wait, action.Type);
        Assert.AreEqual(0, necro.Memory.TelegraphCells.Count);

        CombatCandidates candidates = new CombatCandidates();
        EnemyTelegraph.Begin(necro.Memory, EnemyWindUp.LifeDrain);
        necro.Memory.TelegraphCells.Add(Center + new Vector3Int(2, 0, 0));
        foreach (ICombatOption rule in new ICombatOption[]
                 { new SummonRule(), new PoisonCloudRule(), new LifeDrainRule(), new KeepDistanceRule() })
            rule.AddCandidates(new EnemyContext(necro, true), candidates);
        CollectionAssert.AreEqual(new[] { "LifeDrain" }, Labels(candidates));
    }

    // 19. RuleSet과 프리팹 참조
    [Test]
    public void TelegraphNecro_RuleSetAndPrefabs()
    {
        EnemyRuleSet necroRules = AssetDatabase.LoadAssetAtPath<EnemyRuleSet>(NecroRuleSetPath);
        CollectionAssert.AreEqual(new[]
        {
            EnemyRuleId.Search, EnemyRuleId.Investigate, EnemyRuleId.Patrol, EnemyRuleId.HoldWhenHidden,
            EnemyRuleId.Summon, EnemyRuleId.PoisonCloud, EnemyRuleId.LifeDrain, EnemyRuleId.KeepDistance,
            EnemyRuleId.MeleeAttack, EnemyRuleId.Chase
        }, necroRules.Rules);
        Assert.AreEqual(15, (int)EnemyRuleId.Summon);
        Assert.AreEqual(18, (int)EnemyRuleId.KeepDistance);
        CollectionAssert.AreEqual(new[] { "SummonRule", "PoisonCloudRule", "LifeDrainRule", "KeepDistanceRule", "MeleeAttackRule" },
            OptionNames(BrainOf(NecroRuleSetPath)));

        foreach (string path in new[] { Gob4PrefabPath, GeneralPrefabPath, NecroPrefabPath })
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            EnemyTelegraphView view = prefab.GetComponent<EnemyTelegraphView>();
            Assert.IsNotNull(view, path);
            SerializedObject so = new SerializedObject(view);
            Object material = so.FindProperty("material").objectReferenceValue;
            Assert.AreEqual(TelegraphMaterialGuid, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(material)), path);
            Assert.AreEqual(prefab.GetComponent<EnemyController>(), so.FindProperty("enemy").objectReferenceValue, path);
        }

        ChargeSettings charge = AssetDatabase.LoadAssetAtPath<GameObject>(Gob4PrefabPath).GetComponent<ChargeSettings>();
        Assert.AreEqual(4, charge.MaxTriggerDistance);
        Assert.AreEqual(0.5f, charge.WindUpChance, 0.0001f);
        Assert.AreEqual("ParalyzeEffect", charge.StaggerEffect.name);

        GameObject necro = AssetDatabase.LoadAssetAtPath<GameObject>(NecroPrefabPath);
        Assert.AreEqual(necroRules, RuleSetOf(necro));
        SummonSettings summon = necro.GetComponent<SummonSettings>();
        Assert.AreEqual(4, summon.Entries.Count);
        string[] names = { "SkeletonSword", "SkeletonArcher", "SkeletonDual", "SkeletonGeneral" };
        int[] weights = { 40, 30, 20, 10 };
        for (int i = 0; i < 4; i++)
        {
            Assert.AreEqual(names[i], summon.Entries[i].prefab.name);
            Assert.AreEqual(weights[i], summon.Entries[i].weight);
        }
        Assert.AreEqual(2, summon.SummonCount);
        Assert.AreEqual(2, summon.MaxAliveSummons);   // Core cs:377 (전 4)
        Assert.AreEqual(0.35f, summon.Chance, 0.0001f);
        Assert.AreEqual(5, summon.CooldownTurns);   // Core cs:377 (전 6)

        PoisonCloudSettings poison = necro.GetComponent<PoisonCloudSettings>();
        Assert.AreEqual(0.3f, poison.Chance, 0.0001f);
        Assert.AreEqual(5, poison.Range);
        Assert.AreEqual(3, poison.DamagePerTurn);
        Assert.AreEqual(3, poison.Turns);   // Core cs:377 (전 4)
        Assert.AreEqual(4, poison.CooldownTurns);
        Assert.AreEqual("PoisonGasCloud_32px", poison.GasSprite.name);
        Assert.AreEqual(0.72f, poison.GasOpacity, 0.0001f);
        Assert.AreEqual(3, poison.GasRounds);
        Assert.AreEqual("PoisonEffect", poison.TickEffect.name, "2차 이펙트: 독 틱 연출 켬 (전: 비어 있음)");

        LifeDrainSettings drain = necro.GetComponent<LifeDrainSettings>();
        Assert.AreEqual(0.25f, drain.Chance, 0.0001f);
        Assert.AreEqual(4, drain.Range);
        Assert.AreEqual(1.2f, drain.DamageScale, 0.0001f);
        Assert.AreEqual(4, drain.CooldownTurns);   // Core cs:377 (전 3)

        KeepDistanceSettings keep = necro.GetComponent<KeepDistanceSettings>();
        Assert.AreEqual(2, keep.RetreatWithin);
        Assert.AreEqual(0.6f, keep.RetreatChance, 0.0001f);
        Assert.AreEqual(2, keep.HoldMin);
        Assert.AreEqual(5, keep.HoldMax);

        UnitStats stats = necro.GetComponent<UnitStats>();
        SerializedObject statsSo = new SerializedObject(stats);
        Assert.AreEqual(170, statsSo.FindProperty("maxHealth").intValue);   // Core cs:377 (전 150)
        Assert.AreEqual(17, statsSo.FindProperty("attack").intValue);   // Core cs:377 (전 14)
    }

    // 독 구름 연출: 실행 턴(맞든 빗나가든)에 예고 칸마다 독가스(불투명도 0.72)를 깔고, gasRounds 라운드 뒤 지운다
    [Test]
    public void PoisonCloud_GasOverlayLikeTrap()
    {
        TurnManager turns = Track(new GameObject("TestTurnManager")).AddComponent<TurnManager>();
        PropertyInfo instance = typeof(TurnManager).GetProperty("Instance");
        instance.SetValue(null, turns);

        Texture2D texture = new Texture2D(32, 32);
        created.Add(texture);
        Sprite gas = Sprite.Create(texture, new Rect(0, 0, 32, 32), new Vector2(0.5f, 0.5f), 32);
        created.Add(gas);

        try
        {
            EnemyController necro = CreateNecro(Center + new Vector3Int(2, 0, 0));
            PoisonCloudSettings settings = necro.gameObject.AddComponent<PoisonCloudSettings>();
            SetFloat(settings, "chance", 1f);
            SetObject(settings, "gasSprite", gas);
            PoisonCloudRule rule = new PoisonCloudRule();

            Assert.IsTrue(Decide(rule, necro, out _), "wind up");
            Assert.AreEqual(6, necro.Memory.TelegraphCells.Count);   // 중심 (6,3), 바닥 안 6칸 (전: 9)

            player.PlaceAtCell(new Vector3Int(0, 0, 0));   // 비켜 서도 구름은 깔린다
            LogAssert.Expect(LogType.Log, "TestEnemy whiffs");
            Assert.IsTrue(Decide(rule, necro, out _), "execute");

            EnemyPoisonTracker tracker = EnemyPoisonTracker.Instance;
            Track(EnemyDirector.Instance.gameObject);
            Assert.AreEqual(6, tracker.GasCellCount);

            SpriteRenderer[] views = tracker.GetComponentsInChildren<SpriteRenderer>();
            Assert.AreEqual(6, views.Length);
            foreach (SpriteRenderer view in views)
            {
                Assert.AreEqual(gas, view.sprite);
                Assert.AreEqual(0.72f, view.color.a, 0.0001f);
                Assert.AreEqual(3, view.sortingOrder, "floor order + 3, like trap gas");
            }

            RaiseEvent(turns, "RoundCompleted");
            RaiseEvent(turns, "RoundCompleted");
            Assert.AreEqual(6, tracker.GasCellCount, "still there after 2 rounds");
            RaiseEvent(turns, "RoundCompleted");
            Assert.AreEqual(0, tracker.GasCellCount, "gone after 3 rounds");
            Assert.AreEqual(0, tracker.GetComponentsInChildren<SpriteRenderer>().Length);
        }
        finally
        {
            instance.SetValue(null, null);
        }
    }

    // ══ Gob5(고블린 보스) 주술사: 화염구·번개·치유 + 분노 + 호위 ════════

    private const string Gob5RuleSetPath = "Assets/Data/Enemies/RuleSets/Gob5RuleSet.asset";
    private const string Gob5PrefabPath = "Assets/Prefabs/Enemies/Goblins/Gob5.prefab";

    // HP를 채운 적(기본 UnitStats: HP 100, 공격 10, 방어 2)
    private EnemyController CreateGob5(Vector3Int cell, Vector3Int playerCell)
    {
        EnemyController enemy = CreateEnemy(cell, playerCell);
        SetHealth(enemy.GetComponent<UnitStats>(), 1f);
        return enemy;
    }

    private EnemyController CreateFireballCaster(Vector3Int cell, Vector3Int playerCell)
    {
        EnemyController enemy = CreateGob5(cell, playerCell);
        SetFloat(enemy.gameObject.AddComponent<EnemyFireballSettings>(), "chance", 1f);
        return enemy;
    }

    private EnemyController CreateLightningCaster(Vector3Int cell, Vector3Int playerCell)
    {
        EnemyController enemy = CreateGob5(cell, playerCell);
        SetFloat(enemy.gameObject.AddComponent<LightningSettings>(), "chance", 1f);
        return enemy;
    }

    // 같은 무리에 넣고 HP 비율을 맞춘 무리원
    private EnemyController CreatePackMember(EnemyPack pack, Vector3Int cell, float healthRatio)
    {
        EnemyController member = CreateEnemy(cell, player.CurrentCell);
        SetHealth(member.GetComponent<UnitStats>(), healthRatio);
        member.JoinPack(pack, cell);
        return member;
    }

    // 플레이어 칸이 x 방향으로 길게 이어지도록 3행 바닥을 늘린다 (7x7 밖)
    private void ExtendRow3(int maxX)
    {
        for (int x = 7; x <= maxX; x++)
            floor.SetTile(new Vector3Int(x, 3, 0), tile);
    }

    private static UnitStats AddPlayerStats(PlayerController target)
    {
        UnitStats stats = target.gameObject.AddComponent<UnitStats>();
        SetHealth(stats, 1f);
        return stats;
    }

    // 1. 분노: HP 50% 초과 → 그대로, 50% 이하(경계 포함) → ×1.5, 설정 없음 → 그대로
    [Test]
    public void Gob5_BossRage_Apply()
    {
        EnemyController gob5 = CreateGob5(Center, Center + new Vector3Int(3, 0, 0));
        UnitStats stats = gob5.GetComponent<UnitStats>();
        stats.ApplyCalculatedDamage(80);
        Assert.AreEqual(0.3f, BossRage.Apply(0.3f, gob5), 0.0001f, "no settings");

        gob5.gameObject.AddComponent<BossRageSettings>();
        stats.Heal(100);
        Assert.AreEqual(0.3f, BossRage.Apply(0.3f, gob5), 0.0001f, "100%");

        stats.ApplyCalculatedDamage(49);
        Assert.AreEqual(0.3f, BossRage.Apply(0.3f, gob5), 0.0001f, "51%");

        stats.ApplyCalculatedDamage(1);
        Assert.AreEqual(0.45f, BossRage.Apply(0.3f, gob5), 0.0001f, "50% (boundary)");

        stats.ApplyCalculatedDamage(30);
        Assert.AreEqual(0.375f, BossRage.Apply(0.25f, gob5), 0.0001f, "20%");
    }

    // 2. 화염구 예고 조건: 거리 1 없음, 2·5 있음(.3), 6 없음, 벽에 시야 막힘 없음, 쿨 > 0 없음
    [Test]
    public void Gob5_Fireball_WindUpConditions()
    {
        Vector3Int start = new Vector3Int(0, 3, 0);
        EnemyController gob5 = CreateGob5(start, start + new Vector3Int(1, 0, 0));
        gob5.gameObject.AddComponent<EnemyFireballSettings>();
        FireballRule rule = new FireballRule();

        Assert.AreEqual(0, Collect(rule, gob5).Count, "distance 1");

        foreach (int distance in new[] { 2, 5 })
        {
            player.PlaceAtCell(start + new Vector3Int(distance, 0, 0));
            CombatCandidates candidates = Collect(rule, gob5);
            CollectionAssert.AreEqual(new[] { "FireballWindUp" }, Labels(candidates), $"distance {distance}");
            Assert.AreEqual(0.3f, candidates[0].Score, 0.0001f);
            Assert.AreEqual(EnemyActionType.WindUp, candidates[0].Action.Type);
        }

        player.PlaceAtCell(start + new Vector3Int(6, 0, 0));
        Assert.AreEqual(0, Collect(rule, gob5).Count, "distance 6");

        player.PlaceAtCell(start + new Vector3Int(3, 0, 0));
        walls.SetTile(start + new Vector3Int(1, 0, 0), tile);
        Assert.AreEqual(0, Collect(rule, gob5).Count, "line of sight blocked");
        walls.SetTile(start + new Vector3Int(1, 0, 0), null);
        Assert.AreEqual(1, Collect(rule, gob5).Count, "wall removed");

        gob5.Memory.FireballCooldownRemaining = 1;
        Assert.AreEqual(0, Collect(rule, gob5).Count, "cooldown");

        gob5.Memory.FireballCooldownRemaining = 0;
        Assert.AreEqual(0, Collect(rule, gob5, visible: false).Count, "hidden");
        gob5.SetAlertState(EnemyAlertState.Searching);
        Assert.AreEqual(0, Collect(rule, gob5).Count, "not hostile");
    }

    // 3. 화염구 예고 칸: 플레이어 칸 + 상하좌우, 벽 제외. 쿨 = N + 1
    [Test]
    public void Gob5_Fireball_TelegraphCells()
    {
        Vector3Int target = new Vector3Int(3, 3, 0);
        EnemyController gob5 = CreateFireballCaster(new Vector3Int(0, 3, 0), target);
        walls.SetTile(target + Vector3Int.up, tile);

        Assert.IsTrue(Decide(new FireballRule(), gob5, out EnemyAction windUp));
        Assert.AreEqual(EnemyActionType.WindUp, windUp.Type);
        Assert.AreEqual(target, windUp.TargetCell);
        Assert.AreEqual(EnemyWindUp.Fireball, gob5.Memory.PendingWindUp);
        CollectionAssert.AreEqual(new[]
        {
            target, target + Vector3Int.down, target + Vector3Int.left, target + Vector3Int.right
        }, gob5.Memory.TelegraphCells);
        Assert.AreEqual(4, gob5.Memory.FireballCooldownRemaining);
    }

    // 4. 화염구 다음 턴: 칸 안(중심·십자 끝) → SpellHit(1.3), 밖 → Whiff. 난수 없음, 실행 후 예고·칸 비움
    [Test]
    public void Gob5_Fireball_ExecutesOrWhiffs()
    {
        Vector3Int target = new Vector3Int(3, 3, 0);
        EnemyController gob5 = CreateFireballCaster(new Vector3Int(0, 3, 0), target);
        FireballRule rule = new FireballRule();

        (Vector3Int playerCell, EnemyActionType type, string label)[] cases =
        {
            (target, EnemyActionType.SpellHit, "Fireball"),
            (target + Vector3Int.right, EnemyActionType.SpellHit, "Fireball"),
            (target + new Vector3Int(1, 1, 0), EnemyActionType.Wait, "Whiff")
        };

        foreach ((Vector3Int playerCell, EnemyActionType type, string label) in cases)
        {
            player.PlaceAtCell(target);
            gob5.Memory.FireballCooldownRemaining = 0;
            Assert.IsTrue(Decide(rule, gob5, out _), "wind up");

            player.PlaceAtCell(playerCell);
            CollectionAssert.AreEqual(new[] { label }, Labels(Collect(rule, gob5)), playerCell.ToString());

            Random.State before = Random.state;
            Assert.IsTrue(Decide(rule, gob5, out EnemyAction action));
            Assert.IsTrue(before.Equals(Random.state), "no roll");
            Assert.AreEqual(type, action.Type, playerCell.ToString());
            if (type == EnemyActionType.SpellHit)
                Assert.AreEqual(1.3f, action.DamageScale, 0.0001f);
            Assert.AreEqual(EnemyWindUp.None, gob5.Memory.PendingWindUp);
            Assert.AreEqual(0, gob5.Memory.TelegraphCells.Count);
        }
    }

    // 5. 마법 피해: TakeDamage(round(10 × 1.3) = 13)과 같은 결과, 명중 판정 없음
    [Test]
    public void Gob5_SpellHit_DealsScaledDamage()
    {
        UnitStats playerStats = AddPlayerStats(player);
        UnitStats twin = Track(new GameObject("TestTwin")).AddComponent<UnitStats>();
        SetHealth(twin, 1f);
        int expected = twin.TakeDamage(13);

        EnemyController gob5 = CreateGob5(new Vector3Int(0, 3, 0), new Vector3Int(3, 3, 0));
        int before = playerStats.CurrentHealth;
        LogAssert.Expect(LogType.Log, $"TestEnemy spell hits {expected}");
        int dealt = gob5.ExecuteSpellHit(1.3f);

        Assert.AreEqual(expected, dealt);
        Assert.AreEqual(11, dealt, "13 - defense 2");
        Assert.AreEqual(before - dealt, playerStats.CurrentHealth);
    }

    // 6. 번개 일직선 판정: 8방향 후보, 정렬 안 됨·거리 7·사이 벽 → 없음, 사이 적 → 있음
    [Test]
    public void Gob5_Lightning_LineConditions()
    {
        EnemyController gob5 = CreateGob5(Center, Center);
        gob5.gameObject.AddComponent<LightningSettings>();
        LightningRule rule = new LightningRule();

        Vector3Int[] directions =
        {
            Vector3Int.up, Vector3Int.down, Vector3Int.left, Vector3Int.right,
            new(1, 1, 0), new(-1, -1, 0), new(-1, 1, 0), new(1, -1, 0)
        };
        foreach (Vector3Int direction in directions)
        {
            player.PlaceAtCell(Center + direction * 3);
            CombatCandidates candidates = Collect(rule, gob5);
            CollectionAssert.AreEqual(new[] { "LightningWindUp" }, Labels(candidates), direction.ToString());
            Assert.AreEqual(0.25f, candidates[0].Score, 0.0001f);
        }

        player.PlaceAtCell(Center + new Vector3Int(2, 1, 0));
        Assert.AreEqual(0, Collect(rule, gob5).Count, "not aligned (2,1)");

        Vector3Int start = new Vector3Int(0, 3, 0);
        ExtendRow3(7);
        gob5.PlaceAtCell(start);
        player.PlaceAtCell(start + new Vector3Int(6, 0, 0));
        Assert.AreEqual(1, Collect(rule, gob5).Count, "distance 6");
        player.PlaceAtCell(start + new Vector3Int(7, 0, 0));
        Assert.AreEqual(0, Collect(rule, gob5).Count, "distance 7");

        player.PlaceAtCell(start + new Vector3Int(3, 0, 0));
        walls.SetTile(start + new Vector3Int(2, 0, 0), tile);
        Assert.AreEqual(0, Collect(rule, gob5).Count, "wall between");
        walls.SetTile(start + new Vector3Int(2, 0, 0), null);

        CreateEnemy(start + new Vector3Int(1, 0, 0), player.CurrentCell);
        Assert.AreEqual(1, Collect(rule, gob5).Count, "enemy between does not block");

        gob5.Memory.LightningCooldownRemaining = 1;
        Assert.AreEqual(0, Collect(rule, gob5).Count, "cooldown");
    }

    // 7. 번개 예고 칸: 다음 칸부터 벽 앞까지 최대 8칸, 플레이어 칸을 지나 계속, 적 칸 포함
    [Test]
    public void Gob5_Lightning_TelegraphLine()
    {
        Vector3Int start = new Vector3Int(0, 3, 0);
        ExtendRow3(12);
        EnemyController gob5 = CreateLightningCaster(start, start + new Vector3Int(3, 0, 0));
        CreateEnemy(start + new Vector3Int(5, 0, 0), player.CurrentCell);
        LightningRule rule = new LightningRule();

        Assert.IsTrue(Decide(rule, gob5, out EnemyAction windUp));
        Assert.AreEqual(EnemyActionType.WindUp, windUp.Type);
        Assert.AreEqual(Vector3Int.right, gob5.Memory.WindUpDirection);
        Assert.AreEqual(8, gob5.Memory.TelegraphCells.Count, "max 8 cells");
        for (int i = 0; i < 8; i++)
            Assert.AreEqual(start + new Vector3Int(i + 1, 0, 0), gob5.Memory.TelegraphCells[i]);
        Assert.IsTrue(EnemyTelegraph.Contains(gob5.Memory, start + new Vector3Int(5, 0, 0)), "enemy cell included");
        Assert.AreEqual(5, gob5.Memory.LightningCooldownRemaining);

        // 벽 앞에서 멈춘다
        EnemyTelegraph.Clear(gob5.Memory);
        gob5.Memory.LightningCooldownRemaining = 0;
        walls.SetTile(start + new Vector3Int(6, 0, 0), tile);
        Assert.IsTrue(Decide(rule, gob5, out _));
        Assert.AreEqual(5, gob5.Memory.TelegraphCells.Count, "stops before wall");

        // 대각선: 바닥 끝(6,6)까지
        EnemyTelegraph.Clear(gob5.Memory);
        gob5.Memory.LightningCooldownRemaining = 0;
        gob5.PlaceAtCell(new Vector3Int(0, 0, 0));
        player.PlaceAtCell(new Vector3Int(2, 2, 0));
        Assert.IsTrue(Decide(rule, gob5, out _));
        Assert.AreEqual(new Vector3Int(1, 1, 0), gob5.Memory.WindUpDirection);
        Assert.AreEqual(6, gob5.Memory.TelegraphCells.Count, "diagonal to the floor edge");
        Assert.AreEqual(new Vector3Int(6, 6, 0), gob5.Memory.TelegraphCells[5]);
    }

    // 8. 번개 다음 턴: 칸 안 → SpellHit(1.5), 옆으로 비킴 → Whiff
    [Test]
    public void Gob5_Lightning_ExecutesOrWhiffs()
    {
        Vector3Int start = new Vector3Int(0, 3, 0);
        EnemyController gob5 = CreateLightningCaster(start, start + new Vector3Int(3, 0, 0));
        LightningRule rule = new LightningRule();

        Assert.IsTrue(Decide(rule, gob5, out _), "wind up");
        player.PlaceAtCell(start + new Vector3Int(4, 0, 0));   // 선 위에서 한 칸 뒤로 물러나도 맞는다
        Assert.IsTrue(Decide(rule, gob5, out EnemyAction hit));
        Assert.AreEqual(EnemyActionType.SpellHit, hit.Type);
        Assert.AreEqual(1.5f, hit.DamageScale, 0.0001f);
        Assert.AreEqual(0, gob5.Memory.TelegraphCells.Count);

        gob5.Memory.LightningCooldownRemaining = 0;
        player.PlaceAtCell(start + new Vector3Int(3, 0, 0));
        Assert.IsTrue(Decide(rule, gob5, out _), "wind up again");
        player.PlaceAtCell(start + new Vector3Int(3, 1, 0));
        Assert.IsTrue(Decide(rule, gob5, out EnemyAction whiff));
        Assert.AreEqual(EnemyActionType.Wait, whiff.Type);
        Assert.AreEqual(EnemyWindUp.None, gob5.Memory.PendingWindUp);
    }

    // 9. 치유 예고 조건: 모두 70% 초과 → 없음, 반경 3 안 무리원 70% 이하 → 후보(.2), 반경 4 → 없음, 무리 없음 + 자기 70% 이하 → 후보
    [Test]
    public void Gob5_PackHeal_Conditions()
    {
        Vector3Int bossCell = new Vector3Int(1, 3, 0);
        EnemyController gob5 = CreateGob5(bossCell, new Vector3Int(6, 6, 0));
        gob5.gameObject.AddComponent<PackHealSettings>();
        PackHealRule rule = new PackHealRule();
        Assert.AreEqual(0, Collect(rule, gob5).Count, "no pack, full HP");

        EnemyPack pack = new EnemyPack();
        gob5.JoinPack(pack, bossCell);
        CreatePackMember(pack, new Vector3Int(1, 5, 0), 1f);
        EnemyController hurt = CreatePackMember(pack, new Vector3Int(4, 3, 0), 0.71f);
        Assert.AreEqual(0, Collect(rule, gob5).Count, "all above 70%");

        hurt.GetComponent<UnitStats>().ApplyCalculatedDamage(1);   // 70%
        CombatCandidates candidates = Collect(rule, gob5);
        CollectionAssert.AreEqual(new[] { "HealWindUp" }, Labels(candidates), "ally at 70% in radius 3");
        Assert.AreEqual(0.2f, candidates[0].Score, 0.0001f);
        Assert.AreEqual(bossCell, candidates[0].Action.TargetCell);

        hurt.PlaceAtCell(new Vector3Int(5, 3, 0));
        Assert.AreEqual(0, Collect(rule, gob5).Count, "ally at radius 4");

        gob5.Memory.PackHealCooldownRemaining = 1;
        gob5.GetComponent<UnitStats>().ApplyCalculatedDamage(30);
        Assert.AreEqual(0, Collect(rule, gob5).Count, "cooldown");

        EnemyController alone = CreateGob5(new Vector3Int(0, 0, 0), new Vector3Int(6, 6, 0));
        alone.gameObject.AddComponent<PackHealSettings>();
        alone.GetComponent<UnitStats>().ApplyCalculatedDamage(30);
        Assert.AreEqual(1, Collect(rule, alone).Count, "no pack, self 70%");
    }

    // 10. 치유 예고: 칸 0개, PendingWindUp == PackHeal, 머리 위 "!!"
    [Test]
    public void Gob5_PackHeal_WindUpShowsMarkOnly()
    {
        EnemyController gob5 = CreateGob5(Center, new Vector3Int(6, 6, 0));
        SetFloat(gob5.gameObject.AddComponent<PackHealSettings>(), "chance", 1f);
        gob5.GetComponent<UnitStats>().ApplyCalculatedDamage(50);
        EnemyAlertIcon icon = gob5.gameObject.AddComponent<EnemyAlertIcon>();
        SetObject(icon, "enemy", gob5);
        MethodInfo tryGetMark = typeof(EnemyAlertIcon).GetMethod("TryGetMark", BindingFlags.NonPublic | BindingFlags.Instance);

        Assert.IsTrue(Decide(new PackHealRule(), gob5, out EnemyAction windUp));
        Assert.AreEqual(EnemyActionType.WindUp, windUp.Type);
        Assert.AreEqual(EnemyWindUp.PackHeal, gob5.Memory.PendingWindUp);
        Assert.AreEqual(0, gob5.Memory.TelegraphCells.Count, "no red cells");
        Assert.AreEqual(6, gob5.Memory.PackHealCooldownRemaining);

        object[] args = { null, null };
        Assert.IsTrue((bool)tryGetMark.Invoke(icon, args));
        Assert.AreEqual("!!", (string)args[0]);

        Assert.IsTrue(Decide(new PackHealRule(), gob5, out EnemyAction heal), "next turn");
        Assert.AreEqual(EnemyActionType.PackHeal, heal.Type);
        Assert.AreEqual(EnemyWindUp.None, gob5.Memory.PendingWindUp);
    }

    // 11. 치유 실행: 자기와 반경 안 무리원 각 round(MaxHP × .3) 회복, 반경 밖·죽은 무리원 그대로, 최대 HP를 넘지 않음
    [Test]
    public void Gob5_PackHeal_Execute()
    {
        Vector3Int bossCell = new Vector3Int(1, 3, 0);
        EnemyController gob5 = CreateGob5(bossCell, new Vector3Int(6, 6, 0));
        gob5.gameObject.AddComponent<PackHealSettings>();
        UnitStats bossStats = gob5.GetComponent<UnitStats>();
        bossStats.ApplyCalculatedDamage(50);

        EnemyPack pack = new EnemyPack();
        gob5.JoinPack(pack, bossCell);
        UnitStats near = CreatePackMember(pack, new Vector3Int(3, 3, 0), 0.5f).GetComponent<UnitStats>();
        UnitStats almostFull = CreatePackMember(pack, new Vector3Int(1, 6, 0), 0.9f).GetComponent<UnitStats>();
        UnitStats far = CreatePackMember(pack, new Vector3Int(5, 3, 0), 0.5f).GetComponent<UnitStats>();
        UnitStats dead = CreatePackMember(pack, new Vector3Int(2, 2, 0), 1f).GetComponent<UnitStats>();
        LogAssert.Expect(LogType.Error, new Regex("Destroy may not be called"));
        dead.ApplyCalculatedDamage(dead.MaxHealth);

        LogAssert.Expect(LogType.Log, "TestEnemy heals 3 pack members");
        Assert.AreEqual(3, gob5.ExecutePackHeal());

        Assert.AreEqual(80, bossStats.CurrentHealth, "self 50 + 30");
        Assert.AreEqual(80, near.CurrentHealth, "radius 2");
        Assert.AreEqual(100, almostFull.CurrentHealth, "capped at max");
        Assert.AreEqual(50, far.CurrentHealth, "radius 4 unchanged");
        Assert.AreEqual(0, dead.CurrentHealth, "dead unchanged");
    }

    // 12. 분노: 세 예고 점수 ×1.5, 합 1.125 > 1 → rest 0, 특수끼리 비율(.4/.333/.267)
    [Test]
    public void Gob5_Rage_SpecialSumOverOne()
    {
        EnemyController gob5 = CreateGob5(new Vector3Int(0, 3, 0), new Vector3Int(3, 3, 0));
        gob5.gameObject.AddComponent<EnemyFireballSettings>();
        gob5.gameObject.AddComponent<LightningSettings>();
        gob5.gameObject.AddComponent<PackHealSettings>();
        gob5.gameObject.AddComponent<KeepDistanceSettings>();
        gob5.gameObject.AddComponent<BossRageSettings>();

        CombatCandidates Gather()
        {
            CombatCandidates candidates = new CombatCandidates();
            foreach (ICombatOption rule in new ICombatOption[]
                     { new FireballRule(), new LightningRule(), new PackHealRule(), new KeepDistanceRule(), new MeleeAttackRule() })
                rule.AddCandidates(new EnemyContext(gob5, true), candidates);
            return candidates;
        }

        gob5.GetComponent<UnitStats>().ApplyCalculatedDamage(40);   // 60%: 분노 아님, 치유 조건(70% 이하)만 맞춤
        CombatCandidates calm = Gather();
        CollectionAssert.AreEqual(new[] { "FireballWindUp", "LightningWindUp", "HealWindUp", "Hold" }, Labels(calm));
        Assert.AreEqual(0.25f, CombatChoiceRule.RestWeight(calm), 0.0001f, "1 - .75");

        gob5.GetComponent<UnitStats>().ApplyCalculatedDamage(10);   // 50%: 분노
        CombatCandidates rage = Gather();
        Assert.AreEqual(0.45f, rage[0].Score, 0.0001f);
        Assert.AreEqual(0.375f, rage[1].Score, 0.0001f);
        Assert.AreEqual(0.3f, rage[2].Score, 0.0001f);
        Assert.AreEqual(0f, CombatChoiceRule.RestWeight(rage));
        Assert.AreEqual(3, CombatChoiceRule.CountChoices(rage, false, 0f));
        Assert.AreEqual(0, CombatChoiceRule.Pick(rage, false, 0f, 0.39f));
        Assert.AreEqual(1, CombatChoiceRule.Pick(rage, false, 0f, 0.41f));
        Assert.AreEqual(1, CombatChoiceRule.Pick(rage, false, 0f, 0.73f));
        Assert.AreEqual(2, CombatChoiceRule.Pick(rage, false, 0f, 0.74f));
        Assert.AreEqual(2, CombatChoiceRule.Pick(rage, false, 0f, 1f));
    }

    // 13. 예고 중에는 그 스킬의 실행 후보 하나만(KeepDistance 없음), 두뇌 결정에 난수 없음
    [Test]
    public void Gob5_PendingSkillOnlyAndNoRandom()
    {
        Vector3Int start = new Vector3Int(0, 3, 0);
        EnemyController gob5 = CreateGob5(start, start + new Vector3Int(2, 0, 0));
        gob5.gameObject.AddComponent<EnemyFireballSettings>();
        gob5.gameObject.AddComponent<LightningSettings>();
        gob5.gameObject.AddComponent<PackHealSettings>();
        gob5.gameObject.AddComponent<KeepDistanceSettings>();
        gob5.gameObject.AddComponent<BossRageSettings>();
        gob5.GetComponent<UnitStats>().ApplyCalculatedDamage(60);
        EnemyBrain brain = BrainOf(Gob5RuleSetPath);

        (EnemyWindUp kind, string label, EnemyActionType type)[] cases =
        {
            (EnemyWindUp.Fireball, "Fireball", EnemyActionType.SpellHit),
            (EnemyWindUp.Lightning, "Lightning", EnemyActionType.SpellHit),
            (EnemyWindUp.PackHeal, "PackHeal", EnemyActionType.PackHeal)
        };

        foreach ((EnemyWindUp kind, string label, EnemyActionType type) in cases)
        {
            EnemyTelegraph.Begin(gob5.Memory, kind);
            if (kind != EnemyWindUp.PackHeal)
                gob5.Memory.TelegraphCells.Add(player.CurrentCell);

            CombatCandidates candidates = new CombatCandidates();
            foreach (ICombatOption rule in new ICombatOption[]
                     { new FireballRule(), new LightningRule(), new PackHealRule(), new KeepDistanceRule(), new MeleeAttackRule() })
                rule.AddCandidates(new EnemyContext(gob5, true), candidates);
            CollectionAssert.AreEqual(new[] { label }, Labels(candidates), kind.ToString());

            Random.State before = Random.state;
            EnemyAction action = DecideWith(brain, gob5);
            Assert.IsTrue(before.Equals(Random.state), $"{kind}: no roll");
            Assert.AreEqual(type, action.Type, kind.ToString());
            Assert.AreEqual(EnemyWindUp.None, gob5.Memory.PendingWindUp);
        }
    }

    // 14. 쿨타임: T 예고 → T+1 실행 → T+2 ~ T+N 없음 → T+N+1 다시 예고 (세 스킬 각각)
    [Test]
    public void Gob5_CooldownTimelines()
    {
        Vector3Int start = new Vector3Int(0, 3, 0);
        EnemyController gob5 = CreateGob5(start, start + new Vector3Int(3, 0, 0));
        SetFloat(gob5.gameObject.AddComponent<EnemyFireballSettings>(), "chance", 1f);
        SetFloat(gob5.gameObject.AddComponent<LightningSettings>(), "chance", 1f);
        SetFloat(gob5.gameObject.AddComponent<PackHealSettings>(), "chance", 1f);
        gob5.GetComponent<UnitStats>().ApplyCalculatedDamage(50);

        (ICombatOption rule, int cooldown)[] skills =
        {
            (new FireballRule(), 3), (new LightningRule(), 4), (new PackHealRule(), 5)
        };

        foreach ((ICombatOption rule, int cooldown) in skills)
        {
            string name = rule.GetType().Name;
            Assert.IsTrue(Decide(rule, gob5, out EnemyAction windUp), $"{name} T");
            Assert.AreEqual(EnemyActionType.WindUp, windUp.Type, name);

            EnemyPerception.BeginTurn(gob5);
            Assert.IsTrue(Decide(rule, gob5, out EnemyAction execute), $"{name} T+1");
            Assert.AreNotEqual(EnemyActionType.WindUp, execute.Type, name);

            for (int turn = 2; turn <= cooldown; turn++)
            {
                EnemyPerception.BeginTurn(gob5);
                Assert.AreEqual(0, Collect(rule, gob5).Count, $"{name} T+{turn}");
            }

            EnemyPerception.BeginTurn(gob5);
            Assert.AreEqual(1, Collect(rule, gob5).Count, $"{name} T+{cooldown + 1}");
        }
    }

    // 15. 숨은 턴·Hostile 종료·사망: 새 예고 종류도 예고와 칸이 지워진다
    [Test]
    public void Gob5_TelegraphClearedOnHiddenTurnHostileEndAndDeath()
    {
        EnemyController hidden = CreateGob5(Center, Center + new Vector3Int(2, 0, 0));
        EnemyTelegraph.Begin(hidden.Memory, EnemyWindUp.Fireball);
        hidden.Memory.TelegraphCells.Add(Center + new Vector3Int(2, 0, 0));
        hidden.TakeHiddenTurn();
        Assert.AreEqual(EnemyWindUp.None, hidden.Memory.PendingWindUp, "hidden");
        Assert.AreEqual(0, hidden.Memory.TelegraphCells.Count, "hidden");

        EnemyController calm = CreateGob5(new Vector3Int(40, 40, 0), Center + new Vector3Int(2, 0, 0));
        calm.SetAlertState(EnemyAlertState.Unaware);
        EnemyTelegraph.Begin(calm.Memory, EnemyWindUp.Lightning);
        calm.Memory.TelegraphCells.Add(Center);
        EnemyPerception.BeginTurn(calm);
        Assert.AreEqual(EnemyWindUp.None, calm.Memory.PendingWindUp, "not hostile");
        Assert.AreEqual(0, calm.Memory.TelegraphCells.Count, "not hostile");

        EnemyController dying = CreateGob5(Center + new Vector3Int(-2, 0, 0), Center + new Vector3Int(2, 0, 0));
        InvokePrivate(dying, "Start");   // UnitStats.Died 구독
        EnemyTelegraph.Begin(dying.Memory, EnemyWindUp.PackHeal);
        RaiseEvent(dying.GetComponent<UnitStats>(), "Died");
        Assert.AreEqual(EnemyWindUp.None, dying.Memory.PendingWindUp, "death");
    }

    // 16. 호위: 보스 + 4마리가 같은 무리, 호위의 PatrolOrigin = 보스 칸, 방이 좁으면 들어가는 만큼, 해골 층은 없음
    [Test]
    public void Gob5_BossEscort_SpawnsPackAroundBoss()
    {
        EntitySpawner spawner = Track(new GameObject("TestSpawner")).AddComponent<EntitySpawner>();
        spawner.ConfigureMap(grid, walls, floor);
        SetObject(spawner, "playerPrefab", player);
        spawner.SpawnPlayer(new Vector3Int(6, 6, 0));

        EnemyController template = CreateEnemy(new Vector3Int(30, 30, 0), player.CurrentCell);
        template.SetAlertState(EnemyAlertState.Unaware);
        SerializedObject spawnerSo = new SerializedObject(spawner);
        SerializedProperty goblins = spawnerSo.FindProperty("goblinPrefabs");
        goblins.ClearArray();
        goblins.InsertArrayElementAtIndex(0);
        goblins.GetArrayElementAtIndex(0).objectReferenceValue = template;
        spawnerSo.ApplyModifiedPropertiesWithoutUndo();

        DungeonBuilder builder = Track(new GameObject("TestBuilder")).AddComponent<DungeonBuilder>();
        SetObject(builder, "floor", floor);
        SetObject(builder, "walls", walls);
        DungeonEntityPlacer placer = Track(new GameObject("TestPlacer")).AddComponent<DungeonEntityPlacer>();
        SetObject(placer, "dungeonBuilder", builder);
        SetObject(placer, "entitySpawner", spawner);
        SerializedObject placerSo = new SerializedObject(placer);
        placerSo.FindProperty("faction").enumValueIndex = (int)EnemyFaction.Goblin;
        placerSo.ApplyModifiedPropertiesWithoutUndo();
        Assert.AreEqual(4, placerSo.FindProperty("bossEscortCount").intValue, "default escort count");

        MethodInfo spawnEscort = typeof(DungeonEntityPlacer).GetMethod("SpawnBossEscort", BindingFlags.NonPublic | BindingFlags.Instance);
        // EditMode에서는 OnEnable이 불리지 않아 보스를 직접 목록에 넣는다 (실제 게임에서는 생성 때 들어감)
        int Escort(EnemyController boss, Vector3Int cell, DungeonMap map)
        {
            EnemyController.AllEnemies.Add(boss);
            int result = (int)spawnEscort.Invoke(placer, new object[] { boss, cell, map });
            if (boss.Pack != null)
            {
                for (int i = 1; i < boss.Pack.Members.Count; i++)
                    Track(boss.Pack.Members[i].gameObject);
            }
            return result;
        }

        DungeonMap roomy = new DungeonMap(20, 20, 0);
        roomy.Rooms.Add(new DungeonRoom(new RectInt(1, 1, 5, 5)));
        EnemyController boss = CreateGob5(Center, player.CurrentCell);
        Assert.AreEqual(4, Escort(boss, Center, roomy));
        Assert.IsNotNull(boss.Pack);
        Assert.AreEqual(5, boss.Pack.Members.Count, "boss + 4");
        Assert.AreEqual(boss, boss.Pack.Members[0]);
        for (int i = 1; i < 5; i++)
        {
            EnemyController escort = boss.Pack.Members[i];
            Assert.AreEqual(boss.Pack, escort.Pack);
            Assert.AreEqual(Center, escort.Memory.PatrolOrigin, "patrols around the boss");
            Assert.AreNotEqual(Center, escort.CurrentCell, "not on the boss cell");
            for (int j = 1; j < i; j++)
                Assert.AreNotEqual(boss.Pack.Members[j].CurrentCell, escort.CurrentCell, "one escort per cell");
            Assert.LessOrEqual(EnemyController.GridDistance(escort.CurrentCell, Center), 2, "near the boss");
        }

        DungeonMap narrow = new DungeonMap(20, 20, 0);
        narrow.Rooms.Add(new DungeonRoom(new RectInt(0, 0, 2, 1)));
        EnemyController smallBoss = CreateGob5(new Vector3Int(0, 0, 0), player.CurrentCell);
        Assert.AreEqual(1, Escort(smallBoss, new Vector3Int(0, 0, 0), narrow), "only one free cell (1,0)");
        Assert.AreEqual(2, smallBoss.Pack.Members.Count);

        placerSo.FindProperty("faction").enumValueIndex = (int)EnemyFaction.Skeleton;
        placerSo.ApplyModifiedPropertiesWithoutUndo();
        EnemyController necro = CreateGob5(new Vector3Int(0, 6, 0), player.CurrentCell);
        Assert.AreEqual(0, Escort(necro, new Vector3Int(0, 6, 0), roomy), "skeleton floor");
        Assert.IsNull(necro.Pack);
    }

    // 17. RuleSet 순서, Gob5 프리팹 연결, 설정 5개 값, 예고 표시 재질, 스탯 20/10/2 그대로
    [Test]
    public void Gob5_RuleSetAndPrefab()
    {
        EnemyRuleSet rules = AssetDatabase.LoadAssetAtPath<EnemyRuleSet>(Gob5RuleSetPath);
        CollectionAssert.AreEqual(new[]
        {
            EnemyRuleId.Search, EnemyRuleId.Investigate, EnemyRuleId.Patrol, EnemyRuleId.HoldWhenHidden,
            EnemyRuleId.Fireball, EnemyRuleId.Lightning, EnemyRuleId.PackHeal, EnemyRuleId.KeepDistance,
            EnemyRuleId.MeleeAttack, EnemyRuleId.Chase
        }, rules.Rules);
        Assert.AreEqual(18, (int)EnemyRuleId.KeepDistance);
        Assert.AreEqual(19, (int)EnemyRuleId.Fireball);
        Assert.AreEqual(20, (int)EnemyRuleId.Lightning);
        Assert.AreEqual(21, (int)EnemyRuleId.PackHeal);
        CollectionAssert.AreEqual(new[] { "FireballRule", "LightningRule", "PackHealRule", "KeepDistanceRule", "MeleeAttackRule" },
            OptionNames(BrainOf(Gob5RuleSetPath)));

        GameObject gob5 = AssetDatabase.LoadAssetAtPath<GameObject>(Gob5PrefabPath);
        Assert.AreEqual(rules, RuleSetOf(gob5));

        EnemyFireballSettings fireball = gob5.GetComponent<EnemyFireballSettings>();
        Assert.AreEqual(0.35f, fireball.Chance, 0.0001f);   // Core cs:377 (전 0.3)
        Assert.AreEqual(2, fireball.MinRange);
        Assert.AreEqual(5, fireball.MaxRange);
        Assert.AreEqual(1.3f, fireball.DamageScale, 0.0001f);
        Assert.AreEqual(3, fireball.CooldownTurns);
        Assert.AreEqual("MagicEffect", fireball.CastEffect.name);
        Assert.AreEqual("ArcaneImpact", fireball.ImpactEffect.name, "2차 이펙트: 4인자 SpawnEffect로 재생 (전: 비어 있음)");
        Assert.AreEqual("FireballMissile", fireball.MissileEffect.name);

        LightningSettings lightning = gob5.GetComponent<LightningSettings>();
        Assert.AreEqual(0.35f, lightning.Chance, 0.0001f);   // Core cs:377 (전 0.25)
        Assert.AreEqual(6, lightning.MaxTriggerDistance);
        Assert.AreEqual(8, lightning.MaxLineCells);
        Assert.AreEqual(1.5f, lightning.DamageScale, 0.0001f);
        Assert.AreEqual(4, lightning.CooldownTurns);
        Assert.AreEqual("MagicEffect", lightning.CastEffect.name);
        Assert.AreEqual("ArcaneImpact", lightning.ImpactEffect.name, "2차 이펙트 (전: 비어 있음)");

        PackHealSettings heal = gob5.GetComponent<PackHealSettings>();
        Assert.AreEqual(0.2f, heal.Chance, 0.0001f);
        Assert.AreEqual(3, heal.Radius);
        // Core cs:377 재조정 (전 0.7 / 0.3 / 5)
        Assert.AreEqual(0.5f, heal.TriggerHealthRatio, 0.0001f);
        Assert.AreEqual(0.2f, heal.HealRatio, 0.0001f);
        Assert.AreEqual(6, heal.CooldownTurns);
        Assert.AreEqual("Buff_AnimEffect", heal.CastEffect.name);
        Assert.AreEqual("HealEffect", heal.HealEffect.name);

        KeepDistanceSettings keep = gob5.GetComponent<KeepDistanceSettings>();
        Assert.AreEqual(2, keep.RetreatWithin);
        Assert.AreEqual(0.6f, keep.RetreatChance, 0.0001f);
        Assert.AreEqual(2, keep.HoldMin);
        Assert.AreEqual(5, keep.HoldMax);

        BossRageSettings rage = gob5.GetComponent<BossRageSettings>();
        Assert.AreEqual(0.5f, rage.HealthRatio, 0.0001f);
        Assert.AreEqual(1.5f, rage.ChanceMultiplier, 0.0001f);

        EnemyTelegraphView view = gob5.GetComponent<EnemyTelegraphView>();
        SerializedObject viewSo = new SerializedObject(view);
        Object material = viewSo.FindProperty("material").objectReferenceValue;
        Assert.AreEqual(TelegraphMaterialGuid, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(material)));
        Assert.AreEqual(gob5.GetComponent<EnemyController>(), viewSo.FindProperty("enemy").objectReferenceValue);

        SerializedObject statsSo = new SerializedObject(gob5.GetComponent<UnitStats>());
        // Core cs:377 재조정 (전 20 / 10 / 2)
        Assert.AreEqual(140, statsSo.FindProperty("maxHealth").intValue);
        Assert.AreEqual(15, statsSo.FindProperty("attack").intValue);
        Assert.AreEqual(4, statsSo.FindProperty("defense").intValue);
        Assert.IsFalse(new SerializedObject(gob5.GetComponent<EnemyController>()).FindProperty("logCombatScores").boolValue);
    }

    [UnityTest, Explicit("할당 측정: 이름을 지정해서 실행"), Category("Perf")]
    public IEnumerator Alloc_Gob5Skills()
    {
        Vector3Int start = new Vector3Int(0, 3, 0);
        EnemyController enemy = CreateGob5(start, start + new Vector3Int(3, 0, 0));
        enemy.gameObject.AddComponent<EnemyFireballSettings>();
        enemy.gameObject.AddComponent<LightningSettings>();
        enemy.gameObject.AddComponent<PackHealSettings>();
        enemy.gameObject.AddComponent<KeepDistanceSettings>();
        enemy.gameObject.AddComponent<BossRageSettings>();
        enemy.GetComponent<UnitStats>().ApplyCalculatedDamage(50);   // 분노 + 치유 조건

        // 무리원 4마리(모두 HP 가득)를 돌아야 NeedsHeal의 for 루프 할당도 잰다
        EnemyPack pack = new EnemyPack();
        enemy.JoinPack(pack, start);
        CreatePackMember(pack, new Vector3Int(0, 5, 0), 1f);
        CreatePackMember(pack, new Vector3Int(1, 5, 0), 1f);
        CreatePackMember(pack, new Vector3Int(0, 1, 0), 1f);
        CreatePackMember(pack, new Vector3Int(1, 1, 0), 1f);

        CombatChoiceRule choice = new CombatChoiceRule(new ICombatOption[]
        {
            new FireballRule(), new LightningRule(), new PackHealRule(), new KeepDistanceRule(), new MeleeAttackRule()
        });
        EnemyMemory memory = enemy.Memory;
        yield return AssertNoAllocation("Gob5 (Fireball/Lightning/PackHeal/KeepDistance 예고 선택, 분노, 무리 5)", choice, enemy, () =>
        {
            EnemyTelegraph.Clear(memory);
            memory.FireballCooldownRemaining = 0;
            memory.LightningCooldownRemaining = 0;
            memory.PackHealCooldownRemaining = 0;
        });
    }

    // ══ SkeletonGeneral 내려찍기·찌르기 전사 스킬 이펙트 ════════

    private const string CrushingBlowFxPath = "Assets/Prefabs/Effects/Skills/Weapon/WarriorCrushingBlowFX.prefab";
    private const string ThrustFxPath = "Assets/Prefabs/Effects/Skills/Weapon/WarriorThrustFX.prefab";
    private const string ParalyzeFxPath = "Assets/Prefabs/Effects/Debuffs/ParalyzeEffect.prefab";

    // 씬에 생긴 SkillEffectView 이펙트를 모두 찾아 정리 목록에 넣고 돌려준다 (편집 모드라 스스로 지워지지 않음)
    private SkillEffectView[] TakeSpawnedSkillEffects()
    {
        SkillEffectView[] views = Object.FindObjectsByType<SkillEffectView>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (SkillEffectView view in views)
            Track(view.gameObject);
        return views;
    }

    // 1~3. 방향 있는 SpawnEffect: null → null, SkillEffectView 프리팹 → to에 1개, 아닌 프리팹 → 기존처럼 to에 1개
    [Test]
    public void SwingFx_SpawnEffectOverload()
    {
        Vector3 from = new Vector3(1f, 2f, 0f);
        Vector3 to = new Vector3(2f, 2f, 0f);
        Assert.IsNull(EnemyController.SpawnEffect(null, from, to, Color.white));

        GameObject thrust = Track(EnemyController.SpawnEffect(AssetDatabase.LoadAssetAtPath<GameObject>(ThrustFxPath), from, to, Color.white));
        Assert.AreEqual(to, thrust.transform.position);
        Assert.IsTrue(thrust.TryGetComponent(out SkillEffectView _));
        Assert.AreEqual(1, TakeSpawnedSkillEffects().Length);

        GameObject paralyze = Track(EnemyController.SpawnEffect(AssetDatabase.LoadAssetAtPath<GameObject>(ParalyzeFxPath), from, to, Color.white));
        Assert.AreEqual(to, paralyze.transform.position);
        Assert.IsFalse(paralyze.TryGetComponent(out SkillEffectView _));
        Assert.IsTrue(paralyze.TryGetComponent(out AttackEffect _));
    }

    // 4·6. 내려찍기: 기합 턴에는 없음, 실행 턴에 맞힘·빗나감 모두 예고 중심 칸(P) 중심에 1개, 비어 있으면 없음
    [Test]
    public void SwingFx_CrushingBlowAtTelegraphCenter()
    {
        Vector3Int target = Center + Vector3Int.right;
        EnemyController general = CreateGeneral(target, 1f, 0f);
        CrushingBlowSettings settings = general.GetComponent<CrushingBlowSettings>();
        SetObject(settings, "swingEffect", AssetDatabase.LoadAssetAtPath<GameObject>(CrushingBlowFxPath));
        CrushingBlowRule rule = new CrushingBlowRule();
        Vector3 expected = grid.GetCellCenterWorld(target);

        foreach (Vector3Int playerCell in new[] { target, Center + new Vector3Int(-2, 0, 0) })
        {
            player.PlaceAtCell(target);
            general.Memory.CrushingBlowCooldownRemaining = 0;
            Assert.IsTrue(Decide(rule, general, out EnemyAction windUp));
            Assert.AreEqual(EnemyActionType.WindUp, windUp.Type);
            Assert.AreEqual(0, TakeSpawnedSkillEffects().Length, "no effect on the wind-up turn");

            player.PlaceAtCell(playerCell);
            Assert.IsTrue(Decide(rule, general, out EnemyAction execute));
            SkillEffectView[] spawned = TakeSpawnedSkillEffects();
            Assert.AreEqual(1, spawned.Length, $"player at {playerCell} ({execute.Type})");
            Assert.AreEqual(expected, spawned[0].transform.position);
            Assert.AreEqual(0, general.Memory.TelegraphCells.Count);
            Assert.AreEqual(EnemyWindUp.None, general.Memory.PendingWindUp);
            Object.DestroyImmediate(spawned[0].gameObject);
        }

        SetObject(settings, "swingEffect", null);
        player.PlaceAtCell(target);
        general.Memory.CrushingBlowCooldownRemaining = 0;
        Decide(rule, general, out _);
        Assert.IsTrue(Decide(rule, general, out EnemyAction blow));
        Assert.AreEqual(EnemyActionType.MeleeAttack, blow.Type);
        Assert.AreEqual(0, TakeSpawnedSkillEffects().Length, "empty swingEffect");
    }

    // 5·6. 찌르기: 상하좌우 각각 장군 위치 + 방향 × 1.3에 1개, 맞힘·빗나감 모두, 예고 턴에는 없음
    [Test]
    public void SwingFx_ThrustInFrontOfGeneral()
    {
        EnemyController general = CreateGeneral(Center + new Vector3Int(0, 2, 0), 0f, 1f);
        ThrustSettings settings = general.GetComponent<ThrustSettings>();
        SetObject(settings, "swingEffect", AssetDatabase.LoadAssetAtPath<GameObject>(ThrustFxPath));
        ThrustRule rule = new ThrustRule();
        Vector3 origin = general.transform.position;

        foreach (Vector3Int direction in EnemyController.CardinalDirectionArray)
        {
            Vector3Int side = new Vector3Int(direction.y, direction.x, 0);
            foreach (Vector3Int playerCell in new[] { Center + direction * 2, Center + direction * 2 + side })
            {
                player.PlaceAtCell(Center + direction * 2);
                general.Memory.ThrustCooldownRemaining = 0;
                Assert.IsTrue(Decide(rule, general, out EnemyAction windUp), $"{direction}");
                Assert.AreEqual(EnemyActionType.WindUp, windUp.Type);
                Assert.AreEqual(0, TakeSpawnedSkillEffects().Length, "no effect on the wind-up turn");

                player.PlaceAtCell(playerCell);
                Assert.IsTrue(Decide(rule, general, out EnemyAction execute));
                SkillEffectView[] spawned = TakeSpawnedSkillEffects();
                Assert.AreEqual(1, spawned.Length, $"{direction}, player at {playerCell} ({execute.Type})");
                Vector3 expected = origin + (Vector3)direction * 1.3f;
                Assert.Less(Vector3.Distance(expected, spawned[0].transform.position), 0.0001f, $"{direction}");
                Assert.AreEqual(0, general.Memory.TelegraphCells.Count);
                Object.DestroyImmediate(spawned[0].gameObject);
            }
        }
    }

    // 8. 프리팹: 두 swingEffect, swingOffset 1.3, 장군 피격 이펙트는 그대로 SmallImpact
    [Test]
    public void SwingFx_GeneralPrefabReferences()
    {
        GameObject general = AssetDatabase.LoadAssetAtPath<GameObject>(GeneralPrefabPath);

        GameObject blowFx = general.GetComponent<CrushingBlowSettings>().SwingEffect;
        Assert.AreEqual("7b6d12ffd78fc5c6ef7fb39b77850495", AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(blowFx)));
        ThrustSettings thrust = general.GetComponent<ThrustSettings>();
        Assert.AreEqual("294afd8f39441286b9b5c7fe5d5c5d79", AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(thrust.SwingEffect)));
        Assert.AreEqual(1.3f, thrust.SwingOffset, 0.0001f);
        Assert.IsTrue(blowFx.TryGetComponent(out SkillEffectView _));
        Assert.IsTrue(thrust.SwingEffect.TryGetComponent(out SkillEffectView _));

        UnitImpactFeedback feedback = general.GetComponentInChildren<UnitImpactFeedback>(true);
        Object impact = new SerializedObject(feedback).FindProperty("impactEffect").objectReferenceValue;
        Assert.AreEqual("SmallImpact", impact.name);
    }

    // ══ 네크로맨서 밸런스: 일반 몫 보장 + 소환 사거리 + 독·흡수 모양 ════════

    private static readonly float[] NecroAdjacentScores = { 0.35f, 0.30f, 0.25f, 0.6f };

    // 소환·독·흡수·거리 유지 설정을 붙인 네크로 (necroCell에, 플레이어는 playerCell)
    private EnemyController CreateNecroWithSkills(Vector3Int necroCell, Vector3Int playerCell, float minBasicShare)
    {
        EnemyController necro = CreateEnemy(necroCell, playerCell);
        SetHealth(necro.GetComponent<UnitStats>(), 1f);
        necro.gameObject.AddComponent<SummonSettings>();
        necro.gameObject.AddComponent<PoisonCloudSettings>();
        necro.gameObject.AddComponent<LifeDrainSettings>();
        necro.gameObject.AddComponent<KeepDistanceSettings>();
        if (minBasicShare > 0f)
            SetFloat(necro.gameObject.AddComponent<CombatBalanceSettings>(), "minBasicShare", minBasicShare);
        return necro;
    }

    private static CombatChoiceRule NecroChoice()
    {
        return new CombatChoiceRule(new ICombatOption[]
        {
            new SummonRule(), new PoisonCloudRule(), new LifeDrainRule(), new KeepDistanceRule(), new MeleeAttackRule()
        });
    }

    private static void ResetNecroSkills(EnemyMemory memory)
    {
        EnemyTelegraph.Clear(memory);
        memory.SummonCooldownRemaining = 0;
        memory.PoisonCloudCooldownRemaining = 0;
        memory.LifeDrainCooldownRemaining = 0;
    }

    // 1. SpecialScale: 합 1.5·.3 → .4667, 합 .7 → 1, 합 .9 → .7778, share 0 → 1, 특수 없음 → 1
    [Test]
    public void Balance_SpecialScale()
    {
        Assert.AreEqual(0.4667f, CombatChoiceRule.SpecialScale(Candidates(NecroAdjacentScores), 0.3f), 0.001f);
        Assert.AreEqual(1f, CombatChoiceRule.SpecialScale(Candidates(0.35f, 0.35f), 0.3f), 0.0001f);
        Assert.AreEqual(0.7778f, CombatChoiceRule.SpecialScale(Candidates(0.35f, 0.30f, 0.25f), 0.3f), 0.001f);
        Assert.AreEqual(1f, CombatChoiceRule.SpecialScale(Candidates(NecroAdjacentScores), 0f));

        CombatCandidates basicOnly = new CombatCandidates();
        basicOnly.TryAddBasic(null, EnemyAction.MeleeAttack(), "Attack");
        Assert.AreEqual(1f, CombatChoiceRule.SpecialScale(basicOnly, 0.3f));
    }

    // 2. 배율 RestWeight: 합 1.5·scale → .30, 기본 인자는 기존 값(0)
    [Test]
    public void Balance_RestWeightWithScale()
    {
        CombatCandidates candidates = Candidates(NecroAdjacentScores);
        float scale = CombatChoiceRule.SpecialScale(candidates, 0.3f);
        Assert.AreEqual(0.30f, CombatChoiceRule.RestWeight(candidates, scale), 0.0001f);
        Assert.AreEqual(0f, CombatChoiceRule.RestWeight(candidates));
        Assert.AreEqual(0.65f, CombatChoiceRule.RestWeight(Candidates(0.35f)), 0.0001f, "default scale unchanged");
    }

    // 3. Pick 경계: 줄인 가중치 [.163, .14, .117, .28] + 기본 .30. 특수 비율 7:6:5:12 그대로
    [Test]
    public void Balance_PickBoundaries()
    {
        CombatCandidates candidates = Candidates(NecroAdjacentScores);
        candidates.TryAddBasic(null, EnemyAction.MeleeAttack(), "Attack");
        float scale = CombatChoiceRule.SpecialScale(candidates, 0.3f);

        Assert.AreEqual(5, CombatChoiceRule.CountChoices(candidates, false, 0f, scale));
        Assert.AreEqual(4, CombatChoiceRule.CountChoices(candidates, false, 0f), "default: basic share 0");

        // 누적 경계: .1633 / .3033 / .42 / .70 / 1.0
        (float roll, int expected)[] cases =
        {
            (0f, 0), (0.16f, 0), (0.17f, 1), (0.30f, 1), (0.31f, 2), (0.41f, 2), (0.43f, 3),
            (0.69f, 3), (0.71f, 4), (0.99f, 4), (1f, 4)
        };
        foreach ((float roll, int expected) in cases)
            Assert.AreEqual(expected, CombatChoiceRule.Pick(candidates, false, 0f, roll, scale), $"roll {roll}");
    }

    // 5. 네크로 인접·쿨 0: 로그의 Attack 가중치 .30 + cap 표시, 시드 고정 4000회 Attack 30% ± 3%
    [Test]
    public void Balance_NecroAdjacentAttackShare()
    {
        EnemyController necro = CreateNecroWithSkills(Center, Center + Vector3Int.right, 0.3f);
        CombatChoiceRule choice = NecroChoice();

        SetBool(necro, "logCombatScores", true);
        Random.InitState(42);
        LogAssert.Expect(LogType.Log, new Regex(
            @"SummonWindUp 0\.16 \| PoisonWindUp 0\.14 \| DrainWindUp 0\.12 \| StepBack 0\.28 \| Attack 0\.30 → .* \[cap ×0\.47\]"));
        choice.TryDecide(new EnemyContext(necro, true), out _);
        SetBool(necro, "logCombatScores", false);

        Random.InitState(1234);
        int attacks = 0;
        for (int i = 0; i < 4000; i++)
        {
            ResetNecroSkills(necro.Memory);
            Assert.IsTrue(choice.TryDecide(new EnemyContext(necro, true), out EnemyAction action));
            if (action.Type == EnemyActionType.MeleeAttack)
                attacks++;
        }

        Assert.AreEqual(0.30f, attacks / 4000f, Tolerance);
    }

    // 6. CombatBalanceSettings가 없는 적: 같은 난수에서 결과가 변경 전 계산(기본 인자)과 같다
    [Test]
    public void Balance_NoSettings_SameAsBefore()
    {
        EnemyController guard = CreateGuardEnemy(Center + Vector3Int.right, 0.3f);
        AssertSameAsOldChoice(guard, new CombatChoiceRule(new ICombatOption[] { new GuardRule(), new MeleeAttackRule() }), null);
        Object.DestroyImmediate(guard.gameObject);

        EnemyController necro = CreateNecroWithSkills(Center, Center + Vector3Int.right, 0f);
        AssertSameAsOldChoice(necro, NecroChoice(), () => ResetNecroSkills(necro.Memory));
        Object.DestroyImmediate(necro.gameObject);

        Vector3Int start = new Vector3Int(0, 3, 0);
        EnemyController gob5 = CreateGob5(start, start + new Vector3Int(2, 0, 0));
        gob5.gameObject.AddComponent<EnemyFireballSettings>();
        gob5.gameObject.AddComponent<LightningSettings>();
        gob5.gameObject.AddComponent<PackHealSettings>();
        gob5.gameObject.AddComponent<KeepDistanceSettings>();
        gob5.GetComponent<UnitStats>().ApplyCalculatedDamage(40);
        CombatChoiceRule gob5Choice = new CombatChoiceRule(new ICombatOption[]
            { new FireballRule(), new LightningRule(), new PackHealRule(), new KeepDistanceRule(), new MeleeAttackRule() });
        AssertSameAsOldChoice(gob5, gob5Choice, () =>
        {
            EnemyTelegraph.Clear(gob5.Memory);
            gob5.Memory.FireballCooldownRemaining = 0;
            gob5.Memory.LightningCooldownRemaining = 0;
            gob5.Memory.PackHealCooldownRemaining = 0;
        });
    }

    // 같은 Random 상태에서 "변경 전 계산(기본 인자 함수)"과 실제 TryDecide가 고른 후보가 같은지 300번 비교한다
    private static void AssertSameAsOldChoice(EnemyController enemy, CombatChoiceRule choice, Action reset)
    {
        Random.InitState(7);
        CombatCandidates candidates = new CombatCandidates();

        for (int i = 0; i < 300; i++)
        {
            reset?.Invoke();
            candidates.Clear();
            for (int o = 0; o < choice.Options.Count; o++)
                choice.Options[o].AddCandidates(new EnemyContext(enemy, true), candidates);

            Random.State state = Random.state;
            bool hasPass = !candidates.HasBasic;
            float passWeight = hasPass ? CombatChoiceRule.RestWeight(candidates) : 0f;
            float roll = CombatChoiceRule.CountChoices(candidates, hasPass, passWeight) > 1 ? Random.value : 0f;
            int index = CombatChoiceRule.Pick(candidates, hasPass, passWeight, roll);
            Random.State afterOld = Random.state;

            Random.state = state;
            bool decided = choice.TryDecide(new EnemyContext(enemy, true), out EnemyAction action);
            Assert.AreEqual(index >= 0, decided, $"{enemy.name} decision {i}: pass");
            if (index >= 0)
            {
                Assert.AreEqual(candidates[index].Action.Type, action.Type, $"{enemy.name} decision {i}");
                Assert.AreEqual(candidates[index].Action.TargetCell, action.TargetCell, $"{enemy.name} decision {i}");
            }
            Assert.IsTrue(afterOld.Equals(Random.state), $"{enemy.name} random use {i}");
        }
    }

    // 7. 설정은 적마다 첫 결정에서 한 번만 찾고, 값은 매 결정에 읽는다
    [Test]
    public void Balance_SettingsResolvedOncePerEnemy()
    {
        FieldInfo ownerField = typeof(CombatChoiceRule).GetField("balanceOwner", BindingFlags.NonPublic | BindingFlags.Instance);
        FieldInfo balanceField = typeof(CombatChoiceRule).GetField("balance", BindingFlags.NonPublic | BindingFlags.Instance);

        // 설정 없는 적: 첫 결정에 "없음"을 기억 → 나중에 붙여도 다시 찾지 않는다(매 턴 TryGetComponent 안 함)
        EnemyController plain = CreateNecroWithSkills(Center, Center + Vector3Int.right, 0f);
        CombatChoiceRule plainChoice = NecroChoice();
        plainChoice.TryDecide(new EnemyContext(plain, true), out _);
        Assert.AreSame(plain, ownerField.GetValue(plainChoice));
        Assert.IsNull(balanceField.GetValue(plainChoice));
        plain.gameObject.AddComponent<CombatBalanceSettings>();
        SetBool(plain, "logCombatScores", true);
        ResetNecroSkills(plain.Memory);
        LogAssert.Expect(LogType.Log, new Regex(@"StepBack 0\.60 \| Attack 0\.00 → .*\)$"));
        plainChoice.TryDecide(new EnemyContext(plain, true), out _);
        Assert.IsNull(balanceField.GetValue(plainChoice), "not looked up again");
        Object.DestroyImmediate(plain.gameObject);

        // 설정 있는 적: 한 번 찾아 두고, 값을 바꾸면 다음 결정에 반영
        EnemyController necro = CreateNecroWithSkills(Center, Center + Vector3Int.right, 0.3f);
        CombatChoiceRule choice = NecroChoice();
        SetBool(necro, "logCombatScores", true);
        LogAssert.Expect(LogType.Log, new Regex(@"Attack 0\.30 → .*\[cap ×0\.47\]"));
        choice.TryDecide(new EnemyContext(necro, true), out _);
        CombatBalanceSettings settings = necro.GetComponent<CombatBalanceSettings>();
        Assert.AreSame(settings, balanceField.GetValue(choice));

        SetFloat(settings, "minBasicShare", 0.5f);
        ResetNecroSkills(necro.Memory);
        LogAssert.Expect(LogType.Log, new Regex(@"Attack 0\.50 → .*\[cap ×0\.33\]"));
        choice.TryDecide(new EnemyContext(necro, true), out _);
        Assert.AreSame(settings, balanceField.GetValue(choice));
    }

    // 8. 소환 사거리: 6 → 예고 후보, 7 → 없음, 예고 중이면 거리 10이어도 실행 후보 1개
    [Test]
    public void Balance_SummonRange()
    {
        Vector3Int start = new Vector3Int(0, 3, 0);
        EnemyController necro = CreateEnemy(start, start + new Vector3Int(6, 0, 0));
        SummonSettings settings = necro.gameObject.AddComponent<SummonSettings>();
        Assert.AreEqual(6, settings.Range, "default range");
        SummonRule rule = new SummonRule();

        CollectionAssert.AreEqual(new[] { "SummonWindUp" }, Labels(Collect(rule, necro)), "distance 6");

        player.PlaceAtCell(start + new Vector3Int(7, 0, 0));
        Assert.AreEqual(0, Collect(rule, necro).Count, "distance 7");

        player.PlaceAtCell(start + new Vector3Int(10, 0, 0));
        EnemyTelegraph.Begin(necro.Memory, EnemyWindUp.Summon);
        necro.Memory.TelegraphCells.Add(start + Vector3Int.up);
        CollectionAssert.AreEqual(new[] { "Summon" }, Labels(Collect(rule, necro)), "pending at distance 10");
    }

    // 9. 프리팹: Necromancer에만 CombatBalanceSettings .3, 소환 range 6, 독 centerOffset 1. 다른 수치 그대로
    [Test]
    public void Balance_NecroPrefab()
    {
        GameObject necro = AssetDatabase.LoadAssetAtPath<GameObject>(NecroPrefabPath);
        Assert.AreEqual(0.3f, necro.GetComponent<CombatBalanceSettings>().MinBasicShare, 0.0001f);

        SummonSettings summon = necro.GetComponent<SummonSettings>();
        Assert.AreEqual(6, summon.Range);
        Assert.AreEqual(0.35f, summon.Chance, 0.0001f);
        Assert.AreEqual(5, summon.CooldownTurns);   // Core cs:377 재조정 (전 6)
        Assert.AreEqual(2, summon.MaxAliveSummons);   // Core cs:377 (전 4)
        Assert.AreEqual(2, summon.SummonCount);

        PoisonCloudSettings poison = necro.GetComponent<PoisonCloudSettings>();
        Assert.AreEqual(0, poison.CenterOffset);   // Core cs:377: 플레이어 중심 (전 1)
        Assert.AreEqual(0.3f, poison.Chance, 0.0001f);
        Assert.AreEqual(5, poison.Range);
        Assert.AreEqual(4, poison.CooldownTurns);
        Assert.AreEqual(1, poison.Radius);

        LifeDrainSettings drain = necro.GetComponent<LifeDrainSettings>();
        Assert.AreEqual(0.25f, drain.Chance, 0.0001f);
        Assert.AreEqual(4, drain.Range);
        Assert.AreEqual(4, drain.CooldownTurns);   // Core cs:377 (전 3)
        Assert.AreEqual(0.6f, necro.GetComponent<KeepDistanceSettings>().RetreatChance, 0.0001f);

        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Enemies" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path == NecroPrefabPath)
                continue;
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNull(prefab.GetComponentInChildren<CombatBalanceSettings>(true), path);
        }
    }

    // 10. 독 구름 중심: 플레이어 칸에서 네크로 반대쪽 1칸(우세 축, 대각 동률은 x축), 3x3. centerOffset 0이면 플레이어 중심
    [Test]
    public void Balance_PoisonCloudCenter()
    {
        (Vector3Int necroCell, Vector3Int center)[] cases =
        {
            (Center + new Vector3Int(-2, 0, 0), Center + Vector3Int.right),   // 네크로가 왼쪽
            (Center + new Vector3Int(2, 0, 0), Center + Vector3Int.left),     // 오른쪽
            (Center + new Vector3Int(0, 2, 0), Center + Vector3Int.down),     // 위
            (Center + new Vector3Int(0, -2, 0), Center + Vector3Int.up),      // 아래
            (Center + new Vector3Int(-2, -2, 0), Center + Vector3Int.right),  // 대각 동률 → x축
            (Center + new Vector3Int(-1, -2, 0), Center + Vector3Int.up)      // y가 우세
        };

        foreach ((Vector3Int necroCell, Vector3Int center) in cases)
        {
            Assert.AreEqual(center, PoisonCloudRule.CloudCenter(necroCell, Center, 1), $"{necroCell}");

            EnemyController necro = CreateEnemy(necroCell, Center);
            SetFloat(necro.gameObject.AddComponent<PoisonCloudSettings>(), "chance", 1f);
            Assert.IsTrue(Decide(new PoisonCloudRule(), necro, out EnemyAction windUp), $"{necroCell}");
            Assert.AreEqual(Center, windUp.TargetCell, "still faces the player");
            Assert.AreEqual(9, necro.Memory.TelegraphCells.Count, $"{necroCell}");
            foreach (Vector3Int cell in necro.Memory.TelegraphCells)
                Assert.LessOrEqual(EnemyController.GridDistance(cell, center), 1, $"{necroCell}: {cell}");
            Object.DestroyImmediate(necro.gameObject);
        }

        Assert.AreEqual(Center, PoisonCloudRule.CloudCenter(Center + new Vector3Int(-2, 0, 0), Center, 0), "offset 0");
        EnemyController centered = CreateEnemy(Center + new Vector3Int(-2, 0, 0), Center);
        PoisonCloudSettings settings = centered.gameObject.AddComponent<PoisonCloudSettings>();
        SetFloat(settings, "chance", 1f);
        SerializedObject so = new SerializedObject(settings);
        so.FindProperty("centerOffset").intValue = 0;
        so.ApplyModifiedPropertiesWithoutUndo();
        Assert.IsTrue(Decide(new PoisonCloudRule(), centered, out _));
        Assert.IsTrue(EnemyTelegraph.Contains(centered.Memory, Center + Vector3Int.left), "player-centered 3x3");
        Assert.IsTrue(EnemyTelegraph.Contains(centered.Memory, Center + Vector3Int.right));
    }

    // 11. 독 회피: 네크로 쪽 1칸 → 칸 밖(Whiff), 옆·뒤 1칸 → 칸 안(중독)
    [Test]
    public void Balance_PoisonCloudDodge()
    {
        Vector3Int playerCell = new Vector3Int(2, 3, 0);
        EnemyController necro = CreateEnemy(new Vector3Int(0, 3, 0), playerCell);
        SetFloat(necro.gameObject.AddComponent<PoisonCloudSettings>(), "chance", 1f);
        PoisonCloudRule rule = new PoisonCloudRule();
        Assert.IsTrue(Decide(rule, necro, out _));

        (Vector3Int move, string label)[] cases =
        {
            (Vector3Int.left, "Whiff"),         // 네크로 쪽
            (Vector3Int.up, "PoisonCloud"),     // 옆
            (Vector3Int.down, "PoisonCloud"),   // 옆
            (Vector3Int.right, "PoisonCloud"),  // 뒤
            (Vector3Int.zero, "PoisonCloud")    // 그대로
        };
        foreach ((Vector3Int move, string label) in cases)
        {
            player.PlaceAtCell(playerCell + move);
            CollectionAssert.AreEqual(new[] { label }, Labels(Collect(rule, necro)), $"move {move}");
        }
    }

    // 12. 흡수 칸: 플레이어 칸 1개. 상하좌우 1칸 → Whiff, 그대로 → 흡수
    [Test]
    public void Balance_LifeDrainSingleCell()
    {
        Vector3Int playerCell = Center + new Vector3Int(2, 0, 0);
        EnemyController necro = CreateNecro(playerCell);
        SetFloat(necro.gameObject.AddComponent<LifeDrainSettings>(), "chance", 1f);
        LifeDrainRule rule = new LifeDrainRule();

        Assert.IsTrue(Decide(rule, necro, out _));
        CollectionAssert.AreEqual(new[] { playerCell }, necro.Memory.TelegraphCells);

        foreach (Vector3Int direction in EnemyController.CardinalDirectionArray)
        {
            player.PlaceAtCell(playerCell + direction);
            CollectionAssert.AreEqual(new[] { "Whiff" }, Labels(Collect(rule, necro)), $"{direction}");
        }

        player.PlaceAtCell(playerCell);
        CollectionAssert.AreEqual(new[] { "LifeDrain" }, Labels(Collect(rule, necro)), "stay");
    }

    // 14. (검수 B2, 사용자 결정) 상하좌우 인접이면 독 구름을 옆 축으로 민다. 피할 칸이 막힌 쪽은 피하고, 둘 다 막히면 +쪽
    [Test]
    public void Balance_PoisonCloudAdjacentSideShift()
    {
        EnemyController necro = CreateEnemy(Center, Center + Vector3Int.right);
        SetFloat(necro.gameObject.AddComponent<PoisonCloudSettings>(), "chance", 1f);
        PoisonCloudRule rule = new PoisonCloudRule();

        // 예고하고, 예고 칸이 expectedCenter 둘레 3x3 중 걸을 수 있는 칸과 정확히 같은지 확인한다
        void AssertWindUpCenter(Vector3Int playerCell, Vector3Int expectedCenter, string message)
        {
            EnemyTelegraph.Clear(necro.Memory);
            necro.Memory.PoisonCloudCooldownRemaining = 0;
            player.PlaceAtCell(playerCell);
            Assert.IsTrue(Decide(rule, necro, out EnemyAction windUp), message);
            Assert.AreEqual(EnemyActionType.WindUp, windUp.Type, message);

            List<Vector3Int> expected = new List<Vector3Int>();
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                {
                    Vector3Int cell = expectedCenter + new Vector3Int(x, y, 0);
                    if (DungeonCellRules.IsWalkable(cell, floor, walls))
                        expected.Add(cell);
                }
            CollectionAssert.AreEquivalent(expected, necro.Memory.TelegraphCells, message);
        }

        // 4방향: x축 인접은 +y, y축 인접은 +x 먼저
        (Vector3Int playerCell, Vector3Int side)[] cases =
        {
            (Center + Vector3Int.right, Vector3Int.up),
            (Center + Vector3Int.left, Vector3Int.up),
            (Center + Vector3Int.up, Vector3Int.right),
            (Center + Vector3Int.down, Vector3Int.right)
        };
        foreach ((Vector3Int playerCell, Vector3Int side) in cases)
        {
            AssertWindUpCenter(playerCell, playerCell + side, $"{playerCell}");

            (Vector3Int moveTo, string label)[] moves =
            {
                (playerCell - side, "Whiff"),        // 피하는 칸
                (playerCell, "PoisonCloud"),         // 그대로
                (playerCell + side, "PoisonCloud")   // 반대쪽
            };
            foreach ((Vector3Int moveTo, string label) in moves)
            {
                player.PlaceAtCell(moveTo);
                CollectionAssert.AreEqual(new[] { label }, Labels(Collect(rule, necro)), $"{playerCell} → {moveTo}");
            }
        }

        // 피할 칸이 벽이면 반대쪽으로 민다
        Vector3Int right = Center + Vector3Int.right;
        walls.SetTile(right + Vector3Int.down, tile);
        AssertWindUpCenter(right, right + Vector3Int.down, "wall: shift the other way");
        walls.SetTile(right + Vector3Int.down, null);

        // 피할 칸에 적이 있어도 반대쪽
        EnemyController blocker = CreateEnemy(right + Vector3Int.down, right);
        EnemyController.AllEnemies.Add(blocker);
        EnemyController.AllEnemies.Add(necro);
        AssertWindUpCenter(right, right + Vector3Int.down, "enemy: shift the other way");
        player.PlaceAtCell(right + Vector3Int.up);
        CollectionAssert.AreEqual(new[] { "Whiff" }, Labels(Collect(rule, necro)), "dodge to the free side");

        // 둘 다 막히면 +쪽(못 피함)
        walls.SetTile(right + Vector3Int.up, tile);
        AssertWindUpCenter(right, right + Vector3Int.up, "both blocked: + side");
        walls.SetTile(right + Vector3Int.up, null);

        // 대각 인접과 거리 2는 기존 규칙(반대쪽)
        Assert.AreEqual(Center + new Vector3Int(2, 1, 0), PoisonCloudRule.CloudCenter(necro, Center + new Vector3Int(1, 1, 0), 1), "diagonal");
        Assert.AreEqual(Center + new Vector3Int(3, 0, 0), PoisonCloudRule.CloudCenter(necro, Center + new Vector3Int(2, 0, 0), 1), "distance 2");
        Assert.AreEqual(right, PoisonCloudRule.CloudCenter(necro, right, 0), "offset 0");
    }

    // 13. (검수 B1) 예고 다음 턴에는 cap을 걸지 않는다: 실행 후보 1개, 가중치 1.00, cap 표시 없음, 난수 없음, 반드시 실행
    [Test]
    public void Balance_PendingSkillIgnoresCap()
    {
        (EnemyWindUp kind, string label, EnemyActionType type, Vector3Int playerCell)[] cases =
        {
            (EnemyWindUp.Summon, "Summon", EnemyActionType.Summon, Center + Vector3Int.right),
            (EnemyWindUp.PoisonCloud, "PoisonCloud", EnemyActionType.Wait, Center + Vector3Int.right),
            (EnemyWindUp.LifeDrain, "LifeDrain", EnemyActionType.LifeDrain, Center + Vector3Int.right),
            (EnemyWindUp.LifeDrain, "LifeDrain", EnemyActionType.LifeDrain, Center + new Vector3Int(2, 0, 0))   // 기본 없음 → 넘김 몫
        };

        foreach ((EnemyWindUp kind, string label, EnemyActionType type, Vector3Int playerCell) in cases)
        {
            EnemyController necro = CreateNecroWithSkills(Center, playerCell, 0.3f);
            CombatChoiceRule choice = NecroChoice();
            choice.TryDecide(new EnemyContext(necro, true), out _);   // 설정을 찾아 둔 상태에서 시작
            ResetNecroSkills(necro.Memory);

            EnemyTelegraph.Begin(necro.Memory, kind);
            necro.Memory.TelegraphCells.Add(kind == EnemyWindUp.Summon ? Center + Vector3Int.up : playerCell);
            SetBool(necro, "logCombatScores", true);
            bool adjacent = EnemyController.GridDistance(Center, playerCell) == 1;
            string rest = adjacent ? @" \| Attack 0\.00" : @" \| \(pass 0\.00\)";
            LogAssert.Expect(LogType.Log, new Regex($@": {label} 1\.00{rest} → {label} \(no roll\)$"));

            Random.State before = Random.state;
            Assert.IsTrue(choice.TryDecide(new EnemyContext(necro, true), out EnemyAction action), $"{kind} {playerCell}");
            Assert.IsTrue(before.Equals(Random.state), $"{kind}: no roll");
            Assert.AreEqual(type, action.Type, $"{kind} {playerCell}");

            int specials = 0;
            for (int i = 0; i < CombatChoiceRule.Shared.Count; i++)
            {
                if (!CombatChoiceRule.Shared[i].IsBasic)
                    specials++;
            }
            Assert.AreEqual(1, specials, $"{kind}: only the pending skill");
            Object.DestroyImmediate(necro.gameObject);
        }
    }

    [UnityTest, Explicit("할당 측정: 이름을 지정해서 실행"), Category("Perf")]
    public IEnumerator Alloc_NecromancerBalanced()
    {
        EnemyController enemy = CreateNecroWithSkills(Center, Center + Vector3Int.right, 0.3f);
        CombatChoiceRule choice = NecroChoice();
        EnemyMemory memory = enemy.Memory;
        yield return AssertNoAllocation("Necromancer + CombatBalanceSettings (인접, cap 적용)", choice, enemy,
            () => ResetNecroSkills(memory));
    }

    // ══ 2차 이펙트: Gob5 화염구·번개, Gob4 돌진, 네크로 독 틱·흡수, Gob3 방어 ════════

    private const string FireballMissileFxPath = "Assets/Prefabs/Effects/Skills/FireballMissile.prefab";
    private const string ArcaneImpactFxPath = "Assets/Prefabs/Effects/Skills/ArcaneImpact.prefab";
    private const string HpDownFxPath = "Assets/Prefabs/Effects/Debuffs/Hp_DownEffect.prefab";
    private const string HealFxPath = "Assets/Prefabs/Effects/Interactions/HealEffect.prefab";
    private const string DefUpFxPath = "Assets/Prefabs/Effects/Buffs/Def_UpEffect.prefab";
    private const string PoisonFxPath = "Assets/Prefabs/Effects/Debuffs/PoisonEffect.prefab";

    private static GameObject LoadFx(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);

    // 씬에 생긴 T 컴포넌트 오브젝트를 모두 찾아 정리 목록에 넣고 돌려준다 (편집 모드라 스스로 지워지지 않음)
    private T[] TakeSpawned<T>() where T : Component
    {
        T[] items = Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (T item in items)
            Track(item.gameObject);
        return items;
    }

    private static string GuidOf(Object asset) => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset));

    // 1. 프리팹 참조 (지정 guid), 독 castEffect는 비어 있음, 다른 이펙트 값 그대로
    [Test]
    public void Effects2_PrefabReferences()
    {
        GameObject gob5 = AssetDatabase.LoadAssetAtPath<GameObject>(Gob5PrefabPath);
        EnemyFireballSettings fireball = gob5.GetComponent<EnemyFireballSettings>();
        Assert.AreEqual("cee9151d1c1c175498f193ee26e75458", GuidOf(fireball.MissileEffect));
        Assert.AreEqual("b54ea804e81e7b24095986e6f4ef12ef", GuidOf(fireball.ImpactEffect));
        Assert.IsTrue(fireball.MissileEffect.TryGetComponent(out FireballMissileView _));
        Assert.AreEqual("MagicEffect", fireball.CastEffect.name);
        LightningSettings lightning = gob5.GetComponent<LightningSettings>();
        Assert.AreEqual("b54ea804e81e7b24095986e6f4ef12ef", GuidOf(lightning.ImpactEffect));
        Assert.AreEqual("MagicEffect", lightning.CastEffect.name);
        PackHealSettings heal = gob5.GetComponent<PackHealSettings>();
        Assert.AreEqual("Buff_AnimEffect", heal.CastEffect.name);
        Assert.AreEqual("HealEffect", heal.HealEffect.name);

        ChargeSettings charge = AssetDatabase.LoadAssetAtPath<GameObject>(Gob4PrefabPath).GetComponent<ChargeSettings>();
        Assert.AreEqual("434ecebaee89ad3459d8cb398fee9fcc", GuidOf(charge.HitEffect));
        Assert.AreEqual("ParalyzeEffect", charge.StaggerEffect.name);

        GameObject necro = AssetDatabase.LoadAssetAtPath<GameObject>(NecroPrefabPath);
        PoisonCloudSettings poison = necro.GetComponent<PoisonCloudSettings>();
        Assert.AreEqual("3e91e703dedc8f94591dc920e705dc5c", GuidOf(poison.TickEffect));
        Assert.IsNull(poison.CastEffect, "cast effect stays empty");
        Assert.AreEqual(0, poison.CenterOffset, "necro balance value kept (Core cs:377: 0)");
        LifeDrainSettings drain = necro.GetComponent<LifeDrainSettings>();
        Assert.AreEqual("a5d46cdacdea74440a13072daf8e2d56", GuidOf(drain.HitEffect));
        Assert.AreEqual("HealEffect", drain.HealEffect.name);
        Assert.AreEqual(6, necro.GetComponent<SummonSettings>().Range, "necro balance value kept");
        Assert.AreEqual(0.3f, necro.GetComponent<CombatBalanceSettings>().MinBasicShare, 0.0001f);

        GuardSettings guard = AssetDatabase.LoadAssetAtPath<GameObject>(Gob3PrefabPath).GetComponent<GuardSettings>();
        Assert.AreEqual("6561c077a491e404db4d07ccf754c478", GuidOf(guard.GuardEffect));
        Assert.IsNull(guard.GuardIndicator, "indicator stays empty");
    }

    // 2. 편집 모드 LaunchSpellMissile: 불덩이 없이 impact 1개를 to에, 날아가는 중 아님. 둘 다 비어도 오류 없음
    [Test]
    public void Effects2_LaunchSpellMissileInEditMode()
    {
        EnemyController gob5 = CreateGob5(new Vector3Int(0, 3, 0), new Vector3Int(3, 3, 0));
        Vector3 to = new Vector3(3.5f, 3.5f, 0f);

        gob5.LaunchSpellMissile(LoadFx(FireballMissileFxPath), LoadFx(ArcaneImpactFxPath), to);
        Assert.IsFalse(gob5.IsSpellMissileInFlight);
        Assert.AreEqual(0, TakeSpawned<FireballMissileView>().Length, "no missile in edit mode");
        SkillEffectView[] impacts = TakeSpawned<SkillEffectView>();
        Assert.AreEqual(1, impacts.Length);
        Assert.AreEqual(to, impacts[0].transform.position);
        Object.DestroyImmediate(impacts[0].gameObject);

        gob5.LaunchSpellMissile(null, null, to);
        Assert.IsFalse(gob5.IsSpellMissileInFlight);
        Assert.AreEqual(0, TakeSpawned<SkillEffectView>().Length, "empty fields");
    }

    // 3. 화염구 실행(맞힘·빗나감): ArcaneImpact 1개가 예고 중심 칸에, 예고·칸 비움
    [Test]
    public void Effects2_FireballImpactAtTelegraphCenter()
    {
        Vector3Int target = new Vector3Int(3, 3, 0);
        EnemyController gob5 = CreateFireballCaster(new Vector3Int(0, 3, 0), target);
        EnemyFireballSettings settings = gob5.GetComponent<EnemyFireballSettings>();
        SetObject(settings, "missileEffect", LoadFx(FireballMissileFxPath));
        SetObject(settings, "impactEffect", LoadFx(ArcaneImpactFxPath));
        FireballRule rule = new FireballRule();

        foreach ((Vector3Int playerCell, EnemyActionType type) in new[]
                 { (target, EnemyActionType.SpellHit), (target + new Vector3Int(1, 1, 0), EnemyActionType.Wait) })
        {
            player.PlaceAtCell(target);
            gob5.Memory.FireballCooldownRemaining = 0;
            Assert.IsTrue(Decide(rule, gob5, out _), "wind up");
            Assert.AreEqual(0, TakeSpawned<SkillEffectView>().Length, "no impact on the wind-up turn");

            player.PlaceAtCell(playerCell);
            Assert.IsTrue(Decide(rule, gob5, out EnemyAction action));
            Assert.AreEqual(type, action.Type);
            SkillEffectView[] impacts = TakeSpawned<SkillEffectView>();
            Assert.AreEqual(1, impacts.Length, $"{type}");
            Assert.AreEqual(grid.GetCellCenterWorld(target), impacts[0].transform.position);
            Assert.AreEqual(0, gob5.Memory.TelegraphCells.Count);
            Assert.AreEqual(EnemyWindUp.None, gob5.Memory.PendingWindUp);
            Assert.IsFalse(gob5.IsSpellMissileInFlight);
            Object.DestroyImmediate(impacts[0].gameObject);
        }
    }

    // 4. 번개 실행: 표시 칸 수만큼 ArcaneImpact가 각 칸 중심에
    [Test]
    public void Effects2_LightningImpactPerCell()
    {
        Vector3Int start = new Vector3Int(0, 3, 0);
        EnemyController gob5 = CreateLightningCaster(start, start + new Vector3Int(3, 0, 0));
        SetObject(gob5.GetComponent<LightningSettings>(), "impactEffect", LoadFx(ArcaneImpactFxPath));
        LightningRule rule = new LightningRule();

        Assert.IsTrue(Decide(rule, gob5, out _), "wind up");
        List<Vector3> expected = new List<Vector3>();
        foreach (Vector3Int cell in gob5.Memory.TelegraphCells)
            expected.Add(grid.GetCellCenterWorld(cell));
        Assert.AreEqual(6, expected.Count, "(1..6, 3) on the 7x7 floor");

        Assert.IsTrue(Decide(rule, gob5, out _), "execute");
        SkillEffectView[] impacts = TakeSpawned<SkillEffectView>();
        List<Vector3> positions = new List<Vector3>();
        foreach (SkillEffectView impact in impacts)
            positions.Add(impact.transform.position);
        CollectionAssert.AreEquivalent(expected, positions);
    }

    // 5. 흡수 실행: hitEffect가 플레이어 위치에, healEffect가 네크로 위치에 1개씩. 비면 없음
    [Test]
    public void Effects2_LifeDrainHitAndHealEffects()
    {
        UnitStats playerStats = AddPlayerStats(player);
        EnemyController necro = CreateNecro(Center + new Vector3Int(2, 0, 0));
        LifeDrainSettings settings = necro.gameObject.AddComponent<LifeDrainSettings>();
        necro.GetComponent<UnitStats>().ApplyCalculatedDamage(50);

        necro.ExecuteLifeDrain(1.2f);
        Assert.AreEqual(0, TakeSpawned<AttackEffect>().Length, "empty fields");

        SetObject(settings, "hitEffect", LoadFx(HpDownFxPath));
        SetObject(settings, "healEffect", LoadFx(HealFxPath));
        int before = playerStats.CurrentHealth;
        necro.ExecuteLifeDrain(1.2f);
        Assert.Less(playerStats.CurrentHealth, before);

        AttackEffect[] effects = TakeSpawned<AttackEffect>();
        Assert.AreEqual(2, effects.Length);
        int atPlayer = 0;
        int atNecro = 0;
        foreach (AttackEffect effect in effects)
        {
            if (effect.name.StartsWith("Hp_DownEffect") && effect.transform.position == player.transform.position)
                atPlayer++;
            if (effect.name.StartsWith("HealEffect") && effect.transform.position == necro.transform.position)
                atNecro++;
        }
        Assert.AreEqual(1, atPlayer, "Hp_Down on the player");
        Assert.AreEqual(1, atNecro, "Heal on the necromancer");
    }

    // 6. Gob3 방어 시작: guardEffect 1개(비면 0개), 방패 장착은 그대로
    [Test]
    public void Effects2_GuardStartEffect()
    {
        EnemyController enemy = CreateGuardEnemy(Center + Vector3Int.right, 1f);
        GuardSettings settings = enemy.GetComponent<GuardSettings>();

        enemy.BeginGuard();
        Assert.IsTrue(enemy.Memory.IsGuarding);
        Assert.AreEqual(0, TakeSpawned<AttackEffect>().Length, "empty field");
        enemy.EndGuard();

        SetObject(settings, "guardEffect", LoadFx(DefUpFxPath));
        enemy.BeginGuard();
        AttackEffect[] effects = TakeSpawned<AttackEffect>();
        Assert.AreEqual(1, effects.Length);
        Assert.AreEqual(enemy.transform.position, effects[0].transform.position);
        Assert.AreEqual(settings.GuardShield, enemy.GetComponent<EquipmentManager>().OffHand);
    }

    // 7. 독 틱: tickEffect(PoisonEffect)가 연결돼도 틱 피해 3씩, 틱마다 플레이어 위치에 1개
    [Test]
    public void Effects2_PoisonTickEffect()
    {
        TurnManager turns = Track(new GameObject("TestTurnManager")).AddComponent<TurnManager>();
        PropertyInfo instance = typeof(TurnManager).GetProperty("Instance");
        instance.SetValue(null, turns);

        try
        {
            UnitStats playerStats = AddPlayerStats(player);
            int startHealth = playerStats.CurrentHealth;
            EnemyPoisonTracker tracker = EnemyPoisonTracker.Instance;
            Track(EnemyDirector.Instance.gameObject);
            tracker.Apply(playerStats, 3, 4, LoadFx(PoisonFxPath));

            for (int i = 1; i <= 2; i++)
            {
                RaiseEvent(turns, "UnitTurnStarted", playerStats, player.CurrentCell);
                Assert.AreEqual(startHealth - 3 * i, playerStats.CurrentHealth, $"tick {i}");
                AttackEffect[] effects = TakeSpawned<AttackEffect>();
                Assert.AreEqual(1, effects.Length, $"tick {i}");
                Assert.AreEqual(player.transform.position, effects[0].transform.position);
                Object.DestroyImmediate(effects[0].gameObject);
            }
        }
        finally
        {
            instance.SetValue(null, null);
        }
    }
}
