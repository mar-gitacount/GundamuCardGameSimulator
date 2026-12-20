using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 先制攻撃（ユニット戦で相手より先に AP ダメージ。撃破時は反撃を受けない）の判定。
/// </summary>
public static class CardFirstStrikeExtensions
{
    public static bool HasFirstStrike(this CardController unit)
    {
        if (unit == null)
        {
            return false;
        }

        if (unit.HasFirstStrikeUntilEndOfTurnGrant || unit.HasFirstStrikeUntilEndOfBattleGrant)
        {
            return true;
        }

        if (HasPermanentFirstStrike(unit.Data, unit))
        {
            return true;
        }

        CardController pilot = unit.MountedPilot;
        return pilot?.Data != null && HasPermanentFirstStrike(pilot.Data, unit);
    }

    public static bool HasOperationMeteorFeature(this CardData card)
    {
        return card != null && card.HasFeatureKey(CardFeatureKeys.OperationMeteor);
    }

    /// <summary>
    /// カード定義の常時《先制攻撃》（条件なし Permanent、または条件を満たしたマーカー）。
    /// </summary>
    public static bool HasPermanentFirstStrike(this CardData card)
    {
        return HasPermanentFirstStrike(card, runtimeUnit: null);
    }

    private static bool HasPermanentFirstStrike(CardData card, CardController runtimeUnit)
    {
        if (card == null || card.timedEffects == null)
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

            if (!TimedBlockHasPermanentFirstStrike(timed))
            {
                continue;
            }

            if (timed.HasActivationConditions()
                && !MeetsFirstStrikeActivationConditions(timed, runtimeUnit))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private static bool TimedBlockHasPermanentFirstStrike(TimedEffectData timed)
    {
        IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
        for (int j = 0; j < resolved.Count; j++)
        {
            EffectData effect = resolved[j];
            if (effect != null
                && effect.type == EffectType.FirstStrike
                && effect.duration == EffectDuration.Permanent
                && effect.target == TargetType.Self)
            {
                return true;
            }
        }

        return false;
    }

    private static bool MeetsFirstStrikeActivationConditions(TimedEffectData timed, CardController runtimeUnit)
    {
        if (timed == null || !timed.HasActivationConditions())
        {
            return true;
        }

        if (runtimeUnit == null)
        {
            return false;
        }

        BattleGameMain battle = Object.FindObjectOfType<BattleGameMain>();
        if (battle != null
            && battle.TryBuildHighMobilityActivationContext(runtimeUnit, out EffectActivationContext filled)
            && filled != null)
        {
            return EffectActivationEvaluator.AreTimedConditionsMet(timed, filled);
        }

        EffectActivationContext ctx = new EffectActivationContext(
            BattleGameMain.PlayerType.Player,
            runtimeUnit,
            null,
            null,
            null,
            null,
            isOwnerTurn: true,
            mountHostUnit: runtimeUnit,
            mountedPilot: runtimeUnit.MountedPilot);
        return EffectActivationEvaluator.AreTimedConditionsMet(timed, ctx);
    }
}
