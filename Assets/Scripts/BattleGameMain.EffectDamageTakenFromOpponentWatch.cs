using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// GD02-010 等：相手の効果ダメージでこのユニットの HP が減ったときに割り込み解決する。
/// 戦闘ダメージ・自軍効果・無効化で 0 になった場合は発火しない。
/// </summary>
public partial class BattleGameMain
{
    private struct PendingEffectDamageTakenWatch
    {
        public CardController Unit;
        public PlayerType OwnerType;
        public int OnlineRequestId;
        /// <summary>false のとき自軍効果ダメージ。OnThisUnitTookEffectDamage のみ解決する。</summary>
        public bool FromOpponent;
    }

    private readonly List<PendingEffectDamageTakenWatch> _pendingEffectDamageTakenWatches =
        new List<PendingEffectDamageTakenWatch>();
    private bool _effectDamageTakenWatchFlushRunning;
    private bool _resumeRemoteEffectDamageTakenAfterRemoteApply;
    private bool _effectDamageTakenWatchResolving;

    private bool HasPendingLocalEffectDamageTakenWatch => _pendingEffectDamageTakenWatches.Count > 0;

    /// <summary>
    /// 相手の効果ダメージで実 HP が減った対象を監視キューへ載せる。
    /// オンラインで相手所有なら完了待ち ID を返す。
    /// </summary>
    private int NotifyOpponentEffectDamageTakenIfNeeded(
        CardController sourceCard,
        PlayerType sourceOwner,
        CardController target,
        int hpBefore)
    {
        if (ShouldSkipAutomaticEffectsInTestPlay())
        {
            return 0;
        }

        if (target == null
            || target.Data == null
            || !target.Data.IsUnitLike()
            || target.CurrentHp >= hpBefore)
        {
            return 0;
        }

        PlayerType targetOwner = ResolveCardOwner(target.transform);
        bool fromOpponent = targetOwner != sourceOwner;
        if (!fromOpponent)
        {
            if (!UnitHasUnusedThisUnitTookEffectDamageWatch(target, targetOwner))
            {
                return 0;
            }
        }
        else if (!UnitHasUnusedEffectDamageTakenFromOpponentWatch(target, targetOwner)
            && !UnitHasUnusedThisUnitTookEffectDamageWatch(target, targetOwner))
        {
            return 0;
        }

        if (fromOpponent
            && IsOnlineBattle()
            && !_applyingRemoteBattleAction
            && targetOwner == PlayerType.Enemy)
        {
            int requestId = AllocateOnlineOnDestroyedRequestId();
            _pendingRemoteOnDestroyedRequestIds.Add(requestId);
            ShowOnlineEffectThinkOverlay();
            Debug.Log(
                $"[EffectDmgTakenWatch] wait remote owner request:{requestId} "
                + $"unit:{target.Data.cardName}(id:{target.Data.id})");
            return requestId;
        }

        EnqueueLocalEffectDamageTakenWatch(target, targetOwner, onlineRequestId: 0, fromOpponent);
        return 0;
    }

    private void EnqueueRemoteEffectDamageTakenWatchFromDamageSync(CardController unit, int requestId)
    {
        if (unit == null || unit.Data == null)
        {
            return;
        }

        PlayerType owner = ResolveCardOwner(unit.transform);
        if (owner != PlayerType.Player)
        {
            return;
        }

        if (!UnitHasUnusedEffectDamageTakenFromOpponentWatch(unit, owner)
            && !UnitHasUnusedThisUnitTookEffectDamageWatch(unit, owner))
        {
            if (requestId > 0)
            {
                SendOnlineEffectDamageTakenWatchComplete(requestId);
            }

            return;
        }

        EnqueueLocalEffectDamageTakenWatch(unit, owner, requestId, fromOpponent: true);
        if (_applyingRemoteBattleAction)
        {
            _resumeRemoteEffectDamageTakenAfterRemoteApply = true;
        }
    }

    private void EnqueueLocalEffectDamageTakenWatch(
        CardController unit,
        PlayerType ownerType,
        int onlineRequestId,
        bool fromOpponent)
    {
        if (unit == null)
        {
            return;
        }

        for (int i = 0; i < _pendingEffectDamageTakenWatches.Count; i++)
        {
            if (_pendingEffectDamageTakenWatches[i].Unit == unit)
            {
                PendingEffectDamageTakenWatch merged = _pendingEffectDamageTakenWatches[i];
                if (merged.OnlineRequestId <= 0 && onlineRequestId > 0)
                {
                    merged.OnlineRequestId = onlineRequestId;
                }

                if (fromOpponent)
                {
                    merged.FromOpponent = true;
                }

                _pendingEffectDamageTakenWatches[i] = merged;
                return;
            }
        }

        _pendingEffectDamageTakenWatches.Add(new PendingEffectDamageTakenWatch
        {
            Unit = unit,
            OwnerType = ownerType,
            OnlineRequestId = onlineRequestId,
            FromOpponent = fromOpponent
        });
        Debug.Log(
            $"[EffectDmgTakenWatch] queued {unit.Data?.cardName}(id:{unit.Data?.id}) request:{onlineRequestId}");
    }

    private void ResumeDeferredEffectDamageTakenWatchIfNeeded()
    {
        if (!_resumeRemoteEffectDamageTakenAfterRemoteApply)
        {
            return;
        }

        _resumeRemoteEffectDamageTakenAfterRemoteApply = false;
        if (HasPendingLocalEffectDamageTakenWatch)
        {
            StartCoroutine(FlushPendingEffectDamageTakenFromOpponentWatchCoroutine());
        }
    }

    private IEnumerator FlushPendingEffectDamageTakenFromOpponentWatchCoroutine()
    {
        if (_effectDamageTakenWatchFlushRunning)
        {
            yield return new WaitUntil(() => !_effectDamageTakenWatchFlushRunning);
            yield break;
        }

        if (_pendingEffectDamageTakenWatches.Count == 0)
        {
            yield break;
        }

        _effectDamageTakenWatchFlushRunning = true;
        _effectDamageTakenWatchResolving = true;
        try
        {
            yield return null;

            while (_pendingEffectDamageTakenWatches.Count > 0)
            {
                PendingEffectDamageTakenWatch pending = _pendingEffectDamageTakenWatches[0];
                _pendingEffectDamageTakenWatches.RemoveAt(0);

                bool finished = false;
                ResolveEffectDamageTakenFromOpponentWatch(
                    pending.Unit,
                    pending.OwnerType,
                    pending.OnlineRequestId,
                    pending.FromOpponent,
                    () => finished = true);
                yield return new WaitUntil(() => finished);
            }
        }
        finally
        {
            _effectDamageTakenWatchResolving = false;
            _effectDamageTakenWatchFlushRunning = false;
        }
    }

    private void ResolveEffectDamageTakenFromOpponentWatch(
        CardController unit,
        PlayerType ownerType,
        int onlineRequestId,
        bool fromOpponent,
        Action onComplete)
    {
        void Finish()
        {
            if (onlineRequestId > 0)
            {
                SendOnlineEffectDamageTakenWatchComplete(onlineRequestId);
            }

            onComplete?.Invoke();
        }

        if (unit == null || unit.Data == null)
        {
            Finish();
            return;
        }

        List<EffectDamageTakenWatchBlock> blocks = new List<EffectDamageTakenWatchBlock>();
        CollectEffectDamageTakenWatchBlocksFromCard(unit, unit, ownerType, fromOpponent, blocks);
        CardController pilot = unit.MountedPilot;
        if (pilot != null && pilot.Data != null)
        {
            CollectEffectDamageTakenWatchBlocksFromCard(unit, pilot, ownerType, fromOpponent, blocks);
        }

        if (blocks.Count == 0)
        {
            Finish();
            return;
        }

        Debug.Log(
            $"[EffectDmgTakenWatch] resolve {unit.Data.cardName}(id:{unit.Data.id}) blocks:{blocks.Count}");
        RunEffectDamageTakenFromOpponentBlocks(unit, ownerType, blocks, 0, Finish);
    }

    private struct EffectDamageTakenWatchBlock
    {
        public CardController EffectSource;
        public TimedEffectData Timed;
        public int BlockIndex;
    }

    private bool UnitHasUnusedEffectDamageTakenFromOpponentWatch(CardController unit, PlayerType ownerType)
    {
        return UnitHasUnusedEffectDamageTakenWatch(
            unit,
            ownerType,
            requireFromOpponentTiming: true);
    }

    private bool UnitHasUnusedThisUnitTookEffectDamageWatch(CardController unit, PlayerType ownerType)
    {
        return UnitHasUnusedEffectDamageTakenWatch(
            unit,
            ownerType,
            requireFromOpponentTiming: false);
    }

    private bool UnitHasUnusedEffectDamageTakenWatch(
        CardController unit,
        PlayerType ownerType,
        bool requireFromOpponentTiming)
    {
        if (CardHasUnusedEffectDamageTakenWatch(unit, ownerType, requireFromOpponentTiming))
        {
            return true;
        }

        CardController pilot = unit != null ? unit.MountedPilot : null;
        return CardHasUnusedEffectDamageTakenWatch(pilot, ownerType, requireFromOpponentTiming);
    }

    private bool CardHasUnusedEffectDamageTakenWatch(
        CardController card,
        PlayerType ownerType,
        bool requireFromOpponentTiming)
    {
        if (card?.Data?.timedEffects == null)
        {
            return false;
        }

        for (int i = 0; i < card.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = card.Data.timedEffects[i];
            if (timed == null)
            {
                continue;
            }

            bool matches = requireFromOpponentTiming
                ? timed.IsOnEffectDamageTakenFromOpponentResolutionBlock()
                : timed.IsOnThisUnitTookEffectDamageResolutionBlock();
            if (!matches)
            {
                continue;
            }

            if (timed.oncePerTurn && HasUsedPaidActivationThisTurn(ownerType, card, i))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private void CollectEffectDamageTakenWatchBlocksFromCard(
        CardController hostUnit,
        CardController effectSource,
        PlayerType ownerType,
        bool fromOpponent,
        List<EffectDamageTakenWatchBlock> blocks)
    {
        if (hostUnit == null
            || effectSource?.Data?.timedEffects == null
            || blocks == null)
        {
            return;
        }

        EffectActivationContext ctx = BuildActivationContext(ownerType, hostUnit);
        for (int i = 0; i < effectSource.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = effectSource.Data.timedEffects[i];
            if (timed == null)
            {
                continue;
            }

            bool matches = timed.IsOnThisUnitTookEffectDamageResolutionBlock()
                || (fromOpponent && timed.IsOnEffectDamageTakenFromOpponentResolutionBlock());
            if (!matches)
            {
                continue;
            }

            if (timed.oncePerTurn && HasUsedPaidActivationThisTurn(ownerType, effectSource, i))
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, ctx))
            {
                continue;
            }

            blocks.Add(new EffectDamageTakenWatchBlock
            {
                EffectSource = effectSource,
                Timed = timed,
                BlockIndex = i
            });
        }
    }

    private void RunEffectDamageTakenFromOpponentBlocks(
        CardController hostUnit,
        PlayerType ownerType,
        List<EffectDamageTakenWatchBlock> blocks,
        int index,
        Action onComplete)
    {
        if (blocks == null || index >= blocks.Count)
        {
            onComplete?.Invoke();
            return;
        }

        EffectDamageTakenWatchBlock block = blocks[index];
        TimedEffectData timed = block.Timed;
        if (timed == null)
        {
            RunEffectDamageTakenFromOpponentBlocks(hostUnit, ownerType, blocks, index + 1, onComplete);
            return;
        }

        if (timed.oncePerTurn && block.EffectSource != null)
        {
            MarkPaidActivationUsedThisTurn(ownerType, block.EffectSource, block.BlockIndex);
        }

        IReadOnlyList<EffectData> effects = timed.GetResolvedEffects();
        RunEffectDamageTakenFromOpponentEffectChain(
            hostUnit,
            ownerType,
            effects,
            0,
            () => RunEffectDamageTakenFromOpponentBlocks(hostUnit, ownerType, blocks, index + 1, onComplete));
    }

    private void RunEffectDamageTakenFromOpponentEffectChain(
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
        if (effect == null)
        {
            RunEffectDamageTakenFromOpponentEffectChain(
                sourceCard, ownerType, effects, effectIndex + 1, onComplete);
            return;
        }

        EffectActivationContext activationContext = BuildActivationContext(ownerType, sourceCard);
        if (!ShouldApplyChainedEffect(effect, activationContext, "OnEffectDamageTakenFromOpponent"))
        {
            RunEffectDamageTakenFromOpponentEffectChain(
                sourceCard, ownerType, effects, effectIndex + 1, onComplete);
            return;
        }

        ApplyEffectRespectingLookAsync(
            sourceCard,
            ownerType,
            effect,
            () => RunEffectDamageTakenFromOpponentEffectChain(
                sourceCard, ownerType, effects, effectIndex + 1, onComplete));
    }

    private void SendOnlineEffectDamageTakenWatchComplete(int requestId)
    {
        if (requestId <= 0 || !IsOnlineBattle())
        {
            return;
        }

        int ownerDeckRemain = cardGameRule != null ? cardGameRule.GetRemainingCount() : -1;
        SendOnlineBattleMessage(EosOnlineBattleMessage.CreateOnDestroyedComplete(
            OnlineOnDestroyedCompletePayload.ToJson(requestId, ownerDeckRemain)));
        Debug.Log($"[EffectDmgTakenWatch][Online] complete sent request:{requestId}");
    }
}
