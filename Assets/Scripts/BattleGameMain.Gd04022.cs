using System.Collections.Generic;

/// <summary>
/// GD04-022 キケロガ（MS形態）（GQ）。
/// 自分のユニットトークンは《突破1》を得る。
/// リンク中、ユニットトークン以外の Lv.value 以下は、どちらが配備してもレストで出る。
/// </summary>
public partial class BattleGameMain
{
    /// <summary>味方の常時《突破》付与。ユニットトークンだけに足す。</summary>
    public int GetAllyTokenBreachAuraAmount(CardController unit)
    {
        if (unit == null || unit.Data == null || !unit.Data.IsUnitToken() || unit.CurrentHp <= 0)
        {
            return 0;
        }

        PlayerType owner = ResolveBattleZoneUnitOwner(unit);
        List<CardController> allies = owner == PlayerType.Player
            ? playerBattleZoneCards
            : enemyBattleZoneCards;
        if (allies == null)
        {
            return 0;
        }

        int total = 0;
        for (int i = 0; i < allies.Count; i++)
        {
            total += SumPermanentTokenBreachGrant(allies[i], owner);
        }

        return total;
    }

    /// <summary>リンク中のキケロガ等により、このユニットをレストで配備するか。</summary>
    private bool ShouldForceNonTokenLowLevelUnitDeployRested(CardController unit)
    {
        if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || unit.Data.IsUnitToken())
        {
            return false;
        }

        int level = unit.CurrentLevel;
        if (AnyLinkedUnitForcesNonTokenDeployRested(playerBattleZoneCards, PlayerType.Player, level))
        {
            return true;
        }

        return AnyLinkedUnitForcesNonTokenDeployRested(enemyBattleZoneCards, PlayerType.Enemy, level);
    }

    private bool AnyLinkedUnitForcesNonTokenDeployRested(
        List<CardController> zone,
        PlayerType owner,
        int deployingLevel)
    {
        if (zone == null)
        {
            return false;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            int maxLevel = GetLinkedNonTokenDeployRestedMaxLevel(zone[i], owner);
            if (maxLevel >= 0 && deployingLevel <= maxLevel)
            {
                return true;
            }
        }

        return false;
    }

    private int GetLinkedNonTokenDeployRestedMaxLevel(CardController source, PlayerType owner)
    {
        if (source == null || source.Data == null || source.CurrentHp <= 0 || source.Data.timedEffects == null)
        {
            return -1;
        }

        // リンク判定は搭乗パイロットを直接見る。条件評価だけに頼ると配備判定が落ちる。
        if (!UnitLinkExtensions.HasValidLinkPilot(source.Data, source.MountedPilot))
        {
            return -1;
        }

        EffectActivationContext ctx = BuildActivationContext(owner, source);
        int maxLevel = -1;
        for (int i = 0; i < source.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = source.Data.timedEffects[i];
            if (timed == null || !timed.HasResolvedEffects())
            {
                continue;
            }

            if (timed.HasActivationConditions()
                && !timed.HasSourceUnitIsLinkedActivationRequirement()
                && !EffectActivationEvaluator.AreTimedConditionsMet(timed, ctx))
            {
                continue;
            }

            IReadOnlyList<EffectData> effects = timed.GetResolvedEffects();
            for (int e = 0; e < effects.Count; e++)
            {
                EffectData effect = effects[e];
                if (effect == null || effect.type != EffectType.ForceNonTokenLowLevelUnitsDeployRested)
                {
                    continue;
                }

                int threshold = effect.value > 0 ? effect.value : 3;
                if (threshold > maxLevel)
                {
                    maxLevel = threshold;
                }
            }
        }

        return maxLevel;
    }

    private int SumPermanentTokenBreachGrant(CardController source, PlayerType owner)
    {
        if (source == null || source.Data == null || source.CurrentHp <= 0 || source.Data.timedEffects == null)
        {
            return 0;
        }

        EffectActivationContext ctx = BuildActivationContext(owner, source);
        int total = 0;
        for (int i = 0; i < source.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = source.Data.timedEffects[i];
            if (timed == null || !timed.HasResolvedEffects())
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, ctx))
            {
                continue;
            }

            IReadOnlyList<EffectData> effects = timed.GetResolvedEffects();
            for (int e = 0; e < effects.Count; e++)
            {
                EffectData effect = effects[e];
                if (effect == null
                    || effect.type != EffectType.GrantBreach
                    || effect.duration != EffectDuration.Permanent
                    || effect.target != TargetType.TokenUnit)
                {
                    continue;
                }

                int amount = effect.value > 0 ? effect.value : 1;
                total += amount;
            }
        }

        return total;
    }
}
