using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 自分のターン中、自分のユニットが相手ユニットにバトルダメージを与えたときの場監視
/// （GD03-076 フリーダムガンダム（ミーティア））。
/// トラッシュ送付より前に解決する。HP が 0 になった相手は破壊し、手札には戻さない。
/// </summary>
public partial class BattleGameMain
{
    private struct AllyDealtBattleDamageWatchBlock
    {
        public CardController Watcher;
        public TimedEffectData Timed;
        public int BlockIndex;
    }

    /// <summary>
    /// ユニット戦ダメージ交換のあと、トラッシュ前に呼ぶ。
    /// 実 HP が減った側が相手ユニットなら、与えた味方側の監視効果を解決する。
    /// </summary>
    private void NotifyAllyDealtBattleDamageToEnemyUnitWatchThen(
        CardController attacker,
        PlayerType attackerOwner,
        CardController defender,
        PlayerType defenderOwner,
        int attackerHpBefore,
        int defenderHpBefore,
        Action onComplete)
    {
        if (ShouldSkipAutomaticEffectsInTestPlay())
        {
            onComplete?.Invoke();
            return;
        }

        List<(CardController dealer, CardController damaged, PlayerType dealerOwner)> events =
            new List<(CardController, CardController, PlayerType)>(2);

        TryAddAllyDealtBattleDamageEvent(
            events, attacker, attackerOwner, defender, defenderOwner, defenderHpBefore);
        TryAddAllyDealtBattleDamageEvent(
            events, defender, defenderOwner, attacker, attackerOwner, attackerHpBefore);

        RunAllyDealtBattleDamageEvents(events, 0, onComplete);
    }

    private static void TryAddAllyDealtBattleDamageEvent(
        List<(CardController dealer, CardController damaged, PlayerType dealerOwner)> events,
        CardController dealer,
        PlayerType dealerOwner,
        CardController damaged,
        PlayerType damagedOwner,
        int damagedHpBefore)
    {
        if (events == null
            || dealer == null
            || dealer.Data == null
            || !dealer.Data.IsUnitLike()
            || damaged == null
            || damaged.Data == null
            || !damaged.Data.IsUnitLike()
            || dealerOwner == damagedOwner
            || damaged.CurrentHp <= 0
            || damagedHpBefore <= damaged.CurrentHp)
        {
            return;
        }

        events.Add((dealer, damaged, dealerOwner));
    }

    private void RunAllyDealtBattleDamageEvents(
        List<(CardController dealer, CardController damaged, PlayerType dealerOwner)> events,
        int index,
        Action onComplete)
    {
        if (events == null || index >= events.Count)
        {
            onComplete?.Invoke();
            return;
        }

        (CardController dealer, CardController damaged, PlayerType dealerOwner) ev = events[index];
        NotifyAllyDealtBattleDamageToEnemyUnitWatch(
            ev.dealer,
            ev.damaged,
            ev.dealerOwner,
            () => RunAllyDealtBattleDamageEvents(events, index + 1, onComplete));
    }

    private void NotifyAllyDealtBattleDamageToEnemyUnitWatch(
        CardController dealer,
        CardController damaged,
        PlayerType dealerOwner,
        Action onComplete)
    {
        if (dealer == null
            || damaged == null
            || damaged.CurrentHp <= 0
            || !IsCardOnBattleZone(damaged)
            || dealerOwner != currentPlayerType)
        {
            onComplete?.Invoke();
            return;
        }

        List<CardController> watchers = CollectOwnerUnitsWithAllyDealtBattleDamageWatch(dealerOwner);
        if (watchers.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        List<AllyDealtBattleDamageWatchBlock> blocks = new List<AllyDealtBattleDamageWatchBlock>();
        for (int i = 0; i < watchers.Count; i++)
        {
            CardController watcher = watchers[i];
            EffectActivationContext context = BuildAllyDealtBattleDamageActivationContext(
                dealerOwner,
                watcher,
                dealer,
                damaged);
            CollectAllyDealtBattleDamageBlocks(watcher, dealerOwner, context, blocks);
        }

        if (blocks.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        Debug.Log(
            $"[AllyDealtBattleDmg] dealer:{dealer.Data.cardName}(id:{dealer.Data.id}) "
            + $"damaged:{damaged.Data.cardName}(id:{damaged.Data.id}) "
            + $"owner:{dealerOwner} watchers:{watchers.Count} blocks:{blocks.Count}");

        RunAllyDealtBattleDamageWatchTimedBlocks(
            dealerOwner,
            dealer,
            damaged,
            blocks,
            0,
            onComplete);
    }

    private List<CardController> CollectOwnerUnitsWithAllyDealtBattleDamageWatch(PlayerType ownerType)
    {
        List<CardController> result = new List<CardController>();
        List<CardController> zone = ownerType == PlayerType.Player
            ? playerBattleZoneCards
            : enemyBattleZoneCards;
        if (zone == null)
        {
            return result;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || unit.CurrentHp <= 0)
            {
                continue;
            }

            if (CardHasAllyDealtBattleDamageWatch(unit))
            {
                result.Add(unit);
            }
        }

        return result;
    }

    private static bool CardHasAllyDealtBattleDamageWatch(CardController card)
    {
        if (card?.Data?.timedEffects == null)
        {
            return false;
        }

        for (int t = 0; t < card.Data.timedEffects.Count; t++)
        {
            if (card.Data.timedEffects[t].IsOnAllyDealtBattleDamageToEnemyUnitResolutionBlock())
            {
                return true;
            }
        }

        return false;
    }

    private EffectActivationContext BuildAllyDealtBattleDamageActivationContext(
        PlayerType ownerType,
        CardController watcher,
        CardController dealer,
        CardController damaged)
    {
        CardData[] observed = dealer != null && dealer.Data != null
            ? new[] { dealer.Data }
            : Array.Empty<CardData>();
        return new EffectActivationContext(
            ownerType,
            watcher,
            playerBattleZoneCards,
            enemyBattleZoneCards,
            CollectHandControllers(cardGameRule),
            CollectHandControllers(enemyCardGameRule),
            isOwnerTurn: ownerType == currentPlayerType,
            mountHostUnit: watcher,
            mountedPilot: watcher != null ? watcher.MountedPilot : null,
            observedCards: observed,
            ownerTrashCardIds: cardGameRule != null ? cardGameRule.GetTrashCardIds() : null,
            opponentTrashCardIds: enemyCardGameRule != null ? enemyCardGameRule.GetTrashCardIds() : null,
            destroyingCard: dealer,
            hasDestroyingCardOwner: true,
            destroyingCardOwner: ownerType,
            battlingEnemyUnit: damaged,
            ownerHasDeployedBase: HasOwnerBaseOrExForActivation(ownerType),
            ownerDeployedBase: GetDeployedBaseForRuleSide(ToRuleSide(ownerType)));
    }

    private void CollectAllyDealtBattleDamageBlocks(
        CardController watcher,
        PlayerType ownerType,
        EffectActivationContext activationContext,
        List<AllyDealtBattleDamageWatchBlock> blocks)
    {
        if (watcher?.Data?.timedEffects == null || blocks == null)
        {
            return;
        }

        for (int i = 0; i < watcher.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = watcher.Data.timedEffects[i];
            if (timed == null || !timed.IsOnAllyDealtBattleDamageToEnemyUnitResolutionBlock())
            {
                continue;
            }

            if (timed.oncePerTurn && HasUsedPaidActivationThisTurn(ownerType, watcher, i))
            {
                continue;
            }

            if (!CanRunTimedBlockAtChainTime(timed, activationContext, "OnAllyDealtBattleDamageToEnemyUnit"))
            {
                continue;
            }

            blocks.Add(new AllyDealtBattleDamageWatchBlock
            {
                Watcher = watcher,
                Timed = timed,
                BlockIndex = i
            });
        }
    }

    private void RunAllyDealtBattleDamageWatchTimedBlocks(
        PlayerType ownerType,
        CardController dealer,
        CardController damaged,
        List<AllyDealtBattleDamageWatchBlock> blocks,
        int index,
        Action onComplete)
    {
        if (blocks == null || index >= blocks.Count)
        {
            onComplete?.Invoke();
            return;
        }

        AllyDealtBattleDamageWatchBlock block = blocks[index];
        RunAllyDealtBattleDamageEffectChain(
            block.Watcher,
            ownerType,
            dealer,
            damaged,
            block.Timed,
            block.BlockIndex,
            block.Timed != null ? block.Timed.GetResolvedEffects() : null,
            0,
            markedOncePerTurn: false,
            () => RunAllyDealtBattleDamageWatchTimedBlocks(
                ownerType,
                dealer,
                damaged,
                blocks,
                index + 1,
                onComplete));
    }

    private void RunAllyDealtBattleDamageEffectChain(
        CardController watcher,
        PlayerType ownerType,
        CardController dealer,
        CardController damaged,
        TimedEffectData timed,
        int timedBlockIndex,
        IReadOnlyList<EffectData> effects,
        int effectIndex,
        bool markedOncePerTurn,
        Action onComplete)
    {
        if (effects == null || effectIndex >= effects.Count)
        {
            onComplete?.Invoke();
            return;
        }

        EffectData effect = effects[effectIndex];
        if (effect == null)
        {
            RunAllyDealtBattleDamageEffectChain(
                watcher,
                ownerType,
                dealer,
                damaged,
                timed,
                timedBlockIndex,
                effects,
                effectIndex + 1,
                markedOncePerTurn,
                onComplete);
            return;
        }

        EffectActivationContext activationContext = BuildAllyDealtBattleDamageActivationContext(
            ownerType,
            watcher,
            dealer,
            damaged);
        if (!ShouldApplyChainedEffect(effect, activationContext, "OnAllyDealtBattleDamageToEnemyUnit"))
        {
            RunAllyDealtBattleDamageEffectChain(
                watcher,
                ownerType,
                dealer,
                damaged,
                timed,
                timedBlockIndex,
                effects,
                effectIndex + 1,
                markedOncePerTurn,
                onComplete);
            return;
        }

        void ContinueAfterApply()
        {
            RunAllyDealtBattleDamageEffectChain(
                watcher,
                ownerType,
                dealer,
                damaged,
                timed,
                timedBlockIndex,
                effects,
                effectIndex + 1,
                true,
                onComplete);
        }

        void Skip()
        {
            RunAllyDealtBattleDamageEffectChain(
                watcher,
                ownerType,
                dealer,
                damaged,
                timed,
                timedBlockIndex,
                effects,
                effectIndex + 1,
                markedOncePerTurn,
                onComplete);
        }

        void ApplyToDamaged()
        {
            if (damaged == null
                || damaged.Data == null
                || damaged.CurrentHp <= 0
                || !IsCardOnBattleZone(damaged))
            {
                Skip();
                return;
            }

            if (!markedOncePerTurn && timed != null && timed.oncePerTurn && watcher != null)
            {
                MarkPaidActivationUsedThisTurn(ownerType, watcher, timedBlockIndex);
            }

            ApplyEffectToSpecificTargets(
                watcher,
                ownerType,
                effect,
                new List<CardController> { damaged });
            ContinueAfterApply();
        }

        if (effect.optionalPlayerConfirm)
        {
            TryBeginOptionalConfirmedEffect(
                watcher,
                ownerType,
                effect,
                onAccepted: ApplyToDamaged,
                onDeclined: Skip);
            return;
        }

        ApplyToDamaged();
    }
}
