using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ユニット本体／搭乗パイロットの「低AP／低Lv敵からの戦闘ダメージ無効」パッシブ判定。
/// </summary>
public static class CardPilotBattleDamageImmunityExtensions
{
    /// <summary>
    /// BattleDamageImmunityFromLowApEnemy により、
    /// 敵ユニット（AP または Lv が閾値以下）からの戦闘ダメージを無効化するか。
    /// compareTargetStatToSource 時は閾値＝ダメージ受け側の実効 AP。
    /// timed.oncePerTurn 時は canConsumeOncePerTurnBlock で消費する。
    /// </summary>
    public static bool ShouldIgnoreBattleDamageFromAttacker(
        CardController damageTarget,
        CardController damageSource,
        BattleGameMain.PlayerType damageTargetOwner,
        BattleGameMain.PlayerType damageSourceOwner,
        bool isDamageTargetOwnerTurn,
        Func<TimedEffectData, int, bool> canConsumeOncePerTurnBlock = null,
        IReadOnlyList<CardController> playerBattleZone = null,
        IReadOnlyList<CardController> enemyBattleZone = null)
    {
        if (damageTarget == null
            || damageSource == null
            || damageSource.Data == null
            || !damageSource.Data.IsUnitLike()
            || damageTargetOwner == damageSourceOwner)
        {
            return false;
        }

        EffectActivationContext ctx = BuildCombatImmunityContext(
            damageTarget,
            damageTarget.MountedPilot,
            damageTargetOwner,
            isDamageTargetOwnerTurn,
            playerBattleZone,
            enemyBattleZone);

        if (damageTarget.Data?.timedEffects != null
            && TryIgnoreFromTimedEffects(
                damageTarget.Data.timedEffects,
                damageTarget,
                damageSource,
                ctx,
                damageTarget.Data.cardName,
                canConsumeOncePerTurnBlock))
        {
            return true;
        }

        CardController pilot = damageTarget.MountedPilot;
        if (pilot?.Data?.timedEffects != null
            && TryIgnoreFromTimedEffects(
                pilot.Data.timedEffects,
                pilot,
                damageSource,
                ctx,
                pilot.Data.cardName,
                canConsumeOncePerTurnBlock))
        {
            return true;
        }

        // UntilEOT / UntilEndOfBattle で付与した効果（ST06-013 等）。印刷パッシブとは別リスト。
        if (TryIgnoreFromGrantedImmunities(damageTarget, damageSource))
        {
            return true;
        }

        return false;
    }

    private static bool TryIgnoreFromGrantedImmunities(
        CardController damageTarget,
        CardController damageSource)
    {
        if (damageTarget == null || damageSource == null)
        {
            return false;
        }

        if (TryIgnoreFromGrantList(
                damageTarget.BattleDamageImmunityUntilEndOfTurnGrants,
                damageTarget,
                damageSource))
        {
            return true;
        }

        if (TryIgnoreFromGrantList(
                damageTarget.BattleDamageImmunityUntilEndOfBattleGrants,
                damageTarget,
                damageSource))
        {
            return true;
        }

        return damageTarget.HasGrantedBattleDamageImmunityFromEnemyAp(damageSource.CurrentPower);
    }

    private static bool TryIgnoreFromGrantList(
        IReadOnlyList<EffectData> grants,
        CardController damageTarget,
        CardController damageSource)
    {
        if (grants == null || grants.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < grants.Count; i++)
        {
            EffectData effect = grants[i];
            if (effect == null || effect.type != EffectType.BattleDamageImmunityFromLowApEnemy)
            {
                continue;
            }

            if (effect.filterTargetIsBlocker && !damageSource.HasBlockerKeywordForEffectTarget())
            {
                continue;
            }

            if (effect.GrantsBattleDamageImmunityFromAnyEnemyUnit())
            {
                Debug.Log(
                    $"[BattleDamageImmunity] grant {damageTarget.Data?.cardName} ignores battle dmg "
                    + $"from {damageSource.Data?.cardName} (any enemy Unit)");
                return true;
            }

            int threshold = ResolveImmunityThreshold(effect, damageTarget);
            int attackerStat = ResolveAttackerStatForImmunity(damageSource, effect);
            if (attackerStat > threshold)
            {
                continue;
            }

            string statLabel = FormatImmunityStatLabel(effect);
            Debug.Log(
                $"[BattleDamageImmunity] grant {damageTarget.Data?.cardName} ignores {attackerStat} dmg "
                + $"from {damageSource.Data?.cardName} (max{statLabel}:{threshold})");
            return true;
        }

        return false;
    }

    private static bool TryIgnoreFromTimedEffects(
        IReadOnlyList<TimedEffectData> timedEffects,
        CardController effectOwner,
        CardController damageSource,
        EffectActivationContext ctx,
        string ownerLabel,
        Func<TimedEffectData, int, bool> canConsumeOncePerTurnBlock)
    {
        for (int ti = 0; ti < timedEffects.Count; ti++)
        {
            TimedEffectData timed = timedEffects[ti];
            if (timed == null || !EffectActivationEvaluator.AreTimedConditionsMet(timed, ctx))
            {
                continue;
            }

            IReadOnlyList<EffectData> effects = timed.GetResolvedEffects();
            for (int ei = 0; ei < effects.Count; ei++)
            {
                EffectData effect = effects[ei];
                if (effect == null || effect.type != EffectType.BattleDamageImmunityFromLowApEnemy)
                {
                    continue;
                }

                if (effect.filterTargetIsBlocker && !damageSource.HasBlockerKeywordForEffectTarget())
                {
                    continue;
                }

                if (effect.GrantsBattleDamageImmunityFromAnyEnemyUnit())
                {
                    if (timed.oncePerTurn)
                    {
                        if (canConsumeOncePerTurnBlock == null || !canConsumeOncePerTurnBlock(timed, ti))
                        {
                            continue;
                        }
                    }

                    Debug.Log(
                        $"[BattleDamageImmunity] {ctx.SourceCard?.Data?.cardName} ignores battle dmg "
                        + $"from {damageSource.Data.cardName} (owner:{ownerLabel}, any enemy Unit"
                        + (timed.oncePerTurn ? ", oncePerTurn" : string.Empty) + ")");
                    return true;
                }

                int threshold = ResolveImmunityThreshold(effect, ctx.SourceCard);
                int attackerStat = ResolveAttackerStatForImmunity(damageSource, effect);
                if (attackerStat > threshold)
                {
                    continue;
                }

                if (timed.oncePerTurn)
                {
                    if (canConsumeOncePerTurnBlock == null || !canConsumeOncePerTurnBlock(timed, ti))
                    {
                        continue;
                    }
                }

                string statLabel = FormatImmunityStatLabel(effect);
                Debug.Log(
                    $"[BattleDamageImmunity] {ctx.SourceCard?.Data?.cardName} ignores {attackerStat} dmg "
                    + $"from {damageSource.Data.cardName} (owner:{ownerLabel}, max{statLabel}:{threshold}"
                    + (timed.oncePerTurn ? ", oncePerTurn" : string.Empty) + ")");
                return true;
            }
        }

        return false;
    }

    private static int ResolveImmunityThreshold(EffectData effect, CardController damageTarget)
    {
        if (effect != null && effect.GrantsBattleDamageImmunityFromAnyEnemyUnit())
        {
            return int.MaxValue;
        }

        if (effect != null && effect.compareTargetStatToSource && damageTarget != null)
        {
            return damageTarget.CurrentPower;
        }

        return effect != null && effect.value > 0 ? effect.value : 3;
    }

    private static int ResolveAttackerStatForImmunity(CardController attacker, EffectData effect)
    {
        if (effect != null && effect.statTarget == EffectStatTarget.Level)
        {
            if (attacker?.Data != null && attacker.Data.IsUnitToken())
            {
                return 0;
            }

            return attacker != null ? attacker.CurrentLevel : 0;
        }

        if (effect != null && effect.statTarget == EffectStatTarget.HP)
        {
            return attacker != null ? attacker.CurrentHp : 0;
        }

        return attacker != null ? attacker.CurrentPower : 0;
    }

    private static string FormatImmunityStatLabel(EffectData effect)
    {
        if (effect != null && effect.statTarget == EffectStatTarget.Level)
        {
            return "Lv";
        }

        if (effect != null && effect.statTarget == EffectStatTarget.HP)
        {
            return "HP";
        }

        return "AP";
    }

    private static EffectActivationContext BuildCombatImmunityContext(
        CardController hostUnit,
        CardController pilot,
        BattleGameMain.PlayerType ownerType,
        bool isOwnerTurn,
        IReadOnlyList<CardController> playerBattleZone,
        IReadOnlyList<CardController> enemyBattleZone)
    {
        return new EffectActivationContext(
            ownerType,
            hostUnit,
            playerBattleZone,
            enemyBattleZone,
            playerHand: null,
            enemyHand: null,
            isOwnerTurn: isOwnerTurn,
            mountHostUnit: hostUnit,
            mountedPilot: pilot);
    }
}
