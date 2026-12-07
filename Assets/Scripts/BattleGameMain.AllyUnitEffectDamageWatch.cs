using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 自分のターン中、〔鉄華団〕／〔テイワズ〕の自分のユニットが効果ダメージを受けたときの監視
/// （GD03-053 グシオンリベイクフルシティ、GD03-129 ホタルビ）。
/// 配備ベース／バトルゾーンの監視カードから OnAllyUnitTookEffectDamage を解決する。
/// ダメージ源は相手・自軍を問わない（公式文に相手限定がない）。
/// </summary>
public partial class BattleGameMain
{
    private const int TekkadanFeatureId = 28;
    private const int TeiwazFeatureId = 27;

    private readonly List<PlayerType> _pendingAllyUnitEffectDamageWatchOwners = new List<PlayerType>();
    private bool _allyUnitEffectDamageWatchFlushRunning;
    private bool _allyUnitEffectDamageWatchResolving;

    /// <summary>
    /// 効果ダメージで実 HP が減ったとき、自ターン中の〔鉄華団〕／〔テイワズ〕味方なら監視を積む。
    /// </summary>
    private void NotifyAllyUnitTookEffectDamageIfNeeded(CardController target, int hpBefore)
    {
        if (ShouldSkipAutomaticEffectsInTestPlay())
        {
            return;
        }

        if (target == null
            || target.Data == null
            || !target.Data.IsUnitLike()
            || target.CurrentHp >= hpBefore)
        {
            return;
        }

        if (!DamagedUnitIsTekkadanOrTeiwaz(target))
        {
            return;
        }

        PlayerType targetOwner = ResolveCardOwner(target.transform);
        if (currentPlayerType != targetOwner)
        {
            return;
        }

        if (IsOnlineBattle() && targetOwner == PlayerType.Enemy)
        {
            return;
        }

        if (CollectOwnerCardsWithAllyUnitTookEffectDamageWatch(targetOwner).Count == 0)
        {
            return;
        }

        if (!_pendingAllyUnitEffectDamageWatchOwners.Contains(targetOwner))
        {
            _pendingAllyUnitEffectDamageWatchOwners.Add(targetOwner);
        }

        TryFlushAllyUnitTookEffectDamageWatches();
    }

    private static bool DamagedUnitIsTekkadanOrTeiwaz(CardController unit)
    {
        if (unit == null)
        {
            return false;
        }

        if (unit.HasFeatureId(TekkadanFeatureId)
            || unit.HasFeatureId(TeiwazFeatureId))
        {
            return true;
        }

        if (unit.Data == null)
        {
            return false;
        }

        return unit.Data.HasFeatureKey("Tekkadan") || unit.Data.HasFeatureKey("Teiwaz");
    }

    private void TryFlushAllyUnitTookEffectDamageWatches()
    {
        if (_allyUnitEffectDamageWatchFlushRunning)
        {
            return;
        }

        if (_pendingAllyUnitEffectDamageWatchOwners.Count == 0)
        {
            return;
        }

        StartCoroutine(CoFlushAllyUnitTookEffectDamageWatches());
    }

    private IEnumerator CoFlushAllyUnitTookEffectDamageWatches()
    {
        _allyUnitEffectDamageWatchFlushRunning = true;
        _allyUnitEffectDamageWatchResolving = true;

        yield return null;
        yield return null;

        while (_pendingAllyUnitEffectDamageWatchOwners.Count > 0)
        {
            PlayerType ownerType = _pendingAllyUnitEffectDamageWatchOwners[0];
            _pendingAllyUnitEffectDamageWatchOwners.RemoveAt(0);

            List<CardController> watchers = CollectOwnerCardsWithAllyUnitTookEffectDamageWatch(ownerType);
            if (watchers.Count == 0)
            {
                continue;
            }

            Debug.Log(
                $"[AllyEffectDmgWatch] owner:{ownerType} watchers:{watchers.Count} turn:{currentPlayerType}");

            bool done = false;
            RunAllyUnitTookEffectDamageWatchCards(ownerType, watchers, 0, () => done = true);
            yield return new WaitUntil(() => done);
        }

        _allyUnitEffectDamageWatchResolving = false;
        _allyUnitEffectDamageWatchFlushRunning = false;
    }

    private List<CardController> CollectOwnerCardsWithAllyUnitTookEffectDamageWatch(PlayerType ownerType)
    {
        List<CardController> result = new List<CardController>();

        CardController baseCard = GetDeployedBaseForRuleSide(ToRuleSide(ownerType));
        if (baseCard != null
            && baseCard.Data != null
            && IsCardInBaseSlot(baseCard)
            && baseCard.CurrentHp > 0
            && CardHasAllyUnitTookEffectDamageWatch(baseCard))
        {
            result.Add(baseCard);
        }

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

            if (CardHasAllyUnitTookEffectDamageWatch(unit))
            {
                result.Add(unit);
            }
        }

        return result;
    }

    private static bool CardHasAllyUnitTookEffectDamageWatch(CardController card)
    {
        if (card?.Data?.timedEffects == null)
        {
            return false;
        }

        for (int t = 0; t < card.Data.timedEffects.Count; t++)
        {
            if (card.Data.timedEffects[t].IsOnAllyUnitTookEffectDamageResolutionBlock())
            {
                return true;
            }
        }

        return false;
    }

    private void RunAllyUnitTookEffectDamageWatchCards(
        PlayerType ownerType,
        List<CardController> watchers,
        int index,
        Action onComplete)
    {
        if (watchers == null || index >= watchers.Count)
        {
            onComplete?.Invoke();
            return;
        }

        CardController watcher = watchers[index];
        if (watcher == null || watcher.Data?.timedEffects == null || watcher.CurrentHp <= 0)
        {
            RunAllyUnitTookEffectDamageWatchCards(ownerType, watchers, index + 1, onComplete);
            return;
        }

        EffectActivationContext activationContext = BuildActivationContext(ownerType, watcher);
        List<TimedEffectData> blocks = new List<TimedEffectData>();
        List<int> blockIndices = new List<int>();
        for (int i = 0; i < watcher.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = watcher.Data.timedEffects[i];
            if (!timed.IsOnAllyUnitTookEffectDamageResolutionBlock())
            {
                continue;
            }

            if (timed.oncePerTurn && HasUsedPaidActivationThisTurn(ownerType, watcher, i))
            {
                continue;
            }

            if (!CanRunTimedBlockAtChainTime(timed, activationContext, "OnAllyUnitTookEffectDamage"))
            {
                continue;
            }

            blocks.Add(timed);
            blockIndices.Add(i);
        }

        if (blocks.Count == 0)
        {
            RunAllyUnitTookEffectDamageWatchCards(ownerType, watchers, index + 1, onComplete);
            return;
        }

        BeginEffectChainObservationScope();
        RunAllyUnitTookEffectDamageWatchTimedBlocks(
            watcher,
            ownerType,
            blocks,
            blockIndices,
            0,
            () =>
            {
                EndEffectChainObservationScope();
                RunAllyUnitTookEffectDamageWatchCards(ownerType, watchers, index + 1, onComplete);
            });
    }

    private void RunAllyUnitTookEffectDamageWatchTimedBlocks(
        CardController sourceCard,
        PlayerType ownerType,
        List<TimedEffectData> blocks,
        List<int> blockIndices,
        int blockIndex,
        Action onComplete)
    {
        if (blocks == null || blockIndex >= blocks.Count)
        {
            onComplete?.Invoke();
            return;
        }

        TimedEffectData block = blocks[blockIndex];
        int timedIndex = blockIndices != null && blockIndex < blockIndices.Count
            ? blockIndices[blockIndex]
            : blockIndex;
        if (block != null && block.oncePerTurn)
        {
            MarkPaidActivationUsedThisTurn(ownerType, sourceCard, timedIndex);
        }

        RunAllyUnitTookEffectDamageEffectChain(
            sourceCard,
            ownerType,
            block != null ? block.GetResolvedEffects() : null,
            0,
            () => RunAllyUnitTookEffectDamageWatchTimedBlocks(
                sourceCard,
                ownerType,
                blocks,
                blockIndices,
                blockIndex + 1,
                onComplete));
    }

    private void RunAllyUnitTookEffectDamageEffectChain(
        CardController sourceCard,
        PlayerType ownerType,
        IReadOnlyList<EffectData> effects,
        int effectIndex,
        Action onComplete)
    {
        if (effects == null || effectIndex >= effects.Count)
        {
            onComplete?.Invoke();
            return;
        }

        EffectData effect = effects[effectIndex];
        void ContinueChain()
        {
            RunAllyUnitTookEffectDamageEffectChain(
                sourceCard,
                ownerType,
                effects,
                effectIndex + 1,
                onComplete);
        }

        void SkipOrAbortRemaining()
        {
            if (effect != null && effect.abortRemainingChainOnSkip)
            {
                onComplete?.Invoke();
                return;
            }

            ContinueChain();
        }

        if (effect == null)
        {
            ContinueChain();
            return;
        }

        EffectActivationContext activationContext = BuildActivationContext(ownerType, sourceCard);
        if (!ShouldApplyChainedEffect(effect, activationContext, "AllyEffectDmg"))
        {
            ContinueChain();
            return;
        }

        if (EffectRequiresManualUnitSelection(effect))
        {
            List<CardController> candidates = ResolveSelectableEffectTargets(sourceCard, ownerType, effect);
            if (candidates.Count == 0)
            {
                SkipOrAbortRemaining();
                return;
            }

            if (RequiresInteractiveManualUnitSelectionUi(ownerType))
            {
                StartCoroutine(CoRunAllyUnitTookEffectDamagePlayerManualSelection(
                    sourceCard,
                    ownerType,
                    effect,
                    candidates,
                    ContinueChain,
                    SkipOrAbortRemaining));
                return;
            }

            TryExecuteManualUnitSelectionEffect(
                sourceCard,
                ownerType,
                effect,
                null,
                ContinueChain,
                SkipOrAbortRemaining);
            return;
        }

        void ApplyThenContinue()
        {
            // 配備ベースの Rest Self はユニット対象フィルタで落ちるため、ここで直接 REST してからミルへ進む。
            if (effect.type == EffectType.Rest && effect.target == TargetType.Self)
            {
                if (sourceCard == null || sourceCard.CurrentHp <= 0 || sourceCard.IsRestState)
                {
                    SkipOrAbortRemaining();
                    return;
                }

                if (!TryApplyRestToUnit(sourceCard))
                {
                    SkipOrAbortRemaining();
                    return;
                }

                QueueOnlineUnitRest(sourceCard);
                ContinueChain();
                return;
            }

            ApplyEffectRespectingLookAsync(
                sourceCard,
                ownerType,
                effect,
                ContinueChain);
        }

        if (effect.type == EffectType.Rest
            && effect.target == TargetType.Self
            && (sourceCard == null || sourceCard.CurrentHp <= 0 || sourceCard.IsRestState))
        {
            SkipOrAbortRemaining();
            return;
        }

        if (effect.optionalPlayerConfirm)
        {
            TryBeginOptionalConfirmedEffect(
                sourceCard,
                ownerType,
                effect,
                onAccepted: ApplyThenContinue,
                onDeclined: SkipOrAbortRemaining);
            return;
        }

        ApplyThenContinue();
    }

    private IEnumerator CoRunAllyUnitTookEffectDamagePlayerManualSelection(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect,
        List<CardController> candidates,
        Action onDone,
        Action onSkipped)
    {
        yield return null;
        yield return null;
        yield return null;

        bool resolved = false;
        OpenManualUnitTargetSelectionUI(
            sourceCard,
            ownerType,
            effect,
            candidates,
            null,
            picked =>
            {
                resolved = true;
                if (picked != null)
                {
                    Debug.Log(
                        $"[AllyEffectDmgWatch] プレイヤーが対象を選択: {picked.Data?.cardName}(id:{picked.Data?.id}) "
                        + $"effect:{effect?.type} source:{sourceCard?.Data?.cardName}(id:{sourceCard?.Data?.id})");
                    ApplyEffectToSpecificTargets(
                        sourceCard,
                        ownerType,
                        effect,
                        new List<CardController> { picked });
                    onDone?.Invoke();
                }
                else
                {
                    Debug.Log(
                        $"[AllyEffectDmgWatch] 対象選択キャンセル effect:{effect?.type} "
                        + $"source:{sourceCard?.Data?.cardName}(id:{sourceCard?.Data?.id})");
                    Action skipAction = onSkipped ?? onDone;
                    skipAction?.Invoke();
                }
            });

        yield return new WaitUntil(() => resolved);
    }
}
