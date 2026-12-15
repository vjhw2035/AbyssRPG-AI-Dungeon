using UnityEngine;

public enum EnemyActionType
{
    Wait,
    Move,
    MeleeAttack,
    RangedAttack,
    Guard,
    WindUp,   // 강한 공격 예고: TargetCell 쪽을 바라보고 자세만 잡는다
    Charge,   // 돌진: TargetCell(멈출 칸)까지 직선으로 달린다
    Summon,   // 소환: 예고 칸마다 해골을 소환한다 (EnemyController.ExecuteSummon)
    LifeDrain, // 생명력 흡수: 플레이어에게 피해를 주고 준 만큼 회복한다 (DamageScale = 배율)
    SpellHit,  // 마법 피해: 명중 판정 없이 공격력 × DamageScale 피해 (EnemyController.ExecuteSpellHit)
    PackHeal,  // 치유 주술: 자기와 반경 안 무리원을 회복한다 (EnemyController.ExecutePackHeal)
    HeavyPunch // 강펀치 실행: TargetCell = 착탄점, HitCount 1이면 플레이어가 피해 칸 안 (일반 강타, 공격력 × DamageScale)
}

// 규칙이 고른 이번 턴의 행동. 실행은 EnemyController가 한다 (보이면 애니메이션, 안 보이면 즉시).
public readonly struct EnemyAction
{
    public EnemyActionType Type { get; }
    public Vector3Int TargetCell { get; }

    // 행동 후 플레이어를 다시 찾아볼지 (순찰·수색으로 움직인 뒤 시야에 들어왔는지 확인)
    public bool RecheckDetection { get; }

    // 근접 공격의 타격 횟수와 타격당 공격력 배율 (쌍검 등)
    public int HitCount { get; }
    public float DamageScale { get; }
    public AbyssEnemyAbility Ability { get; }
    public bool SpecialMelee { get; }

    private EnemyAction(EnemyActionType type, Vector3Int targetCell, bool recheckDetection,
        int hitCount = 1, float damageScale = 1f, AbyssEnemyAbility ability = AbyssEnemyAbility.GenericMagic, bool specialMelee = false)
    {
        Type = type;
        TargetCell = targetCell;
        RecheckDetection = recheckDetection;
        HitCount = hitCount;
        DamageScale = damageScale;
        Ability = ability;
        SpecialMelee = specialMelee;
    }

    public static EnemyAction Wait(bool recheckDetection = false)
    {
        return new EnemyAction(EnemyActionType.Wait, Vector3Int.zero, recheckDetection);
    }

    public static EnemyAction MoveTo(Vector3Int cell, bool recheckDetection = false)
    {
        return new EnemyAction(EnemyActionType.Move, cell, recheckDetection);
    }

    public static EnemyAction MeleeAttack(int hitCount = 1, float damageScale = 1f, bool specialMelee = false)
    {
        return new EnemyAction(EnemyActionType.MeleeAttack, Vector3Int.zero, false, hitCount, damageScale, specialMelee: specialMelee);
    }

    public static EnemyAction Guard()
    {
        return new EnemyAction(EnemyActionType.Guard, Vector3Int.zero, false);
    }

    public static EnemyAction RangedAttack()
    {
        return new EnemyAction(EnemyActionType.RangedAttack, Vector3Int.zero, false);
    }

    // facingCell: 바라볼 칸 (현재 칸 + 방향, 또는 플레이어 칸)
    public static EnemyAction WindUp(Vector3Int facingCell)
    {
        return new EnemyAction(EnemyActionType.WindUp, facingCell, false);
    }

    // stopCell: 멈출 칸. 플레이어를 치면 HitCount = 1, 지나치면 0
    public static EnemyAction Charge(Vector3Int stopCell, bool hitsPlayer, float damageScale)
    {
        return new EnemyAction(EnemyActionType.Charge, stopCell, false, hitsPlayer ? 1 : 0, damageScale);
    }

    public static EnemyAction HeavyPunch(Vector3Int target, bool hitsPlayer, float damageScale)
    {
        return new EnemyAction(EnemyActionType.HeavyPunch, target, false, hitsPlayer ? 1 : 0, damageScale);
    }

    public static EnemyAction Summon()
    {
        return new EnemyAction(EnemyActionType.Summon, Vector3Int.zero, false);
    }

    public static EnemyAction LifeDrain(float damageScale)
    {
        return new EnemyAction(EnemyActionType.LifeDrain, Vector3Int.zero, false, 1, damageScale);
    }

    public static EnemyAction SpellHit(float damageScale, AbyssEnemyAbility ability = AbyssEnemyAbility.GenericMagic)
    {
        return new EnemyAction(EnemyActionType.SpellHit, Vector3Int.zero, false, 1, damageScale, ability);
    }

    public static EnemyAction PackHeal()
    {
        return new EnemyAction(EnemyActionType.PackHeal, Vector3Int.zero, false);
    }

    public override string ToString()
    {
        if (Type == EnemyActionType.Move || Type == EnemyActionType.Charge)
            return $"{Type} {TargetCell}";

        if (Type == EnemyActionType.MeleeAttack && HitCount > 1)
            return $"MeleeAttack x{HitCount}";

        return Type.ToString();
    }
}
