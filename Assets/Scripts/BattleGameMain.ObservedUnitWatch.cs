using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>MarkObservedUnit によるユニット監視と OnObservedUnitTrigger 報酬の解決。</summary>
public partial class BattleGameMain
{
    private sealed class ObservedUnitWatchEntry
    {
        public CardController SourceCard;
        public CardData SourceData;
        public PlayerType Owner;
        public ObservedUnitTriggerKind TriggerKind;
        public bool KeepAfterSourceRemoved;
        public bool RequireBattleDamageKill;
        public bool ExpiresAtBattleEnd;
        /// <summary>
        /// 味方全体＋時限の MarkObservedUnit。配備時点の盤面だけでなく、
        /// このターン中に後から出た対象ユニットの撃破も監視する（ペーネロペー等）。
        /// </summary>
        public bool WatchMatchingOwnerAlliesUntilExpiry;
        public List<CardFeatureData> RequiredFeatures;
        public readonly HashSet<int> MarkedInstanceIds = new HashSet<int>();
    }

    private readonly List<ObservedUnitWatchEntry> _observedUnitWatches = new List<ObservedUnitWatchEntry>();

    /// <summary>
    /// 監視登録種別と発火イベントが対応するか。
    /// 敵ユニット破壊監視はシールド／配備ベース／EXベース破壊でも同様に発火する。
    /// </summary>
    private static bool IsObservedUnitWatchTriggerMatch(
        ObservedUnitTriggerKind watchKind,
        ObservedUnitTriggerKind eventKind)
    {
        if (watchKind == eventKind)
        {
            return true;
        }

        return watchKind == ObservedUnitTriggerKind.EnemyUnitDestroyed
            && (eventKind == ObservedUnitTriggerKind.ShieldDestroyed
                || eventKind == ObservedUnitTriggerKind.BaseDestroyed
                || eventKind == ObservedUnitTriggerKind.ExBaseDestroyed);
    }

    private void ClearObservedUnitWatches()
    {
        Debug.Log($"[ObservedUnitWatch] クリア 登録数:{_observedUnitWatches.Count}");
        _observedUnitWatches.Clear();
    }

    private void RegisterObservedUnitWatch(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect,
        List<CardController> markedUnits)
    {
        if (sourceCard == null || sourceCard.Data == null || effect == null)
        {
            return;
        }

        bool watchMatchingOwnerAlliesUntilExpiry =
            effect.target == TargetType.AllyAllUnits
            && (effect.duration == EffectDuration.UntilEndOfTurn
                || effect.duration == EffectDuration.UntilEndOfBattle);

        if (!watchMatchingOwnerAlliesUntilExpiry
            && (markedUnits == null || markedUnits.Count == 0))
        {
            return;
        }

        ObservedUnitTriggerKind triggerKind = effect.ResolveObservedUnitTriggerKind();
        ObservedUnitWatchEntry entry = new ObservedUnitWatchEntry
        {
            SourceCard = sourceCard,
            SourceData = sourceCard.Data,
            Owner = ownerType,
            TriggerKind = triggerKind,
            KeepAfterSourceRemoved = effect.duration == EffectDuration.UntilEndOfTurn
                || effect.duration == EffectDuration.UntilEndOfBattle,
            RequireBattleDamageKill = effect.resolveAfterDealtBattleDamage,
            ExpiresAtBattleEnd = effect.duration == EffectDuration.UntilEndOfBattle,
            WatchMatchingOwnerAlliesUntilExpiry = watchMatchingOwnerAlliesUntilExpiry,
            RequiredFeatures = new List<CardFeatureData>(effect.GetTargetFeatures()),
        };

        if (markedUnits != null)
        {
            for (int i = 0; i < markedUnits.Count; i++)
            {
                CardController unit = markedUnits[i];
                if (unit == null || unit.Data == null || !unit.Data.IsUnitLike())
                {
                    continue;
                }

                AssignBattleInstanceIdIfNeeded(unit);
                if (unit.BattleInstanceId > 0)
                {
                    entry.MarkedInstanceIds.Add(unit.BattleInstanceId);
                }
            }
        }

        if (entry.MarkedInstanceIds.Count == 0 && !entry.WatchMatchingOwnerAlliesUntilExpiry)
        {
            return;
        }

        _observedUnitWatches.Add(entry);
        Debug.Log(
            $"[ObservedUnitWatch] 登録 source:{sourceCard.Data.cardName}(id:{sourceCard.Data.id}) "
            + $"trigger:{triggerKind} units:{entry.MarkedInstanceIds.Count} "
            + $"watchAllAllies:{entry.WatchMatchingOwnerAlliesUntilExpiry}");
    }

    private void PruneObservedUnitWatchesOnCardRemoved(CardController removedCard)
    {
        if (removedCard == null)
        {
            return;
        }

        for (int i = _observedUnitWatches.Count - 1; i >= 0; i--)
        {
            ObservedUnitWatchEntry entry = _observedUnitWatches[i];
            if (entry.SourceCard == removedCard)
            {
                if (!entry.KeepAfterSourceRemoved)
                {
                    _observedUnitWatches.RemoveAt(i);
                    continue;
                }

                entry.SourceCard = null;
            }

            if (removedCard.BattleInstanceId > 0)
            {
                entry.MarkedInstanceIds.Remove(removedCard.BattleInstanceId);
            }

            if (entry.SourceData == null)
            {
                _observedUnitWatches.RemoveAt(i);
                continue;
            }

            if (entry.MarkedInstanceIds.Count == 0 && !entry.WatchMatchingOwnerAlliesUntilExpiry)
            {
                _observedUnitWatches.RemoveAt(i);
            }
        }
    }

    private void ClearObservedUnitWatchesAtEndOfBattle()
    {
        for (int i = _observedUnitWatches.Count - 1; i >= 0; i--)
        {
            if (_observedUnitWatches[i] != null && _observedUnitWatches[i].ExpiresAtBattleEnd)
            {
                _observedUnitWatches.RemoveAt(i);
            }
        }
    }

    private void TriggerObservedUnitWatchEffects(
        CardController destroyedUnit,
        PlayerType destroyedOwner,
        CardController killer,
        PlayerType killerOwner,
        ObservedUnitTriggerKind triggerKind,
        System.Action onComplete,
        bool destroyedByBattleDamage = false)
    {
        if (killer == null || killer.Data == null || killer.BattleInstanceId <= 0)
        {
            onComplete?.Invoke();
            return;
        }

        List<ObservedUnitWatchEntry> matches = new List<ObservedUnitWatchEntry>();
        for (int i = 0; i < _observedUnitWatches.Count; i++)
        {
            ObservedUnitWatchEntry entry = _observedUnitWatches[i];
            if (entry == null
                || entry.SourceData == null
                || (entry.RequireBattleDamageKill && !destroyedByBattleDamage)
                || !IsObservedUnitWatchTriggerMatch(entry.TriggerKind, triggerKind)
                || !ObservedUnitWatchMatchesKiller(entry, killer, killerOwner))
            {
                continue;
            }

            if (!HasEffectTiming(entry.SourceData, EffectTiming.OnObservedUnitTrigger))
            {
                continue;
            }

            matches.Add(entry);
        }

        if (matches.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        Debug.Log(
            $"[OnObservedUnitTrigger] actor:{killer.Data.cardName}(id:{killer.Data.id}) "
            + $"trigger:{triggerKind} victim:{destroyedUnit?.Data?.cardName} watches:{matches.Count}");
        RunObservedUnitWatchRewardQueue(
            matches,
            0,
            killerOwner,
            killer,
            destroyedUnit,
            triggerKind,
            destroyedByBattleDamage,
            onComplete);
    }

    /// <summary>
    /// 明示マーク済み、または味方全体時限監視で特徴が一致する自軍ユニットか。
    /// </summary>
    private static bool ObservedUnitWatchMatchesKiller(
        ObservedUnitWatchEntry entry,
        CardController killer,
        PlayerType killerOwner)
    {
        if (entry == null || killer == null || killer.Data == null || !killer.Data.IsUnitLike())
        {
            return false;
        }

        if (killer.BattleInstanceId > 0 && entry.MarkedInstanceIds.Contains(killer.BattleInstanceId))
        {
            return true;
        }

        if (!entry.WatchMatchingOwnerAlliesUntilExpiry || killerOwner != entry.Owner)
        {
            return false;
        }

        return MatchesRequiredFeatures(killer, entry.RequiredFeatures);
    }

    private void RunObservedUnitWatchRewardQueue(
        List<ObservedUnitWatchEntry> matches,
        int matchIndex,
        PlayerType actingOwner,
        CardController actingUnit,
        CardController triggerContextUnit,
        ObservedUnitTriggerKind triggerKind,
        bool destroyedByBattleDamage,
        System.Action onComplete)
    {
        if (matches == null || matchIndex >= matches.Count)
        {
            onComplete?.Invoke();
            return;
        }

        ObservedUnitWatchEntry entry = matches[matchIndex];
        ResolveOnObservedUnitTriggerRewards(
            entry,
            entry.Owner,
            actingUnit,
            triggerContextUnit,
            triggerKind,
            destroyedByBattleDamage,
            () => RunObservedUnitWatchRewardQueue(
                matches,
                matchIndex + 1,
                actingOwner,
                actingUnit,
                triggerContextUnit,
                triggerKind,
                destroyedByBattleDamage,
                onComplete));
    }

    private void ResolveOnObservedUnitTriggerRewards(
        ObservedUnitWatchEntry entry,
        PlayerType ownerType,
        CardController actingUnit,
        CardController triggerContextUnit,
        ObservedUnitTriggerKind triggerKind,
        bool destroyedByBattleDamage,
        System.Action onComplete)
    {
        if (entry == null || entry.SourceData == null)
        {
            onComplete?.Invoke();
            return;
        }

        CardController sourceCard = entry.SourceCard != null ? entry.SourceCard : actingUnit;
        if (sourceCard == null)
        {
            onComplete?.Invoke();
            return;
        }

        EffectActivationContext activationContext =
            BuildObservedUnitTriggerActivationContext(
                ownerType,
                sourceCard,
                actingUnit,
                triggerContextUnit,
                destroyedByBattleDamage);
        List<TimedEffectData> blocks = new List<TimedEffectData>();
        for (int i = 0; i < entry.SourceData.timedEffects.Count; i++)
        {
            TimedEffectData timed = entry.SourceData.timedEffects[i];
            if (timed == null
                || !timed.IsOnObservedUnitTriggerResolutionBlock()
                || !timed.MatchesObservedUnitTriggerKind(triggerKind))
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, activationContext))
            {
                continue;
            }

            blocks.Add(timed);
        }

        if (blocks.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        RunOnObservedUnitTriggerTimedBlocks(
            sourceCard,
            ownerType,
            actingUnit,
            triggerContextUnit,
            destroyedByBattleDamage,
            blocks,
            0,
            onComplete);
    }

    private void RunOnObservedUnitTriggerTimedBlocks(
        CardController sourceCard,
        PlayerType ownerType,
        CardController actingUnit,
        CardController triggerContextUnit,
        bool destroyedByBattleDamage,
        List<TimedEffectData> blocks,
        int blockIndex,
        System.Action onComplete)
    {
        if (blocks == null || blockIndex >= blocks.Count)
        {
            onComplete?.Invoke();
            return;
        }

        TimedEffectData block = blocks[blockIndex];
        EffectActivationContext activationContext =
            BuildObservedUnitTriggerActivationContext(
                ownerType,
                sourceCard,
                actingUnit,
                triggerContextUnit,
                destroyedByBattleDamage);
        if (!CanRunTimedBlockAtChainTime(block, activationContext, "OnObservedUnitTrigger"))
        {
            RunOnObservedUnitTriggerTimedBlocks(
                sourceCard,
                ownerType,
                actingUnit,
                triggerContextUnit,
                destroyedByBattleDamage,
                blocks,
                blockIndex + 1,
                onComplete);
            return;
        }

        TryExecuteOnObservedUnitTriggerEffectChain(
            sourceCard,
            ownerType,
            actingUnit,
            triggerContextUnit,
            destroyedByBattleDamage,
            block.GetResolvedEffects(),
            0,
            () => RunOnObservedUnitTriggerTimedBlocks(
                sourceCard,
                ownerType,
                actingUnit,
                triggerContextUnit,
                destroyedByBattleDamage,
                blocks,
                blockIndex + 1,
                onComplete));
    }

    private void TryExecuteOnObservedUnitTriggerEffectChain(
        CardController sourceCard,
        PlayerType ownerType,
        CardController actingUnit,
        CardController triggerContextUnit,
        bool destroyedByBattleDamage,
        IReadOnlyList<EffectData> effects,
        int index,
        System.Action onDone)
    {
        if (effects == null || index >= effects.Count)
        {
            onDone?.Invoke();
            return;
        }

        EffectData effect = effects[index];
        if (effect == null)
        {
            TryExecuteOnObservedUnitTriggerEffectChain(
                sourceCard, ownerType, actingUnit, triggerContextUnit, destroyedByBattleDamage, effects, index + 1, onDone);
            return;
        }

        if (effect.type == EffectType.MarkObservedUnit)
        {
            TryExecuteOnObservedUnitTriggerEffectChain(
                sourceCard, ownerType, actingUnit, triggerContextUnit, destroyedByBattleDamage, effects, index + 1, onDone);
            return;
        }

        if (effect.type == EffectType.Destroy
            && effect.resolveAfterDealtBattleDamage
            && triggerContextUnit != null)
        {
            List<CardController> singleTarget = new List<CardController> { triggerContextUnit };
            FilterTargetsByUnitCondition(singleTarget, effect, sourceCard, ownerType);
            if (singleTarget.Count > 0)
            {
                ApplyEffectToSpecificTargets(sourceCard, ownerType, effect, singleTarget);
            }

            TryExecuteOnObservedUnitTriggerEffectChain(
                sourceCard, ownerType, actingUnit, triggerContextUnit, destroyedByBattleDamage, effects, index + 1, onDone);
            return;
        }

        EffectActivationContext activationContext =
            BuildObservedUnitTriggerActivationContext(
                ownerType,
                sourceCard,
                actingUnit,
                triggerContextUnit,
                destroyedByBattleDamage);
        if (!ShouldApplyChainedEffect(effect, activationContext, "OnObservedUnitTrigger"))
        {
            TryExecuteOnObservedUnitTriggerEffectChain(
                sourceCard, ownerType, actingUnit, triggerContextUnit, destroyedByBattleDamage, effects, index + 1, onDone);
            return;
        }

        if (TryExecutePriorChainPickedTargetEffect(
            sourceCard,
            ownerType,
            effect,
            () => TryExecuteOnObservedUnitTriggerEffectChain(
                sourceCard, ownerType, actingUnit, triggerContextUnit, destroyedByBattleDamage, effects, index + 1, onDone)))
        {
            return;
        }

        if (effect.type == EffectType.DeployBase && effect.RequiresDeployBaseFromTrashSelection())
        {
            int baseMagnitude = ResolveEffectMagnitude(effect, ownerType, sourceCard);
            ApplyDeployBaseEffect(
                sourceCard,
                ownerType,
                effect,
                baseMagnitude > 0 ? baseMagnitude : 1,
                allowBurstSource: false,
                onComplete: () => TryExecuteOnObservedUnitTriggerEffectChain(
                    sourceCard, ownerType, actingUnit, triggerContextUnit, destroyedByBattleDamage, effects, index + 1, onDone));
            return;
        }

        if (effect.type == EffectType.DeployUnit && effect.RequiresDeployUnitZoneSelection())
        {
            ApplyDeployUnitEffect(
                sourceCard,
                ownerType,
                effect,
                () => TryExecuteOnObservedUnitTriggerEffectChain(
                    sourceCard, ownerType, actingUnit, triggerContextUnit, destroyedByBattleDamage, effects, index + 1, onDone));
            return;
        }

        if (EffectRequiresManualHandSelection(effect))
        {
            TryExecuteManualHandSelectionEffect(
                sourceCard,
                ownerType,
                effect,
                () => TryExecuteOnObservedUnitTriggerEffectChain(
                    sourceCard, ownerType, actingUnit, triggerContextUnit, destroyedByBattleDamage, effects, index + 1, onDone));
            return;
        }

        if (EffectRequiresManualUnitSelection(effect))
        {
            TryExecuteManualUnitSelectionEffect(
                sourceCard,
                ownerType,
                effect,
                null,
                () => TryExecuteOnObservedUnitTriggerEffectChain(
                    sourceCard, ownerType, actingUnit, triggerContextUnit, destroyedByBattleDamage, effects, index + 1, onDone));
            return;
        }

        if (IsFieldWideUnitDamageEffect(effect))
        {
            TryApplyFieldWideDamageWithPreviewAsync(
                sourceCard,
                ownerType,
                effect,
                () => TryExecuteOnObservedUnitTriggerEffectChain(
                    sourceCard, ownerType, actingUnit, triggerContextUnit, destroyedByBattleDamage, effects, index + 1, onDone));
            return;
        }

        ApplyEffectRespectingLookAsync(
            sourceCard,
            ownerType,
            effect,
            () => TryExecuteOnObservedUnitTriggerEffectChain(
                sourceCard, ownerType, actingUnit, triggerContextUnit, destroyedByBattleDamage, effects, index + 1, onDone));
    }

    private IEnumerator WaitObservedUnitWatchEffectsCoroutine(
        CardController killer,
        PlayerType killerOwner,
        ObservedUnitTriggerKind triggerKind)
    {
        bool done = false;
        TriggerObservedUnitWatchEffects(
            destroyedUnit: null,
            destroyedOwner: killerOwner == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player,
            killer: killer,
            killerOwner: killerOwner,
            triggerKind,
            () => done = true);
        yield return new WaitUntil(() => done);
    }

    private EffectActivationContext BuildObservedUnitTriggerActivationContext(
        PlayerType ownerType,
        CardController sourceCard,
        CardController actingUnit,
        CardController triggerContextUnit,
        bool destroyedByBattleDamage = false)
    {
        EffectActivationContext baseContext = BuildActivationContext(ownerType, sourceCard);
        CardController mountHost = actingUnit != null ? actingUnit : triggerContextUnit;
        return new EffectActivationContext(
            baseContext.OwnerType,
            baseContext.SourceCard,
            baseContext.PlayerBattleZone,
            baseContext.EnemyBattleZone,
            baseContext.PlayerHand,
            baseContext.EnemyHand,
            baseContext.IsOwnerTurn,
            mountHost,
            mountHost != null ? mountHost.MountedPilot : null,
            baseContext.ObservedCards,
            baseContext.OwnerTrashCardIds,
            baseContext.OpponentTrashCardIds,
            baseContext.FrozenOwnerBattleAliveUnitCount,
            baseContext.PriorChainDealtDamage,
            baseContext.PriorChainPickedUnits,
            baseContext.DestroyingCard,
            baseContext.HasDestroyingCardOwner,
            baseContext.DestroyingCardOwner,
            destroyedByBattleDamage);
    }
}
