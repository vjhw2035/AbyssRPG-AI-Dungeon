using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Abyss.UI;
using NUnit.Framework;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Gob4 돌진 피격 시 플레이어 기절 (_ai_work/design_gob4_stun.md 5절)
// EditMode라 수명 함수(Awake·OnDisable·LateUpdate)는 직접 부르고, 코루틴은 손으로 돌린다.
public class PlayerStunTests
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;
    private const string Gob4Path = "Assets/Prefabs/Enemies/Goblins/Gob4.prefab";
    private const string Gob4RuleSetPath = "Assets/Data/Enemies/RuleSets/Gob4RuleSet.asset";
    private const string StunIconGuid = "1178d73e3c806544c8da481f1b7b08c8";
    private static readonly Vector3Int PlayerCell = new(4, 3, 0);
    private static readonly Vector3Int EnemyCell = new(3, 3, 0);

    private readonly List<Object> created = new();
    private HashSet<GameObject> sceneRoots;
    private Random.State randomState;
    private TurnManager previousTurns;
    private Grid grid;
    private Tilemap floor;
    private Tilemap walls;
    private PlayerController player;
    private UnitStats playerStats;
    private TurnManager turns;
    private int turnsEnded;

    [SetUp]
    public void SetUp()
    {
        randomState = Random.state;
        Random.InitState(1234);
        sceneRoots = new HashSet<GameObject>(SceneManager.GetActiveScene().GetRootGameObjects());
        EnemyController.AllEnemies.Clear();
        DungeonCellRules.Rebuild(null, null);

        GameObject gridObject = Track(new GameObject("TestGrid"));
        grid = gridObject.AddComponent<Grid>();
        floor = CreateTilemap("Floor", gridObject.transform);
        walls = CreateTilemap("Walls", gridObject.transform);
        Tile tile = Track(ScriptableObject.CreateInstance<Tile>());
        for (int x = 0; x < 9; x++)
            for (int y = 0; y < 7; y++)
                floor.SetTile(new Vector3Int(x, y, 0), tile);

        player = Track(new GameObject("TestPlayer")).AddComponent<PlayerController>();
        player.Initialize(grid, null, walls, floor);
        playerStats = player.gameObject.AddComponent<UnitStats>();
        Invoke(playerStats, "Awake");
        player.PlaceAtCell(PlayerCell);

        previousTurns = TurnManager.Instance;
        turns = Track(new GameObject("TestTurns")).AddComponent<TurnManager>();
        SetInstance(turns);
        SetField(turns, "turnPlayer", player);
        turnsEnded = 0;
        turns.PlayerTurnEnded += () => turnsEnded++;
    }

    [TearDown]
    public void TearDown()
    {
        EnemyController.AllEnemies.Clear();
        foreach (Object obj in created)
            if (obj != null) Object.DestroyImmediate(obj);
        created.Clear();
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            if (!sceneRoots.Contains(root)) Object.DestroyImmediate(root);
        SetInstance(previousTurns);
        Random.state = randomState;
    }

    // ── 도우미 ─────────────────────────────────────────────

    private T Track<T>(T obj) where T : Object { created.Add(obj); return obj; }

    private static Tilemap CreateTilemap(string name, Transform parent)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent);
        return go.AddComponent<Tilemap>();
    }

    private static void SetInstance(TurnManager value) =>
        typeof(TurnManager).GetField("<Instance>k__BackingField", PrivateStatic).SetValue(null, value);

    private static void SetField(object target, string name, object value) =>
        target.GetType().GetField(name, Private).SetValue(target, value);

    private static T GetField<T>(object target, string name) =>
        (T)target.GetType().GetField(name, Private).GetValue(target);

    private static void Invoke(object target, string method) =>
        target.GetType().GetMethod(method, Private).Invoke(target, null);

    private void SetEnemyPhase()
    {
        SetField(turns, "<CurrentState>k__BackingField", TurnState.EnemyTurn);
        SetField(turns, "<IsProcessingTurn>k__BackingField", true);
    }

    private void SetPlayerPhase()
    {
        SetField(turns, "<CurrentState>k__BackingField", TurnState.PlayerTurn);
        SetField(turns, "<IsProcessingTurn>k__BackingField", false);
    }

    private static ChargeSettings Gob4Settings =>
        AssetDatabase.LoadAssetAtPath<GameObject>(Gob4Path).GetComponent<ChargeSettings>();

    // Gob4 프리팹의 돌진 설정을 그대로 복사한 적. 기절 턴 수만 바꿀 수 있다
    private EnemyController CreateEnemy(Vector3Int cell, int stunTurns = 1)
    {
        GameObject go = Track(new GameObject("TestEnemy"));
        UnitStats stats = go.AddComponent<UnitStats>();
        Invoke(stats, "Awake");
        ChargeSettings settings = go.AddComponent<ChargeSettings>();
        EditorUtility.CopySerialized(Gob4Settings, settings);
        SetField(settings, "stunTurns", stunTurns);
        SetField(settings, "hitEffect", null);
        SetField(settings, "staggerEffect", null);

        EnemyController enemy = go.AddComponent<EnemyController>();
        enemy.Initialize(grid, walls, floor, player);
        SetField(enemy, "unitStats", stats);
        SetField(enemy, "moveDuration", 0f);
        enemy.PlaceAtCell(cell);
        enemy.SetAlertState(EnemyAlertState.Hostile);
        EnemyController.AllEnemies.Add(enemy);
        return enemy;
    }

    private static IEnumerator Call(object target, string method, params object[] args) =>
        (IEnumerator)target.GetType().GetMethods(Private)
            .Single(info => info.Name == method && info.GetParameters().Length == args.Length)
            .Invoke(target, args);

    // 끝날 때까지 돌리고 기다린 단계 수를 돌려준다. 중첩 IEnumerator는 따라 들어간다
    private static int Run(IEnumerator routine, Action<int> onStep = null)
    {
        Stack<IEnumerator> stack = new();
        stack.Push(routine);
        int steps = 0;
        while (stack.Count > 0)
        {
            IEnumerator top = stack.Peek();
            if (!top.MoveNext()) { stack.Pop(); continue; }
            if (top.Current is IEnumerator nested) { stack.Push(nested); continue; }
            Assert.IsFalse(top.Current is Coroutine, "a Coroutine handle cannot be followed");
            steps++;
            Assert.Less(steps, 500, "did not finish");
            onStep?.Invoke(steps);
        }
        return steps;
    }

    private static void Charge(EnemyController enemy, int hitCount = 1, float scale = 1f, Action<int> onStep = null) =>
        Run(Call(enemy, "ChargeTo", enemy.CurrentCell, hitCount, scale), onStep);

    // 적이 없는 한 라운드의 끝: UnitTurnStarted → RoundCompleted → BeforePlayerTurn → 플레이어 턴
    private int RunRoundEnd()
    {
        EnemyController.AllEnemies.Clear();
        return Run(Call(turns, "ProcessEnemyTurn"));
    }

    private int TurnsLeft => player.TryGetComponent(out StunnedStatus status) ? status.TurnsLeft : 0;

    private PlayerStunHandler Handler => player.GetComponent<PlayerStunHandler>();

    private SpriteRenderer Icon => GetField<SpriteRenderer>(Handler, "icon");

    private int HandlerSubscriptions()
    {
        Delegate subscribers = GetField<Delegate>(turns, "BeforePlayerTurn");
        return subscribers == null ? 0 : subscribers.GetInvocationList().Count(action => action.Target is PlayerStunHandler);
    }

    private void AssertNoStun(string message)
    {
        Assert.AreEqual(0, TurnsLeft, message);
        Assert.IsFalse(player.TryGetComponent(out PlayerStunHandler _), message + ": no handler");
        Assert.AreEqual(0, HandlerSubscriptions(), message + ": no subscription");
    }

    private void StunByCharge(int stunTurns = 1)
    {
        SetEnemyPhase();
        Charge(CreateEnemy(EnemyCell, stunTurns));
        Assert.AreEqual(stunTurns, TurnsLeft, "stunned by the charge");
    }

    // ── 1. 명중 ────────────────────────────────────────────

    [Test]
    public void ChargeHit_StunsOneTurn()
    {
        int before = playerStats.CurrentHealth;
        StunByCharge();
        Assert.Less(playerStats.CurrentHealth, before, "HP went down");
        Assert.AreEqual(1, player.GetComponents<PlayerStunHandler>().Length);
        Assert.IsTrue(Icon.enabled);
        Assert.AreEqual(1.5f, Icon.transform.localPosition.y, 0.0001f);
        Assert.AreEqual(0.7f, Icon.transform.localScale.x, 0.0001f);
        Assert.AreEqual("Effects", Icon.sortingLayerName);
        Assert.AreEqual(220, Icon.sortingOrder);
    }

    [Test]
    public void ChargeHit_ThroughTakeTurnWithGob4RuleSet()
    {
        EnemyController enemy = CreateEnemy(new Vector3Int(1, 3, 0));
        EnemyRuleSet rules = AssetDatabase.LoadAssetAtPath<EnemyRuleSet>(Gob4RuleSetPath);
        SetField(enemy, "brain", EnemyRules.CreateBrain(rules, EnemyCombatStyle.Melee));
        enemy.Memory.PendingWindUp = EnemyWindUp.Charge;
        enemy.Memory.WindUpDirection = Vector3Int.right;

        SetEnemyPhase();
        Run(enemy.TakeTurn());

        Assert.AreEqual(EnemyCell, enemy.CurrentCell, "charged next to the player");
        Assert.AreEqual(1, TurnsLeft);
    }

    // ── 2. HP가 깎이지 않으면 없음 ─────────────────────────

    [Test]
    public void Dodged_NoStun()
    {
        player.gameObject.AddComponent<SkillCombatEffects>();
        RogueEvasionStatus.Apply(playerStats, 100, 3);
        Assert.AreEqual(100, RogueEvasionStatus.Bonus(playerStats), "precondition: always dodges");
        int before = playerStats.CurrentHealth;
        Charge(CreateEnemy(EnemyCell));
        Assert.AreEqual(before, playerStats.CurrentHealth);
        AssertNoStun("dodge");
    }

    [Test]
    public void OffBalanceMiss_NoStun()
    {
        EnemyController enemy = CreateEnemy(EnemyCell);
        AthleticsOffBalance.Apply(enemy.GetComponent<UnitStats>(), 100);
        int before = playerStats.CurrentHealth;
        Charge(enemy);
        Assert.AreEqual(before, playerStats.CurrentHealth);
        AssertNoStun("off balance");
    }

    [Test]
    public void FullyAbsorbed_NoStun()
    {
        EquipmentItemData staff = Track(ScriptableObject.CreateInstance<EquipmentItemData>());
        staff.slot = EquipmentSlot.Weapon;
        staff.attackType = AttackType.Magic;
        staff.weaponFamily = WeaponFamily.Staff;
        Assert.IsTrue(player.gameObject.AddComponent<EquipmentManager>().Equip(staff, EquipmentSlot.Weapon));

        UISkillData shield = Track(ScriptableObject.CreateInstance<UISkillData>());
        shield.skillClass = SkillClass.Mage;
        shield.passive = SkillPassive.ManaShield;
        shield.kind = SkillKind.Passive;
        shield.power = 100;
        PlayerSkills skills = player.gameObject.AddComponent<PlayerSkills>();
        GetField<List<UISkillData>>(skills, "learned").Add(shield);
        SkillCombatEffects effects = player.gameObject.AddComponent<SkillCombatEffects>();
        SetField(effects, "skills", skills);

        SetField(playerStats, "maxMana", 50);   // 시험 유닛은 기본 마나가 0
        Invoke(playerStats, "Awake");
        int health = playerStats.CurrentHealth;
        int mana = playerStats.CurrentMana;
        Charge(CreateEnemy(EnemyCell), scale: 0f);   // 최소 피해 1 → 마나가 전부 흡수
        Assert.AreEqual(health, playerStats.CurrentHealth);
        Assert.Less(playerStats.CurrentMana, mana, "precondition: mana absorbed it");
        AssertNoStun("absorbed");
    }

    [Test]
    public void ChargePast_NoStun()
    {
        Charge(CreateEnemy(EnemyCell), hitCount: 0);
        AssertNoStun("charge past");
    }

    [Test]
    public void ChargeEndsAwayFromPlayer_NoStun()
    {
        Charge(CreateEnemy(new Vector3Int(1, 3, 0)));
        AssertNoStun("not adjacent");
    }

    // ── 3. 사망 ────────────────────────────────────────────

    [Test]
    public void KilledByThatHit_NoStun()
    {
        EnemyController enemy = CreateEnemy(EnemyCell);
        Charge(enemy, scale: 1000f);
        Assert.IsTrue(playerStats.IsDead);
        AssertNoStun("died");
    }

    [Test]
    public void ChargerDestroyedBeforeImpact_NoStun()
    {
        EnemyController enemy = CreateEnemy(EnemyCell);
        int before = playerStats.CurrentHealth;
        Charge(enemy, onStep: step => { if (step == 1) Object.DestroyImmediate(enemy.gameObject); });
        Assert.AreEqual(before, playerStats.CurrentHealth);
        AssertNoStun("charger gone");
    }

    // ── 4. 값이 0이면 없음, 프리팹 ─────────────────────────

    [Test]
    public void ZeroTurns_NoStun()
    {
        int before = playerStats.CurrentHealth;
        Charge(CreateEnemy(EnemyCell, stunTurns: 0));
        Assert.Less(playerStats.CurrentHealth, before, "still damaged");
        AssertNoStun("stunTurns 0");
    }

    [Test]
    public void NewSettings_DefaultToNoStun()
    {
        ChargeSettings settings = Track(new GameObject("Defaults")).AddComponent<ChargeSettings>();
        Assert.AreEqual(0, settings.StunTurns);
        Assert.IsNull(settings.StunIcon);
    }

    [Test]
    public void Prefabs_OnlyGob4Stuns()
    {
        int others = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            foreach (ChargeSettings settings in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<ChargeSettings>(true))
            {
                // Golem2 보스와 Golem3(Core cs:377에서 돌진 기절 추가) 기절은 GolemTests에서 본다
                if (path == Gob4Path || path == GolemTests.Golem2Path || path == GolemTests.Golem3Path) continue;
                others++;
                Assert.AreEqual(0, settings.StunTurns, path);
            }
        }

        ChargeSettings gob4 = Gob4Settings;
        Assert.AreEqual(1, gob4.StunTurns);
        Assert.AreEqual(0.6f, gob4.StunPause, 0.0001f);
        Assert.IsNotNull(gob4.StunIcon, "icon resolves to a sprite");
        Assert.AreEqual(StunIconGuid, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(gob4.StunIcon)));
    }

    // ── 5. 다른 공격은 없음 ────────────────────────────────

    [TestCase("Melee")]
    [TestCase("DualStrike")]
    [TestCase("Thrust")]
    [TestCase("CrushingBlow")]
    public void OtherAttacks_NoStun(string attack)
    {
        EnemyController enemy = CreateEnemy(EnemyCell);   // 기절하는 돌진 설정을 갖고 있어도
        ICombatOption option;
        switch (attack)
        {
            case "DualStrike":
                enemy.gameObject.AddComponent<DualStrikeSettings>();
                option = new DualStrikeRule();
                break;
            case "Thrust":
                enemy.gameObject.AddComponent<ThrustSettings>();
                EnemyTelegraph.Begin(enemy.Memory, EnemyWindUp.Thrust);
                enemy.Memory.TelegraphCells.Add(PlayerCell);
                option = new ThrustRule();
                break;
            case "CrushingBlow":
                enemy.gameObject.AddComponent<CrushingBlowSettings>();
                EnemyTelegraph.Begin(enemy.Memory, EnemyWindUp.CrushingBlow);
                enemy.Memory.TelegraphCells.Add(PlayerCell);
                option = new CrushingBlowRule();
                break;
            default:
                option = new MeleeAttackRule();
                break;
        }
        SetField(enemy, "brain", new EnemyBrain(new IEnemyRule[] { new CombatChoiceRule(new[] { option }) }));

        int before = playerStats.CurrentHealth;
        Run(enemy.TakeTurn());
        Assert.Less(playerStats.CurrentHealth, before, "precondition: the attack hit");
        AssertNoStun(attack);
    }

    // ── 6. 다시 걸림 ───────────────────────────────────────

    [Test]
    public void HitTwiceSameRound_StillOneTurn_AndAgainAfterConsume()
    {
        SetEnemyPhase();
        Charge(CreateEnemy(EnemyCell));
        Charge(CreateEnemy(PlayerCell + Vector3Int.up));
        Assert.AreEqual(1, TurnsLeft);

        Assert.IsTrue(player.GetComponent<StunnedStatus>().ConsumeTurn());
        Assert.AreEqual(0, TurnsLeft);
        Charge(CreateEnemy(PlayerCell + Vector3Int.right));
        Assert.AreEqual(1, TurnsLeft, "chain stun is allowed");
    }

    // ── 7. 넘김 ────────────────────────────────────────────

    [Test]
    public void TrySkip_NotDuringEnemyPhase()
    {
        StunByCharge();
        Assert.IsFalse(Handler.TrySkipTurn());
        Invoke(Handler, "Update");
        Invoke(Handler, "LateUpdate");
        Assert.AreEqual(1, TurnsLeft);
        Assert.AreEqual(0, turnsEnded);
    }

    [Test]
    public void TrySkip_OnceEvenIfCalledTwice()
    {
        StunByCharge(stunTurns: 2);   // 1턴 설정으로는 "소비해서 막힘"과 "적 턴이라 막힘"을 구분할 수 없다
        SetPlayerPhase();
        Assert.IsTrue(Handler.TrySkipTurn());
        Assert.IsFalse(turns.CanPlayerAct, "the enemy turn started at once");
        Assert.IsFalse(Handler.TrySkipTurn());
        Assert.AreEqual(1, TurnsLeft);
        Assert.AreEqual(1, turnsEnded);
    }

    [Test]
    public void TrySkip_OneTurnOnly()
    {
        StunByCharge();
        SetPlayerPhase();
        Invoke(Handler, "Update");
        Assert.AreEqual(0, TurnsLeft);
        Assert.AreEqual(1, turnsEnded);

        turns.StopAllCoroutines();
        SetPlayerPhase();   // 다음 플레이어 턴
        Invoke(Handler, "Update");
        Invoke(Handler, "LateUpdate");
        Assert.IsTrue(turns.CanPlayerAct);
        Assert.AreEqual(1, turnsEnded);
    }

    [Test]
    public void FullRound_PauseThenSkipBeforeInput()
    {
        StunByCharge();
        bool actedDuringPause = false;
        EnemyController.AllEnemies.Clear();
        int steps = Run(Call(turns, "ProcessEnemyTurn"), _ =>
        {
            actedDuringPause |= turns.CanPlayerAct || Handler.TrySkipTurn();
        });
        Assert.AreEqual(1, steps, "one pause");
        Assert.IsFalse(actedDuringPause);
        Assert.IsTrue(turns.CanPlayerAct, "turn handed back");

        Invoke(Handler, "LateUpdate");   // 같은 프레임
        Assert.IsFalse(turns.CanPlayerAct);
        Assert.AreEqual(1, turnsEnded);
        Assert.AreEqual(0, TurnsLeft);
    }

    [Test]
    public void AppliedDuringEnemyPhase_WorksSameRound()
    {
        EnemyController enemy = CreateEnemy(EnemyCell);
        turns.UnitTurnStarted += (unit, cell) => Charge(enemy);   // 핸들러가 라운드 도중 처음 붙는다
        Assert.AreEqual(1, RunRoundEnd(), "pause in the same round");
        Assert.AreEqual(1, TurnsLeft);
    }

    [Test]
    public void ZeroPause_StillWaitsOnce()
    {
        EnemyController enemy = CreateEnemy(EnemyCell);
        SetField(enemy.GetComponent<ChargeSettings>(), "stunPause", 0f);
        Charge(enemy);
        Assert.AreEqual(1, RunRoundEnd());
    }

    [Test]
    public void GameOver_NoSkip()
    {
        StunByCharge();
        turns.GameOver();
        Assert.IsFalse(Handler.TrySkipTurn());
        Assert.AreEqual(1, TurnsLeft);
        Assert.AreEqual(0, turnsEnded);
    }

    [Test]
    public void DiesWhileStunned_NoPauseNoSkipNoIcon()
    {
        StunByCharge();
        playerStats.ApplyCalculatedDamage(playerStats.CurrentHealth);
        Assert.AreEqual(0, Run(Call(Handler, "BeforePlayerTurn")));
        SetPlayerPhase();
        Assert.IsFalse(Handler.TrySkipTurn());
        Invoke(Handler, "LateUpdate");
        Assert.IsFalse(Icon.enabled);
    }

    [Test]
    public void Handler_RunsBeforeInputScripts()
    {
        DefaultExecutionOrder order = typeof(PlayerStunHandler).GetCustomAttribute<DefaultExecutionOrder>();
        Assert.AreEqual(-10000, order.order);
    }

    // ── 8. 해제가 먼저 ─────────────────────────────────────

    [TestCase("AfterHit", 0)]
    [TestCase("TurnStarted", 0)]
    [TestCase("RoundCompleted", 0)]
    [TestCase("AfterPause", 1)]
    public void ClearedFirst_NoSkip(string moment, int expectedPauses)
    {
        StunByCharge();
        StunnedStatus status = player.GetComponent<StunnedStatus>();
        switch (moment)
        {
            case "AfterHit":
                status.ClearForAthleticsEscape();
                break;
            case "TurnStarted":
                turns.UnitTurnStarted += (unit, cell) => status.ClearForAthleticsEscape();
                break;
            case "RoundCompleted":
                turns.RoundCompleted += status.ClearForAthleticsEscape;
                break;
            case "AfterPause":
                turns.BeforePlayerTurn += () => ClearLater(status);   // 핸들러보다 뒤에 구독
                break;
        }

        Assert.AreEqual(expectedPauses, RunRoundEnd(), "pause");
        Invoke(Handler, "Update");
        Invoke(Handler, "LateUpdate");
        Assert.IsTrue(turns.CanPlayerAct, "the player acts this turn");
        Assert.AreEqual(0, turnsEnded);
        Assert.IsFalse(Icon.enabled);
    }

    private static IEnumerator ClearLater(StunnedStatus status)
    {
        status.ClearForAthleticsEscape();
        yield break;
    }

    // ── 9. 구독·아이콘 ─────────────────────────────────────

    [Test]
    public void ApplyMany_OneSubscriptionOneIcon_DisableCleansUp()
    {
        EnemyController enemy = CreateEnemy(EnemyCell);
        ChargeSettings settings = enemy.GetComponent<ChargeSettings>();
        for (int i = 0; i < 5; i++) PlayerStunHandler.Apply(playerStats, settings);
        Assert.AreEqual(1, HandlerSubscriptions());
        Assert.AreEqual(1, player.GetComponentsInChildren<SpriteRenderer>(true).Length);

        PlayerStunHandler handler = Handler;
        handler.enabled = false;
        if (HandlerSubscriptions() > 0) Invoke(handler, "OnDisable");
        Assert.AreEqual(0, HandlerSubscriptions());
        Assert.IsFalse(Icon.enabled);

        handler.enabled = true;
        Invoke(handler, "OnEnable");
        Invoke(handler, "OnEnable");
        Assert.AreEqual(1, HandlerSubscriptions(), "subscribed again, once");
    }

    [Test]
    public void IconStaysBrieflyAfterConsume_ThenHides()
    {
        StunByCharge();
        StunnedStatus status = player.GetComponent<StunnedStatus>();
        status.ConsumeTurn();
        Invoke(Handler, "LateUpdate");
        Assert.IsTrue(Icon.enabled, "kept after consuming");

        SetField(status, "iconUntil", float.NegativeInfinity);
        Invoke(Handler, "LateUpdate");
        Assert.IsFalse(Icon.enabled);
    }

    [Test]
    public void NoSprite_NoIconButStillStuns()
    {
        EnemyController enemy = CreateEnemy(EnemyCell);
        SetField(enemy.GetComponent<ChargeSettings>(), "stunIcon", null);
        Charge(enemy);
        Assert.AreEqual(1, TurnsLeft);
        Assert.AreEqual(0, player.GetComponentsInChildren<SpriteRenderer>(true).Length);
    }

    // ── 10. 돌진한 적이 없어져도 ───────────────────────────

    [Test]
    public void ChargerDestroyedAfterHit_PauseIconAndSkipStillWork()
    {
        EnemyController enemy = CreateEnemy(EnemyCell);
        SetEnemyPhase();
        Charge(enemy);
        EnemyController.AllEnemies.Clear();
        Object.DestroyImmediate(enemy.gameObject);

        Assert.AreEqual(1, RunRoundEnd(), "pause");
        Assert.IsTrue(Icon.enabled);
        Invoke(Handler, "LateUpdate");
        Assert.AreEqual(0, TurnsLeft);
        Assert.AreEqual(1, turnsEnded);
    }

    // ── 할당 (Explicit) ────────────────────────────────────

    // 횟수는 현재 스레드만, 바이트는 짧은 작업의 최솟값 (DungeonMinimapTests와 같은 이유·방법)
    private const int AllocSamples = 1000;
    private const int FramesPerSample = 20;

    private Action FrameWork(PlayerStunHandler handler)
    {
        Action update = (Action)Delegate.CreateDelegate(typeof(Action), handler, typeof(PlayerStunHandler).GetMethod("Update", Private));
        Action late = (Action)Delegate.CreateDelegate(typeof(Action), handler, typeof(PlayerStunHandler).GetMethod("LateUpdate", Private));
        return () => { update(); late(); };
    }

    [TestCase(true), TestCase(false), Explicit("할당 측정: 이름을 지정해서 실행"), Category("Perf")]
    public void Alloc_UpdateAndLateUpdate(bool stunned)
    {
        StunByCharge();
        if (!stunned)
        {
            player.GetComponent<StunnedStatus>().ClearForAthleticsEscape();
            SetPlayerPhase();
        }
        Action frame = FrameWork(Handler);
        void Work() { for (int i = 0; i < FramesPerSample; i++) frame(); }
        Work();
        (long bytes, int count) = Measure(Work);
        Debug.Log($"ALLOC_RESULT 기절 {(stunned ? "중" : "아님")} (Update+LateUpdate {FramesPerSample}번): {bytes} B/{count}회");
        Assert.AreEqual(0, count);
        Assert.AreEqual(0, bytes);
    }

    [Test, Explicit("측정 방법 확인"), Category("Perf")]
    public void Alloc_PositiveControl()
    {
        object[] sink = new object[FramesPerSample];
        void Work() { for (int i = 0; i < FramesPerSample; i++) sink[i] = new byte[32]; }
        (long bytes, int count) = Measure(Work);
        GC.KeepAlive(sink);
        Debug.Log($"ALLOC_RESULT 기절 양성 대조 (32 B x {FramesPerSample}): {bytes} B/{count}회");
        Assert.AreEqual(FramesPerSample, count);
        Assert.GreaterOrEqual(bytes, FramesPerSample * 32);
    }

    private static (long bytes, int count) Measure(Action work)
    {
        using ProfilerRecorder total = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
        Recorder thread = Recorder.Get("GC.Alloc");
        thread.enabled = false;
        thread.FilterToCurrentThread();
        // 켠 직후 첫 표본에는 측정기 쪽 할당이 가끔 잡힌다(작업과 무관, 양성 대조에서도 난다) → 한 번은 버린다
        thread.enabled = true;
        work();
        thread.enabled = false;

        long minBytes = long.MaxValue;
        int maxCount = 0;
        for (int i = 0; i < AllocSamples; i++)
        {
            long before = total.CurrentValue;
            thread.enabled = true;
            work();
            thread.enabled = false;
            minBytes = Math.Min(minBytes, total.CurrentValue - before);
            maxCount = Math.Max(maxCount, thread.sampleBlockCount);
        }

        thread.CollectFromAllThreads();
        return (minBytes, maxCount);
    }
}
