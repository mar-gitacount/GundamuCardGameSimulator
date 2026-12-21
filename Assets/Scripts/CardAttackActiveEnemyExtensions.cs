using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// アクティブ（REST でない）敵ユニットを攻撃できる能力のデータ判定。
/// </summary>
public static class CardAttackActiveEnemyExtensions
{
    /// <summary>カード定義の Permanent AttackActiveEnemyUnit 効果を収集。条件は見ない。</summary>
    public static void CollectPermanentAttackActiveEnemyEffects(CardData card, List<EffectData> results)
    {
        CollectPermanentAttackActiveEnemyEffects(card, results, runtimeUnit: null, requireConditionsMet: false);
    }

    /// <summary>
    /// フィールド上のユニット向け。発動条件（セット中・トラッシュ枚数など）を満たす Permanent だけ集める。
    /// </summary>
    public static void CollectPermanentAttackActiveEnemyEffects(
        CardData card,
        List<EffectData> results,
        CardController runtimeUnit)
    {
        CollectPermanentAttackActiveEnemyEffects(card, results, runtimeUnit, requireConditionsMet: true);
    }

    private static void CollectPermanentAttackActiveEnemyEffects(
        CardData card,
        List<EffectData> results,
        CardController runtimeUnit,
        bool requireConditionsMet)
    {
        if (card == null || results == null || card.timedEffects == null)
        {
            return;
        }

        for (int i = 0; i < card.timedEffects.Count; i++)
        {
            TimedEffectData timed = card.timedEffects[i];
            if (timed == null || !timed.HasResolvedEffects())
            {
                continue;
            }

            if (requireConditionsMet && !MeetsAttackActiveEnemyActivationConditions(timed, runtimeUnit))
            {
                continue;
            }

            IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
            for (int j = 0; j < resolved.Count; j++)
            {
                EffectData effect = resolved[j];
                if (effect != null
                    && effect.type == EffectType.AttackActiveEnemyUnit
                    && effect.duration == EffectDuration.Permanent)
                {
                    results.Add(effect);
                }
            }
        }
    }

    /// <summary>条件なしなら true。条件付きはホストユニットの現在状態で判定する。</summary>
    private static bool MeetsAttackActiveEnemyActivationConditions(
        TimedEffectData timed,
        CardController runtimeUnit)
    {
        if (timed == null || !timed.HasActivationConditions())
        {
            return true;
        }

        if (runtimeUnit == null)
        {
            return false;
        }

        BattleGameMain battle = UnityEngine.Object.FindObjectOfType<BattleGameMain>();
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

    /// <summary>カード定義に常時（Permanent）のアクティブ攻撃マーカーがあるか。</summary>
    public static bool HasPermanentAttackActiveEnemyAbility(this CardData card)
    {
        if (card == null)
        {
            return false;
        }

        var scratch = new List<EffectData>(2);
        CollectPermanentAttackActiveEnemyEffects(card, scratch);
        return scratch.Count > 0;
    }

    /// <summary>攻撃者が持つ AttackActiveEnemyUnit 効果を収集（本体・搭乗パイロット・ランタイム付与）。</summary>
    public static void CollectAttackActiveEnemyEffects(CardController unit, List<EffectData> results)
    {
        if (unit == null || results == null)
        {
            return;
        }

        AppendAttackActiveEnemyGrants(unit.AttackActiveEnemyUntilEndOfTurnGrants, results);
        AppendAttackActiveEnemyGrants(unit.AttackActiveEnemyUntilEndOfBattleGrants, results);

        if (unit.Data != null)
        {
            CollectPermanentAttackActiveEnemyEffects(unit.Data, results, unit);
        }

        CardController pilot = unit.MountedPilot;
        if (pilot == null)
        {
            return;
        }

        AppendAttackActiveEnemyGrants(pilot.AttackActiveEnemyUntilEndOfTurnGrants, results);
        AppendAttackActiveEnemyGrants(pilot.AttackActiveEnemyUntilEndOfBattleGrants, results);

        if (pilot.Data != null)
        {
            CollectPermanentAttackActiveEnemyEffects(pilot.Data, results, unit);
        }
    }

    private static void AppendAttackActiveEnemyGrants(
        IReadOnlyList<EffectData> grants,
        List<EffectData> results)
    {
        if (grants == null)
        {
            return;
        }

        for (int i = 0; i < grants.Count; i++)
        {
            EffectData effect = grants[i];
            if (effect != null && effect.type == EffectType.AttackActiveEnemyUnit)
            {
                results.Add(effect);
            }
        }
    }

    /// <summary>フィールド上のユニット（搭乗パイロット含む）がアクティブ攻撃を持つか。</summary>
    public static bool HasAttackActiveEnemyAbility(this CardController unit)
    {
        if (unit == null)
        {
            return false;
        }

        var scratch = new List<EffectData>(4);
        CollectAttackActiveEnemyEffects(unit, scratch);
        return scratch.Count > 0;
    }

    /// <summary>REST でない敵ユニットを、この攻撃者の AttackActiveEnemyUnit 効果で攻撃できるか。</summary>
    public static bool CanAttackerTargetActiveEnemy(this CardController attacker, CardController target)
    {
        if (attacker == null || target == null || target.IsRestState)
        {
            return false;
        }

        var effects = new List<EffectData>(4);
        CollectAttackActiveEnemyEffects(attacker, effects);
        if (effects.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < effects.Count; i++)
        {
            EffectData effect = effects[i];
            if (effect == null)
            {
                continue;
            }

            // Feature は付与先候補用。攻撃可能敵の条件はステータスとキーワード。
            if (!effect.HasAttackActiveEnemyTargetStatFilter() && !effect.requireTargetHasKeywordEffect)
            {
                return true;
            }

            if (effect.MatchesAttackActiveEnemyTargetFilter(target, attacker))
            {
                return true;
            }
        }

        return false;
    }
}
