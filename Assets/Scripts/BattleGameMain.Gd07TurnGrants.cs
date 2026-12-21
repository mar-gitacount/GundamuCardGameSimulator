using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// GD07-039 / GD07-098 のターン限定付与。
/// セット時のアタック時1ダメージと、リンク時のダメージ済みブロッカー封じを扱う。
/// </summary>
public partial class BattleGameMain
{
    private const string GrantedAttackDeal1EffectSetName = "Damage1_Enemy_SelectSingle";

    /// <summary>同一アタックで、付与されたアタック時1ダメージを二重に解決しない。</summary>
    private bool _grantedAttackDeal1ResolvedThisAttack;

    private TimedEffectData _grantedAttackDeal1Timed;

    /// <summary>新しいアタックの効果解決開始時に、付与アタック効果の解決済みを戻す。</summary>
    private void ResetGrantedAttackDeal1ResolvedThisAttack()
    {
        _grantedAttackDeal1ResolvedThisAttack = false;
    }

    private TimedEffectData GetGrantedAttackDeal1Timed()
    {
        if (_grantedAttackDeal1Timed == null)
        {
            _grantedAttackDeal1Timed = new TimedEffectData
            {
                timing = EffectTiming.OnAttack,
                effectsName = GrantedAttackDeal1EffectSetName,
                effects = new List<EffectData>()
            };
        }

        return _grantedAttackDeal1Timed;
    }

    /// <summary>付与された【アタック時】1ダメージを、印刷効果と同じ敵選択へ載せる。</summary>
    private void AppendGrantedAttackDeal1BlockIfNeeded(
        CardController sourceCard,
        CardController attacker,
        List<TimedEffectData> blocks)
    {
        if (blocks == null
            || sourceCard == null
            || attacker == null
            || sourceCard != attacker
            || !attacker.HasGrantedAttackDeal1UntilEndOfTurn)
        {
            return;
        }

        blocks.Add(GetGrantedAttackDeal1Timed());
    }

    /// <summary>
    /// 印刷の敵対象 OnAttack を終えたあと、セット時に得たアタック時1ダメージを解決する。
    /// 解決 UI を開いたら true。
    /// </summary>
    private bool TryBeginGrantedAttackDeal1OnAttack(
        CardController sourceCard,
        CardController attacker,
        PlayerType attackerOwner,
        CardController attackedTarget,
        System.Action onResolved,
        int sourceIndex)
    {
        if (_grantedAttackDeal1ResolvedThisAttack
            || sourceCard == null
            || attacker == null
            || sourceCard != attacker
            || !attacker.HasGrantedAttackDeal1UntilEndOfTurn)
        {
            return false;
        }

        _grantedAttackDeal1ResolvedThisAttack = true;
        IReadOnlyList<EffectData> effects = NamedEffectSetRegistry.GetEffects(GrantedAttackDeal1EffectSetName);
        if (effects == null || effects.Count == 0 || effects[0] == null)
        {
            Debug.LogWarning("[GD07-098] Damage1_Enemy_SelectSingle が見つからないため、付与アタック効果を解決できません。");
            return false;
        }

        EffectData effect = effects[0];
        List<CardController> candidates = ResolveSelectableEffectTargets(attacker, attackerOwner, effect);
        OnAttackEnemyEffectCursor nextCursor = new OnAttackEnemyEffectCursor(sourceIndex + 1, 0, 0);
        System.Action stepResolved = () => ContinueOnAttackEnemyEffectResolution(
            attacker,
            attackerOwner,
            attackedTarget,
            onResolved,
            nextCursor);

        if (candidates == null || candidates.Count == 0)
        {
            Debug.Log($"[GD07-098] 付与アタック効果の対象なし attacker:{attacker.Data?.cardName}");
            return false;
        }

        Debug.Log(
            $"[GD07-098] 付与アタック効果を解決 attacker:{attacker.Data?.cardName}(id:{attacker.Data?.id}) "
            + $"candidates:{candidates.Count}");
        return TryResolveOnAttackManualUnitPick(
            attacker,
            attacker,
            attackerOwner,
            effect,
            candidates,
            stepResolved,
            onResolved,
            attackedTarget);
    }

    /// <summary>GD07-098：搭乗先へ、このターン中のアタック時1ダメージを付与する。</summary>
    private bool TryApplyGrantAttackDeal1UntilEndOfTurn(EffectData effect, List<CardController> targets)
    {
        if (effect == null || effect.type != EffectType.GrantAttackDeal1UntilEndOfTurn)
        {
            return false;
        }

        if (targets == null || targets.Count == 0)
        {
            return true;
        }

        for (int i = 0; i < targets.Count; i++)
        {
            CardController unit = targets[i];
            if (unit != null && unit.Data != null && unit.Data.IsPilot())
            {
                unit = ResolveEffectSourceBattleHost(unit) ?? unit;
            }

            if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || unit.CurrentHp <= 0)
            {
                continue;
            }

            AbsorbDeployedFieldUnitsIntoBattleZoneLists();
            CardController live = ResolveLiveBattleZoneUnit(unit) ?? unit;
            if (live == null || live.Data == null || !live.Data.IsUnitLike() || live.CurrentHp <= 0)
            {
                continue;
            }

            live.GrantAttackDeal1UntilEndOfTurn();
            QueueOnlineGrantAttackDeal1UntilEndOfTurn(live);
            Debug.Log(
                $"[GD07-098] アタック時1ダメージを付与 {live.Data.cardName}(id:{live.Data.id})");
        }

        return true;
    }

    /// <summary>GD07-039：解決時点の〔CB〕味方へ、ダメージ済みブロッカー封じを付与する。</summary>
    private bool TryApplyGrantDamagedEnemyBlockerLockUntilEndOfTurn(EffectData effect, List<CardController> targets)
    {
        if (effect == null || effect.type != EffectType.GrantDamagedEnemyBlockerLockUntilEndOfTurn)
        {
            return false;
        }

        if (targets == null || targets.Count == 0)
        {
            return true;
        }

        for (int i = 0; i < targets.Count; i++)
        {
            CardController unit = targets[i];
            if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || unit.CurrentHp <= 0)
            {
                continue;
            }

            AbsorbDeployedFieldUnitsIntoBattleZoneLists();
            CardController live = ResolveLiveBattleZoneUnit(unit) ?? unit;
            if (live == null || live.Data == null || !live.Data.IsUnitLike() || live.CurrentHp <= 0)
            {
                continue;
            }

            live.GrantDamagedEnemyBlockerLockUntilEndOfTurn();
            QueueOnlineGrantDamagedEnemyBlockerLockUntilEndOfTurn(live);
            Debug.Log(
                $"[GD07-039] ダメージ済みブロッカー封じを付与 {live.Data.cardName}(id:{live.Data.id})");
        }

        return true;
    }

    /// <summary>
    /// アタック中のユニットが封じを持ち、ブロッカーがダメージを受けているなら《ブロッカー》を発動できない。
    /// </summary>
    private bool IsDamagedBlockerLockedByCurrentAttacker(CardController blocker)
    {
        if (blocker == null || !blocker.IsDamagedForWhileDamagedEffects())
        {
            return false;
        }

        CardController attacker = attackFlowAttackerUnit != null
            ? attackFlowAttackerUnit
            : pendingUnitAttackAttacker;
        return attacker != null && attacker.HasDamagedEnemyBlockerLockUntilEndOfTurn;
    }

    private void ClearGd07TurnGrantsForAllInPlayUnits()
    {
        ClearGd07TurnGrantsOnZone(playerBattleZoneCards);
        ClearGd07TurnGrantsOnZone(enemyBattleZoneCards);
    }

    private static void ClearGd07TurnGrantsOnZone(List<CardController> zone)
    {
        if (zone == null)
        {
            return;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (unit == null)
            {
                continue;
            }

            unit.ClearGrantedAttackDeal1UntilEndOfTurn();
            unit.ClearDamagedEnemyBlockerLockUntilEndOfTurn();
        }
    }
}
