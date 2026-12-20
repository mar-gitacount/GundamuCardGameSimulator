using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public partial class BattleGameMain
{
    private CardController _onDestroyedPendingDetachedPilot;

    /// <summary>
    /// 代替コスト配備（Unicorn Mode 破壊）が可能なら UI を出し、不可なら false。
    /// </summary>
    private bool TryOpenHandDeployAlternateCostFlow(
        GameObject filterPanel,
        GameObject filterContent,
        CardController cardController,
        PlayerType ownerType,
        CardGameRule ownerRule,
        Gundam2024RuleScript.PlayerSide ownerSide,
        RectTransform closeBtnRect,
        float handActionY,
        int currentLevel,
        bool allowNormalDeploy)
    {
        if (filterContent == null || cardController?.Data == null)
        {
            return false;
        }

        if (TryOpenHandDeployTrashCommandExileFlow(
                filterPanel,
                filterContent,
                cardController,
                ownerType,
                ownerRule,
                ownerSide,
                closeBtnRect,
                handActionY,
                currentLevel,
                allowNormalDeploy))
        {
            return true;
        }

        if (!CardHandDeployAlternateCost.TryGetProfile(cardController.Data, out CardHandDeployAlternateCost.Profile profile))
        {
            return false;
        }

        List<CardController> zone = ownerType == PlayerType.Player
            ? playerBattleZoneCards
            : enemyBattleZoneCards;
        List<CardController> candidates = CardHandDeployAlternateCost.CollectSacrificeCandidates(
            ownerType,
            profile,
            zone,
            cc => ResolveCardOwner(cc.transform),
            IsCardOnBattleZone);
        if (candidates.Count == 0)
        {
            return false;
        }

        PinFilterCloseButton(closeBtnRect);
        float y = handActionY;

        if (allowNormalDeploy)
        {
            Button normalBtn = filterContent.CreateChildButton(
                GameLocale.T("通常配備", "Deploy normally"));
            RectTransform normalRt = normalBtn.GetComponent<RectTransform>();
            normalRt.sizeDelta = new Vector2(320f, 50f);
            normalRt.anchoredPosition = new Vector2(0f, y);
            y -= 60f;
            normalBtn.onClick.AddListener(() =>
            {
                BeginStandardHandUnitDeployPayment(
                    filterPanel,
                    filterContent,
                    cardController,
                    ownerType,
                    ownerRule,
                    ownerSide,
                    closeBtnRect);
            });
        }

        Button altBtn = filterContent.CreateChildButton(
            GameLocale.T(
                "Unicorn Mode を破壊して Lv.0/Cost 0 で配備",
                "Destroy Unicorn Mode to deploy at Lv.0 / Cost 0"));
        RectTransform altRt = altBtn.GetComponent<RectTransform>();
        altRt.sizeDelta = new Vector2(420f, 50f);
        altRt.anchoredPosition = new Vector2(0f, y);
        altBtn.onClick.AddListener(() =>
        {
            OpenHandDeploySacrificeUnitPicker(
                filterPanel,
                cardController,
                ownerType,
                ownerRule,
                ownerSide,
                profile,
                candidates);
        });

        if (!allowNormalDeploy)
        {
            TextMeshProUGUI hint = filterContent.CreateChildTextCustom(
                "AlternateDeployHint",
                UIAnchor.TopCenter,
                440,
                48);
            hint.text = GameLocale.T(
                "レベル不足のため、Unicorn Mode 破壊でのみ配備できます。",
                "Level too low — deploy only by destroying Unicorn Mode.");
            RectTransform hintRt = hint.GetComponent<RectTransform>();
            if (hintRt != null)
            {
                hintRt.anchoredPosition = new Vector2(0f, y - 56f);
            }
        }

        return true;
    }

    /// <summary>
    /// GD07-073：トラッシュのコマンド1〜5枚をゲームから除外し、除外枚数だけ Lv/Cost を下げて手札配備する。
    /// </summary>
    private bool TryOpenHandDeployTrashCommandExileFlow(
        GameObject filterPanel,
        GameObject filterContent,
        CardController cardController,
        PlayerType ownerType,
        CardGameRule ownerRule,
        Gundam2024RuleScript.PlayerSide ownerSide,
        RectTransform closeBtnRect,
        float handActionY,
        int currentLevel,
        bool allowNormalDeploy)
    {
        if (!CardHandDeployAlternateCost.HasTrashCommandExileDeploy(cardController.Data))
        {
            return false;
        }

        IReadOnlyList<int> trashIds = ownerRule != null ? ownerRule.GetTrashCardIds() : null;
        int commandCount = TrashCardQuery.CountCommands(trashIds);
        int printedLevel = cardController.CurrentLevel;
        int printedCost = cardController.CurrentCost;
        int maxExile = Mathf.Min(5, commandCount);

        var playableExileCounts = new List<int>();
        for (int n = 1; n <= maxExile; n++)
        {
            int reducedLevel = Mathf.Max(0, printedLevel - n);
            int reducedCost = Mathf.Max(0, printedCost - n);
            bool levelOk = currentLevel >= reducedLevel;
            bool costOk = IsTestPlayBattle()
                || gundamRule == null
                || gundamRule.CanPlayCardWithAnyEx(ownerSide, reducedLevel, reducedCost);
            if (levelOk && costOk)
            {
                playableExileCounts.Add(n);
            }
        }

        if (playableExileCounts.Count == 0 && !allowNormalDeploy)
        {
            return false;
        }

        if (playableExileCounts.Count == 0 && allowNormalDeploy)
        {
            return false;
        }

        PinFilterCloseButton(closeBtnRect);
        float y = handActionY;

        if (allowNormalDeploy)
        {
            Button normalBtn = filterContent.CreateChildButton(
                GameLocale.T("通常配備", "Deploy normally"));
            RectTransform normalRt = normalBtn.GetComponent<RectTransform>();
            normalRt.sizeDelta = new Vector2(320f, 50f);
            normalRt.anchoredPosition = new Vector2(0f, y);
            y -= 56f;
            normalBtn.onClick.AddListener(() =>
            {
                BeginStandardHandUnitDeployPayment(
                    filterPanel,
                    filterContent,
                    cardController,
                    ownerType,
                    ownerRule,
                    ownerSide,
                    closeBtnRect);
            });
        }

        for (int i = 0; i < playableExileCounts.Count; i++)
        {
            int n = playableExileCounts[i];
            int requiredLevel = Mathf.Max(0, printedLevel - n);
            int requiredCost = Mathf.Max(0, printedCost - n);
            Button exileBtn = filterContent.CreateChildButton(
                GameLocale.T(
                    $"コマンド{n}枚除外して Lv.{requiredLevel}/Cost {requiredCost} で配備",
                    $"Exile {n} Command(s): deploy at Lv.{requiredLevel} / Cost {requiredCost}"));
            RectTransform exileRt = exileBtn.GetComponent<RectTransform>();
            exileRt.sizeDelta = new Vector2(520f, 48f);
            exileRt.anchoredPosition = new Vector2(0f, y);
            y -= 54f;
            exileBtn.onClick.AddListener(() =>
            {
                StartCoroutine(HandDeployWithTrashCommandExileCoroutine(
                    filterPanel,
                    cardController,
                    ownerType,
                    ownerRule,
                    ownerSide,
                    n,
                    requiredLevel,
                    requiredCost));
            });
        }

        return true;
    }

    private IEnumerator HandDeployWithTrashCommandExileCoroutine(
        GameObject filterPanel,
        CardController deployingCard,
        PlayerType ownerType,
        CardGameRule ownerRule,
        Gundam2024RuleScript.PlayerSide ownerSide,
        int exileCount,
        int requiredLevel,
        int requiredCost)
    {
        if (filterPanel != null)
        {
            filterPanel.SetActive(false);
            Destroy(filterPanel);
        }

        if (deployingCard == null || exileCount <= 0)
        {
            yield break;
        }

        yield return null;

        bool exileDone = false;
        bool exileSkipped = false;
        EffectData exileEffect = new EffectData
        {
            type = EffectType.ExileFromTrash,
            value = exileCount,
            target = TargetType.SelfPlayer,
            selectionMode = EffectSelectionMode.SelectSingle,
            filterByTargetCardType = true,
            targetCardType = Type.Command,
            requireExactExileCount = true
        };

        ApplyExileFromTrashEffect(
            deployingCard,
            ownerType,
            exileEffect,
            () => exileDone = true,
            () => exileSkipped = true);

        yield return new WaitUntil(() => exileDone || exileSkipped);
        if (exileSkipped || !exileDone)
        {
            yield break;
        }

        int exToUse = 0;
        if (!IsTestPlayBattle() && requiredCost > 0)
        {
            bool paymentOk = false;
            yield return WaitForResourcePaymentCoroutine(
                ownerType,
                requiredCost,
                requiredLevel,
                (ok, chosenEx) =>
                {
                    paymentOk = ok;
                    exToUse = chosenEx;
                });
            if (!paymentOk)
            {
                Debug.LogWarning(
                    "[HandDeployTrashExile] 支払いキャンセル。除外は確定済みです。");
                yield break;
            }
        }

        bool slotReady = false;
        bool cancelled = false;
        yield return CoEnsureBattleZoneDeploySlot(
            ownerType,
            deployingCard,
            () => slotReady = true,
            () => cancelled = true);
        if (cancelled || !slotReady)
        {
            yield break;
        }

        if (!TryPayHandDeployCost(
                ownerSide,
                deployingCard,
                exToUse,
                requiredLevel,
                requiredCost))
        {
            Debug.Log("リソースポイントが足りません！");
            yield break;
        }

        SendCardToField(deployingCard, ownerType, ownerRule);
        SyncResourceViewsFromRule(ownerSide);
    }

    private void BeginStandardHandUnitDeployPayment(
        GameObject filterPanel,
        GameObject filterContent,
        CardController cardController,
        PlayerType ownerType,
        CardGameRule ownerRule,
        Gundam2024RuleScript.PlayerSide ownerSide,
        RectTransform closeBtnRect,
        int? levelOverride = null,
        int? costOverride = null)
    {
        if (cardController == null || ownerRule == null)
        {
            return;
        }

        int cost = costOverride ?? cardController.CurrentCost;
        int requiredLevel = levelOverride ?? cardController.CurrentLevel;
        PinFilterCloseButton(closeBtnRect);
        EmbedResourcePaymentUI(
            filterContent,
            ownerType,
            cost,
            requiredLevel,
            -10f,
            exToUse =>
            {
                DeployToBattleZoneWithCapGate(
                    ownerType,
                    cardController,
                    () =>
                    {
                        if (!TryPayHandDeployCost(
                                ownerSide,
                                cardController,
                                exToUse,
                                levelOverride,
                                costOverride))
                        {
                            Debug.Log("リソースポイントが足りません！");
                            return;
                        }

                        SendCardToField(cardController, ownerType, ownerRule);
                        SyncResourceViewsFromRule(ownerSide);
                        Destroy(filterPanel);
                    },
                    () => Destroy(filterPanel));
            },
            () => Destroy(filterPanel));
    }

    private void OpenHandDeploySacrificeUnitPicker(
        GameObject filterPanel,
        CardController deployingCard,
        PlayerType ownerType,
        CardGameRule ownerRule,
        Gundam2024RuleScript.PlayerSide ownerSide,
        CardHandDeployAlternateCost.Profile profile,
        List<CardController> candidates)
    {
        if (deployingCard == null || candidates == null || candidates.Count == 0)
        {
            return;
        }

        EffectData pickEffect = new EffectData
        {
            type = EffectType.Destroy,
            target = TargetType.AllyUnit,
            selectionMode = EffectSelectionMode.SelectSingle,
            value = 1,
            targetCardNameContains = profile.sacrificeNameContains,
            filterTargetUnitLevel = true,
            targetUnitFilterStat = EffectTargetUnitFilterStat.Level,
            targetUnitStatCompareOp = EffectCompareOperator.Equal,
            targetUnitStatCompareValue = profile.sacrificePrintedLevel
        };

        List<CardController> filtered = new List<CardController>();
        for (int i = 0; i < candidates.Count; i++)
        {
            CardController candidate = candidates[i];
            if (CardHandDeployAlternateCost.IsSacrificeCandidate(
                    candidate,
                    ownerType,
                    profile,
                    cc => ResolveCardOwner(cc.transform),
                    IsCardOnBattleZone))
            {
                filtered.Add(candidate);
            }
        }

        if (filtered.Count == 0)
        {
            return;
        }

        OpenManualUnitTargetSelectionUI(
            deployingCard,
            ownerType,
            pickEffect,
            filtered,
            null,
            picked =>
            {
                Destroy(filterPanel);
                if (picked == null)
                {
                    return;
                }

                StartCoroutine(HandDeployWithAlternateCostCoroutine(
                    deployingCard,
                    picked,
                    ownerType,
                    ownerRule,
                    ownerSide,
                    profile));
            });
    }

    private IEnumerator HandDeployWithAlternateCostCoroutine(
        CardController deployingCard,
        CardController sacrifice,
        PlayerType ownerType,
        CardGameRule ownerRule,
        Gundam2024RuleScript.PlayerSide ownerSide,
        CardHandDeployAlternateCost.Profile profile)
    {
        if (deployingCard == null || sacrifice == null || profile == null)
        {
            yield break;
        }

        int pipelineBefore = _pendingSendToTrashPipelines;
        SendCardToTrash(sacrifice, ownerType, deployingCard);
        yield return new WaitUntil(
            () => _pendingSendToTrashPipelines <= pipelineBefore
                  && (sacrifice == null || !unitsPendingSendToTrash.Contains(sacrifice)));

        bool slotReady = false;
        bool cancelled = false;
        yield return CoEnsureBattleZoneDeploySlot(
            ownerType,
            deployingCard,
            () => slotReady = true,
            () => cancelled = true);
        if (cancelled || !slotReady)
        {
            yield break;
        }

        if (!TryPayHandDeployCost(
                ownerSide,
                deployingCard,
                0,
                profile.alternateLevel,
                profile.alternateCost))
        {
            Debug.LogWarning("[HandDeployAlternateCost] 代替コスト支払いに失敗しました。");
            yield break;
        }

        SendCardToField(deployingCard, ownerType, ownerRule);
        SyncResourceViewsFromRule(ownerSide);
    }

    private void ApplyReturnMountedPilotToHandEffect(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect = null)
    {
        CardController hostUnit;
        CardController pilot = ResolveReturnMountedPilotCandidate(sourceCard, effect, out hostUnit);
        if (pilot == null || pilot.Data == null)
        {
            Debug.LogWarning(
                $"[ReturnMountedPilotToHand] 対象パイロットなし source:{sourceCard?.Data?.cardName ?? "?"}");
            return;
        }

        bool fromDestroyedDetach = _onDestroyedPendingDetachedPilot == pilot;
        if (!fromDestroyedDetach && hostUnit != null && hostUnit.MountedPilot == pilot)
        {
            pilot = hostUnit.DetachMountedPilotWithoutDestroy();
            if (pilot == null)
            {
                return;
            }

            hostUnit.SetBattleStatOverlayVisible(true);
        }

        CardGameRule rule = ownerType == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        if (!TryReturnCardInstanceToHand(pilot, ownerType, rule))
        {
            Debug.LogWarning(
                $"[ReturnMountedPilotToHand] 手札戻し失敗 pilot:{pilot.Data.cardName}(id:{pilot.Data.id})");
            return;
        }

        if (fromDestroyedDetach)
        {
            _onDestroyedPendingDetachedPilot = null;
            MarkOnDestroyedCardReturnedToHand(pilot);
        }
        else
        {
            RefreshAllFieldOwnerTurnPassives();
        }

        Debug.Log(
            $"[ReturnMountedPilotToHand] {pilot.Data.cardName}(id:{pilot.Data.id}) → {ownerType} hand "
            + $"(from unit:{sourceCard?.Data?.cardName ?? "?"})");
    }

    /// <summary>
    /// GD04-099：選んだ相手ユニットにセットされているパイロットを、その持ち主の手札へ戻す。
    /// ユニット本体は場に残す。
    /// </summary>
    private void ApplyReturnSelectedEnemyPilotsToHand(List<CardController> hosts)
    {
        if (hosts == null)
        {
            return;
        }

        for (int i = 0; i < hosts.Count; i++)
        {
            CardController host = hosts[i];
            if (host == null || host.MountedPilot == null || host.MountedPilot.Data == null)
            {
                continue;
            }

            CardController pilot = host.DetachMountedPilotWithoutDestroy();
            if (pilot == null)
            {
                continue;
            }

            PlayerType pilotOwner = ResolveCardOwner(host.transform);
            CardGameRule rule = pilotOwner == PlayerType.Player ? cardGameRule : enemyCardGameRule;
            if (!TryReturnCardInstanceToHand(pilot, pilotOwner, rule))
            {
                host.TryAttachPilot(pilot);
                Debug.LogWarning(
                    $"[ReturnEnemyPilot] 手札戻し失敗 pilot:{pilot.Data.cardName} host:{host.Data?.cardName}");
                continue;
            }

            host.SetBattleStatOverlayVisible(true);
            QueueOnlineReturnPairedPilotToHand(host);
            Debug.Log(
                $"[ReturnEnemyPilot] {pilot.Data.cardName}(id:{pilot.Data.id}) → {pilotOwner} hand "
                + $"from {host.Data?.cardName}");
        }

        RefreshAllFieldOwnerTurnPassives();
    }

    /// <summary>
    /// 破壊時切り離し済み、または場の搭乗パイロットを返す。
    /// filterTargetUnitColor があるときはその色のパイロットのみ。
    /// </summary>
    private CardController ResolveReturnMountedPilotCandidate(
        CardController sourceCard,
        EffectData effect,
        out CardController hostUnit)
    {
        hostUnit = null;
        if (_onDestroyedPendingDetachedPilot != null
            && _onDestroyedPendingDetachedPilot.Data != null
            && PilotMatchesReturnMountedFilter(_onDestroyedPendingDetachedPilot, effect))
        {
            return _onDestroyedPendingDetachedPilot;
        }

        hostUnit = sourceCard;
        if (hostUnit != null && hostUnit.Data != null && hostUnit.Data.IsPilot())
        {
            hostUnit = hostUnit.MountedUnit;
        }

        if (hostUnit == null || hostUnit.Data == null || !hostUnit.Data.IsUnitLike())
        {
            return null;
        }

        CardController pilot = hostUnit.MountedPilot;
        if (!PilotMatchesReturnMountedFilter(pilot, effect))
        {
            return null;
        }

        return pilot;
    }

    private static bool PilotMatchesReturnMountedFilter(CardController pilot, EffectData effect)
    {
        if (pilot == null || pilot.Data == null || !pilot.Data.IsPilot())
        {
            return false;
        }

        if (effect != null
            && effect.filterTargetUnitColor
            && (int)pilot.Data.color != effect.filterTargetUnitColorValue)
        {
            return false;
        }

        return true;
    }

    private void MarkOnDestroyedCardReturnedToHand(CardController card)
    {
        if (card?.Data == null)
        {
            return;
        }

        _pendingOnDestroyedReturnedToHandCardId = card.Data.id;
    }
}
