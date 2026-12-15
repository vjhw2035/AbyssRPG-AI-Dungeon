using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

// 전투 선택 (Hostile일 때 한 턴의 전투 행동 고르기):
//   묶인 전투 후보 규칙들이 후보를 넣으면, 점수 비율로 하나를 뽑는다 (Weighted Random).
//   특수 후보 점수 = 확률, 기본 후보 점수 = 1 - 특수 점수 합.
//   기본 후보가 없으면 그 몫은 "넘김"이 되어 false를 돌려주고 다음 우선순위 규칙이 결정한다.
//   선택지가 하나뿐이면 난수를 굴리지 않는다.
public class CombatChoiceRule : IEnemyRule
{
    // 적의 턴은 메인 스레드에서 한 마리씩 진행되므로 하나를 공유해도 안전하다
    public static readonly CombatCandidates Shared = new();

    private readonly ICombatOption[] options;

    // 일반 몫 보장 설정(CombatBalanceSettings). 두뇌는 적마다 하나라 처음 결정한 적에서 한 번만 찾아 둔다
    // (TryGetSettings는 못 찾은 결과를 기억하지 않아, 설정 없는 적이 매 턴 TryGetComponent를 부르지 않게).
    // 값(MinBasicShare)은 매 턴 컴포넌트에서 읽어 플레이 중 Inspector 변경이 바로 반영된다.
    private EnemyController balanceOwner;
    private CombatBalanceSettings balance;

    public IReadOnlyList<ICombatOption> Options => options;

    public CombatChoiceRule(IReadOnlyList<ICombatOption> combatOptions)
    {
        options = new ICombatOption[combatOptions.Count];
        for (int i = 0; i < options.Length; i++)
            options[i] = combatOptions[i];
    }

    public bool TryDecide(in EnemyContext context, out EnemyAction action)
    {
        action = default;

        if (!context.IsHostile)
            return false;

        Shared.Clear();
        PresentationCombatSettings.AddShot(context, Shared);
        for (int i = 0; i < options.Length; i++)
            options[i].AddCandidates(context, Shared);

        // 예고 다음 턴(실행 후보 점수 1 하나)에는 일반 몫을 보장하지 않는다 → 난수 없이 반드시 실행된다
        float minBasicShare = context.Memory.PendingWindUp != EnemyWindUp.None ? 0f : MinBasicShareOf(context.Enemy);
        return Choose(context, Shared, minBasicShare, out action);
    }

    private float MinBasicShareOf(EnemyController enemy)
    {
        if (!ReferenceEquals(balanceOwner, enemy))
        {
            balanceOwner = enemy;
            enemy.TryGetSettings(out balance);
        }

        return balance != null ? balance.MinBasicShare : 0f;
    }

    // 후보 규칙 하나만 넣은 전투 선택. 후보 규칙의 TryDecide가 이것을 쓴다.
    public static bool DecideSingle(ICombatOption option, in EnemyContext context, out EnemyAction action)
    {
        action = default;

        if (!context.IsHostile)
            return false;

        Shared.Clear();
        option.AddCandidates(context, Shared);
        return Choose(context, Shared, 0f, out action);
    }

    // minBasicShare: 기본 후보(또는 넘김)가 최소한 받는 몫. 0이면 기존과 같다
    private static bool Choose(in EnemyContext context, CombatCandidates candidates, float minBasicShare, out EnemyAction action)
    {
        action = default;

        float specialScale = SpecialScale(candidates, minBasicShare);
        bool hasPass = !candidates.HasBasic;
        float passWeight = hasPass ? RestWeight(candidates, specialScale) : 0f;
        bool rolled = CountChoices(candidates, hasPass, passWeight, specialScale) > 1;
        float roll01 = rolled ? Random.value : 0f;
        int index = Pick(candidates, hasPass, passWeight, roll01, specialScale);

        if (context.Enemy.LogCombatScores)
            Log(context, candidates, hasPass, passWeight, index, rolled, roll01, specialScale);

        if (index < 0)
            return false;

        CombatCandidate chosen = candidates[index];
        chosen.Owner.OnChosen(context, chosen);
        action = chosen.Action;
        return true;
    }

    // ── 순수 계산 (테스트 가능) ──────────────────────────────

    // specialScale: 특수 후보 가중치 배율(= 점수 × specialScale). 기본값 1이면 기존 계산과 같다.

    // 기본 후보 또는 넘김이 받는 몫 = max(0, 1 - 특수 점수 합 × specialScale)
    public static float RestWeight(IReadOnlyList<CombatCandidate> candidates, float specialScale = 1f)
    {
        return Mathf.Max(0f, 1f - SpecialSum(candidates) * specialScale);
    }

    // 특수 점수 합이 (1 - minBasicShare)를 넘으면 그 안으로 줄이는 배율. 특수끼리의 비율은 그대로다.
    public static float SpecialScale(IReadOnlyList<CombatCandidate> candidates, float minBasicShare)
    {
        if (minBasicShare <= 0f)
            return 1f;

        float specialSum = SpecialSum(candidates);
        float cap = 1f - minBasicShare;
        return specialSum <= cap ? 1f : cap / specialSum;
    }

    private static float SpecialSum(IReadOnlyList<CombatCandidate> candidates)
    {
        float specialSum = 0f;
        for (int i = 0; i < candidates.Count; i++)
        {
            if (!candidates[i].IsBasic)
                specialSum += candidates[i].Score;
        }

        return specialSum;
    }

    // 점수가 0보다 큰 선택지(후보와 넘김)의 수
    public static int CountChoices(IReadOnlyList<CombatCandidate> candidates, bool hasPass, float passWeight,
        float specialScale = 1f)
    {
        float rest = RestWeight(candidates, specialScale);
        int count = hasPass && passWeight > 0f ? 1 : 0;

        for (int i = 0; i < candidates.Count; i++)
        {
            if (WeightOf(candidates[i], rest, specialScale) > 0f)
                count++;
        }

        return count;
    }

    // roll01(0~1)로 하나를 고른다. 특수 후보(넣은 순서) → 기본 후보 → 넘김 순서로 점수를 누적하고,
    // roll < 누적인 첫 선택지를 돌려준다. 넘김이면 -1.
    // 합계가 1이면 "roll < 특수 점수 → 특수"가 되어 기존 Random.value < chance 판정과 경계가 같다.
    public static int Pick(IReadOnlyList<CombatCandidate> candidates, bool hasPass, float passWeight, float roll01,
        float specialScale = 1f)
    {
        float rest = RestWeight(candidates, specialScale);
        float pass = hasPass ? Mathf.Max(0f, passWeight) : 0f;
        float total = pass;

        for (int i = 0; i < candidates.Count; i++)
            total += WeightOf(candidates[i], rest, specialScale);

        if (total <= 0f)
            return -1;

        float roll = roll01 * total;
        float cumulative = 0f;
        int last = -1;

        for (int i = 0; i < candidates.Count; i++)
        {
            if (candidates[i].IsBasic)
                continue;

            cumulative += candidates[i].Score * specialScale;
            last = i;
            if (roll < cumulative)
                return i;
        }

        for (int i = 0; i < candidates.Count; i++)
        {
            if (!candidates[i].IsBasic || rest <= 0f)
                continue;

            cumulative += rest;
            last = i;
            if (roll < cumulative)
                return i;
        }

        // 남은 몫은 넘김. roll01이 1이거나 반올림 오차로 끝까지 온 경우 마지막 선택지를 고른다
        return pass > 0f ? -1 : last;
    }

    private static float WeightOf(in CombatCandidate candidate, float rest, float specialScale)
    {
        return candidate.IsBasic ? rest : candidate.Score * specialScale;
    }

    // ── 디버그 로그 (logCombatScores가 켜진 적만, 켜졌을 때만 문자열을 만든다) ──

    private static void Log(in EnemyContext context, CombatCandidates candidates, bool hasPass, float passWeight,
        int index, bool rolled, float roll01, float specialScale)
    {
        EnemyController enemy = context.Enemy;
        float rest = RestWeight(candidates, specialScale);
        StringBuilder text = new StringBuilder("[Combat] ").Append(enemy.name).Append(": ");

        for (int i = 0; i < candidates.Count; i++)
        {
            if (i > 0)
                text.Append(" | ");

            AppendLabel(text, candidates[i]);
            text.Append(' ').Append(Format(WeightOf(candidates[i], rest, specialScale)));
        }

        if (hasPass)
        {
            if (candidates.Count > 0)
                text.Append(" | ");
            text.Append("(pass ").Append(Format(passWeight)).Append(')');
        }

        text.Append(" → ");
        if (index < 0)
            text.Append("pass");
        else
            AppendLabel(text, candidates[index]);

        text.Append(rolled ? $" (roll {Format(roll01)})" : " (no roll)");

        // 일반 몫 보장으로 특수 점수를 줄였을 때만 (CombatBalanceSettings)
        if (specialScale < 1f)
            text.Append(" [cap ×").Append(Format(specialScale)).Append(']');

        // 상황 배율 (튜닝 에셋이 연결된 적만)
        CombatSituationTuning tuning = enemy.SituationTuning;
        if (tuning != null)
        {
            float multiplier = tuning.Multiplier(context.SelfHealthRatio, context.PlayerHealthRatio, context.NearbyAllyCount);
            text.Append(" [hp ").Append(Format(context.SelfHealthRatio))
                .Append(", player ").Append(Format(context.PlayerHealthRatio))
                .Append(", allies ").Append(context.NearbyAllyCount < 0 ? "none" : context.NearbyAllyCount.ToString())
                .Append(" → ×").Append(Format(multiplier)).Append(']');
        }

        Debug.Log(text.ToString(), enemy);
    }

    private static void AppendLabel(StringBuilder text, in CombatCandidate candidate)
    {
        text.Append(candidate.Label);

        if (candidate.Action.Type == EnemyActionType.MeleeAttack && candidate.Action.HitCount > 1)
            text.Append(" x").Append(candidate.Action.HitCount);
    }

    private static string Format(float value)
    {
        return value.ToString("0.00", CultureInfo.InvariantCulture);
    }
}
