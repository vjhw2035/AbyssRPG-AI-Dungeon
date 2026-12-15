using System.Collections.Generic;
using UnityEngine;

// 사용할 수 있는 행동 규칙 목록. 새 규칙을 만들면 여기에 추가하고 EnemyRules.Create에 연결한다.
// 새 규칙은 항상 맨 뒤에 추가한다 (에셋이 번호로 저장함)
public enum EnemyRuleId
{
    Search,          // 시야를 놓친 뒤 마지막으로 본 위치 수색
    Patrol,          // 플레이어를 모를 때 시작 지점 주변 순찰
    HoldWhenHidden,  // 플레이어 화면 밖에서는 기습 공격하지 않고 대기
    Retreat,         // 인접하면 확률적으로 한 칸 후퇴 (원거리)
    Shoot,           // 사거리 안 + 사선이 열려 있으면 사격 (원거리)
    Reposition,      // 사거리 안인데 사선이 막히면 쏠 수 있는 칸으로 이동 (원거리)
    MeleeAttack,     // 인접하면 근접 공격
    Chase,           // 플레이어에게 한 칸 접근 (A*)
    Investigate,     // 전달받은 위치를 조사하고 원래 자리로 복귀
    Surround,        // 무리가 플레이어 주변으로 흩어져 포위
    Guard,           // 인접한 플레이어 앞에서 확률적으로 방어 자세 (GuardSettings 필요)
    DualStrike,      // 십자 2회 / 대각 1회 공격, 대각이면 확률적으로 십자 칸으로 이동 (DualStrikeSettings 필요)
    Charge,          // 일직선 2~3칸이면 확률적으로 예고 후 다음 턴 벽까지 돌진 (ChargeSettings 필요)
    CrushingBlow,    // 인접하면 확률적으로 기합 후 다음 턴 강타 (CrushingBlowSettings 필요)
    Thrust,          // 일직선 2칸이면 확률적으로 예고 후 다음 턴 찌르기 (ThrustSettings 필요)
    Summon,          // 예고 후 다음 턴 주변에 해골 소환 (SummonSettings 필요, 네크로맨서)
    PoisonCloud,     // 예고 후 다음 턴 플레이어 주변 3x3 중독 (PoisonCloudSettings 필요, 네크로맨서)
    LifeDrain,       // 예고 후 다음 턴 십자 칸 생명력 흡수 (LifeDrainSettings 필요, 네크로맨서)
    KeepDistance,    // 가까우면 물러나고, 적당한 거리면 버틴다 (KeepDistanceSettings 필요, 네크로맨서)
    Fireball,        // 예고 후 다음 턴 플레이어 십자 칸 화염구 (EnemyFireballSettings 필요, Gob5)
    Lightning,       // 일직선이면 예고 후 다음 턴 벽까지 번개 (LightningSettings 필요, Gob5)
    PackHeal,        // 다친 무리원이 있으면 예고 후 다음 턴 주변 무리 회복 (PackHealSettings 필요, Gob5)
    StoneSkin,       // 몸이 하얀 돌처럼 굳어 몇 턴 동안 피해를 크게 줄인다 (StoneSkinSettings 필요, 3층 리자드 우두머리)
    FireBarrage,     // 플레이어 주변 넓은 칸을 예고하고, 다음 턴마다 플레이어를 쫓아 여러 번 폭격한다 (FireBarrageSettings 필요, 3층 드래곤 보스)
    TailSweep,       // 붙어 있으면 예고 후 다음 턴 꼬리로 주변 8칸을 휩쓴다 (TailSweepSettings 필요, 3층 리자드)
    VenomSpit,       // 일직선(대각 포함)이면 예고 후 다음 턴 그 줄로 독침을 뱉는다 + 중독 (VenomSpitSettings 필요, 3층 리자드)
    FlameBreath,     // 가까우면 예고 후 다음 턴 앞쪽 부채꼴로 불을 뿜는다 (FlameBreathSettings 필요, 3층 드래곤)
    WingDive,        // 떨어져 있으면 예고 후 다음 턴 날아올라 플레이어 자리에 내리꽂는다 (WingDiveSettings 필요, 3층 드래곤)
    Inferno,         // 가까우면 넓은 사각형을 예고하고, 보스 칸부터 한 턴에 한 겹씩 불길이 번진다 (InfernoSettings 필요, 3층 드래곤 보스)
    GolemLaser,      // 보이면 플레이어 쪽 곧은 선(비스듬해도 됨)을 벽 앞까지 예고하고, 다음 턴에 쏜다 (GolemLaserSettings 필요, Golem5)
    Rockfall,        // 가까우면 주변 바닥 대부분에 낙석을 예고하고(안전 칸 1곳 보장), 다음 턴에 떨어뜨린다 (RockfallSettings 필요, Golem2 보스)
    GroundRift,      // 일직선(대각 포함)이면 플레이어 쪽 바닥을 예고하고, 다음 턴부터 가까운 칸부터 몇 칸씩 갈라진다 (GroundRiftSettings 필요, Golem4)
    HeavyPunch       // 착탄점을 예고하고 한 턴 기를 모은 뒤 20칸을 강타한다 (HeavyPunchSettings 필요, Golem2 보스)
}

// 적 종류별 규칙 순서. 위에 있을수록 우선한다. 인스펙터에서 순서를 바꾸거나 규칙을 빼고 더할 수 있다.
[CreateAssetMenu(menuName = "Enemies/AI Rule Set", fileName = "EnemyRuleSet")]
public class EnemyRuleSet : ScriptableObject
{
    [SerializeField] private List<EnemyRuleId> rules = new();

    public IReadOnlyList<EnemyRuleId> Rules => rules;
}

public static class EnemyRules
{
    // 규칙 세트를 지정하지 않은 적이 쓰는 기본 순서
    public static readonly EnemyRuleId[] DefaultMelee =
    {
        EnemyRuleId.Search,
        EnemyRuleId.Investigate,
        EnemyRuleId.Patrol,
        EnemyRuleId.HoldWhenHidden,
        EnemyRuleId.MeleeAttack,
        EnemyRuleId.Surround,
        EnemyRuleId.Chase
    };

    public static readonly EnemyRuleId[] DefaultRanged =
    {
        EnemyRuleId.Search,
        EnemyRuleId.Investigate,
        EnemyRuleId.Patrol,
        EnemyRuleId.HoldWhenHidden,
        EnemyRuleId.Retreat,
        EnemyRuleId.Shoot,
        EnemyRuleId.Reposition,
        EnemyRuleId.Chase
    };

    // 규칙은 상태가 없어서 모든 적이 같은 인스턴스를 공유한다 (적마다의 상태는 EnemyMemory에 있음)
    private static readonly Dictionary<EnemyRuleId, IEnemyRule> Instances = new()
    {
        { EnemyRuleId.Search, new SearchRule() },
        { EnemyRuleId.Patrol, new PatrolRule() },
        { EnemyRuleId.HoldWhenHidden, new HoldWhenHiddenRule() },
        { EnemyRuleId.Retreat, new RetreatRule() },
        { EnemyRuleId.Shoot, new ShootRule() },
        { EnemyRuleId.Reposition, new RepositionRule() },
        { EnemyRuleId.MeleeAttack, new MeleeAttackRule() },
        { EnemyRuleId.Chase, new ChaseRule() },
        { EnemyRuleId.Investigate, new InvestigateRule() },
        { EnemyRuleId.Surround, new SurroundRule() },
        { EnemyRuleId.Guard, new GuardRule() },
        { EnemyRuleId.DualStrike, new DualStrikeRule() },
        { EnemyRuleId.Charge, new ChargeRule() },
        { EnemyRuleId.CrushingBlow, new CrushingBlowRule() },
        { EnemyRuleId.Thrust, new ThrustRule() },
        { EnemyRuleId.Summon, new SummonRule() },
        { EnemyRuleId.PoisonCloud, new PoisonCloudRule() },
        { EnemyRuleId.LifeDrain, new LifeDrainRule() },
        { EnemyRuleId.KeepDistance, new KeepDistanceRule() },
        { EnemyRuleId.Fireball, new FireballRule() },
        { EnemyRuleId.Lightning, new LightningRule() },
        { EnemyRuleId.PackHeal, new PackHealRule() },
        { EnemyRuleId.StoneSkin, new StoneSkinRule() },
        { EnemyRuleId.FireBarrage, new FireBarrageRule() },
        { EnemyRuleId.TailSweep, new TailSweepRule() },
        { EnemyRuleId.VenomSpit, new VenomSpitRule() },
        { EnemyRuleId.FlameBreath, new FlameBreathRule() },
        { EnemyRuleId.WingDive, new WingDiveRule() },
        { EnemyRuleId.Inferno, new InfernoRule() },
        { EnemyRuleId.GolemLaser, new GolemLaserRule() },
        { EnemyRuleId.Rockfall, new RockfallRule() },
        { EnemyRuleId.GroundRift, new GroundRiftRule() },
        { EnemyRuleId.HeavyPunch, new HeavyPunchRule() }
    };

    // 전투 후보 규칙(ICombatOption)은 한 묶음으로 점수 비교된다.
    // 첫 번째 후보 규칙이 있던 자리에 CombatChoiceRule 하나로 묶어 넣는다. 나머지 규칙은 순서 그대로다.
    public static EnemyBrain CreateBrain(EnemyRuleSet ruleSet, EnemyCombatStyle style)
    {
        IReadOnlyList<EnemyRuleId> ids = ruleSet != null && ruleSet.Rules.Count > 0
            ? ruleSet.Rules
            : style == EnemyCombatStyle.Ranged ? DefaultRanged : DefaultMelee;

        List<IEnemyRule> rules = new();
        List<ICombatOption> combatOptions = new();
        int combatIndex = -1;

        foreach (EnemyRuleId id in ids)
        {
            IEnemyRule rule = Instances[id];

            if (rule is ICombatOption option)
            {
                if (combatIndex < 0)
                    combatIndex = rules.Count;
                combatOptions.Add(option);
            }
            else
            {
                rules.Add(rule);
            }
        }

        // CombatChoiceRule은 두뇌마다 새로 만든다. 묶인 후보 규칙 인스턴스는 공유한다.
        if (combatIndex >= 0)
            rules.Insert(combatIndex, new CombatChoiceRule(combatOptions));

        return new EnemyBrain(rules);
    }
}
