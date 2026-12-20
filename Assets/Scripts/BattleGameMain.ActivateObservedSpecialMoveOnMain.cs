using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// チェーン観測された〔必殺技〕コマンドの【メイン】をコストなしで任意発動する（Domon Kasshu 等）。
/// </summary>
public partial class BattleGameMain
{
    private void ApplyActivateObservedSpecialMoveCommandOnMain(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect,
        Action onComplete)
    {
        CardData commandData = FindLatestObservedSpecialMoveCommand();
        if (commandData == null)
        {
            Debug.Log(
                $"[ActivateObservedSpecialMoveOnMain] 観測に〔必殺技〕コマンドなし "
                + $"(by:{sourceCard?.Data?.cardName ?? "?"})。スキップ。");
            onComplete?.Invoke();
            return;
        }

        List<EffectData> mainEffects = CollectFreeOnMainEffectsFromCardData(commandData);
        if (mainEffects.Count == 0)
        {
            Debug.Log(
                $"[ActivateObservedSpecialMoveOnMain] OnMain なし: {commandData.cardName}(id:{commandData.id})。スキップ。");
            onComplete?.Invoke();
            return;
        }

        TryBeginOptionalConfirmedEffect(
            sourceCard,
            ownerType,
            effect,
            onAccepted: () => RunObservedSpecialMoveCommandOnMain(ownerType, commandData, mainEffects, onComplete),
            onDeclined: () =>
            {
                Debug.Log(
                    $"[ActivateObservedSpecialMoveOnMain] プレイヤーが辞退: {commandData.cardName}(id:{commandData.id})");
                onComplete?.Invoke();
            });
    }

    private void RunObservedSpecialMoveCommandOnMain(
        PlayerType ownerType,
        CardData commandData,
        List<EffectData> mainEffects,
        Action onComplete)
    {
        if (commandData == null || mainEffects == null || mainEffects.Count == 0 || CardImagePrefab == null)
        {
            onComplete?.Invoke();
            return;
        }

        // 捨て札済みのため一時コントローラで【メイン】解決（場に戻さない）
        GameObject tempGo = Instantiate(CardImagePrefab);
        tempGo.name = $"TempSpecialMoveOnMain_{commandData.id}";
        tempGo.SetActive(false);
        CardController temp = tempGo.GetComponent<CardController>();
        if (temp == null)
        {
            Destroy(tempGo);
            onComplete?.Invoke();
            return;
        }

        temp.SetUp(commandData, _ => { });
        Debug.Log(
            $"[ActivateObservedSpecialMoveOnMain] {commandData.cardName}(id:{commandData.id}) の【メイン】を "
            + $"コストなしで発動 (effects:{mainEffects.Count})");

        EffectActivationContext chainContext = BuildActivationContext(ownerType, temp);
        TryExecuteOnMainEffectChain(
            ownerType,
            temp,
            mainEffects,
            0,
            activationCostAlreadyPaid: true,
            chainContext,
            () =>
            {
                if (tempGo != null)
                {
                    Destroy(tempGo);
                }

                NotifyOwnerSpecialMoveCommandActivated(ownerType, commandData, onComplete);
            });
    }

    private CardData FindLatestObservedSpecialMoveCommand()
    {
        IReadOnlyList<CardData> observed = GetActiveObservedCardsForActivation();
        if (observed == null || observed.Count == 0)
        {
            return null;
        }

        for (int i = observed.Count - 1; i >= 0; i--)
        {
            CardData data = observed[i];
            if (data == null || !data.IsCommand() || !data.HasFeatureId(SpecialMoveFeatureId))
            {
                continue;
            }

            return data;
        }

        return null;
    }

    private static List<EffectData> CollectFreeOnMainEffectsFromCardData(CardData cardData)
    {
        return CollectMountedCardOnMainEffectsForFreeActivation(cardData);
    }

    /// <summary>
    /// GD07-074：トラッシュの〔必殺技〕コマンド1枚の【メイン】（無ければ【アクション】）を発動する。
    /// 効果でトラッシュを離れたカード（サイクロンパンチの〔MF〕搭乗など）は除外しない。
    /// トラッシュに残ったカードだけを除外する。
    /// </summary>
    private void ApplyActivateTrashSpecialMoveThenExile(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect,
        Action onComplete)
    {
        CardGameRule trashRule = ownerType == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        List<TrashExileCandidate> candidates = CollectTrashExileCandidates(trashRule, effect);
        for (int i = candidates.Count - 1; i >= 0; i--)
        {
            CardData data = candidates[i].Data;
            if (CollectCommandPlayEffects(data).Count == 0
                && CollectCommandMountFromTrashEffects(data).Count == 0)
            {
                candidates.RemoveAt(i);
            }
        }

        if (candidates.Count == 0)
        {
            Debug.Log(
                $"[ActivateTrashSpecialMove] 対象なし source:{sourceCard?.Data?.cardName ?? "?"}");
            onComplete?.Invoke();
            return;
        }

        if (ownerType == PlayerType.Enemy && !RequiresInteractiveManualUnitSelectionUi(ownerType))
        {
            ActivateTrashSpecialMoveThenExile(ownerType, trashRule, candidates[0], onComplete);
            return;
        }

        StartCoroutine(CoPickTrashSpecialMoveThenExile(sourceCard, ownerType, trashRule, candidates, onComplete));
    }

    private IEnumerator CoPickTrashSpecialMoveThenExile(
        CardController sourceCard,
        PlayerType ownerType,
        CardGameRule trashRule,
        List<TrashExileCandidate> candidates,
        Action onComplete)
    {
        Canvas canvas = ResolveBattleCanvas();
        if (canvas == null || CardImagePrefab == null)
        {
            onComplete?.Invoke();
            yield break;
        }

        bool resolved = false;
        TrashExileCandidate picked = default;
        bool accepted = false;
        GameObject root = new GameObject(
            "TrashSpecialMoveSelect",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        activeOnActionPopupRoot = root;
        isOnActionPopupOpen = true;
        root.transform.SetParent(canvas.transform, false);
        root.transform.SetAsLastSibling();
        root.SetFullSize();
        Image dim = root.GetComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.55f);
        dim.raycastTarget = true;

        TextMeshProUGUI title = root.CreateChildTextCustom("TrashSpecialMoveTitle", UIAnchor.TopCenter, 760, 56);
        title.text = GameLocale.T(
            "トラッシュの〔必殺技〕コマンド1枚を発動（キャンセル可）",
            "Activate 1 (Special Move) Command from trash (optional)");
        title.fontSize = 22;
        title.alignment = TextAlignmentOptions.Center;
        title.color = Color.white;
        title.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -16f);

        GameObject scrollGo = root.CreateGridScrollView(760, 400, UIAnchor.TopCenter);
        RectTransform scrollRt = scrollGo.GetComponent<RectTransform>();
        scrollRt.anchoredPosition = new Vector2(0f, -80f);
        scrollGo.ConfigureGridCellFromViewportHeight(0.78f, 56f);
        ScrollRect sr = scrollGo.GetComponent<ScrollRect>();
        RectTransform content = sr != null ? sr.content : null;

        void Close()
        {
            isOnActionPopupOpen = false;
            activeOnActionPopupRoot = null;
            if (root != null)
            {
                Destroy(root);
            }
        }

        if (content != null)
        {
            for (int i = 0; i < candidates.Count; i++)
            {
                TrashExileCandidate candidate = candidates[i];
                if (candidate.Data == null)
                {
                    continue;
                }

                GameObject go = Instantiate(CardImagePrefab, content);
                CardController preview = go.GetComponent<CardController>();
                TrashExileCandidate captured = candidate;
                if (preview != null)
                {
                    preview.SetUp(candidate.Data, _ =>
                    {
                        if (resolved)
                        {
                            return;
                        }

                        resolved = true;
                        accepted = true;
                        picked = captured;
                        Close();
                    });
                }
            }
        }

        Button cancel = root.CreateChildButton("Cancel");
        RectTransform cancelRt = cancel.GetComponent<RectTransform>();
        cancelRt.sizeDelta = new Vector2(180f, 46f);
        cancelRt.anchoredPosition = new Vector2(0f, 36f);
        cancel.onClick.AddListener(() =>
        {
            if (resolved)
            {
                return;
            }

            resolved = true;
            Close();
        });

        yield return new WaitUntil(() => resolved);
        if (!accepted)
        {
            Debug.Log($"[ActivateTrashSpecialMove] skipped source:{sourceCard?.Data?.cardName}");
            onComplete?.Invoke();
            yield break;
        }

        bool chainDone = false;
        ActivateTrashSpecialMoveThenExile(ownerType, trashRule, picked, () => chainDone = true);
        yield return new WaitUntil(() => chainDone);
        onComplete?.Invoke();
    }

    private void ActivateTrashSpecialMoveThenExile(
        PlayerType ownerType,
        CardGameRule trashRule,
        TrashExileCandidate candidate,
        Action onComplete)
    {
        CardData commandData = candidate.Data;
        List<EffectData> playEffects = CollectCommandPlayEffects(commandData);
        List<EffectData> mountEffects = CollectCommandMountFromTrashEffects(commandData);
        if (commandData == null || (playEffects.Count == 0 && mountEffects.Count == 0))
        {
            onComplete?.Invoke();
            return;
        }

        int trashCopiesBefore = CountTrashCopies(trashRule, commandData.id);
        Action afterPlay = () =>
        {
            TryExecuteDeferredMountSelfFromTrashChain(
                ownerType,
                commandData.id,
                commandData,
                mountEffects,
                0,
                () =>
                {
                    int trashCopiesAfter = CountTrashCopies(trashRule, commandData.id);
                    if (trashCopiesAfter < trashCopiesBefore)
                    {
                        Debug.Log(
                            $"[ActivateTrashSpecialMove] {commandData.cardName}(id:{commandData.id}) は"
                            + "効果でトラッシュを離れたため除外しない。");
                        onComplete?.Invoke();
                        return;
                    }

                    ExileActivatedTrashCommand(trashRule, ownerType, candidate);
                    onComplete?.Invoke();
                });
        };

        if (playEffects.Count == 0)
        {
            NotifyOwnerSpecialMoveCommandActivated(ownerType, commandData, afterPlay);
            return;
        }

        RunObservedSpecialMoveCommandOnMain(ownerType, commandData, playEffects, afterPlay);
    }

    private static int CountTrashCopies(CardGameRule trashRule, int cardId)
    {
        if (trashRule == null || cardId <= 0)
        {
            return 0;
        }

        IReadOnlyList<int> ids = trashRule.GetTrashCardIds();
        if (ids == null)
        {
            return 0;
        }

        int count = 0;
        for (int i = 0; i < ids.Count; i++)
        {
            if (ids[i] == cardId)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>発動するタイミングと同じ〔必殺技〕の、トラッシュから自身をセットする効果。</summary>
    private static List<EffectData> CollectCommandMountFromTrashEffects(CardData cardData)
    {
        if (cardData?.timedEffects == null)
        {
            return new List<EffectData>();
        }

        bool hasMain = false;
        for (int i = 0; i < cardData.timedEffects.Count; i++)
        {
            TimedEffectData timed = cardData.timedEffects[i];
            if (timed != null && timed.timing == EffectTiming.OnMain && timed.HasResolvedEffects())
            {
                hasMain = true;
                break;
            }
        }

        EffectTiming timing = hasMain ? EffectTiming.OnMain : EffectTiming.OnAction;
        List<EffectData> mounts = new List<EffectData>();
        for (int i = 0; i < cardData.timedEffects.Count; i++)
        {
            TimedEffectData timed = cardData.timedEffects[i];
            if (timed == null || timed.timing != timing || !timed.HasResolvedEffects())
            {
                continue;
            }

            IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
            for (int e = 0; e < resolved.Count; e++)
            {
                EffectData effect = resolved[e];
                if (effect != null && effect.type == EffectType.MountSelfFromTrashAsPilot)
                {
                    mounts.Add(effect);
                }
            }
        }

        return mounts;
    }

    /// <summary>【メイン】があればそれだけ。無ければ【アクション】。両方は発動しない。</summary>
    private static List<EffectData> CollectCommandPlayEffects(CardData cardData)
    {
        List<EffectData> main = CollectMountedCardOnMainEffectsForFreeActivation(cardData);
        if (main.Count > 0)
        {
            return main;
        }

        List<EffectData> action = new List<EffectData>();
        if (cardData?.timedEffects == null)
        {
            return action;
        }

        for (int i = 0; i < cardData.timedEffects.Count; i++)
        {
            TimedEffectData timed = cardData.timedEffects[i];
            if (timed == null || timed.timing != EffectTiming.OnAction || !timed.HasResolvedEffects())
            {
                continue;
            }

            IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
            for (int e = 0; e < resolved.Count; e++)
            {
                if (resolved[e] != null)
                {
                    action.Add(resolved[e]);
                }
            }
        }

        return action;
    }

    private void ExileActivatedTrashCommand(
        CardGameRule trashRule,
        PlayerType trashOwner,
        TrashExileCandidate candidate)
    {
        if (trashRule == null || candidate.CardId < 0)
        {
            return;
        }

        IReadOnlyList<int> ids = trashRule.GetTrashCardIds();
        int index = -1;
        if (ids != null
            && candidate.TrashIndex >= 0
            && candidate.TrashIndex < ids.Count
            && ids[candidate.TrashIndex] == candidate.CardId)
        {
            index = candidate.TrashIndex;
        }
        else if (ids != null)
        {
            for (int i = 0; i < ids.Count; i++)
            {
                if (ids[i] == candidate.CardId)
                {
                    index = i;
                    break;
                }
            }
        }

        if (index < 0)
        {
            Debug.Log(
                $"[ActivateTrashSpecialMove] {candidate.Data?.cardName}(id:{candidate.CardId}) は"
                + "トラッシュに残っていないため除外しない。");
            return;
        }

        CommitTrashExileAtIndex(
            trashRule,
            index,
            candidate.Data,
            FormatTrashOwnerLabel(trashOwner),
            null,
            trashOwner);
    }
}
