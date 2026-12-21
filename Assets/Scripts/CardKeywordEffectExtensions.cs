using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// フィールド上のユニットが、keyword_effect_master.json のキーワードを持つか判定する。
/// 印刷に加え、搭乗パイロット由来とターン終了までの付与も含む。
/// 新しいキーワードは RegisterDetector で検出器を足し、JSON へエントリを追加する。
/// </summary>
public static class CardKeywordEffectExtensions
{
    private static readonly Dictionary<string, Func<CardController, bool>> detectors =
        new Dictionary<string, Func<CardController, bool>>(StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> missingDetectorLogged =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    static CardKeywordEffectExtensions()
    {
        RegisterDetector(KeywordEffectKeys.Repair, HasRepairKeyword);
        RegisterDetector(KeywordEffectKeys.Breach, HasBreachKeyword);
        RegisterDetector(KeywordEffectKeys.FirstStrike, HasFirstStrikeKeyword);
        RegisterDetector(KeywordEffectKeys.Support, HasSupportKeyword);
        RegisterDetector(KeywordEffectKeys.HighMobility, HasHighMobilityKeyword);
        RegisterDetector(KeywordEffectKeys.Suppress, HasSuppressKeyword);
        RegisterDetector(KeywordEffectKeys.Blocker, HasBlockerKeyword);
    }

    /// <summary>後から追加するキーワードの検出器を登録する。同じ key は上書きする。</summary>
    public static void RegisterDetector(string keywordKey, Func<CardController, bool> detector)
    {
        if (string.IsNullOrWhiteSpace(keywordKey) || detector == null)
        {
            return;
        }

        detectors[keywordKey.Trim()] = detector;
    }

    public static bool HasDetector(string keywordKey)
    {
        return !string.IsNullOrWhiteSpace(keywordKey) && detectors.ContainsKey(keywordKey.Trim());
    }

    /// <summary>登録済みキーワードのいずれかを持つか（JSON 一覧が定義）。</summary>
    public static bool HasAnyRegisteredKeywordEffect(this CardController unit)
    {
        return KeywordEffectRegistry.UnitHasAnyRegisteredKeyword(unit);
    }

    /// <summary>指定 keywordKey のキーワードを、いまのユニットが持つか。</summary>
    public static bool HasKeywordEffect(this CardController unit, string keywordKey)
    {
        if (unit == null || string.IsNullOrWhiteSpace(keywordKey))
        {
            return false;
        }

        string key = keywordKey.Trim();
        if (!detectors.TryGetValue(key, out Func<CardController, bool> detector) || detector == null)
        {
            if (missingDetectorLogged.Add(key))
            {
                Debug.LogWarning(
                    $"[KeywordEffect] keywordKey '{key}' の検出器がありません。JSON 追加後に RegisterDetector してください。");
            }

            return false;
        }

        return detector(unit);
    }

    private static bool HasRepairKeyword(CardController unit)
    {
        if (unit == null)
        {
            return false;
        }

        if (unit.ShouldShowRepairKeywordIcon())
        {
            return true;
        }

        if (CardHasRepairKeyword(unit.Data, unit))
        {
            return true;
        }

        CardController pilot = unit.MountedPilot;
        return pilot != null && CardHasRepairKeyword(pilot.Data, unit);
    }

    private static bool CardHasRepairKeyword(CardData card, CardController host)
    {
        if (card == null)
        {
            return false;
        }

        if (card.isRepair && card.repairAmount > 0)
        {
            return true;
        }

        if (card.timedEffects == null)
        {
            return false;
        }

        for (int i = 0; i < card.timedEffects.Count; i++)
        {
            TimedEffectData timed = card.timedEffects[i];
            if (timed == null)
            {
                continue;
            }

            string effectsName = timed.effectsName ?? string.Empty;
            if (string.Equals(
                    effectsName.Trim(),
                    "GrantRepair1_WhileOtherUnitWithFeature",
                    StringComparison.Ordinal)
                && MeetsKeywordActivationConditions(timed, host))
            {
                return true;
            }

            if (!timed.HasResolvedEffects() || !MeetsKeywordActivationConditions(timed, host))
            {
                continue;
            }

            IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
            for (int j = 0; j < resolved.Count; j++)
            {
                EffectData effect = resolved[j];
                if (effect != null
                    && effect.type == EffectType.GrantTurnEndRepair
                    && effect.duration == EffectDuration.Permanent)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool HasBreachKeyword(CardController unit)
    {
        return unit != null && unit.GetBreachAmount() > 0;
    }

    private static bool HasFirstStrikeKeyword(CardController unit)
    {
        return unit != null && unit.HasFirstStrike();
    }

    private static bool HasSupportKeyword(CardController unit)
    {
        if (unit == null)
        {
            return false;
        }

        if (unit.CopiedSupportApUntilEndOfTurn > 0)
        {
            return true;
        }

        if (CardHasSupportKeyword(unit.Data, unit))
        {
            return true;
        }

        CardController pilot = unit.MountedPilot;
        return pilot != null && CardHasSupportKeyword(pilot.Data, unit);
    }

    private static bool CardHasSupportKeyword(CardData card, CardController host)
    {
        if (card?.timedEffects == null)
        {
            return false;
        }

        for (int i = 0; i < card.timedEffects.Count; i++)
        {
            TimedEffectData timed = card.timedEffects[i];
            if (timed == null || timed.timing != EffectTiming.OnMain)
            {
                continue;
            }

            if (!MeetsKeywordActivationConditions(timed, host))
            {
                continue;
            }

            string effectsName = timed.effectsName ?? string.Empty;
            if (effectsName.IndexOf("Support", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            if (LooksLikeSupportResolved(timed))
            {
                return true;
            }
        }

        return false;
    }

    private static bool LooksLikeSupportResolved(TimedEffectData timed)
    {
        IReadOnlyList<EffectData> resolved = timed?.GetResolvedEffects();
        if (resolved == null || resolved.Count < 2)
        {
            return false;
        }

        EffectData rest = resolved[0];
        if (rest == null || rest.type != EffectType.Rest || rest.target != TargetType.Self)
        {
            return false;
        }

        for (int i = 1; i < resolved.Count; i++)
        {
            EffectData buff = resolved[i];
            if (buff == null || buff.type != EffectType.Buff)
            {
                continue;
            }

            if (buff.target != TargetType.AllyOtherUnit && buff.target != TargetType.AllyUnit)
            {
                continue;
            }

            if (buff.statTarget == EffectStatTarget.AP || buff.statTarget == EffectStatTarget.Both)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasHighMobilityKeyword(CardController unit)
    {
        return unit != null && unit.HasHighMobilityAbility();
    }

    private static bool HasSuppressKeyword(CardController unit)
    {
        if (unit == null)
        {
            return false;
        }

        if (unit.HasSuppressUntilEndOfTurnGrant)
        {
            return true;
        }

        if (CardHasSuppressKeyword(unit.Data, unit))
        {
            return true;
        }

        CardController pilot = unit.MountedPilot;
        return pilot != null && CardHasSuppressKeyword(pilot.Data, unit);
    }

    private static bool CardHasSuppressKeyword(CardData card, CardController host)
    {
        if (card?.timedEffects == null)
        {
            return false;
        }

        for (int i = 0; i < card.timedEffects.Count; i++)
        {
            TimedEffectData timed = card.timedEffects[i];
            if (timed == null || !timed.HasResolvedEffects())
            {
                continue;
            }

            if (timed.timing != EffectTiming.OnShieldAttack
                && timed.timing != EffectTiming.OnPlayed)
            {
                continue;
            }

            if (!MeetsKeywordActivationConditions(timed, host))
            {
                continue;
            }

            IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
            for (int j = 0; j < resolved.Count; j++)
            {
                EffectData effect = resolved[j];
                if (effect == null || effect.type != EffectType.Suppress)
                {
                    continue;
                }

                if (timed.timing == EffectTiming.OnShieldAttack
                    || effect.duration == EffectDuration.Permanent)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool HasBlockerKeyword(CardController unit)
    {
        return unit != null && unit.HasBlockerKeywordForEffectTarget();
    }

    /// <summary>条件なしなら true。条件付きはホストユニットの現在状態で判定する。</summary>
    private static bool MeetsKeywordActivationConditions(TimedEffectData timed, CardController host)
    {
        if (timed == null || !timed.HasActivationConditions())
        {
            return true;
        }

        if (host == null)
        {
            return false;
        }

        BattleGameMain battle = UnityEngine.Object.FindObjectOfType<BattleGameMain>();
        if (battle != null
            && battle.TryBuildHighMobilityActivationContext(host, out EffectActivationContext filled)
            && filled != null)
        {
            return EffectActivationEvaluator.AreTimedConditionsMet(timed, filled);
        }

        EffectActivationContext ctx = new EffectActivationContext(
            BattleGameMain.PlayerType.Player,
            host,
            null,
            null,
            null,
            null,
            isOwnerTurn: true,
            mountHostUnit: host,
            mountedPilot: host.MountedPilot);
        return EffectActivationEvaluator.AreTimedConditionsMet(timed, ctx);
    }
}
