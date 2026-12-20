using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 味方ユニットが相手からダメージを受けたとき（GD04-018 ガンダム・ファラクト）。
/// 戦闘ダメージと効果ダメージの両方。HP が実際に減ったときだけ。
/// 受けたユニットは発動条件の MountHostUnit。〔学園〕や「このユニット以外」はカード側の条件で見る。
/// </summary>
public partial class BattleGameMain
{
    /// <summary>
    /// 相手が与えたダメージで味方ユニットの HP が減ったとき、場の監視ユニットを解決する。
    /// </summary>
    private void NotifyAllyDamagedByOpponentIfNeeded(
        CardController damagedUnit,
        PlayerType damageSourceOwner,
        int hpBefore)
    {
        if (damagedUnit == null
            || damagedUnit.Data == null
            || !damagedUnit.Data.IsUnitLike()
            || damagedUnit.CurrentHp >= hpBefore)
        {
            return;
        }

        PlayerType damagedOwner = ResolveCardOwner(damagedUnit.transform);
        if (damagedOwner == damageSourceOwner)
        {
            return;
        }

        List<CardController> zone = damagedOwner == PlayerType.Player
            ? playerBattleZoneCards
            : enemyBattleZoneCards;
        if (zone == null)
        {
            return;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            CardController watcher = zone[i];
            if (watcher == null || watcher.Data?.timedEffects == null || watcher.CurrentHp <= 0)
            {
                continue;
            }

            if (!watcher.Data.IsUnitLike())
            {
                continue;
            }

            TryResolveAllyDamagedByOpponentWatch(watcher, damagedOwner, damagedUnit);
        }
    }

    private void TryResolveAllyDamagedByOpponentWatch(
        CardController watcher,
        PlayerType ownerType,
        CardController damagedUnit)
    {
        EffectActivationContext activationContext = BuildActivationContext(ownerType, watcher, damagedUnit);
        for (int i = 0; i < watcher.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = watcher.Data.timedEffects[i];
            if (timed == null || !timed.IsOnAllyUnitDamagedByOpponentResolutionBlock())
            {
                continue;
            }

            if (timed.oncePerTurn && HasUsedPaidActivationThisTurn(ownerType, watcher, i))
            {
                continue;
            }

            if (!CanRunTimedBlockAtChainTime(timed, activationContext, "AllyDamagedByOpponent"))
            {
                continue;
            }

            if (timed.oncePerTurn)
            {
                MarkPaidActivationUsedThisTurn(ownerType, watcher, i);
            }

            IReadOnlyList<EffectData> effects = timed.GetResolvedEffects();
            Debug.Log(
                $"[Pharact] {watcher.Data.cardName} EX監視 "
                + $"damaged:{damagedUnit?.Data?.cardName} owner:{ownerType}");
            if (effects == null)
            {
                continue;
            }

            for (int e = 0; e < effects.Count; e++)
            {
                if (effects[e] == null)
                {
                    continue;
                }

                ApplyEffect(watcher, ownerType, effects[e]);
            }
        }
    }
}
