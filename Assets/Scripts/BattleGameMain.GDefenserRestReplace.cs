using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// GD03-079 Gディフェンサー：自分のユニット効果で味方ベースをレストするとき、
/// かわりにこのユニットをレストしてもよい。
/// </summary>
public partial class BattleGameMain
{
    private const int GDefenserCardId = 1000339;

    private const string GDefenserReplacePromptJa =
        "自分のユニットの効果で自分のベースをレストにするとき、かわりにこのユニットをレストにしてもよい。";

    private const string GDefenserReplacePromptEn =
        "When one of your Unit effects would rest one of your Bases, you may rest this Unit instead.";

    /// <summary>置換解決中は通常の Rest 適用へフォールバックする。</summary>
    private bool _gDefenserRestReplaceApplying;

    private bool TryBeginGDefenserFriendlyBaseRestReplace(
        EffectData effect,
        List<CardController> targets,
        CardController sourceCard,
        PlayerType sourceOwner)
    {
        if (ShouldSkipAutomaticEffectsInTestPlay()
            || effect == null
            || effect.type != EffectType.Rest
            || targets == null
            || targets.Count == 0
            || !IsOwnUnitRestEffectSource(sourceCard, sourceOwner))
        {
            return false;
        }

        // オンラインの相手側は相手クライアントが置換 UI を出す
        if (IsOnlineBattle() && sourceOwner == PlayerType.Enemy)
        {
            return false;
        }

        List<CardController> replaceableBases = CollectFriendlyActiveBasesBeingRested(
            effect,
            targets,
            sourceCard,
            sourceOwner);
        if (replaceableBases.Count == 0)
        {
            return false;
        }

        List<CardController> substitutes = CollectActiveGDefenserSubstitutes(sourceOwner);
        if (substitutes.Count == 0)
        {
            return false;
        }

        StartCoroutine(
            CoResolveGDefenserFriendlyBaseRestReplace(
                effect,
                targets,
                sourceCard,
                sourceOwner,
                replaceableBases,
                substitutes));
        return true;
    }

    private bool IsOwnUnitRestEffectSource(CardController sourceCard, PlayerType sourceOwner)
    {
        return sourceCard != null
            && sourceCard.Data != null
            && sourceCard.Data.IsUnitLike()
            && sourceCard.CurrentHp > 0
            && ResolveCardOwner(sourceCard.transform) == sourceOwner;
    }

    private List<CardController> CollectFriendlyActiveBasesBeingRested(
        EffectData effect,
        List<CardController> targets,
        CardController sourceCard,
        PlayerType sourceOwner)
    {
        List<CardController> bases = new List<CardController>();
        int limit = ResolveRestEffectApplyLimit(effect, targets.Count);
        int counted = 0;
        for (int i = 0; i < targets.Count && counted < limit; i++)
        {
            CardController liveTarget = ResolveLiveBattleZoneUnit(targets[i]);
            if (liveTarget == null || liveTarget.Data == null || liveTarget.CurrentHp <= 0)
            {
                continue;
            }

            counted++;
            if (!IsFriendlyActiveDeployedBase(liveTarget, sourceCard, sourceOwner))
            {
                continue;
            }

            bases.Add(liveTarget);
        }

        return bases;
    }

    private bool IsFriendlyActiveDeployedBase(
        CardController card,
        CardController sourceCard,
        PlayerType sourceOwner)
    {
        if (card == null || card.Data == null || card.Data.type != Type.Base || card.IsRestState)
        {
            return false;
        }

        if (!IsCardInBaseSlot(card) && !ReferenceEquals(card, sourceCard))
        {
            CardController deployed = GetDeployedBaseForRuleSide(ToRuleSide(sourceOwner));
            if (!ReferenceEquals(card, deployed))
            {
                return false;
            }
        }

        return ResolveCardOwner(card.transform) == sourceOwner;
    }

    private List<CardController> CollectActiveGDefenserSubstitutes(PlayerType ownerType)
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
            if (!IsEligibleGDefenserSubstitute(unit, ownerType))
            {
                continue;
            }

            result.Add(unit);
        }

        return result;
    }

    private bool IsEligibleGDefenserSubstitute(CardController unit, PlayerType ownerType)
    {
        return unit != null
            && unit.Data != null
            && unit.Data.IsUnitLike()
            && unit.CurrentHp > 0
            && !unit.IsRestState
            && IsCardOnBattleZone(unit)
            && ResolveCardOwner(unit.transform) == ownerType
            && UnitHasGDefenserBaseRestReplace(unit);
    }

    private static bool UnitHasGDefenserBaseRestReplace(CardController unit)
    {
        if (unit == null || unit.Data == null)
        {
            return false;
        }

        if (unit.Data.id == GDefenserCardId)
        {
            return true;
        }

        IList<TimedEffectData> timedList = unit.Data.timedEffects;
        if (timedList == null)
        {
            return false;
        }

        for (int i = 0; i < timedList.Count; i++)
        {
            TimedEffectData timed = timedList[i];
            if (timed == null)
            {
                continue;
            }

            IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
            for (int e = 0; e < resolved.Count; e++)
            {
                if (resolved[e] != null && resolved[e].type == EffectType.ReplaceFriendlyBaseRestWithSelf)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private IEnumerator CoResolveGDefenserFriendlyBaseRestReplace(
        EffectData effect,
        List<CardController> targets,
        CardController sourceCard,
        PlayerType sourceOwner,
        List<CardController> replaceableBases,
        List<CardController> substitutes)
    {
        _gDefenserRestReplaceApplying = true;
        _lastRestAppliedCount = 0;
        try
        {
            List<CardController> remainingTargets = new List<CardController>();
            HashSet<CardController> replaceSet = new HashSet<CardController>(replaceableBases);
            for (int i = 0; i < targets.Count; i++)
            {
                CardController live = ResolveLiveBattleZoneUnit(targets[i]);
                if (live != null && replaceSet.Contains(live))
                {
                    continue;
                }

                remainingTargets.Add(targets[i]);
            }

            if (remainingTargets.Count > 0)
            {
                ApplyRestEffect(effect, remainingTargets, sourceCard, sourceOwner);
            }

            HashSet<CardController> usedSubstitutes = new HashSet<CardController>();
            for (int b = 0; b < replaceableBases.Count; b++)
            {
                CardController baseCard = replaceableBases[b];
                if (baseCard == null || baseCard.Data == null || baseCard.IsRestState)
                {
                    continue;
                }

                bool replaced = false;
                for (int s = 0; s < substitutes.Count; s++)
                {
                    CardController defenser = substitutes[s];
                    if (defenser == null
                        || usedSubstitutes.Contains(defenser)
                        || !IsEligibleGDefenserSubstitute(defenser, sourceOwner))
                    {
                        continue;
                    }

                    bool accepted;
                    if (sourceOwner == PlayerType.Enemy || !RequiresInteractiveManualUnitSelectionUi(sourceOwner))
                    {
                        accepted = true;
                    }
                    else
                    {
                        bool decided = false;
                        bool yes = false;
                        yield return CoShowGDefenserRestReplaceConfirm(
                            defenser,
                            ok =>
                            {
                                yes = ok;
                                decided = true;
                            });
                        yield return new WaitUntil(() => decided);
                        accepted = yes;
                    }

                    if (!accepted)
                    {
                        continue;
                    }

                    if (TryRestOneCardForGDefenserReplace(defenser, sourceOwner))
                    {
                        usedSubstitutes.Add(defenser);
                        replaced = true;
                        Debug.Log(
                            $"[GD03-079] ベースRESTを置換 defenser:{defenser.Data.cardName} "
                            + $"base:{baseCard.Data.cardName} owner:{sourceOwner}");
                        break;
                    }
                }

                if (!replaced)
                {
                    TryRestOneCardForGDefenserReplace(baseCard, sourceOwner);
                }
            }
        }
        finally
        {
            _gDefenserRestReplaceApplying = false;
        }
    }

    private bool TryRestOneCardForGDefenserReplace(CardController card, PlayerType sourceOwner)
    {
        CardController liveTarget = ResolveLiveBattleZoneUnit(card) ?? card;
        if (liveTarget == null
            || liveTarget.Data == null
            || liveTarget.CurrentHp <= 0)
        {
            return false;
        }

        bool isBattleUnit = liveTarget.Data.IsUnitLike() && IsCardOnBattleZone(liveTarget);
        bool isDeployedBase = liveTarget.Data.type == Type.Base
            && (IsCardInBaseSlot(liveTarget)
                || ReferenceEquals(liveTarget, GetDeployedBaseForRuleSide(ToRuleSide(sourceOwner))));
        if (!isBattleUnit && !isDeployedBase)
        {
            return false;
        }

        if (!TryApplyRestToUnit(liveTarget))
        {
            return false;
        }

        QueueOnlineUnitRest(liveTarget);
        _lastRestAppliedCount++;
        PlayerType restOwner = ResolveCardOwner(liveTarget.transform);
        StartCoroutine(CoNotifyUnitRestedByEffect(liveTarget, restOwner));
        if (ShouldNotifyAllyUnitRestedByOpponentEffect(sourceOwner, restOwner))
        {
            NotifyAllyUnitRestedByOpponentEffect(restOwner);
        }

        return true;
    }

    private IEnumerator CoShowGDefenserRestReplaceConfirm(
        CardController defenser,
        System.Action<bool> onDecided)
    {
        Canvas canvas = ResolveBattleCanvas();
        if (canvas == null)
        {
            onDecided?.Invoke(false);
            yield break;
        }

        DestroyActiveOnActionPopupIfAny();
        GameObject root = new GameObject(
            "GDefenserRestReplaceConfirm",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        activeOnActionPopupRoot = root;
        isOnActionPopupOpen = true;
        root.transform.SetParent(canvas.transform, false);
        root.transform.SetAsLastSibling();
        root.SetFullSize();
        EnsureOnActionPopupOverlayCanvas(root);
        Image dim = root.GetComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.62f);
        dim.raycastTarget = true;

        TextMeshProUGUI title = root.CreateChildTextCustom("GDefenserTitle", UIAnchor.TopCenter, 780, 48);
        title.SetLocalizedText("この効果を使いますか？", "Use this effect?");
        title.fontSize = 26;
        title.fontStyle = FontStyles.Bold;
        title.color = Color.white;
        title.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -48f);

        ResolveGDefenserReplacePrompt(defenser, out string promptJa, out string promptEn);

        TextMeshProUGUI promptLine = root.CreateChildTextCustom("GDefenserPrompt", UIAnchor.TopCenter, 820, 96);
        promptLine.SetLocalizedText(promptJa, promptEn);
        promptLine.fontSize = 18;
        promptLine.color = Color.white;
        promptLine.enableWordWrapping = true;
        promptLine.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -120f);

        if (CardImagePrefab != null && defenser != null && defenser.Data != null)
        {
            GameObject sourceCardGo = Instantiate(CardImagePrefab, root.transform);
            RectTransform sourceRt = sourceCardGo.GetComponent<RectTransform>();
            if (sourceRt != null)
            {
                sourceRt.anchorMin = new Vector2(0.5f, 1f);
                sourceRt.anchorMax = new Vector2(0.5f, 1f);
                sourceRt.pivot = new Vector2(0.5f, 1f);
                sourceRt.sizeDelta = new Vector2(160f, 224f);
                sourceRt.anchoredPosition = new Vector2(0f, -240f);
            }

            CardController preview = sourceCardGo.GetComponent<CardController>();
            if (preview != null)
            {
                preview.SetUp(defenser.Data, _ => { });
            }

            Button sourceBlocker = sourceCardGo.GetComponent<Button>();
            if (sourceBlocker != null)
            {
                sourceBlocker.interactable = false;
            }
        }

        bool dismissed = false;
        bool accepted = false;

        void ClosePopup()
        {
            isOnActionPopupOpen = false;
            if (activeOnActionPopupRoot == root)
            {
                activeOnActionPopupRoot = null;
            }

            Image overlay = root != null ? root.GetComponent<Image>() : null;
            if (overlay != null)
            {
                overlay.raycastTarget = false;
            }

            if (root != null)
            {
                Destroy(root);
            }
        }

        Button noBtn = root.CreateChildButton("No");
        RectTransform noRt = noBtn.GetComponent<RectTransform>();
        noRt.sizeDelta = new Vector2(180f, 50f);
        noRt.anchorMin = new Vector2(0.5f, 0f);
        noRt.anchorMax = new Vector2(0.5f, 0f);
        noRt.pivot = new Vector2(0.5f, 0f);
        noRt.anchoredPosition = new Vector2(-110f, 80f);
        TextMeshProUGUI noLabel = noBtn.GetComponentInChildren<TextMeshProUGUI>();
        if (noLabel != null)
        {
            noLabel.text = "No";
        }

        noBtn.onClick.AddListener(() =>
        {
            accepted = false;
            dismissed = true;
            ClosePopup();
        });

        Button yesBtn = root.CreateChildButton("Yes");
        RectTransform yesRt = yesBtn.GetComponent<RectTransform>();
        yesRt.sizeDelta = new Vector2(180f, 50f);
        yesRt.anchorMin = new Vector2(0.5f, 0f);
        yesRt.anchorMax = new Vector2(0.5f, 0f);
        yesRt.pivot = new Vector2(0.5f, 0f);
        yesRt.anchoredPosition = new Vector2(110f, 80f);
        TextMeshProUGUI yesLabel = yesBtn.GetComponentInChildren<TextMeshProUGUI>();
        if (yesLabel != null)
        {
            yesLabel.text = "Yes";
        }

        yesBtn.onClick.AddListener(() =>
        {
            accepted = true;
            dismissed = true;
            ClosePopup();
        });

        yield return new WaitUntil(() => dismissed || root == null);
        onDecided?.Invoke(dismissed && accepted);
    }

    private static void ResolveGDefenserReplacePrompt(
        CardController defenser,
        out string promptJa,
        out string promptEn)
    {
        promptJa = GDefenserReplacePromptJa;
        promptEn = GDefenserReplacePromptEn;
        if (defenser?.Data?.timedEffects == null)
        {
            return;
        }

        for (int i = 0; i < defenser.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = defenser.Data.timedEffects[i];
            if (timed == null)
            {
                continue;
            }

            IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
            for (int e = 0; e < resolved.Count; e++)
            {
                EffectData effect = resolved[e];
                if (effect == null || effect.type != EffectType.ReplaceFriendlyBaseRestWithSelf)
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(effect.choicePromptJa))
                {
                    promptJa = effect.choicePromptJa;
                }

                if (!string.IsNullOrEmpty(effect.choicePromptEn))
                {
                    promptEn = effect.choicePromptEn;
                }

                return;
            }
        }
    }
}
