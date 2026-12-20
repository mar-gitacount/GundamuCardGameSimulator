using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>山札トップを見る（Look）効果と OnLook 誘発。</summary>
public partial class BattleGameMain
{
    /// <summary>
    /// Look / OnLook UI 専用ルート。
    /// OnAction の activeOnActionPopupRoot と共有すると、アクション終了や相手ターン進行で破壊時 Look が消えるため分離する。
    /// </summary>
    private GameObject _activeLookDeckPopupRoot;

    private sealed class LookedDeckEntry
    {
        public int DeckIndex;
        public int CardId;
        public CardData Data;
    }

    private enum LookedRemainderDispositionChoice
    {
        ReturnToDeckTop,
        ShuffleToDeckBottom,
        Trash
    }

    private enum LookDeckPickCommitKind
    {
        AddToHand,
        ChooseToDeckTopThenTrashRemainder,
        ChooseToHandThenTrashRemainder,
        ChooseToDeckTopThenBottomRemainder,
        DeployToBattle,
        MountPilotToSource
    }

    private sealed class LookResolutionContext
    {
        public CardController SourceCard;
        /// <summary>パイロット効果の Look 時は搭乗ホスト（「このユニットのLv」比較用）。</summary>
        public CardController MountHostUnit;
        public PlayerType OwnerType;
        public CardGameRule DeckRule;
        public PlayerType DeckOwnerType;
        public string DeckLabel;
        public int RequestedLookCount;
        public List<LookedDeckEntry> Entries = new List<LookedDeckEntry>();
        public HashSet<int> TakenCardIds = new HashSet<int>();
    }

    private void BeginLookDeckPopup(GameObject root)
    {
        DestroyActiveLookDeckPopupIfAny();
        _activeLookDeckPopupRoot = root;
        // OnAction UI は残したまま前面に Look を重ねる（アクション／相手ターンでも破壊時 Look を消さない）
        isOnActionPopupOpen = true;
    }

    private void EndLookDeckPopup(GameObject root)
    {
        if (_activeLookDeckPopupRoot == root)
        {
            _activeLookDeckPopupRoot = null;
        }

        if (root != null)
        {
            Destroy(root);
        }

        // OnAction ポップアップが残っていれば開いたまま、無ければ閉じる
        isOnActionPopupOpen = activeOnActionPopupRoot != null || _activeLookDeckPopupRoot != null;
    }

    private void DestroyActiveLookDeckPopupIfAny()
    {
        if (_activeLookDeckPopupRoot == null)
        {
            return;
        }

        Destroy(_activeLookDeckPopupRoot);
        _activeLookDeckPopupRoot = null;
    }

    private CardGameRule ResolveDeckRuleForLook(PlayerType effectOwner, EffectData effect)
    {
        bool opponentDeck = effect != null && effect.target == TargetType.EnemyPlayer;
        PlayerType deckOwner = opponentDeck
            ? (effectOwner == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player)
            : effectOwner;
        return deckOwner == PlayerType.Player ? cardGameRule : enemyCardGameRule;
    }

    private static string FormatLookDeckOwnerLabel(PlayerType deckOwner)
    {
        return deckOwner == PlayerType.Player
            ? GameLocale.T("あなた", "Your")
            : GameLocale.T("相手", "Opponent");
    }

    private static PlayerType ResolveHandOwnerForLookEffect(PlayerType effectOwner, TargetType target)
    {
        if (target == TargetType.EnemyPlayer)
        {
            return effectOwner == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
        }

        return effectOwner;
    }

    private List<CardData> ResolveCardDataListFromIds(List<int> cardIds)
    {
        List<CardData> cards = new List<CardData>();
        if (cardIds == null || cardIds.Count == 0)
        {
            return cards;
        }

        for (int i = 0; i < cardIds.Count; i++)
        {
            CardData data = TrashCardQuery.GetCardData(cardIds[i]);
            if (data != null)
            {
                cards.Add(data);
            }
        }

        return cards;
    }

    private static List<LookedDeckEntry> BuildLookedDeckEntries(List<int> peekedIds)
    {
        List<LookedDeckEntry> entries = new List<LookedDeckEntry>();
        if (peekedIds == null)
        {
            return entries;
        }

        for (int i = 0; i < peekedIds.Count; i++)
        {
            CardData data = TrashCardQuery.GetCardData(peekedIds[i]);
            if (data == null)
            {
                continue;
            }

            entries.Add(new LookedDeckEntry
            {
                DeckIndex = i,
                CardId = peekedIds[i],
                Data = data
            });
        }

        return entries;
    }

    /// <summary>Look 効果を解決。OnLook があれば見た枚から手札追加 UI 等を続けて解決する。</summary>
    private void ApplyLookEffect(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect,
        System.Action onComplete)
    {
        int magnitude = ResolveEffectMagnitude(effect, ownerType, sourceCard);
        if (magnitude <= 0)
        {
            onComplete?.Invoke();
            return;
        }

        CardGameRule deckRule = ResolveDeckRuleForLook(ownerType, effect);
        if (deckRule == null)
        {
            onComplete?.Invoke();
            return;
        }

        List<int> peekedIds = deckRule.PeekTopCardIds(magnitude);
        bool opponentDeck = effect != null && effect.target == TargetType.EnemyPlayer;
        PlayerType deckOwner = opponentDeck
            ? (ownerType == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player)
            : ownerType;
        string deckLabel = FormatLookDeckOwnerLabel(deckOwner);
        List<LookedDeckEntry> entries = BuildLookedDeckEntries(peekedIds);
        string cardNames = entries.Count > 0
            ? string.Join(", ", entries.ConvertAll(e => $"{e.Data.cardName}(id:{e.Data.id})"))
            : "(none)";

        Debug.Log(
            $"[Effect] Look x{magnitude} deck:{deckLabel} actual:{peekedIds.Count} "
            + $"by cardId:{sourceCard?.Data?.id} → {cardNames}");

        LookResolutionContext context = new LookResolutionContext
        {
            SourceCard = sourceCard,
            MountHostUnit = ResolveLookMountHostUnit(sourceCard),
            OwnerType = ownerType,
            DeckRule = deckRule,
            DeckOwnerType = deckOwner,
            DeckLabel = deckLabel,
            RequestedLookCount = magnitude,
            Entries = entries
        };

        if (entries.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        TriggerOnLookEffects(context, onComplete);
    }

    /// <summary>Look 時の「このユニット」参照。パイロットなら搭乗ホスト、ユニットなら自身。</summary>
    private CardController ResolveLookMountHostUnit(CardController sourceCard)
    {
        if (_pilotMountEffectHostUnit != null
            && _pilotMountEffectHostUnit.Data != null
            && _pilotMountEffectHostUnit.Data.IsUnitLike())
        {
            return _pilotMountEffectHostUnit;
        }

        return ResolveEffectSourceBattleHost(sourceCard);
    }

    private void ApplyEffectRespectingLookAsync(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect,
        System.Action onChainContinue)
    {
        if (effect != null && effect.type == EffectType.Look)
        {
            ApplyLookEffect(sourceCard, ownerType, effect, onChainContinue);
            return;
        }

        if (effect != null && effect.type == EffectType.MillTopToTrash)
        {
            ApplyMillTopToTrashEffect(sourceCard, ownerType, effect, onChainContinue);
            return;
        }

        if (effect != null && effect.type == EffectType.ExileFromDeck)
        {
            ApplyExileFromDeckEffect(sourceCard, ownerType, effect, onChainContinue);
            return;
        }

        if (effect != null && effect.type == EffectType.ExileFromTrash)
        {
            if (effect.abortRemainingChainOnSkip)
            {
                ApplyExileFromTrashEffect(
                    sourceCard,
                    ownerType,
                    effect,
                    onComplete: onChainContinue,
                    onSkipped: () =>
                    {
                        Debug.Log(
                            $"[EffectChain] ExileFromTrash skipped — abort remaining (cardId:{sourceCard?.Data?.id})");
                    });
                return;
            }

            ApplyExileFromTrashEffect(sourceCard, ownerType, effect, onChainContinue);
            return;
        }

        if (effect != null && effect.type == EffectType.AddObservedToHandFromTrash)
        {
            ApplyAddObservedToHandFromTrashEffect(sourceCard, ownerType, effect, onChainContinue);
            return;
        }

        if (effect != null && effect.type == EffectType.ChooseOne)
        {
            ApplyChooseOneEffect(sourceCard, ownerType, effect, onChainContinue);
            return;
        }

        if (effect != null && effect.type == EffectType.DeploySelfAsBattleUnit)
        {
            TryApplyDeploySelfAsBattleUnit(sourceCard, ownerType, effect);
            onChainContinue?.Invoke();
            return;
        }

        if (effect != null && effect.type == EffectType.DestroyEnemyDeployedBase)
        {
            TryApplyDestroyEnemyDeployedBase(effect, ownerType);
            onChainContinue?.Invoke();
            return;
        }

        if (effect != null && effect.damageAllDeployedBases)
        {
            BeginOnlineEffectSyncBatch(ownerType);
            TryApplyDamageAllDeployedBases(effect, sourceCard, ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            onChainContinue?.Invoke();
            return;
        }

        if (effect != null && effect.type == EffectType.AddFromTrashToHand)
        {
            if (CollectAddFromTrashToHandCandidates(ownerType, effect).Count == 0)
            {
                Debug.Log(
                    $"[EffectChain] AddFromTrashToHand 候補なし。効果をスキップ "
                    + $"(cardId:{sourceCard?.Data?.id})");
                if (effect.abortRemainingChainOnSkip)
                {
                    return;
                }

                onChainContinue?.Invoke();
                return;
            }

            ApplyAddFromTrashToHandEffect(
                sourceCard,
                ownerType,
                effect,
                onComplete: onChainContinue,
                onSkipped: () =>
                {
                    if (effect.abortRemainingChainOnSkip)
                    {
                        return;
                    }

                    onChainContinue?.Invoke();
                });
            return;
        }

        if (effect != null && effect.type == EffectType.ActivateMountedCardOnMain)
        {
            ApplyActivateMountedCardOnMain(sourceCard, ownerType, onChainContinue);
            return;
        }

        if (effect != null && effect.type == EffectType.ActivateMountedCardOnAction)
        {
            ApplyActivateMountedCardOnAction(sourceCard, ownerType, onChainContinue);
            return;
        }

        if (effect != null && effect.type == EffectType.ActivateObservedSpecialMoveCommandOnMain)
        {
            ApplyActivateObservedSpecialMoveCommandOnMain(sourceCard, ownerType, effect, onChainContinue);
            return;
        }

        if (effect != null && effect.type == EffectType.ActivateSelfOnMain)
        {
            ApplyActivateSelfOnMain(sourceCard, ownerType, onChainContinue);
            return;
        }

        if (effect != null && effect.type == EffectType.CopyKeywordsFromTrashUnit)
        {
            ApplyCopyKeywordsFromTrashUnitEffect(sourceCard, ownerType, effect, onChainContinue);
            return;
        }

        if (effect != null && effect.type == EffectType.ReturnMountedPilotToHand)
        {
            ApplyReturnMountedPilotToHandEffect(sourceCard, ownerType, effect);
            onChainContinue?.Invoke();
            return;
        }

        if (effect != null && effect.type == EffectType.DeployBase
            && effect.RequiresDeployBaseFromTrashSelection())
        {
            int baseMagnitude = ResolveEffectMagnitude(effect, ownerType, sourceCard);
            ApplyDeployBaseEffect(
                sourceCard,
                ownerType,
                effect,
                baseMagnitude > 0 ? baseMagnitude : 1,
                allowBurstSource: false,
                onComplete: onChainContinue);
            return;
        }

        if (effect != null && effect.type == EffectType.DeployUnit)
        {
            ApplyDeployUnitEffect(sourceCard, ownerType, effect, onChainContinue);
            return;
        }

        if (ShouldRevealDrawnCards(effect, ownerType))
        {
            StartCoroutine(ApplyDrawEffectWithRevealCoroutine(sourceCard, ownerType, effect, onChainContinue));
            return;
        }

        if (EffectRequiresManualUnitSelection(effect))
        {
            TryExecuteManualUnitSelectionEffect(
                sourceCard,
                ownerType,
                effect,
                null,
                onChainContinue ?? (() => { }),
                onChainContinue);
            return;
        }

        ApplyEffect(sourceCard, ownerType, effect);
        onChainContinue?.Invoke();
    }

    private List<TimedEffectData> CollectOnLookBlocks(CardController sourceCard, PlayerType ownerType)
    {
        List<TimedEffectData> blocks = new List<TimedEffectData>();
        if (sourceCard == null)
        {
            return blocks;
        }

        EffectActivationContext activationContext = BuildActivationContext(ownerType, sourceCard);
        AppendOnLookBlocksFromTimedList(sourceCard.Data?.timedEffects, activationContext, blocks);
        AppendOnLookBlocksFromTimedList(sourceCard.MountedPilot?.Data?.timedEffects, activationContext, blocks);
        return blocks;
    }

    private static bool SourceHasChooseLookedToDeckTopOnLook(CardController sourceCard)
    {
        return TimedListHasChooseLookedToDeckTopOnLook(sourceCard?.Data?.timedEffects)
            || TimedListHasChooseLookedToDeckTopOnLook(sourceCard?.MountedPilot?.Data?.timedEffects);
    }

    private static bool TimedListHasChooseLookedToDeckTopOnLook(IList<TimedEffectData> timedList)
    {
        if (timedList == null)
        {
            return false;
        }

        for (int i = 0; i < timedList.Count; i++)
        {
            TimedEffectData timed = timedList[i];
            if (timed == null || timed.timing != EffectTiming.OnLook)
            {
                continue;
            }

            IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
            for (int ei = 0; ei < resolved.Count; ei++)
            {
                EffectData effect = resolved[ei];
                if (effect != null
                    && (effect.type == EffectType.ChooseLookedToDeckTopThenTrashRemainder
                        || effect.type == EffectType.ChooseLookedToDeckTopThenBottomRemainder))
                {
                    return true;
                }
            }

            if (!string.IsNullOrEmpty(timed.effectsName)
                && timed.effectsName.IndexOf("DeckTop", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    private static void AppendOnLookBlocksFromTimedList(
        IList<TimedEffectData> timedList,
        EffectActivationContext activationContext,
        List<TimedEffectData> blocks)
    {
        if (timedList == null || blocks == null)
        {
            return;
        }

        for (int i = 0; i < timedList.Count; i++)
        {
            TimedEffectData timed = timedList[i];
            if (timed == null || !timed.IsOnLookResolutionBlock())
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, activationContext))
            {
                continue;
            }

            if (blocks.Contains(timed))
            {
                continue;
            }

            blocks.Add(timed);
        }
    }

    private void TriggerOnLookEffects(LookResolutionContext context, System.Action onComplete)
    {
        if (context == null || context.SourceCard == null)
        {
            onComplete?.Invoke();
            return;
        }

        List<TimedEffectData> blocks = CollectOnLookBlocks(context.SourceCard, context.OwnerType);
        if (blocks.Count == 0)
        {
            if (context.OwnerType == PlayerType.Player)
            {
                if (SourceHasChooseLookedToDeckTopOnLook(context.SourceCard))
                {
                    ShowLookDeckPickToTopThenTrashPopup(context, 1, onComplete);
                    return;
                }

                ShowLookDeckViewOnlyPopup(context, onComplete);
            }
            else
            {
                onComplete?.Invoke();
            }

            return;
        }

        Debug.Log(
            $"[OnLook] 開始: {context.SourceCard.Data?.cardName}(id:{context.SourceCard.Data?.id}) blocks:{blocks.Count}");

        void runChain()
        {
            RunOnLookTimedBlocks(context, blocks, 0, onComplete);
        }

        if (context.OwnerType == PlayerType.Player
            && !OnLookBlocksContainPickFromLooked(blocks)
            && OnLookBlocksContainRemainderDisposition(blocks))
        {
            ShowLookDeckViewOnlyPopup(context, runChain);
            return;
        }

        runChain();
    }

    private static bool OnLookBlocksContainPickFromLooked(List<TimedEffectData> blocks)
    {
        return OnLookBlocksContainEffectType(blocks, EffectType.AddToHandFromLooked)
            || OnLookBlocksContainEffectType(blocks, EffectType.DeployUnitFromLooked)
            || OnLookBlocksContainEffectType(blocks, EffectType.MountPilotFromLooked)
            || OnLookBlocksContainEffectType(blocks, EffectType.ChooseLookedToDeckTopThenTrashRemainder)
            || OnLookBlocksContainEffectType(blocks, EffectType.ChooseLookedToDeckTopThenBottomRemainder);
    }

    private static bool OnLookBlocksContainAddToHand(List<TimedEffectData> blocks)
    {
        return OnLookBlocksContainEffectType(blocks, EffectType.AddToHandFromLooked);
    }

    private static bool OnLookBlocksContainRemainderDisposition(List<TimedEffectData> blocks)
    {
        return OnLookBlocksContainEffectType(blocks, EffectType.ReturnLookedRemainderToDeckTop)
            || OnLookBlocksContainEffectType(blocks, EffectType.ShuffleLookedRemainderToDeckBottom)
            || OnLookBlocksContainEffectType(blocks, EffectType.TrashLookedRemainder)
            || OnLookBlocksContainEffectType(blocks, EffectType.ChooseLookedRemainderDisposition);
    }

    private static bool OnLookBlocksContainEffectType(List<TimedEffectData> blocks, EffectType type)
    {
        if (blocks == null)
        {
            return false;
        }

        for (int bi = 0; bi < blocks.Count; bi++)
        {
            TimedEffectData block = blocks[bi];
            if (block == null)
            {
                continue;
            }

            IReadOnlyList<EffectData> effects = block.GetResolvedEffects();
            for (int ei = 0; ei < effects.Count; ei++)
            {
                EffectData effect = effects[ei];
                if (effect != null && effect.type == type)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void RunOnLookTimedBlocks(
        LookResolutionContext context,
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
        TryExecuteOnLookEffectChain(
            context,
            block.GetResolvedEffects(),
            0,
            () => RunOnLookTimedBlocks(context, blocks, blockIndex + 1, onComplete));
    }

    private void TryExecuteOnLookEffectChain(
        LookResolutionContext context,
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
            TryExecuteOnLookEffectChain(context, effects, index + 1, onDone);
            return;
        }

        if (effect.type == EffectType.AddToHandFromLooked)
        {
            ApplyAddToHandFromLookedEffect(
                context,
                effect,
                () => TryExecuteOnLookEffectChain(context, effects, index + 1, onDone));
            return;
        }

        if (effect.type == EffectType.DeployUnitFromLooked)
        {
            ApplyDeployUnitFromLookedEffect(
                context,
                effect,
                () => TryExecuteOnLookEffectChain(context, effects, index + 1, onDone));
            return;
        }

        if (effect.type == EffectType.MountPilotFromLooked)
        {
            ApplyMountPilotFromLookedEffect(
                context,
                effect,
                () => TryExecuteOnLookEffectChain(context, effects, index + 1, onDone));
            return;
        }

        if (effect.type == EffectType.ReturnLookedRemainderToDeckTop)
        {
            ApplyReturnLookedRemainderToDeckTop(context);
            TryExecuteOnLookEffectChain(context, effects, index + 1, onDone);
            return;
        }

        if (effect.type == EffectType.ShuffleLookedRemainderToDeckBottom)
        {
            ApplyShuffleLookedRemainderToDeckBottom(context);
            TryExecuteOnLookEffectChain(context, effects, index + 1, onDone);
            return;
        }

        if (effect.type == EffectType.TrashLookedRemainder)
        {
            ApplyTrashLookedRemainder(context);
            TryExecuteOnLookEffectChain(context, effects, index + 1, onDone);
            return;
        }

        if (effect.type == EffectType.ChooseLookedRemainderDisposition)
        {
            ApplyChooseLookedRemainderDispositionEffect(
                context,
                () => TryExecuteOnLookEffectChain(context, effects, index + 1, onDone),
                effect);
            return;
        }

        if (effect.type == EffectType.ChooseLookedToDeckTopThenTrashRemainder)
        {
            ApplyChooseLookedToDeckTopThenTrashRemainderEffect(
                context,
                effect,
                () => TryExecuteOnLookEffectChain(context, effects, index + 1, onDone));
            return;
        }

        if (effect.type == EffectType.ChooseLookedToDeckTopThenBottomRemainder)
        {
            ApplyChooseLookedToDeckTopThenBottomRemainderEffect(
                context,
                effect,
                () => TryExecuteOnLookEffectChain(context, effects, index + 1, onDone));
            return;
        }

        Debug.LogWarning($"[OnLook] 未対応の効果タイプ {effect.type} — スキップ");
        TryExecuteOnLookEffectChain(context, effects, index + 1, onDone);
    }

    private void ApplyAddToHandFromLookedEffect(
        LookResolutionContext context,
        EffectData effect,
        System.Action onComplete)
    {
        if (context == null || effect == null || context.Entries.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        bool hasCardTypeFilter = effect.filterByTargetCardType || effect.filterTargetAsUnitOrPilot;
        if (!effect.HasTargetFeatureFilter() && !hasCardTypeFilter && !effect.allowAnyLookedCard)
        {
            Debug.LogWarning(
                $"[OnLook] AddToHandFromLooked には targetFeature / targetFeatureId、"
                + $"filterByTargetCardType / filterTargetAsUnitOrPilot、または allowAnyLookedCard の指定が必要です "
                + $"(cardId:{context.SourceCard?.Data?.id})");
            if (context.OwnerType == PlayerType.Player)
            {
                ShowLookDeckViewOnlyPopup(context, onComplete);
            }
            else
            {
                onComplete?.Invoke();
            }

            return;
        }

        int pickCount = Mathf.Max(1, ResolveEffectMagnitude(effect, context.OwnerType, context.SourceCard));
        PlayerType handOwner = ResolveHandOwnerForLookEffect(context.OwnerType, effect.target);
        CardGameRule handRule = handOwner == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        List<LookedDeckEntry> selectable = FilterLookedEntriesForAddEffect(
            context.Entries,
            effect,
            context.MountHostUnit);
        if (context.TakenCardIds != null && context.TakenCardIds.Count > 0)
        {
            for (int i = selectable.Count - 1; i >= 0; i--)
            {
                LookedDeckEntry entry = selectable[i];
                if (entry != null && context.TakenCardIds.Contains(entry.CardId))
                {
                    selectable.RemoveAt(i);
                }
            }
        }
        string featureLabel = effect.FormatTargetFeaturesLabel();
        string typeLabel = effect.FormatTargetCardTypeFilterLabel();
        string filterLabel;
        if (!string.IsNullOrEmpty(typeLabel) && !string.IsNullOrEmpty(featureLabel))
        {
            filterLabel = $"{typeLabel}・{featureLabel}";
        }
        else if (!string.IsNullOrEmpty(typeLabel))
        {
            filterLabel = typeLabel;
        }
        else if (!string.IsNullOrEmpty(featureLabel))
        {
            filterLabel = featureLabel;
        }
        else
        {
            filterLabel = GameLocale.T("未指定", "Any");
        }

        if (effect.compareTargetStatToMountHostUnit && context.MountHostUnit != null)
        {
            int hostLv = context.MountHostUnit.CurrentLevel;
            filterLabel = GameLocale.T(
                $"{filterLabel}・ホストLv.{hostLv}以下",
                $"{filterLabel} · host Lv.{hostLv} or less");
        }

        if (context.OwnerType == PlayerType.Enemy)
        {
            for (int i = 0; i < pickCount && selectable.Count > 0; i++)
            {
                LookedDeckEntry pick = selectable[0];
                TakeLookedEntryToHand(context, handRule, handOwner, pick, effect);
                selectable.RemoveAt(0);
            }

            ContinueAfterAddToHandFromLooked(context, effect, onComplete);
            return;
        }

        if (selectable.Count == 0)
        {
            Debug.Log(
                $"[OnLook] 手札に加えられるカードなし（条件:{filterLabel}）— 閲覧のみ");
            ShowLookDeckViewOnlyPopup(
                context,
                onComplete,
                GameLocale.T(
                    $"条件「{filterLabel}」に合うカードはありませんでした",
                    $"No cards matched filter \"{filterLabel}\""));
            return;
        }

        string subtitle = effect.revealDiscardedToOpponent
            ? GameLocale.T(
                $"条件に合うカードを1枚選んで OK（相手に公開して手札へ）— {filterLabel}",
                $"Choose 1 matching card, then OK (reveal to opponent, add to hand) — {filterLabel}")
            : GameLocale.T(
                $"条件に合うカードを1枚選んで OK（手札へ）— {filterLabel}",
                $"Choose 1 matching card, then OK (add to hand) — {filterLabel}");
        if (pickCount > 1)
        {
            subtitle = effect.revealDiscardedToOpponent
                ? GameLocale.T(
                    $"手札に加えるカードを選び OK（最大{pickCount}枚・相手に公開）— {filterLabel}",
                    $"Choose cards to add to hand, then OK (up to {pickCount}, reveal) — {filterLabel}")
                : GameLocale.T(
                    $"手札に加えるカードを選び OK（最大{pickCount}枚）— {filterLabel}",
                    $"Choose cards to add to hand, then OK (up to {pickCount}) — {filterLabel}");
        }

        ShowLookDeckPickToHandPopup(
            context,
            effect,
            selectable,
            pickCount,
            handOwner,
            handRule,
            () => ContinueAfterAddToHandFromLooked(context, effect, onComplete),
            subtitle);
    }

    /// <summary>
    /// 見た山札から条件に合うユニットをバトルゾーンへ配備（コストなし・してもよい）。
    /// </summary>
    private void ApplyDeployUnitFromLookedEffect(
        LookResolutionContext context,
        EffectData effect,
        System.Action onComplete)
    {
        if (context == null || effect == null || context.Entries.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        int magnitude = ResolveEffectMagnitude(effect, context.OwnerType, context.SourceCard);
        int pickCount = magnitude > 0 ? magnitude : 1;

        List<LookedDeckEntry> selectable = FilterLookedEntriesForDeployEffect(context.Entries, effect);
        string filterLabel = FormatLookedDeployFilterLabel(effect);

        if (context.OwnerType == PlayerType.Enemy)
        {
            BeginOnlineEffectSyncBatch(context.OwnerType);
            for (int i = 0; i < pickCount && selectable.Count > 0; i++)
            {
                LookedDeckEntry pick = selectable[0];
                TakeLookedEntryToBattle(context, effect, pick);
                selectable.RemoveAt(0);
            }

            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            InvokeAfterOnlineDeployConfirmIfNeeded(onComplete);
            return;
        }

        if (selectable.Count == 0)
        {
            Debug.Log(
                $"[OnLook] 配備できるユニットなし（条件:{filterLabel}）— 閲覧のみ");
            ShowLookDeckViewOnlyPopup(
                context,
                onComplete,
                GameLocale.T(
                    $"条件「{filterLabel}」に合うユニットはありませんでした",
                    $"No units matched filter \"{filterLabel}\""));
            return;
        }

        string subtitle = GameLocale.T(
            $"条件に合うユニットを選んで配備してもよい（最大{pickCount}体）— {filterLabel}",
            $"You may deploy up to {pickCount} matching unit(s) — {filterLabel}");

        ShowLookDeckPickToDeployPopup(
            context,
            effect,
            selectable,
            pickCount,
            () => InvokeAfterOnlineDeployConfirmIfNeeded(onComplete),
            subtitle);
    }

    private static string FormatLookedDeployFilterLabel(EffectData effect)
    {
        if (effect == null)
        {
            return GameLocale.T("未指定", "Any");
        }

        string featureLabel = effect.FormatTargetFeaturesLabel();
        if (string.IsNullOrEmpty(featureLabel))
        {
            featureLabel = GameLocale.T("特徴なし", "Any trait");
        }

        string typeLabel = effect.FormatTargetCardTypeFilterLabel();
        if (string.IsNullOrEmpty(typeLabel))
        {
            typeLabel = GameLocale.T("ユニット", "Unit");
        }

        string statLabel = effect.FormatTargetUnitFilterDescription();
        if (string.IsNullOrEmpty(statLabel))
        {
            return $"{typeLabel}・{featureLabel}";
        }

        return $"{typeLabel}・{featureLabel}・{statLabel}";
    }

    private static List<LookedDeckEntry> FilterLookedEntriesForDeployEffect(
        List<LookedDeckEntry> entries,
        EffectData effect)
    {
        List<LookedDeckEntry> result = new List<LookedDeckEntry>();
        if (entries == null)
        {
            return result;
        }

        for (int i = 0; i < entries.Count; i++)
        {
            LookedDeckEntry entry = entries[i];
            if (entry?.Data != null && effect.MatchesLookedCardDataDeployFilter(entry.Data))
            {
                result.Add(entry);
            }
        }

        return result;
    }

    private void TakeLookedEntryToBattle(
        LookResolutionContext context,
        EffectData effect,
        LookedDeckEntry entry)
    {
        if (context?.DeckRule == null || entry?.Data == null || effect == null)
        {
            return;
        }

        if (!entry.Data.IsUnitLike())
        {
            Debug.LogWarning($"[OnLook] DeployUnitFromLooked 非ユニット id:{entry.CardId}");
            return;
        }

        if (!context.DeckRule.TryTakeCardById(entry.CardId, out _))
        {
            Debug.LogWarning($"[OnLook] 山札からの取得に失敗 id:{entry.CardId}");
            return;
        }

        context.TakenCardIds.Add(entry.CardId);

        PlayerType recipient = ResolveDeployRecipientPlayerType(context.OwnerType, effect);
        CardGameRule rule = ResolveDeployRecipientRule(recipient);
        if (rule?.PlayerDeployPanel == null)
        {
            Debug.LogWarning("[OnLook] DeployUnitFromLooked: deploy panel missing");
            return;
        }

        CardController spawned = InstantiateBattleUnit(entry.Data, rule.PlayerDeployPanel);
        if (spawned == null)
        {
            Debug.LogWarning($"[OnLook] DeployUnitFromLooked: spawn failed id:{entry.CardId}");
            return;
        }

        DeployUnitToBattleZone(
            spawned,
            recipient,
            rule,
            effect.deployUnitTriggerOnPlayed,
            fromHand: false,
            deployAsRested: effect.deployUnitAsRested);

        Debug.Log(
            $"[Effect] DeployUnitFromLooked {entry.Data.cardName}(id:{entry.CardId}) → {recipient} "
            + $"by cardId:{context.SourceCard?.Data?.id}");
    }

    /// <summary>見た山札から条件に合うパイロットを発動元ユニットへセットしてもよい。</summary>
    private void ApplyMountPilotFromLookedEffect(
        LookResolutionContext context,
        EffectData effect,
        System.Action onComplete)
    {
        if (context == null || effect == null || context.Entries.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        CardController host = context.SourceCard;
        if (host == null || !host.CanMountPilot())
        {
            Debug.Log("[OnLook] MountPilotFromLooked: 搭乗先がセット不可 — スキップ");
            onComplete?.Invoke();
            return;
        }

        int magnitude = ResolveEffectMagnitude(effect, context.OwnerType, context.SourceCard);
        int pickCount = magnitude > 0 ? magnitude : 1;
        List<LookedDeckEntry> selectable = FilterLookedEntriesForMountPilotEffect(context.Entries, effect);
        string filterLabel = FormatLookedDeployFilterLabel(effect);

        if (context.OwnerType == PlayerType.Enemy)
        {
            BeginOnlineEffectSyncBatch(context.OwnerType);
            if (selectable.Count > 0)
            {
                TakeLookedEntryToMountOnSource(context, selectable[0]);
            }

            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            InvokeAfterOnlineDeployConfirmIfNeeded(onComplete);
            return;
        }

        if (selectable.Count == 0)
        {
            ShowLookDeckViewOnlyPopup(
                context,
                onComplete,
                GameLocale.T(
                    $"セットできるパイロットなし（条件:{filterLabel}）",
                    $"No pairing pilots matched \"{filterLabel}\""));
            return;
        }

        string subtitle = GameLocale.T(
            $"〔Biological CPU〕パイロットをこのユニットにセットしてもよい（最大{pickCount}枚）",
            $"You may pair up to {pickCount} matching Pilot(s) with this Unit");
        ShowLookDeckPopupCore(
            context,
            selectable,
            pickCount,
            handOwner: context.OwnerType,
            handRule: null,
            addEffect: effect,
            onComplete,
            subtitle,
            LookDeckPickCommitKind.MountPilotToSource,
            allowSkip: true);
    }

    private static List<LookedDeckEntry> FilterLookedEntriesForMountPilotEffect(
        List<LookedDeckEntry> entries,
        EffectData effect)
    {
        List<LookedDeckEntry> result = new List<LookedDeckEntry>();
        if (entries == null)
        {
            return result;
        }

        for (int i = 0; i < entries.Count; i++)
        {
            LookedDeckEntry entry = entries[i];
            if (entry?.Data == null || !entry.Data.IsPilot())
            {
                continue;
            }

            if (effect.MatchesLookedCardDataFeatureFilter(entry.Data))
            {
                result.Add(entry);
            }
        }

        return result;
    }

    private void TakeLookedEntryToMountOnSource(LookResolutionContext context, LookedDeckEntry entry)
    {
        if (context?.DeckRule == null || entry?.Data == null || context.SourceCard == null)
        {
            return;
        }

        CardController host = context.SourceCard;
        if (!host.CanMountPilot() || !entry.Data.IsPilot() || CardImagePrefab == null)
        {
            return;
        }

        if (!context.DeckRule.TryTakeCardById(entry.CardId, out _))
        {
            Debug.LogWarning($"[OnLook] MountPilotFromLooked 山札取得失敗 id:{entry.CardId}");
            return;
        }

        context.TakenCardIds.Add(entry.CardId);

        GameObject pilotObject = Instantiate(CardImagePrefab, host.transform);
        CardController pilotController = pilotObject.GetComponent<CardController>();
        if (pilotController == null)
        {
            Destroy(pilotObject);
            return;
        }

        pilotController.SetUp(entry.Data, OnCardClicked);
        if (!host.TryAttachPilot(pilotController))
        {
            Destroy(pilotObject);
            Debug.LogWarning(
                $"[OnLook] MountPilotFromLooked TryAttachPilot 失敗 host:{host.Data?.cardName}");
            return;
        }

        PlayerType ownerType = context.OwnerType;
        ApplyOnPilotMountedAllyBuffsDirect(host, pilotController, ownerType);
        if (ownerType == PlayerType.Player)
        {
            NotifyLocalPilotMounted(host, pilotController);
        }

        ApplyUnitAttackFlgFromLink(host, ownerType);
        TryGrantOperationMeteorFirstStrikeOnPilotMount(host, pilotController, ownerType);
        TriggerOnPilotMountedEffects(host, pilotController, ownerType, () =>
        {
            TriggerOnLinkEffects(host, pilotController, ownerType, () =>
            {
                TriggerOnPlayedEffects(pilotController, ownerType, RefreshAllHandsConditionalOnHandAuto);
            });
        });

        Debug.Log(
            $"[Effect] MountPilotFromLooked {entry.Data.cardName}(id:{entry.CardId}) → "
            + $"{host.Data?.cardName} by cardId:{host.Data?.id}");
    }

    /// <summary>手札追加後、必要なら相手公開してから OnLook チェーンを続行する。</summary>
    private void ContinueAfterAddToHandFromLooked(
        LookResolutionContext context,
        EffectData effect,
        System.Action onComplete)
    {
        if (context == null
            || effect == null
            || !effect.revealDiscardedToOpponent
            || context.TakenCardIds == null
            || context.TakenCardIds.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        StartCoroutine(RevealLookedCardsAddedToHandCoroutine(context, onComplete));
    }

    private IEnumerator RevealLookedCardsAddedToHandCoroutine(
        LookResolutionContext context,
        System.Action onComplete)
    {
        if (context?.TakenCardIds == null || context.TakenCardIds.Count == 0)
        {
            onComplete?.Invoke();
            yield break;
        }

        PlayerType handOwner = context.OwnerType;
        List<int> takenIds = new List<int>(context.TakenCardIds);
        for (int i = 0; i < takenIds.Count; i++)
        {
            int cardId = takenIds[i];
            CardData data = DeckSettinObject.Instance != null
                ? DeckSettinObject.Instance.GetCardDataById(cardId)
                : null;
            string cardName = data != null ? data.cardName : $"id:{cardId}";

            if (handOwner == PlayerType.Player && data != null)
            {
                MemorizeEnemyAiPlayerPlayedCard(data, "AddToHandFromLooked");
            }

            string revealTitle = handOwner == PlayerType.Enemy
                ? GameLocale.T(
                    "相手が山札から手札に加えたカード（公開）",
                    "Opponent added a card from deck to hand (revealed)")
                : GameLocale.T(
                    "山札から手札に加えたカードを相手に公開",
                    "Reveal card added from deck to hand");
            yield return WaitForHandDiscardRevealAcknowledgedCoroutine(
                cardId,
                cardName,
                handOwner,
                context.OwnerType,
                isInitiator: handOwner == PlayerType.Player && context.OwnerType == PlayerType.Player,
                revealTitle);
        }

        onComplete?.Invoke();
    }

    private static List<LookedDeckEntry> FilterLookedEntriesForAddEffect(
        List<LookedDeckEntry> entries,
        EffectData effect,
        CardController mountHostUnit = null)
    {
        List<LookedDeckEntry> result = new List<LookedDeckEntry>();
        if (entries == null)
        {
            return result;
        }

        for (int i = 0; i < entries.Count; i++)
        {
            LookedDeckEntry entry = entries[i];
            if (entry?.Data != null
                && effect.MatchesLookedCardDataFeatureFilter(entry.Data, mountHostUnit))
            {
                result.Add(entry);
            }
        }

        return result;
    }

    private void TakeLookedEntryToHand(
        LookResolutionContext context,
        CardGameRule handRule,
        PlayerType handOwner,
        LookedDeckEntry entry,
        EffectData effect)
    {
        if (context?.DeckRule == null || entry == null || handRule == null)
        {
            return;
        }

        if (!context.DeckRule.TryTakeCardById(entry.CardId, out _))
        {
            Debug.LogWarning($"[OnLook] 山札からの取得に失敗 id:{entry.CardId}");
            return;
        }

        context.TakenCardIds.Add(entry.CardId);
        AddCardIdToHand(handRule, handOwner, entry.CardId);
        NoteEffectDrawResolved(handOwner, 1);
        Debug.Log(
            $"[Effect] AddToHandFromLooked {entry.Data.cardName}(id:{entry.CardId}) "
            + $"feature:{effect?.FormatTargetFeaturesLabel() ?? "any"} "
            + $"handOwner:{handOwner} by cardId:{context.SourceCard?.Data?.id}");
    }

    private void AddCardIdToHand(CardGameRule targetRule, PlayerType targetType, int cardId)
    {
        if (targetRule == null || cardId < 0)
        {
            return;
        }

        CardData cardData = DeckSettinObject.Instance.GetCardDataById(cardId);
        if (cardData == null || CardImagePrefab == null || targetRule.HandScrollContent == null)
        {
            return;
        }

        GameObject cardImage = Instantiate(CardImagePrefab, targetRule.HandScrollContent);
        CardController drawnCard = cardImage.GetComponent<CardController>();
        drawnCard.SetUp(cardData, OnCardClicked);
        if (targetType == PlayerType.Player)
        {
            playerHandCards.Add(drawnCard.Data);
        }
        else
        {
            enemyHandCards.Add(drawnCard.Data);
        }

        TriggerOnHandAutoEffects(drawnCard, targetType, skipHandZoneCheck: true);
        targetRule.RefreshHandCountDisplay();
        if (targetType == PlayerType.Player)
        {
            NotifyLocalPlayerHandDeckSnapshot();
        }
    }

    private static List<int> CollectUntakenLookedCardIdsStillInDeck(LookResolutionContext context)
    {
        List<int> result = new List<int>();
        if (context?.Entries == null || context.DeckRule == null)
        {
            return result;
        }

        for (int i = 0; i < context.Entries.Count; i++)
        {
            LookedDeckEntry entry = context.Entries[i];
            if (entry == null || entry.CardId < 0)
            {
                continue;
            }

            if (context.TakenCardIds.Contains(entry.CardId))
            {
                continue;
            }

            if (!context.DeckRule.ContainsCardId(entry.CardId))
            {
                continue;
            }

            result.Add(entry.CardId);
        }

        return result;
    }

    private static void RemoveCardIdsFromDeck(CardGameRule deckRule, List<int> cardIds)
    {
        if (deckRule == null || cardIds == null)
        {
            return;
        }

        for (int i = 0; i < cardIds.Count; i++)
        {
            deckRule.TryTakeCardById(cardIds[i], out _);
        }
    }

    private void ApplyReturnLookedRemainderToDeckTop(LookResolutionContext context)
    {
        if (context?.DeckRule == null)
        {
            return;
        }

        List<int> remainder = CollectUntakenLookedCardIdsStillInDeck(context);
        if (remainder.Count == 0)
        {
            return;
        }

        ApplyLookedRemainderDisposition(context, LookedRemainderDispositionChoice.ReturnToDeckTop);
    }

    private void ApplyShuffleLookedRemainderToDeckBottom(LookResolutionContext context)
    {
        ApplyLookedRemainderDisposition(context, LookedRemainderDispositionChoice.ShuffleToDeckBottom);
    }

    private void ApplyTrashLookedRemainder(LookResolutionContext context)
    {
        ApplyLookedRemainderDisposition(context, LookedRemainderDispositionChoice.Trash);
    }

    private void ApplyLookedRemainderDisposition(
        LookResolutionContext context,
        LookedRemainderDispositionChoice disposition)
    {
        if (context?.DeckRule == null)
        {
            return;
        }

        List<int> remainder = CollectUntakenLookedCardIdsStillInDeck(context);
        if (remainder.Count == 0)
        {
            return;
        }

        RemoveCardIdsFromDeck(context.DeckRule, remainder);
        if (disposition == LookedRemainderDispositionChoice.ReturnToDeckTop)
        {
            context.DeckRule.PrependCardsToTopInOrder(remainder);
            Debug.Log(
                $"[Effect] ReturnLookedRemainderToDeckTop count:{remainder.Count} deck:{context.DeckLabel} "
                + $"by cardId:{context.SourceCard?.Data?.id}");
            return;
        }

        if (disposition == LookedRemainderDispositionChoice.Trash)
        {
            WithZoneSyncSuppressed(() =>
            {
                for (int i = 0; i < remainder.Count; i++)
                {
                    context.DeckRule.AddCardToTrash(remainder[i]);
                }
            });

            int deckRemain = context.DeckRule.GetRemainingCount();
            SyncGundamRuleDeckCount(context.DeckOwnerType, deckRemain);
            NotifyLocalZoneDeckToTrash(context.DeckOwnerType, remainder, deckRemain);
            Debug.Log(
                $"[Effect] TrashLookedRemainder count:{remainder.Count} deck:{context.DeckLabel} "
                + $"by cardId:{context.SourceCard?.Data?.id}");
            return;
        }

        for (int i = remainder.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            int tmp = remainder[i];
            remainder[i] = remainder[j];
            remainder[j] = tmp;
        }

        context.DeckRule.AppendCardsToBottom(remainder);
        Debug.Log(
            $"[Effect] ShuffleLookedRemainderToDeckBottom count:{remainder.Count} deck:{context.DeckLabel} "
            + $"by cardId:{context.SourceCard?.Data?.id}");
    }

    private void ApplyChooseLookedRemainderDispositionEffect(
        LookResolutionContext context,
        System.Action onComplete,
        EffectData effect = null)
    {
        if (context?.DeckRule == null)
        {
            onComplete?.Invoke();
            return;
        }

        List<int> remainder = CollectUntakenLookedCardIdsStillInDeck(context);
        if (remainder.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        if (context.OwnerType == PlayerType.Enemy)
        {
            LookedRemainderDispositionChoice pick = UnityEngine.Random.value < 0.5f
                ? LookedRemainderDispositionChoice.ReturnToDeckTop
                : (effect != null && effect.lookedRemainderTrashInsteadOfBottom
                    ? LookedRemainderDispositionChoice.Trash
                    : LookedRemainderDispositionChoice.ShuffleToDeckBottom);
            ApplyLookedRemainderDisposition(context, pick);
            onComplete?.Invoke();
            return;
        }

        ShowLookRemainderDispositionChoicePopup(
            context,
            remainder.Count,
            effect != null && effect.lookedRemainderTrashInsteadOfBottom,
            choice =>
            {
                ApplyLookedRemainderDisposition(context, choice);
                onComplete?.Invoke();
            });
    }

    private void ShowLookRemainderDispositionChoicePopup(
        LookResolutionContext context,
        int remainderCount,
        bool trashInsteadOfBottom,
        System.Action<LookedRemainderDispositionChoice> onChosen)
    {
        Canvas canvas = ResolveBattleCanvas();
        if (canvas == null)
        {
            onChosen?.Invoke(
                trashInsteadOfBottom
                    ? LookedRemainderDispositionChoice.Trash
                    : LookedRemainderDispositionChoice.ShuffleToDeckBottom);
            return;
        }

        DestroyActiveLookDeckPopupIfAny();
        GameObject root = new GameObject(
            "LookRemainderDispositionChoice",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        BeginLookDeckPopup(root);
        root.transform.SetParent(canvas.transform, false);
        root.transform.SetAsLastSibling();
        root.SetFullSize();
        Image dim = root.GetComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.55f);
        dim.raycastTarget = true;

        TextMeshProUGUI title = root.CreateChildTextCustom("DispositionTitle", UIAnchor.TopCenter, 720, 56);
        if (remainderCount <= 1)
        {
            title.SetLocalizedText(
                "見たカードの置き場所を選んでください",
                "Choose where to place the looked card");
        }
        else
        {
            title.SetLocalizedText(
                $"残りの{remainderCount}枚の置き場所を選んでください",
                $"Choose where to place the remaining {remainderCount} cards");
        }

        title.fontSize = 24;
        title.color = Color.white;
        title.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -80f);

        TextMeshProUGUI sub = root.CreateChildTextCustom("DispositionSubtitle", UIAnchor.TopCenter, 700, 40);
        sub.SetLocalizedText($"山札: {context.DeckLabel}", $"Deck: {context.DeckLabel}");
        sub.fontSize = 18;
        sub.color = new Color(0.85f, 0.9f, 1f, 1f);
        sub.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -130f);

        void CloseAndChoose(LookedRemainderDispositionChoice choice)
        {
            EndLookDeckPopup(root);
            Debug.Log($"[OnLook] ChooseLookedRemainderDisposition → {choice}");
            onChosen?.Invoke(choice);
        }

        Button topBtn = root.CreateChildButton("ReturnToDeckTop");
        RectTransform topRt = topBtn.GetComponent<RectTransform>();
        topRt.sizeDelta = new Vector2(320f, 52f);
        topRt.anchorMin = new Vector2(0.5f, 0.5f);
        topRt.anchorMax = new Vector2(0.5f, 0.5f);
        topRt.pivot = new Vector2(0.5f, 0.5f);
        topRt.anchoredPosition = new Vector2(0f, 24f);
        TextMeshProUGUI topLabel = topBtn.GetComponentInChildren<TextMeshProUGUI>();
        if (topLabel != null)
        {
            topLabel.SetLocalizedText("山札の上に戻す", "Put on top of deck");
        }

        topBtn.onClick.AddListener(() => CloseAndChoose(LookedRemainderDispositionChoice.ReturnToDeckTop));

        Button bottomBtn = root.CreateChildButton("ShuffleToDeckBottom");
        RectTransform bottomRt = bottomBtn.GetComponent<RectTransform>();
        bottomRt.sizeDelta = new Vector2(320f, 52f);
        bottomRt.anchorMin = new Vector2(0.5f, 0.5f);
        bottomRt.anchorMax = new Vector2(0.5f, 0.5f);
        bottomRt.pivot = new Vector2(0.5f, 0.5f);
        bottomRt.anchoredPosition = new Vector2(0f, -44f);
        TextMeshProUGUI bottomLabel = bottomBtn.GetComponentInChildren<TextMeshProUGUI>();
        if (bottomLabel != null)
        {
            if (trashInsteadOfBottom)
            {
                bottomLabel.SetLocalizedText("トラッシュに置く", "Place into trash");
            }
            else if (remainderCount <= 1)
            {
                // 1枚ならランダム順は意味がない
                bottomLabel.SetLocalizedText("山札の下に置く", "Put on bottom of deck");
            }
            else
            {
                bottomLabel.SetLocalizedText(
                    "山札の下に置く（順番ランダム）",
                    "Put on bottom of deck (random order)");
            }
        }

        bottomBtn.onClick.AddListener(() => CloseAndChoose(
            trashInsteadOfBottom
                ? LookedRemainderDispositionChoice.Trash
                : LookedRemainderDispositionChoice.ShuffleToDeckBottom));
    }

    private void ApplyChooseLookedToDeckTopThenTrashRemainderEffect(
        LookResolutionContext context,
        EffectData effect,
        System.Action onComplete)
    {
        if (context?.DeckRule == null || context.Entries == null || context.Entries.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        int pickCount = Mathf.Max(1, ResolveEffectMagnitude(effect, context.OwnerType, context.SourceCard));
        pickCount = Mathf.Min(pickCount, context.Entries.Count);

        if (context.OwnerType == PlayerType.Enemy || context.Entries.Count <= pickCount)
        {
            List<LookedDeckEntry> autoPicks = new List<LookedDeckEntry>(pickCount);
            for (int i = 0; i < pickCount; i++)
            {
                autoPicks.Add(context.Entries[i]);
            }

            if (ShouldPleTwelveAddLookedCardToHand(context))
            {
                CommitLookedToHandThenTrashRemainder(context, autoPicks);
            }
            else
            {
                CommitLookedToDeckTopThenTrashRemainder(context, autoPicks);
            }
            onComplete?.Invoke();
            return;
        }

        ShowLookDeckPickToTopThenTrashPopup(context, pickCount, onComplete);
    }

    /// <summary>
    /// 見たカードから value 枚を山札上へ、残りを山札下へ（ST02-015 等）。
    /// </summary>
    private void ApplyChooseLookedToDeckTopThenBottomRemainderEffect(
        LookResolutionContext context,
        EffectData effect,
        System.Action onComplete)
    {
        if (context?.DeckRule == null || context.Entries == null || context.Entries.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        int pickCount = Mathf.Max(1, ResolveEffectMagnitude(effect, context.OwnerType, context.SourceCard));
        pickCount = Mathf.Min(pickCount, context.Entries.Count);

        if (context.OwnerType == PlayerType.Enemy || context.Entries.Count <= pickCount)
        {
            List<LookedDeckEntry> autoPicks = new List<LookedDeckEntry>(pickCount);
            for (int i = 0; i < pickCount; i++)
            {
                autoPicks.Add(context.Entries[i]);
            }

            CommitLookedToDeckTopThenBottomRemainder(context, autoPicks);
            onComplete?.Invoke();
            return;
        }

        ShowLookDeckPickToTopThenBottomPopup(context, pickCount, onComplete);
    }

    private void CommitLookedToDeckTopThenTrashRemainder(
        LookResolutionContext context,
        List<LookedDeckEntry> chosenTopFirst)
    {
        if (context?.DeckRule == null)
        {
            return;
        }

        HashSet<int> chosenDeckIndexes = new HashSet<int>();
        List<int> topIds = new List<int>();
        if (chosenTopFirst != null)
        {
            for (int i = 0; i < chosenTopFirst.Count; i++)
            {
                LookedDeckEntry pick = chosenTopFirst[i];
                if (pick == null || !chosenDeckIndexes.Add(pick.DeckIndex))
                {
                    continue;
                }

                topIds.Add(pick.CardId);
            }
        }

        List<LookedDeckEntry> toRemove = new List<LookedDeckEntry>();
        List<int> trashIds = new List<int>();
        for (int i = 0; i < context.Entries.Count; i++)
        {
            LookedDeckEntry entry = context.Entries[i];
            if (entry == null)
            {
                continue;
            }

            toRemove.Add(entry);
            if (!chosenDeckIndexes.Contains(entry.DeckIndex))
            {
                trashIds.Add(entry.CardId);
            }
        }

        toRemove.Sort((a, b) => b.DeckIndex.CompareTo(a.DeckIndex));

        WithZoneSyncSuppressed(() =>
        {
            for (int i = 0; i < toRemove.Count; i++)
            {
                context.DeckRule.TryTakeCardAtDeckIndex(toRemove[i].DeckIndex, out _);
            }

            if (topIds.Count > 0)
            {
                context.DeckRule.PrependCardsToTopInOrder(topIds);
            }

            for (int i = 0; i < trashIds.Count; i++)
            {
                context.DeckRule.AddCardToTrash(trashIds[i]);
            }
        });

        int deckRemain = context.DeckRule.GetRemainingCount();
        SyncGundamRuleDeckCount(context.DeckOwnerType, deckRemain);
        if (trashIds.Count > 0)
        {
            NotifyLocalZoneDeckToTrash(context.DeckOwnerType, trashIds, deckRemain);
        }

        Debug.Log(
            $"[OnLook] ChooseLookedToDeckTopThenTrashRemainder top:{topIds.Count} trash:{trashIds.Count} "
            + $"deck:{context.DeckLabel} by cardId:{context.SourceCard?.Data?.id}");
    }

    private void CommitLookedToDeckTopThenBottomRemainder(
        LookResolutionContext context,
        List<LookedDeckEntry> chosenTopFirst)
    {
        if (context?.DeckRule == null)
        {
            return;
        }

        HashSet<int> chosenDeckIndexes = new HashSet<int>();
        List<int> topIds = new List<int>();
        if (chosenTopFirst != null)
        {
            for (int i = 0; i < chosenTopFirst.Count; i++)
            {
                LookedDeckEntry pick = chosenTopFirst[i];
                if (pick == null || !chosenDeckIndexes.Add(pick.DeckIndex))
                {
                    continue;
                }

                topIds.Add(pick.CardId);
            }
        }

        List<LookedDeckEntry> toRemove = new List<LookedDeckEntry>();
        List<int> bottomIds = new List<int>();
        for (int i = 0; i < context.Entries.Count; i++)
        {
            LookedDeckEntry entry = context.Entries[i];
            if (entry == null)
            {
                continue;
            }

            toRemove.Add(entry);
            if (!chosenDeckIndexes.Contains(entry.DeckIndex))
            {
                bottomIds.Add(entry.CardId);
            }
        }

        toRemove.Sort((a, b) => b.DeckIndex.CompareTo(a.DeckIndex));

        WithZoneSyncSuppressed(() =>
        {
            for (int i = 0; i < toRemove.Count; i++)
            {
                context.DeckRule.TryTakeCardAtDeckIndex(toRemove[i].DeckIndex, out _);
            }

            if (topIds.Count > 0)
            {
                context.DeckRule.PrependCardsToTopInOrder(topIds);
            }

            if (bottomIds.Count > 0)
            {
                // 公式「無作為に下に戻す」（GD02-104）。順序指定のない ST02-015 も同様に無作為。
                for (int i = bottomIds.Count - 1; i > 0; i--)
                {
                    int j = UnityEngine.Random.Range(0, i + 1);
                    int tmp = bottomIds[i];
                    bottomIds[i] = bottomIds[j];
                    bottomIds[j] = tmp;
                }

                context.DeckRule.AppendCardsToBottom(bottomIds);
            }
        });

        int deckRemain = context.DeckRule.GetRemainingCount();
        SyncGundamRuleDeckCount(context.DeckOwnerType, deckRemain);

        Debug.Log(
            $"[OnLook] ChooseLookedToDeckTopThenBottomRemainder top:{topIds.Count} bottom:{bottomIds.Count} "
            + $"deck:{context.DeckLabel} by cardId:{context.SourceCard?.Data?.id}");
    }

    private bool ShouldPleTwelveAddLookedCardToHand(LookResolutionContext context)
    {
        if (context?.SourceCard?.Data?.id != 1000665)
        {
            return false;
        }

        int playerShields = cardGameRule != null
            ? cardGameRule.GetShieldZoneCardCount()
            : gundamRule?.Player != null ? gundamRule.Player.shield : int.MaxValue;
        int enemyShields = enemyCardGameRule != null
            ? enemyCardGameRule.GetShieldZoneCardCount()
            : gundamRule?.Enemy != null ? gundamRule.Enemy.shield : int.MaxValue;

        bool addToHand = playerShields <= 3 || enemyShields <= 3;
        Debug.Log(
            $"[ST12-012] シールド条件 Player:{playerShields} Enemy:{enemyShields} "
            + $"=> {(addToHand ? "手札へ加える" : "山札の上へ戻す")}");
        return addToHand;
    }

    private void CommitLookedToHandThenTrashRemainder(
        LookResolutionContext context,
        List<LookedDeckEntry> chosenForHand)
    {
        if (context?.DeckRule == null)
        {
            return;
        }

        HashSet<int> chosenDeckIndexes = new HashSet<int>();
        List<int> handIds = new List<int>();
        if (chosenForHand != null)
        {
            for (int i = 0; i < chosenForHand.Count; i++)
            {
                LookedDeckEntry pick = chosenForHand[i];
                if (pick != null && chosenDeckIndexes.Add(pick.DeckIndex))
                {
                    handIds.Add(pick.CardId);
                }
            }
        }

        List<LookedDeckEntry> toRemove = new List<LookedDeckEntry>(context.Entries);
        toRemove.Sort((a, b) => b.DeckIndex.CompareTo(a.DeckIndex));
        List<int> trashIds = new List<int>();

        WithZoneSyncSuppressed(() =>
        {
            for (int i = 0; i < toRemove.Count; i++)
            {
                LookedDeckEntry entry = toRemove[i];
                if (entry == null)
                {
                    continue;
                }

                context.DeckRule.TryTakeCardAtDeckIndex(entry.DeckIndex, out _);
                if (!chosenDeckIndexes.Contains(entry.DeckIndex))
                {
                    trashIds.Add(entry.CardId);
                    context.DeckRule.AddCardToTrash(entry.CardId);
                }
            }
        });

        for (int i = 0; i < handIds.Count; i++)
        {
            context.TakenCardIds.Add(handIds[i]);
            AddCardIdToHand(context.DeckRule, context.OwnerType, handIds[i]);
        }

        if (handIds.Count > 0)
        {
            NoteEffectDrawResolved(context.OwnerType, handIds.Count);
        }

        int deckRemain = context.DeckRule.GetRemainingCount();
        SyncGundamRuleDeckCount(context.DeckOwnerType, deckRemain);
        if (trashIds.Count > 0)
        {
            NotifyLocalZoneDeckToTrash(context.DeckOwnerType, trashIds, deckRemain);
        }

        Debug.Log(
            $"[OnLook][ST12-012] hand:{handIds.Count} trash:{trashIds.Count} "
            + $"deck:{context.DeckLabel}");
    }

    private void ShowLookDeckPickToTopThenTrashPopup(
        LookResolutionContext context,
        int pickCount,
        System.Action onComplete)
    {
        bool addToHand = ShouldPleTwelveAddLookedCardToHand(context);
        string subtitle = addToHand
            ? GameLocale.T(
                $"{pickCount}枚選んで OK（手札へ。残りはトラッシュ）",
                $"Choose {pickCount}, then OK (add to hand; rest to trash)")
            : pickCount <= 1
                ? GameLocale.T(
                    "1枚選んで OK（山札の上へ。残りはトラッシュ）",
                    "Choose 1 card, then OK (put on top; rest to trash)")
                : GameLocale.T(
                    $"{pickCount}枚選んで OK（山札の上へ。残りはトラッシュ）",
                    $"Choose {pickCount} cards, then OK (put on top; rest to trash)");

        ShowLookDeckPopupCore(
            context,
            context.Entries,
            pickCount,
            context.OwnerType,
            handRule: null,
            addEffect: null,
            onComplete,
            subtitle,
            addToHand
                ? LookDeckPickCommitKind.ChooseToHandThenTrashRemainder
                : LookDeckPickCommitKind.ChooseToDeckTopThenTrashRemainder,
            allowSkip: false);
    }

    private void ShowLookDeckPickToTopThenBottomPopup(
        LookResolutionContext context,
        int pickCount,
        System.Action onComplete)
    {
        string subtitle = pickCount <= 1
            ? GameLocale.T(
                "1枚選んで OK（山札の上へ。残りは下へ）",
                "Choose 1 card, then OK (put on top; rest to bottom)")
            : GameLocale.T(
                $"{pickCount}枚選んで OK（山札の上へ。残りは下へ）",
                $"Choose {pickCount} cards, then OK (put on top; rest to bottom)");

        ShowLookDeckPopupCore(
            context,
            context.Entries,
            pickCount,
            context.OwnerType,
            handRule: null,
            addEffect: null,
            onComplete,
            subtitle,
            LookDeckPickCommitKind.ChooseToDeckTopThenBottomRemainder,
            allowSkip: false);
    }

    private void ShowLookDeckViewOnlyPopup(
        LookResolutionContext context,
        System.Action onClose,
        string subtitle = null)
    {
        ShowLookDeckPopupCore(
            context,
            selectableEntries: null,
            pickCount: 0,
            handOwner: context.OwnerType,
            handRule: null,
            addEffect: null,
            onClose,
            subtitle);
    }

    private void ShowLookDeckPickToHandPopup(
        LookResolutionContext context,
        EffectData addEffect,
        List<LookedDeckEntry> selectableEntries,
        int pickCount,
        PlayerType handOwner,
        CardGameRule handRule,
        System.Action onComplete,
        string subtitle = null)
    {
        if (string.IsNullOrEmpty(subtitle))
        {
            string featureLabel = addEffect?.FormatTargetFeaturesLabel();
            subtitle = string.IsNullOrEmpty(featureLabel)
                ? GameLocale.T(
                    $"見たカードから{pickCount}枚選んで手札に加えられます",
                    $"Choose up to {pickCount} looked card(s) to add to hand")
                : GameLocale.T(
                    $"特性「{featureLabel}」のカードを{pickCount}枚選んで手札に加えられます",
                    $"Choose up to {pickCount} card(s) with trait \"{featureLabel}\" to add to hand");
        }

        ShowLookDeckPopupCore(
            context,
            selectableEntries,
            pickCount,
            handOwner,
            handRule,
            addEffect,
            onComplete,
            subtitle);
    }

    private void ShowLookDeckPickToDeployPopup(
        LookResolutionContext context,
        EffectData deployEffect,
        List<LookedDeckEntry> selectableEntries,
        int pickCount,
        System.Action onComplete,
        string subtitle = null)
    {
        if (string.IsNullOrEmpty(subtitle))
        {
            subtitle = GameLocale.T(
                $"見たカードから{pickCount}体まで配備できます",
                $"You may deploy up to {pickCount} looked unit(s)");
        }

        ShowLookDeckPopupCore(
            context,
            selectableEntries,
            pickCount,
            handOwner: context.OwnerType,
            handRule: null,
            addEffect: deployEffect,
            onComplete,
            subtitle,
            LookDeckPickCommitKind.DeployToBattle,
            allowSkip: true);
    }

    private void ShowLookDeckPopupCore(
        LookResolutionContext context,
        List<LookedDeckEntry> selectableEntries,
        int pickCount,
        PlayerType handOwner,
        CardGameRule handRule,
        EffectData addEffect,
        System.Action onClose,
        string subtitle = null,
        LookDeckPickCommitKind commitKind = LookDeckPickCommitKind.AddToHand,
        bool allowSkip = true)
    {
        if (context == null || context.Entries.Count == 0 || CardImagePrefab == null)
        {
            onClose?.Invoke();
            return;
        }

        Canvas canvas = ResolveBattleCanvas();
        if (canvas == null)
        {
            onClose?.Invoke();
            return;
        }

        if ((commitKind == LookDeckPickCommitKind.ChooseToDeckTopThenTrashRemainder
                || commitKind == LookDeckPickCommitKind.ChooseToHandThenTrashRemainder
                || commitKind == LookDeckPickCommitKind.ChooseToDeckTopThenBottomRemainder)
            && (selectableEntries == null || selectableEntries.Count == 0))
        {
            selectableEntries = context.Entries;
        }

        if (pickCount <= 0
            && (commitKind == LookDeckPickCommitKind.ChooseToDeckTopThenTrashRemainder
                || commitKind == LookDeckPickCommitKind.ChooseToHandThenTrashRemainder
                || commitKind == LookDeckPickCommitKind.ChooseToDeckTopThenBottomRemainder))
        {
            pickCount = 1;
        }

        bool selectionMode = selectableEntries != null && selectableEntries.Count > 0 && pickCount > 0;

        DestroyActiveLookDeckPopupIfAny();
        GameObject root = new GameObject("LookDeckTopPopup", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        BeginLookDeckPopup(root);
        root.transform.SetParent(canvas.transform, false);
        root.transform.SetAsLastSibling();
        root.SetFullSize();
        Image dim = root.GetComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.55f);
        dim.raycastTarget = true;

        Canvas overlayCanvas = root.GetComponent<Canvas>();
        if (overlayCanvas == null)
        {
            overlayCanvas = root.AddComponent<Canvas>();
        }

        overlayCanvas.overrideSorting = true;
        overlayCanvas.sortingOrder = 560;
        if (root.GetComponent<UnityEngine.UI.GraphicRaycaster>() == null)
        {
            root.AddComponent<UnityEngine.UI.GraphicRaycaster>();
        }

        EnsureOnActionPopupOverlayCanvas(root, 560);

        TextMeshProUGUI title = root.CreateChildTextCustom("LookDeckTitle", UIAnchor.TopCenter, 720, 52);
        if (selectionMode)
        {
            title.SetLocalizedText(
                $"山札を見る — {context.DeckLabel}（上から{context.RequestedLookCount}枚）",
                $"Look at deck — {context.DeckLabel} (top {context.RequestedLookCount})");
        }
        else
        {
            title.SetLocalizedText(
                $"山札を見る（{context.DeckLabel} · 上から{context.RequestedLookCount}枚中{context.Entries.Count}枚）",
                $"Look at deck ({context.DeckLabel} · {context.Entries.Count} of top {context.RequestedLookCount})");
        }

        title.fontSize = 24;
        title.color = Color.white;
        title.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -20f);

        if (!string.IsNullOrEmpty(subtitle))
        {
            TextMeshProUGUI sub = root.CreateChildTextCustom("LookDeckSubtitle", UIAnchor.TopCenter, 700, 36);
            sub.text = subtitle;
            sub.fontSize = 18;
            sub.color = new Color(0.85f, 0.9f, 1f, 1f);
            sub.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -58f);
        }

        GameObject scrollGo = root.CreateGridScrollView(700, 400, UIAnchor.TopCenter);
        RectTransform scrollRt = scrollGo.GetComponent<RectTransform>();
        scrollRt.anchoredPosition = new Vector2(0f, -100f);
        scrollGo.ConfigureGridCellFromViewportHeight(0.78f, 56f);
        Image scrollBg = scrollGo.GetComponent<Image>();
        if (scrollBg != null)
        {
            scrollBg.color = new Color(0f, 0f, 0f, 0f);
            scrollBg.raycastTarget = false;
        }

        ScrollRect sr = scrollGo.GetComponent<ScrollRect>();
        RectTransform content = sr != null ? sr.content : null;

        // 選択確定用（クリック即手札追加ではなく、選んで OK）
        List<LookedDeckEntry> pendingPicks = new List<LookedDeckEntry>();
        Dictionary<int, GameObject> cardVisualById = new Dictionary<int, GameObject>();

        void ClosePopup()
        {
            // Look OK／確定時に破壊側 effectthink を解除する完了通知を送る
            NotifyOnlineOnDestroyedPlayerAcknowledged();
            EndLookDeckPopup(root);
            onClose?.Invoke();
        }

        void RefreshSelectionVisuals()
        {
            foreach (KeyValuePair<int, GameObject> kv in cardVisualById)
            {
                if (kv.Value == null)
                {
                    continue;
                }

                bool isSelected = false;
                for (int p = 0; p < pendingPicks.Count; p++)
                {
                    if (pendingPicks[p] != null && pendingPicks[p].DeckIndex == kv.Key)
                    {
                        isSelected = true;
                        break;
                    }
                }

                SetExileTrashSelectionHighlight(kv.Value, isSelected);
            }
        }

        void TogglePendingPick(LookedDeckEntry entry)
        {
            if (entry == null || !selectionMode)
            {
                return;
            }

            for (int i = 0; i < pendingPicks.Count; i++)
            {
                if (pendingPicks[i] != null && pendingPicks[i].DeckIndex == entry.DeckIndex)
                {
                    pendingPicks.RemoveAt(i);
                    RefreshSelectionVisuals();
                    return;
                }
            }

            if (pendingPicks.Count >= pickCount)
            {
                if (pickCount == 1)
                {
                    pendingPicks.Clear();
                    pendingPicks.Add(entry);
                }

                RefreshSelectionVisuals();
                return;
            }

            pendingPicks.Add(entry);
            RefreshSelectionVisuals();
        }

        bool IsSelectableLookedEntry(LookedDeckEntry entry)
        {
            if (entry == null || selectableEntries == null)
            {
                return false;
            }

            for (int s = 0; s < selectableEntries.Count; s++)
            {
                LookedDeckEntry selectable = selectableEntries[s];
                if (selectable != null && selectable.DeckIndex == entry.DeckIndex)
                {
                    return true;
                }
            }

            return false;
        }

        void ConfirmPendingPicks()
        {
            if (!selectionMode)
            {
                return;
            }

            // 「加えてもよい」は未選択の OK をスキップ扱いにする（選ばないと押せないように見えない）
            if (pendingPicks.Count == 0)
            {
                if (allowSkip)
                {
                    ClosePopup();
                }

                return;
            }

            if (commitKind == LookDeckPickCommitKind.ChooseToDeckTopThenTrashRemainder
                || commitKind == LookDeckPickCommitKind.ChooseToHandThenTrashRemainder
                || commitKind == LookDeckPickCommitKind.ChooseToDeckTopThenBottomRemainder)
            {
                if (pendingPicks.Count != pickCount)
                {
                    return;
                }

                if (commitKind == LookDeckPickCommitKind.ChooseToHandThenTrashRemainder)
                {
                    CommitLookedToHandThenTrashRemainder(context, pendingPicks);
                }
                else if (commitKind == LookDeckPickCommitKind.ChooseToDeckTopThenBottomRemainder)
                {
                    CommitLookedToDeckTopThenBottomRemainder(context, pendingPicks);
                }
                else
                {
                    CommitLookedToDeckTopThenTrashRemainder(context, pendingPicks);
                }
                ClosePopup();
                return;
            }

            if (commitKind == LookDeckPickCommitKind.DeployToBattle)
            {
                BeginOnlineEffectSyncBatch(context.OwnerType);
                for (int i = 0; i < pendingPicks.Count; i++)
                {
                    TakeLookedEntryToBattle(context, addEffect, pendingPicks[i]);
                }

                FlushOnlineEffectSyncBatch();
                SyncAllResourceViewsFromRule();
                ClosePopup();
                return;
            }

            if (commitKind == LookDeckPickCommitKind.MountPilotToSource)
            {
                BeginOnlineEffectSyncBatch(context.OwnerType);
                for (int i = 0; i < pendingPicks.Count; i++)
                {
                    TakeLookedEntryToMountOnSource(context, pendingPicks[i]);
                }

                FlushOnlineEffectSyncBatch();
                SyncAllResourceViewsFromRule();
                ClosePopup();
                return;
            }

            for (int i = 0; i < pendingPicks.Count; i++)
            {
                TakeLookedEntryToHand(context, handRule, handOwner, pendingPicks[i], addEffect);
            }

            ClosePopup();
        }

        if (content != null)
        {
            for (int i = 0; i < context.Entries.Count; i++)
            {
                LookedDeckEntry entry = context.Entries[i];
                if (entry?.Data == null)
                {
                    continue;
                }

                bool canPick = selectionMode && IsSelectableLookedEntry(entry);
                GameObject go = Instantiate(CardImagePrefab, content);
                cardVisualById[entry.DeckIndex] = go;
                CardController cc = go.GetComponent<CardController>();
                if (cc != null)
                {
                    cc.SetUp(entry.Data, _ => { });
                }

                LookedDeckEntry entryRef = entry;
                BindLookDeckCardPickButton(go, canPick ? () => TogglePendingPick(entryRef) : null);
                SetExileTrashSelectionHighlight(go, false);

                TextMeshProUGUI info = go.CreateChildTextCustom("LookDeckCardOrder", UIAnchor.TopLeft, 120, 24);
                info.text = $"#{i + 1}";
                info.fontSize = 14;
                info.color = Color.white;
                info.raycastTarget = false;
                info.GetComponent<RectTransform>().anchoredPosition = new Vector2(4f, -4f);
            }
        }

        if (selectionMode && pickCount == 1 && selectableEntries != null && selectableEntries.Count == 1)
        {
            TogglePendingPick(selectableEntries[0]);
        }

        if (selectionMode)
        {
            Button okBtn = root.CreateChildButton("LookDeckOk");
            RectTransform okRt = okBtn.GetComponent<RectTransform>();
            okRt.sizeDelta = new Vector2(180f, 48f);
            okRt.anchorMin = new Vector2(0.5f, 0f);
            okRt.anchorMax = new Vector2(0.5f, 0f);
            okRt.pivot = new Vector2(0.5f, 0f);
            okRt.anchoredPosition = allowSkip ? new Vector2(-110f, 36f) : new Vector2(0f, 36f);
            TextMeshProUGUI okLabel = okBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (okLabel != null)
            {
                okLabel.text = "OK";
            }

            okBtn.onClick.AddListener(ConfirmPendingPicks);

            if (allowSkip)
            {
                Button skipBtn = root.CreateChildButton("LookDeckSkip");
                RectTransform skipRt = skipBtn.GetComponent<RectTransform>();
                skipRt.sizeDelta = new Vector2(180f, 48f);
                skipRt.anchorMin = new Vector2(0.5f, 0f);
                skipRt.anchorMax = new Vector2(0.5f, 0f);
                skipRt.pivot = new Vector2(0.5f, 0f);
                skipRt.anchoredPosition = new Vector2(110f, 36f);
                TextMeshProUGUI skipLabel = skipBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (skipLabel != null)
                {
                    skipLabel.text = "Skip";
                }

                skipBtn.onClick.AddListener(ClosePopup);
            }
        }
        else
        {
            Button closeBtn = root.CreateChildButton("Close");
            RectTransform closeRt = closeBtn.GetComponent<RectTransform>();
            closeRt.sizeDelta = new Vector2(180f, 48f);
            closeRt.anchorMin = new Vector2(0.5f, 0f);
            closeRt.anchorMax = new Vector2(0.5f, 0f);
            closeRt.pivot = new Vector2(0.5f, 0f);
            closeRt.anchoredPosition = new Vector2(0f, 36f);
            closeBtn.onClick.AddListener(ClosePopup);
        }
    }

    /// <summary>
    /// ユニット選択 UI と同じく Button.onClick で選ぶ。
    /// Card は詳細（FilterPanel）を出すので外す。
    /// </summary>
    private static void BindLookDeckCardPickButton(GameObject go, System.Action onPick)
    {
        if (go == null)
        {
            return;
        }

        Card detailCard = go.GetComponent<Card>();
        if (detailCard != null)
        {
            detailCard.enabled = false;
            UnityEngine.Object.DestroyImmediate(detailCard);
        }

        Button btn = go.GetComponent<Button>();
        if (btn == null)
        {
            btn = go.AddComponent<Button>();
        }

        Image graphic = go.GetComponent<Image>();
        if (graphic != null)
        {
            graphic.color = Color.white;
            graphic.raycastTarget = true;
        }

        btn.enabled = true;
        btn.interactable = true;
        btn.transition = Selectable.Transition.None;
        btn.targetGraphic = graphic;
        ColorBlock colors = btn.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = Color.white;
        colors.pressedColor = Color.white;
        colors.selectedColor = Color.white;
        colors.disabledColor = Color.white;
        btn.colors = colors;
        btn.onClick = new Button.ButtonClickedEvent();
        if (onPick != null)
        {
            btn.onClick.AddListener(() => onPick());
        }
    }
}
