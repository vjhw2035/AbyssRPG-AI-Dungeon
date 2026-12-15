using UnityEngine;

// 화염구 (전투 후보, EnemyFireballSettings가 있는 적만, 예고형, Gob5):
//   플레이어가 minRange~maxRange 거리이고 보이면 예고 후보(점수 = chance, 분노면 배율)를 넣는다.
//   예고하면 플레이어 칸과 상하좌우 칸(벽 제외)을 붉게 표시한다.
//   설정 area = SquareAhead(Golem1 바위)면 플레이어보다 시전자 쪽 한 칸 앞을 가운데로 한 3x3을 표시한다(시전자 칸 제외).
//   다음 턴에 플레이어가 그 칸 안이면 마법 피해(EnemyController.ExecuteSpellHit), 아니면 헛친다.
public class FireballRule : ICombatOption
{
    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        return CombatChoiceRule.DecideSingle(this, context, out action);
    }

    public void AddCandidates(in EnemyContext context, CombatCandidates candidates)
    {
        if (!context.IsHostile || !context.IsVisible ||
            !context.Enemy.TryGetSettings(out EnemyFireballSettings settings))
            return;

        EnemyMemory memory = context.Memory;

        if (memory.PendingWindUp == EnemyWindUp.Fireball)
        {
            if (EnemyTelegraph.Contains(memory, context.PlayerCell))
                candidates.AddSpecial(this, EnemyAction.SpellHit(settings.DamageScale, settings.Area == EnemyFireballSettings.AreaShape.SquareAhead ? AbyssEnemyAbility.GolemRock : context.Enemy.IsBoss && context.Enemy.gameObject.scene.name == "DungeonFloor01_Goblins" ? AbyssEnemyAbility.ShamanCross : AbyssEnemyAbility.Fireball), 1f, "Fireball");
            else
                candidates.AddSpecial(this, EnemyAction.Wait(), 1f, "Whiff");
            return;
        }

        if (memory.PendingWindUp != EnemyWindUp.None || memory.FireballCooldownRemaining > 0 ||
            context.DistanceToPlayer < settings.MinRange || context.DistanceToPlayer > settings.MaxRange ||
            !GridVision.HasLineOfSight(context.Cell, context.PlayerCell, context.Enemy.Walls))
            return;

        float score = BossRage.Apply(settings.Chance, context.Enemy);
        candidates.AddSpecial(this, EnemyAction.WindUp(context.PlayerCell), score, "FireballWindUp");
    }

    public void OnChosen(in EnemyContext context, in CombatCandidate chosen)
    {
        if (!context.Enemy.TryGetSettings(out EnemyFireballSettings settings))
            return;

        EnemyController enemy = context.Enemy;
        EnemyMemory memory = context.Memory;

        if (chosen.Action.Type == EnemyActionType.WindUp)
        {
            EnemyTelegraph.Begin(memory, EnemyWindUp.Fireball);
            Vector3Int center = chosen.Action.TargetCell;

            if (settings.Area == EnemyFireballSettings.AreaShape.SquareAhead)
            {
                // Golem1 바위: 플레이어보다 시전자 쪽으로 한 칸 앞이 가운데인 3x3. 가운데를 첫 칸으로 넣는다(착지 이펙트 자리)
                // centerOnPlayer(Golem1 등가시)면 예고할 때의 플레이어 칸이 가운데다
                if (!settings.CenterOnPlayer)
                {
                    Vector3Int toward = enemy.CurrentCell - center;
                    center += new Vector3Int(System.Math.Sign(toward.x), System.Math.Sign(toward.y), 0);
                }
                AddSquare(enemy, center);
            }
            else
            {
                EnemyTelegraph.AddIfWalkable(enemy, center);
                foreach (Vector3Int direction in EnemyController.CardinalDirectionArray)
                    EnemyTelegraph.AddIfWalkable(enemy, center + direction);
            }

            // 등가시 연출(Golem1)은 본체 그림이 예고를 보여 주므로 시전 이펙트를 쓰지 않는다
            if (!enemy.SkillMotionDrawsSpell(out _))
                EnemyController.SpawnEffect(settings.CastEffect, enemy.transform.position);

            // BeginTurn이 매 턴 1씩 줄이므로 +1: 예고한 턴 T 기준 T+N+1부터 다시 예고할 수 있다
            memory.FireballCooldownRemaining = settings.CooldownTurns + 1;
            return;
        }

        // 실행 턴: 맞든 빗나가든 예고 중심 칸으로 불덩이가 날아가 떨어진다 (피해는 TakeTurn이 착지를 기다린 뒤)
        // 등가시 연출(Golem1): 등에서 가시가 날아가 예고 중심에 떨어지고, 피해는 착지 뒤 (SpellHitLeadTime)
        if (enemy.MovementGrid != null && memory.TelegraphCells.Count > 0)
        {
            Vector3 target = enemy.MovementGrid.GetCellCenterWorld(memory.TelegraphCells[0]);
            if (enemy.SkillMotionDrawsSpell(out BossSkillMotion motion))
            {
                float flight = motion.LaunchSpike(target);
                if (chosen.Action.Type == EnemyActionType.SpellHit)
                    enemy.SpellHitLeadTime = flight;
            }
            else
            {
                enemy.LaunchSpellMissile(settings.MissileEffect, settings.ImpactEffect, target);
            }
        }

        EnemyTelegraph.Clear(memory);

        if (chosen.Action.Type == EnemyActionType.Wait)
            Debug.Log($"{enemy.name} whiffs", enemy);
    }

    // center 칸을 먼저, 그다음 둘레 8칸 (벽·시전자 칸 제외)
    private static void AddSquare(EnemyController enemy, Vector3Int center)
    {
        if (center != enemy.CurrentCell)
            EnemyTelegraph.AddIfWalkable(enemy, center);

        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                Vector3Int cell = center + new Vector3Int(dx, dy, 0);
                if ((dx != 0 || dy != 0) && cell != enemy.CurrentCell)
                    EnemyTelegraph.AddIfWalkable(enemy, cell);
            }
        }
    }
}
