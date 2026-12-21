using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>ベースカードの配備（シールドゾーン EX 枠）とシールド攻撃時のベース HP 処理。</summary>
public partial class BattleGameMain
{
    /// <summary>オンライン同期用。直近の配備ベース HP 変化（-1=なし、0=破壊、1+=現在HP）。</summary>
    private int _pendingDefenderDeployedBaseHpForOnlineSync = -1;

    /// <summary>
    /// true のとき効果ダメージ／突破の防御領域 Notify を抑止する。
    /// エフェクトバトル撃破時は UnitAttack にスナップショットを同梱するため二重送信を避ける。
    /// </summary>
    private bool _suppressOnlineDefenderAreaStateNotify;

    private void ClearPendingDefenderDeployedBaseHpForOnlineSync()
    {
        _pendingDefenderDeployedBaseHpForOnlineSync = -1;
    }

    private void MarkPendingDefenderDeployedBaseHpForOnlineSync(int hpAfter)
    {
        _pendingDefenderDeployedBaseHpForOnlineSync = Mathf.Max(0, hpAfter);
    }

    private int ConsumePendingDefenderDeployedBaseHpForOnlineSync()
    {
        int value = _pendingDefenderDeployedBaseHpForOnlineSync;
        _pendingDefenderDeployedBaseHpForOnlineSync = -1;
        return value;
    }

    private int ResolveOnlineSyncDeployedBaseHp(Gundam2024RuleScript.PlayerSide defenderSide)
    {
        CardController baseCard = GetDeployedBaseForRuleSide(defenderSide);
        if (baseCard != null && baseCard.Data != null)
        {
            return Mathf.Max(0, baseCard.CurrentHp);
        }

        return -1;
    }

    private void RegisterBaseProtectionCallbacks()
    {
        if (gundamRule == null)
        {
            return;
        }

        gundamRule.HasActiveDeployedBase = HasActiveDeployedBaseForRuleSide;
    }

    private CardGameRule GetCardRuleForRuleSide(Gundam2024RuleScript.PlayerSide side)
    {
        return side == Gundam2024RuleScript.PlayerSide.Player ? cardGameRule : enemyCardGameRule;
    }

    private bool IsLivingDeployedBaseCard(CardController baseCard)
    {
        if (baseCard == null
            || baseCard.Data == null
            || baseCard.Data.type != Type.Base
            || baseCard.CurrentHp <= 0)
        {
            return false;
        }

        if (!baseCard.gameObject.activeInHierarchy)
        {
            return false;
        }

        return !unitsPendingSendToTrash.Contains(baseCard);
    }

    private CardController GetDeployedBaseForRuleSide(Gundam2024RuleScript.PlayerSide side)
    {
        CardGameRule rule = GetCardRuleForRuleSide(side);
        if (rule == null)
        {
            return null;
        }

        if (IsLivingDeployedBaseCard(rule.DeployedBase))
        {
            return rule.DeployedBase;
        }

        if (rule.BaseSlotContent == null)
        {
            return null;
        }

        for (int i = 0; i < rule.BaseSlotContent.childCount; i++)
        {
            CardController occupant = rule.BaseSlotContent.GetChild(i).GetComponent<CardController>();
            if (IsLivingDeployedBaseCard(occupant))
            {
                return occupant;
            }
        }

        return null;
    }

    private bool HasActiveDeployedBaseForRuleSide(Gundam2024RuleScript.PlayerSide side)
    {
        CardController baseCard = GetDeployedBaseForRuleSide(side);
        return baseCard != null && baseCard.Data != null && baseCard.CurrentHp > 0;
    }

    /// <summary>シールドエリアの EX ベースが残っている。</summary>
    private bool HasOwnerExBasePoints(PlayerType ownerType)
    {
        if (gundamRule == null)
        {
            return false;
        }

        Gundam2024RuleScript.PlayerState state = ownerType == PlayerType.Player
            ? gundamRule.Player
            : gundamRule.Enemy;
        return state != null && state.exBase > 0;
    }

    /// <summary>
    /// 「味方のベースがある」発動条件用。配備ベースカードまたは EX ベース。
    /// 色指定（compareOp=Equal）は評価側で配備ベースカードに限定する。
    /// </summary>
    private bool HasOwnerBaseOrExForActivation(PlayerType ownerType)
    {
        return HasActiveDeployedBaseForRuleSide(ToRuleSide(ownerType))
            || HasOwnerExBasePoints(ownerType);
    }

    /// <summary>効果ダメージ後の配備ベース。HP表示を更新し、0ならベースとして破壊する。</summary>
    private bool FinishEffectDamageOnDeployedBaseIfNeeded(CardController target)
    {
        if (target == null || target.Data == null || target.Data.type != Type.Base || !IsCardInBaseSlot(target))
        {
            return false;
        }

        PlayerType owner = ResolveDeployedBaseOwner(target);
        Gundam2024RuleScript.PlayerSide side = ToRuleSide(owner);
        RefreshDeployedBaseHpOverlay(target);
        SyncBaseZoneHeaderDisplay(side);
        MarkPendingDefenderDeployedBaseHpForOnlineSync(target.CurrentHp);
        if (target.CurrentHp > 0)
        {
            return false;
        }

        CardGameRule ownerRule = owner == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        SendDeployedBaseToTrash(target, owner, ownerRule);
        QueueOnlineDestroyDeployedBase(owner);
        Debug.Log($"[EffectDamage] 配備ベースを効果ダメージで破壊 {target.Data.cardName} owner:{owner}");
        return true;
    }

    private bool IsCardInBaseSlot(CardController card)
    {
        if (card == null)
        {
            return false;
        }

        return (cardGameRule.BaseSlotContent != null && card.transform.IsChildOf(cardGameRule.BaseSlotContent))
            || (enemyCardGameRule.BaseSlotContent != null && card.transform.IsChildOf(enemyCardGameRule.BaseSlotContent));
    }

    private const string DeployedBaseHpOverlayName = "BaseHpOverlay";

    private void RefreshDeployedBaseHpOverlay(CardController baseCard)
    {
        if (baseCard == null || baseCard.Data == null)
        {
            return;
        }

        Transform existing = baseCard.transform.Find(DeployedBaseHpOverlayName);
        TextMeshProUGUI hpText;
        if (existing == null)
        {
            GameObject overlayRoot = new GameObject(DeployedBaseHpOverlayName, typeof(RectTransform), typeof(Image));
            overlayRoot.transform.SetParent(baseCard.transform, false);
            overlayRoot.transform.SetAsLastSibling();
            RectTransform overlayRt = overlayRoot.GetComponent<RectTransform>();
            overlayRt.anchorMin = new Vector2(0f, 1f);
            overlayRt.anchorMax = new Vector2(1f, 1f);
            overlayRt.pivot = new Vector2(0.5f, 1f);
            overlayRt.sizeDelta = new Vector2(0f, 20f);
            overlayRt.anchoredPosition = Vector2.zero;
            Image bg = overlayRoot.GetComponent<Image>();
            bg.color = new Color(0.1f, 0.1f, 0.15f, 0.85f);
            bg.raycastTarget = false;

            hpText = overlayRoot.CreateChildTextCustom("BaseHpText", UIAnchor.FullSize, 58, 20);
            hpText.fontSize = 14;
            hpText.fontStyle = FontStyles.Bold;
            hpText.color = Color.white;
            hpText.alignment = TextAlignmentOptions.Center;
            hpText.enableWordWrapping = false;
        }
        else
        {
            hpText = existing.GetComponentInChildren<TextMeshProUGUI>();
        }

        if (hpText != null)
        {
            hpText.text = $"HP {baseCard.CurrentHp}";
        }
    }

    private void SyncBaseZoneHeaderDisplay(Gundam2024RuleScript.PlayerSide side)
    {
        CardGameRule rule = GetCardRuleForRuleSide(side);
        if (rule == null)
        {
            return;
        }

        CardController baseCard = rule.DeployedBase;
        if (baseCard != null && baseCard.Data != null)
        {
            RefreshDeployedBaseHpOverlay(baseCard);
            return;
        }

        Gundam2024RuleScript.PlayerState state = side == Gundam2024RuleScript.PlayerSide.Player
            ? gundamRule.Player
            : gundamRule.Enemy;
        rule.SetExBaseDisplay(state.exBase);
    }

    /// <summary>手札からの配備用。CanPlayCard とリソース消費をまとめて行う（バースト配備は使わない）。</summary>
    private bool TryPayHandDeployCost(
        Gundam2024RuleScript.PlayerSide side,
        CardController card,
        int exToUse = 0,
        int? levelOverride = null,
        int? costOverride = null)
    {
        if (card == null || card.Data == null || gundamRule == null)
        {
            return false;
        }

        if (IsTestPlayBattle())
        {
            return true;
        }

        int requiredLevel = levelOverride ?? card.CurrentLevel;
        int cost = costOverride ?? card.CurrentCost;
        if (!gundamRule.CanPlayCard(side, requiredLevel, cost, exToUse))
        {
            Gundam2024RuleScript.PlayerState state = GetRuleState(side);
            Debug.Log(
                $"[DeployPay] Cannot play from hand card:{card.Data.cardName}(id:{card.Data.id}) "
                + $"lvReq:{requiredLevel} cost:{cost} exUse:{exToUse} side:{side} "
                + $"totalLv:{state.TotalLevel} resource:{state.resource} exRes:{state.exResource}");
            return false;
        }

        if (!gundamRule.TryConsumeResource(side, cost, exToUse, card.Data.id, requiredLevel))
        {
            return false;
        }

        AfterLocalResourceConsumed(side, exToUse, card.Data);
        return true;
    }

    /// <summary>
    /// トラッシュ等からの効果配備用。カードの Lv/Cost を最小 EX で支払う。
    /// </summary>
    private bool TryPayCardDataDeployCost(PlayerType ownerType, CardData data)
    {
        if (data == null || gundamRule == null)
        {
            return false;
        }

        if (IsTestPlayBattle())
        {
            return true;
        }

        Gundam2024RuleScript.PlayerSide side = ToRuleSide(ownerType);
        ResolveTrashDeployPrintedLevelAndCost(ownerType, data, out int requiredLevel, out int cost);
        if (!gundamRule.CanPlayCardWithAnyEx(side, requiredLevel, cost))
        {
            Gundam2024RuleScript.PlayerState state = GetRuleState(side);
            Debug.Log(
                $"[DeployPay] Cannot pay effect-deploy card:{data.cardName}(id:{data.id}) "
                + $"lvReq:{requiredLevel} cost:{cost} side:{side} "
                + $"totalLv:{state.TotalLevel} resource:{state.resource} exRes:{state.exResource}");
            return false;
        }

        Gundam2024RuleScript.PlayerState payState = GetRuleState(side);
        int maxEx = Mathf.Min(payState.exResource, cost);
        for (int ex = 0; ex <= maxEx; ex++)
        {
            if (!gundamRule.CanPlayCard(side, requiredLevel, cost, ex))
            {
                continue;
            }

            if (!gundamRule.TryConsumeResource(side, cost, ex, data.id, requiredLevel))
            {
                continue;
            }

            AfterLocalResourceConsumed(side, ex, data);
            return true;
        }

        return false;
    }

    /// <summary>効果による「コストを支払って配備」が可能か（EX 込み）。</summary>
    private bool CanAffordCardDataDeployCost(PlayerType ownerType, CardData data)
    {
        if (data == null || gundamRule == null)
        {
            return false;
        }

        if (IsTestPlayBattle())
        {
            return true;
        }

        ResolveTrashDeployPrintedLevelAndCost(ownerType, data, out int requiredLevel, out int cost);
        return gundamRule.CanPlayCardWithAnyEx(ToRuleSide(ownerType), requiredLevel, cost);
    }

    /// <summary>
    /// トラッシュからのコスト支払い配備用。印刷 Lv/Cost に
    /// <see cref="EffectType.ModifyTrashPrintedCostAndLevel"/> を適用する。
    /// </summary>
    private void ResolveTrashDeployPrintedLevelAndCost(
        PlayerType ownerType,
        CardData data,
        out int requiredLevel,
        out int cost)
    {
        requiredLevel = data != null ? data.level : 0;
        cost = data != null ? Mathf.Max(0, data.cost) : 0;
        if (data?.timedEffects == null || data.timedEffects.Count == 0)
        {
            return;
        }

        EffectActivationContext ctx = BuildActivationContext(ownerType, null);
        int costReduction = 0;
        int levelReduction = 0;
        for (int i = 0; i < data.timedEffects.Count; i++)
        {
            TimedEffectData timed = data.timedEffects[i];
            if (timed == null || !timed.HasResolvedEffects())
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, ctx))
            {
                continue;
            }

            IReadOnlyList<EffectData> effects = timed.GetResolvedEffects();
            for (int j = 0; j < effects.Count; j++)
            {
                EffectData effect = effects[j];
                if (effect == null || effect.type != EffectType.ModifyTrashPrintedCostAndLevel)
                {
                    continue;
                }

                int reduction = Mathf.Max(0, effect.value);
                if (effect.statTarget == EffectStatTarget.Cost)
                {
                    costReduction = Mathf.Max(costReduction, reduction);
                }
                else if (effect.statTarget == EffectStatTarget.Level)
                {
                    levelReduction = Mathf.Max(levelReduction, reduction);
                }
                else
                {
                    // 未指定 / Both / AP: レジェンド等の既存「印刷 Lv と Cost を同じ値だけ下げる」
                    costReduction = Mathf.Max(costReduction, reduction);
                    levelReduction = Mathf.Max(levelReduction, reduction);
                }
            }
        }

        if (levelReduction > 0)
        {
            requiredLevel = Mathf.Max(0, requiredLevel - levelReduction);
        }

        if (costReduction > 0)
        {
            cost = Mathf.Max(0, cost - costReduction);
        }
    }

    private void BeginDeployBaseFromHand(CardController cardController, PlayerType ownerType, CardGameRule ownerRule)
    {
        if (cardController == null || cardController.Data == null || cardController.Data.type != Type.Base)
        {
            return;
        }

        DeployBaseFromHand(cardController, ownerType, ownerRule);
    }

    private void DeployBaseFromHand(
        CardController cardController,
        PlayerType ownerType,
        CardGameRule ownerRule)
    {
        if (DeployCardToBaseZone(cardController, ownerType, ownerRule, triggerOnPlayed: true))
        {
            Debug.Log(
                $"[BaseDeploy] {cardController.Data.cardName}(id:{cardController.Data.id}) side:{ownerType} HP:{cardController.CurrentHp} (shields unchanged)");
        }
    }

    private bool HadActiveBaseLayerBeforeDeploy(PlayerType ownerType, CardGameRule ownerRule)
    {
        Gundam2024RuleScript.PlayerSide ruleSide = ToRuleSide(ownerType);
        Gundam2024RuleScript.PlayerState state = GetRuleState(ruleSide);
        if (state.exBase > 0)
        {
            return true;
        }

        CardController deployed = ownerRule != null ? ownerRule.DeployedBase : null;
        if (deployed != null && deployed.Data != null && deployed.CurrentHp > 0)
        {
            return true;
        }

        return ownerRule != null && ownerRule.HasOccupantInBaseSlot();
    }

    /// <summary>EX ベース（数値）とベース枠のカードを破壊してから新ベースを置く。</summary>
    private void DestroyExistingBaseLayerBeforeDeploy(
        PlayerType ownerType,
        CardGameRule ownerRule,
        CardController incomingCard)
    {
        if (ownerRule == null)
        {
            return;
        }

        Gundam2024RuleScript.PlayerSide ruleSide = ToRuleSide(ownerType);
        gundamRule.SetExBasePoints(ruleSide, 0);

        CardController registered = ownerRule.DeployedBase;
        if (registered != null && registered != incomingCard)
        {
            SendDeployedBaseToTrash(registered, ownerType, ownerRule);
        }

        if (ownerRule.BaseSlotContent == null)
        {
            return;
        }

        for (int i = ownerRule.BaseSlotContent.childCount - 1; i >= 0; i--)
        {
            CardController occupant = ownerRule.BaseSlotContent.GetChild(i).GetComponent<CardController>();
            if (occupant != null && occupant != incomingCard)
            {
                SendDeployedBaseToTrash(occupant, ownerType, ownerRule);
            }
        }
    }

    /// <summary>ベース配備前にシールドゾーン登録を外し、ゾーンからの昇格ならシールド枚数を1減らす。</summary>
    private void PrepareCardForBaseZoneDeploy(
        CardController cardController,
        PlayerType ownerType,
        CardGameRule ownerRule,
        Gundam2024RuleScript.PlayerSide ruleSide,
        ref bool wasInHand)
    {
        if (cardController == null || ownerRule == null)
        {
            return;
        }

        cardController.SetEligibleForShieldZoneDeploy(false);

        bool inShieldZone = ownerRule.ShieldCardsContent != null
            && cardController.transform.IsChildOf(ownerRule.ShieldCardsContent);
        bool wasTrackedInShieldZone = ownerRule.TryUnregisterShieldZoneCard(cardController);

        // シールド破壊バースト経由は DamageShield で既に枚数減算済み。再減算すると OnBaseDeployed の
        // AddShieldToHand が盾0扱いになり失敗する。
        if (burstDeployBasePreferSourceCard)
        {
            return;
        }

        if (!wasInHand && (wasTrackedInShieldZone || inShieldZone))
        {
            if (!gundamRule.TryReduceShieldCountForHandMove(ruleSide, 1))
            {
                Debug.LogWarning(
                    $"[BaseDeploy] Shield count could not be reduced when promoting {cardController.Data?.cardName} to base.");
            }
        }
    }

    /// <summary>ベースカードを EX ベース枠へ配備する共通処理。</summary>
    private bool DeployCardToBaseZone(
        CardController cardController,
        PlayerType ownerType,
        CardGameRule ownerRule,
        bool triggerOnPlayed)
    {
        if (cardController == null || cardController.Data == null || cardController.Data.type != Type.Base || ownerRule == null)
        {
            return false;
        }

        // 既に正式登録済みのときだけスキップ（枠の子になっているだけでは未配備扱い）
        if (ownerRule.DeployedBase == cardController && IsCardInBaseSlot(cardController))
        {
            if (IsResolvingBurstEffect)
            {
                MarkBurstCardRetained(cardController);
            }

            return true;
        }

        Gundam2024RuleScript.PlayerSide ruleSide = ToRuleSide(ownerType);
        bool replacingBaseLayer = HadActiveBaseLayerBeforeDeploy(ownerType, ownerRule);
        DestroyExistingBaseLayerBeforeDeploy(ownerType, ownerRule, cardController);

        bool wasInHand = ownerRule.HandScrollContent != null
            && cardController.transform.IsChildOf(ownerRule.HandScrollContent);
        PrepareCardForBaseZoneDeploy(cardController, ownerType, ownerRule, ruleSide, ref wasInHand);
        if (ownerType == PlayerType.Player && wasInHand)
        {
            RecordEnemyAiObservedPlayerCardPlay(cardController, "DeployBase");
        }

        RemoveCardFromHandLists(cardController, ownerType);
        cardController.RevealShieldFace();
        ownerRule.AttachDeployedBaseCard(cardController);
        cardController.ResetRuntimeStatsFromData();
        // Axis: 配備前に自分効果で自ユニットを破壊していれば、ここでアームしてメイン起動可能にする
        TryArmCardFromOwnEffectDestroyHistory(cardController, ownerType);
        RefreshDeployedBaseHpOverlay(cardController);

        if (triggerOnPlayed)
        {
            TriggerOnPlayedEffects(cardController, ownerType, () =>
            {
                RefreshAllHandsConditionalOnHandAuto();
                ContinueBaseDeployAfterOnPlayed(cardController, ownerType, ownerRule, replacingBaseLayer);
            });
            if (IsResolvingBurstEffect)
            {
                MarkBurstCardRetained(cardController);
            }

            return true;
        }

        ContinueBaseDeployAfterOnPlayed(cardController, ownerType, ownerRule, replacingBaseLayer);
        if (IsResolvingBurstEffect)
        {
            MarkBurstCardRetained(cardController);
        }

        return true;
    }

    private void ContinueBaseDeployAfterOnPlayed(
        CardController cardController,
        PlayerType ownerType,
        CardGameRule ownerRule,
        bool replacingBaseLayer)
    {
        Gundam2024RuleScript.PlayerSide ruleSide = ToRuleSide(ownerType);
        int shieldZoneBeforeDeployEffects = ownerRule.GetShieldZoneCardCount();
        TriggerBaseDeployedEffects(cardController, ownerType, replacingBaseLayer);

        // バースト配備→【配備時】シールド手札：OnBaseDeployed が何らかの理由で取れなかった場合のフォールバック
        if (burstDeployBasePreferSourceCard
            && shieldZoneBeforeDeployEffects > 0
            && ownerRule.GetShieldZoneCardCount() == shieldZoneBeforeDeployEffects)
        {
            Debug.LogWarning(
                $"[BaseDeploy] OnBaseDeployed AddShield が未適用のため再試行 "
                + $"(card:{cardController.Data.cardName} zone:{shieldZoneBeforeDeployEffects})");
            TryMoveShieldFromZoneToHand(ownerRule, ownerType, ruleSide);
        }

        SyncResourceViewsFromRule(ruleSide);
        SyncBaseZoneHeaderDisplay(ruleSide);

        if (replacingBaseLayer)
        {
            Debug.Log(
                $"[BaseDeploy] Replaced base layer with {cardController.Data.cardName}(id:{cardController.Data.id}) side:{ownerType}");
        }

        NotifyLocalDeployBaseSynced(cardController, ownerType);
        RefreshAllFieldOwnerTurnPassives();
        StartCoroutine(FlushPendingExResourceRemovedAndApReducedWatchesCoroutine());
    }

    private List<TrashExileCandidate> CollectTrashDeployBaseCandidates(CardGameRule trashRule, EffectData effect)
    {
        List<TrashExileCandidate> result = new List<TrashExileCandidate>();
        if (trashRule == null || effect == null)
        {
            return result;
        }

        IReadOnlyList<int> trashIds = trashRule.GetTrashCardIds();
        for (int i = 0; i < trashIds.Count; i++)
        {
            int cardId = trashIds[i];
            CardData data = DeckSettinObject.Instance.GetCardDataById(cardId);
            if (!effect.MatchesDeployBaseCandidateFilter(data))
            {
                continue;
            }

            result.Add(new TrashExileCandidate(i, cardId, data));
        }

        return result;
    }

    private bool TryDeployBaseFromTrashIndex(
        CardGameRule trashRule,
        PlayerType recipient,
        int trashIndex,
        CardData data,
        bool triggerOnPlayed)
    {
        if (trashRule == null)
        {
            return false;
        }

        int removedId = -1;
        WithZoneSyncSuppressed(() =>
        {
            if (!trashRule.TryRemoveCardFromTrashAt(trashIndex, out removedId))
            {
                removedId = -1;
            }
        });

        if (removedId < 0)
        {
            return false;
        }

        CardData resolved = data ?? DeckSettinObject.Instance.GetCardDataById(removedId);
        if (resolved == null || resolved.type != Type.Base)
        {
            trashRule.AddCardToTrash(removedId);
            return false;
        }

        CardGameRule deployRule = recipient == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        if (deployRule == null || CardImagePrefab == null)
        {
            trashRule.AddCardToTrash(removedId);
            return false;
        }

        // ベース枠の子として生成すると DeployCardToBaseZone が「既に枠内」と誤判定するため、親なしで生成する
        GameObject go = Instantiate(CardImagePrefab);
        CardController spawned = go.GetComponent<CardController>();
        if (spawned == null)
        {
            Destroy(go);
            trashRule.AddCardToTrash(removedId);
            return false;
        }

        spawned.SetUp(resolved, OnCardClicked);
        if (!DeployCardToBaseZone(spawned, recipient, deployRule, triggerOnPlayed))
        {
            Destroy(go);
            trashRule.AddCardToTrash(removedId);
            return false;
        }

        // 手札へ誤配置されていないことを保証する
        if (deployRule.HandScrollContent != null
            && spawned.transform.IsChildOf(deployRule.HandScrollContent))
        {
            Debug.LogWarning(
                $"[DeployBase] trash deploy landed in hand — re-attaching to base zone. card:{resolved.cardName}");
            RemoveCardFromHandLists(spawned, recipient);
            if (!DeployCardToBaseZone(spawned, recipient, deployRule, triggerOnPlayed: false))
            {
                trashRule.AddCardToTrash(removedId);
                Destroy(go);
                return false;
            }
        }

        Debug.Log(
            $"[DeployBase] from trash {resolved.cardName}(id:{resolved.id}) → {recipient} base zone "
            + $"(registered:{deployRule.DeployedBase == spawned})");
        return true;
    }

    private void ApplyDeployBaseFromTrashAuto(
        CardGameRule trashRule,
        PlayerType recipient,
        List<TrashExileCandidate> candidates,
        int pickCount,
        bool triggerOnPlayed)
    {
        List<TrashExileCandidate> ordered = new List<TrashExileCandidate>(candidates);
        ordered.Sort((a, b) => b.TrashIndex.CompareTo(a.TrashIndex));
        int deployed = 0;
        for (int i = 0; i < ordered.Count && deployed < pickCount; i++)
        {
            TrashExileCandidate candidate = ordered[i];
            if (TryDeployBaseFromTrashIndex(
                trashRule,
                recipient,
                candidate.TrashIndex,
                candidate.Data,
                triggerOnPlayed))
            {
                deployed++;
            }
        }
    }

    private void ApplyDeployBaseFromTrashEffect(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect,
        int magnitude,
        Action onComplete)
    {
        CardGameRule trashRule = ResolveTrashRuleForEffect(ownerType, effect);
        if (trashRule == null)
        {
            onComplete?.Invoke();
            return;
        }

        PlayerType recipient = ResolveEffectOwnerPlayerType(ownerType, effect.target);
        List<TrashExileCandidate> candidates = CollectTrashDeployBaseCandidates(trashRule, effect);
        if (candidates.Count == 0)
        {
            Debug.Log(
                $"[DeployBase] trash candidates empty (Neo Zeon Base etc.) by cardId:{sourceCard?.Data?.id ?? -1}");
            onComplete?.Invoke();
            return;
        }

        int pickCount = Mathf.Max(1, magnitude);
        pickCount = Mathf.Min(pickCount, candidates.Count);

        if (ownerType == PlayerType.Enemy)
        {
            BeginOnlineEffectSyncBatch(ownerType);
            ApplyDeployBaseFromTrashAuto(
                trashRule,
                recipient,
                candidates,
                pickCount,
                effect.deployUnitTriggerOnPlayed);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            onComplete?.Invoke();
            return;
        }

        if (candidates.Count == 1 && pickCount == 1)
        {
            BeginOnlineEffectSyncBatch(ownerType);
            TryDeployBaseFromTrashIndex(
                trashRule,
                recipient,
                candidates[0].TrashIndex,
                candidates[0].Data,
                effect.deployUnitTriggerOnPlayed);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            onComplete?.Invoke();
            return;
        }

        StartCoroutine(ShowDeployBaseFromTrashSelectionCoroutine(
            trashRule,
            ownerType,
            recipient,
            effect,
            candidates,
            pickCount,
            onComplete));
    }

    private IEnumerator ShowDeployBaseFromTrashSelectionCoroutine(
        CardGameRule trashRule,
        PlayerType ownerType,
        PlayerType recipient,
        EffectData effect,
        List<TrashExileCandidate> candidates,
        int pickCount,
        Action onComplete)
    {
        if (trashRule == null || candidates == null || candidates.Count == 0 || CardImagePrefab == null)
        {
            onComplete?.Invoke();
            yield break;
        }

        Canvas canvas = ResolveBattleCanvas();
        if (canvas == null)
        {
            onComplete?.Invoke();
            yield break;
        }

        int remaining = pickCount;
        HashSet<int> usedTrashIndices = new HashSet<int>();

        while (remaining > 0)
        {
            List<TrashExileCandidate> available = new List<TrashExileCandidate>();
            for (int i = 0; i < candidates.Count; i++)
            {
                TrashExileCandidate c = candidates[i];
                if (!usedTrashIndices.Contains(c.TrashIndex))
                {
                    available.Add(c);
                }
            }

            if (available.Count == 0)
            {
                break;
            }

            if (available.Count == 1)
            {
                TrashExileCandidate only = available[0];
                BeginOnlineEffectSyncBatch(ownerType);
                TryDeployBaseFromTrashIndex(
                    trashRule,
                    recipient,
                    only.TrashIndex,
                    only.Data,
                    effect != null && effect.deployUnitTriggerOnPlayed);
                FlushOnlineEffectSyncBatch();
                SyncAllResourceViewsFromRule();
                usedTrashIndices.Add(only.TrashIndex);
                remaining--;
                continue;
            }

            bool pickedThisRound = false;
            DestroyActiveOnActionPopupIfAny();
            GameObject root = new GameObject(
                "DeployBaseFromTrashSelect",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image));
            activeOnActionPopupRoot = root;
            isOnActionPopupOpen = true;
            root.transform.SetParent(canvas.transform, false);
            root.transform.SetAsLastSibling();
            root.SetFullSize();
            Image dim = root.GetComponent<Image>();
            dim.color = new Color(0f, 0f, 0f, 0.62f);
            dim.raycastTarget = true;

            TextMeshProUGUI title = root.CreateChildTextCustom("DeployBaseTrashTitle", UIAnchor.TopCenter, 760, 48);
            if (remaining > 1)
            {
                title.SetLocalizedText(
                    $"トラッシュからベースを配備 ({remaining}枚)",
                    $"Deploy Base from Trash ({remaining} left)");
            }
            else
            {
                title.SetLocalizedText("トラッシュからベースを配備", "Deploy Base from Trash");
            }

            title.fontSize = 26;
            title.fontStyle = FontStyles.Bold;
            title.color = Color.white;
            title.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -18f);

            GameObject scrollGo = root.CreateGridScrollView(560, 360, UIAnchor.TopCenter);
            RectTransform scrollRt = scrollGo.GetComponent<RectTransform>();
            scrollRt.anchoredPosition = new Vector2(0f, -72f);
            scrollGo.ConfigureGridCellFromViewportHeight(0.75f, 56f);
            ScrollRect sr = scrollGo.GetComponent<ScrollRect>();
            RectTransform content = sr != null ? sr.content : null;

            if (content != null)
            {
                for (int i = 0; i < available.Count; i++)
                {
                    TrashExileCandidate candidate = available[i];
                    CardData data = candidate.Data ?? DeckSettinObject.Instance.GetCardDataById(candidate.CardId);
                    if (data == null)
                    {
                        continue;
                    }

                    GameObject go = Instantiate(CardImagePrefab, content);
                    CardController display = go.GetComponent<CardController>();
                    if (display != null)
                    {
                        display.SetUp(data, _ => { });
                        go.transform.localScale = new Vector3(0.4f, 0.4f, 1f);
                    }

                    Button pickBtn = go.GetComponent<Button>();
                    if (pickBtn == null)
                    {
                        pickBtn = go.AddComponent<Button>();
                    }

                    int trashIndex = candidate.TrashIndex;
                    CardData pickData = data;
                    pickBtn.onClick.AddListener(() =>
                    {
                        if (pickedThisRound)
                        {
                            return;
                        }

                        pickedThisRound = true;
                        BeginOnlineEffectSyncBatch(ownerType);
                        TryDeployBaseFromTrashIndex(
                            trashRule,
                            recipient,
                            trashIndex,
                            pickData,
                            effect != null && effect.deployUnitTriggerOnPlayed);
                        FlushOnlineEffectSyncBatch();
                        SyncAllResourceViewsFromRule();
                        usedTrashIndices.Add(trashIndex);
                        remaining--;
                        DestroyActiveOnActionPopupIfAny();
                    });
                }
            }

            while (!pickedThisRound && isOnActionPopupOpen && root != null)
            {
                yield return null;
            }

            if (!pickedThisRound)
            {
                break;
            }
        }

        onComplete?.Invoke();
    }

    private void ApplyDeployBaseEffect(
        CardController sourceCard,
        PlayerType sourceOwner,
        EffectData effect,
        int magnitude,
        bool allowBurstSource = false,
        Action onComplete = null)
    {
        if (effect != null && effect.deployUnitSource == DeployUnitSource.Trash)
        {
            ApplyDeployBaseFromTrashEffect(sourceCard, sourceOwner, effect, magnitude, onComplete);
            return;
        }

        if (TryDeployBaseTokenImmediate(effect, sourceOwner, sourceCard, onComplete))
        {
            return;
        }

        // バースト配備は常に破壊されたカードのオーナー側へ（旧 JSON の target=EnemyAllUnits でも自陣）
        PlayerType recipient = allowBurstSource
            ? sourceOwner
            : ResolveEffectOwnerPlayerType(sourceOwner, effect != null ? effect.target : TargetType.SelfPlayer);
        CardGameRule rule = recipient == PlayerType.Player ? cardGameRule : enemyCardGameRule;

        int applied = 0;
        int want = Mathf.Max(1, magnitude);
        for (int i = 0; i < want; i++)
        {
            if (allowBurstSource
                && sourceCard != null
                && recipient == sourceOwner
                && applied == 0
                && DeployCardToBaseZone(sourceCard, recipient, rule, triggerOnPlayed: false))
            {
                Debug.Log(
                    $"[DeployBase] burst source {sourceCard.Data.cardName}(id:{sourceCard.Data.id}) → {recipient} base zone");
                applied++;
                continue;
            }

            if (applied == 0)
            {
                Debug.LogWarning($"[DeployBase] No deployable base for burst side:{recipient}");
            }

            break;
        }

        Debug.Log(
            $"[Effect] DeployBase x{applied}/{want} target:{(effect != null ? effect.target.ToString() : "?")} "
            + $"by cardId:{sourceCard?.Data?.id ?? -1}");
        onComplete?.Invoke();
    }

    /// <summary>deployCardId の Base トークンを新規生成してベース枠へ配備する（GD06-129 等）。</summary>
    private bool TryDeployBaseTokenImmediate(
        EffectData effect,
        PlayerType sourceOwner,
        CardController sourceCard,
        Action onComplete)
    {
        if (effect == null || effect.deployCardId <= 0)
        {
            return false;
        }

        if (effect.deployUnitSource != DeployUnitSource.Token
            && effect.deployUnitSource != DeployUnitSource.Hand)
        {
            return false;
        }

        CardData tokenData = DeckSettinObject.Instance != null
            ? DeckSettinObject.Instance.GetCardDataById(effect.deployCardId)
            : null;
        if (tokenData == null || tokenData.type != Type.Base)
        {
            return false;
        }

        PlayerType recipient = ResolveEffectOwnerPlayerType(
            sourceOwner,
            effect.target);
        CardGameRule deployRule = recipient == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        if (deployRule == null || CardImagePrefab == null)
        {
            onComplete?.Invoke();
            return true;
        }

        GameObject go = Instantiate(CardImagePrefab);
        CardController spawned = go.GetComponent<CardController>();
        if (spawned == null)
        {
            Destroy(go);
            onComplete?.Invoke();
            return true;
        }

        spawned.SetUp(tokenData, OnCardClicked);
        if (!DeployCardToBaseZone(spawned, recipient, deployRule, triggerOnPlayed: false))
        {
            Destroy(go);
            Debug.LogWarning(
                $"[DeployBase] token deploy failed id:{tokenData.id} recipient:{recipient}");
            onComplete?.Invoke();
            return true;
        }

        Debug.Log(
            $"[DeployBase] token {tokenData.cardName}(id:{tokenData.id}) → {recipient} "
            + $"by cardId:{sourceCard?.Data?.id ?? -1}");
        onComplete?.Invoke();
        return true;
    }

    private void RemoveCardFromHandLists(CardController cardController, PlayerType ownerType)
    {
        if (cardController == null || cardController.Data == null)
        {
            return;
        }

        if (ownerType == PlayerType.Player)
        {
            playerHandCards.Remove(cardController.Data);
            NotifyLocalPlayerHandDeckSnapshotAfterHandListChange();
        }
        else
        {
            enemyHandCards.Remove(cardController.Data);
        }
    }

    /// <summary>
    /// 両方の配備ベースと EX ベースに効果ダメージ（GD03-041 パトゥーリア）。
    /// シールドには波及しない。配備ベースと EX はそれぞれ別対象として同量を受ける。
    /// </summary>
    private bool TryApplyDamageAllDeployedBases(
        EffectData effect,
        CardController sourceCard,
        PlayerType ownerType)
    {
        if (effect == null || !effect.damageAllDeployedBases)
        {
            return false;
        }

        int amount = effect.value > 0 ? effect.value : 3;
        ApplyDamageToAllBasesOnSide(Gundam2024RuleScript.PlayerSide.Player, amount, sourceCard);
        ApplyDamageToAllBasesOnSide(Gundam2024RuleScript.PlayerSide.Enemy, amount, sourceCard);
        Debug.Log(
            $"[Effect] DamageAllDeployedBases amount:{amount} by cardId:{sourceCard?.Data?.id} owner:{ownerType}");
        return true;
    }

    private void ApplyDamageToAllBasesOnSide(
        Gundam2024RuleScript.PlayerSide targetSide,
        int amount,
        CardController sourceCard)
    {
        if (amount <= 0 || gundamRule == null)
        {
            return;
        }

        if (ShouldIgnoreShieldAreaDamageFromEnemyUnit(targetSide, sourceCard))
        {
            Debug.Log(
                $"[EffectDamage] Base/EX immune to unit damage (side:{targetSide}, source:"
                + $"{(sourceCard?.Data != null ? sourceCard.Data.cardName : "-")}).");
            return;
        }

        PlayerType owner = targetSide == Gundam2024RuleScript.PlayerSide.Player
            ? PlayerType.Player
            : PlayerType.Enemy;
        Gundam2024RuleScript.PlayerState targetState = targetSide == Gundam2024RuleScript.PlayerSide.Player
            ? gundamRule.Player
            : gundamRule.Enemy;
        int shieldBefore = targetState != null ? targetState.shield : 0;
        int exBefore = targetState != null ? targetState.exBase : 0;

        CardController defenderBase = GetDeployedBaseForRuleSide(targetSide);
        if (defenderBase != null && defenderBase.Data != null && defenderBase.CurrentHp > 0)
        {
            AssignBattleInstanceIdIfNeeded(defenderBase);
            if (TryApplyEffectDamageToDeployedBase(
                    targetSide,
                    amount,
                    out string logMessage,
                    out bool destroyed,
                    sourceCard))
            {
                if (!string.IsNullOrEmpty(logMessage))
                {
                    Debug.Log(logMessage);
                }

                if (destroyed)
                {
                    QueueOnlineDestroyDeployedBase(owner);
                }
                else
                {
                    CardController live = GetDeployedBaseForRuleSide(targetSide);
                    if (live != null)
                    {
                        QueueOnlineUnitDamage(live, sourceCard);
                        live.SetBattleStatOverlayVisible(true);
                        RefreshDeployedBaseHpOverlay(live);
                    }
                }
            }
        }

        if (ShouldIgnoreFriendlyBaseDamageFromLinkedRestedUnitLevelOrLess(
                null,
                sourceCard,
                targetSide))
        {
            Debug.Log(
                $"[EffectDamage] EX Base immune to unit damage (side:{targetSide}, source:"
                + $"{(sourceCard?.Data != null ? sourceCard.Data.cardName : "-")}).");
        }
        else
        {
            int exDamage = ResolveEffectDamageAmount(amount);
            if (targetState != null && targetState.exBase > 0 && exDamage > 0)
            {
                gundamRule.DamageExBaseOnly(targetSide, exDamage);
                RefreshConditionalBlockerAbilities();
                Debug.Log($"[EffectDamage] Dealt {exDamage} to EX Base (now {targetState.exBase}).");
                SyncResourceViewsFromRule(targetSide);
                SyncBaseZoneHeaderDisplay(targetSide);
            }
        }

        if (targetSide == Gundam2024RuleScript.PlayerSide.Enemy)
        {
            TryNotifyOnlineDefenderAreaStateAfterEffectDamage(targetSide, shieldBefore, exBefore);
        }
        else if (targetState != null && targetState.exBase != exBefore)
        {
            NotifyLocalDeployExBaseSynced(PlayerType.Player);
        }
    }

    /// <summary>
    /// GD04-049 等：相手の EX ベースを破壊対象にできるか。
    /// トークンの Lv／コストは 0 として、既存のステータス条件を適用する。
    /// </summary>
    private bool CanOfferEnemyExBaseAsUnitOrBaseDestroyTarget(PlayerType ownerType, EffectData effect)
    {
        if (effect == null
            || effect.type != EffectType.Destroy
            || !effect.AllowsEnemyUnitOrBaseAsBattleTarget()
            || gundamRule == null)
        {
            return false;
        }

        PlayerType enemy = ownerType == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
        if (!HasOwnerExBasePoints(enemy))
        {
            return false;
        }

        if (!effect.HasTargetUnitStatFilter())
        {
            return true;
        }

        Gundam2024RuleScript.PlayerState enemyState = enemy == PlayerType.Player
            ? gundamRule.Player
            : gundamRule.Enemy;
        EffectTargetUnitFilterStat statFilter = effect.GetTargetUnitFilterStat();
        int exStat = 0;
        if (statFilter == EffectTargetUnitFilterStat.HP)
        {
            exStat = enemyState != null ? enemyState.exBase : 0;
        }

        return EffectCompareHelper.Compare(
            exStat,
            effect.targetUnitStatCompareValue,
            effect.targetUnitStatCompareOp);
    }

    /// <summary>選んだ相手 EX ベースを破壊する。配備ベースが残っている場合は EX だけ消す。</summary>
    private void DestroyChosenEnemyExBase(PlayerType ownerType)
    {
        PlayerType enemy = ownerType == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
        if (!HasOwnerExBasePoints(enemy) || gundamRule == null)
        {
            return;
        }

        Gundam2024RuleScript.PlayerSide enemySide = ToRuleSide(enemy);
        Gundam2024RuleScript.PlayerState enemyState = enemy == PlayerType.Player
            ? gundamRule.Player
            : gundamRule.Enemy;
        int shieldBefore = enemyState != null ? enemyState.shield : 0;
        int exBefore = enemyState != null ? enemyState.exBase : 0;
        CardController deployed = GetDeployedBaseForRuleSide(enemySide);
        bool hasDeployed = deployed != null && deployed.Data != null && deployed.CurrentHp > 0;
        if (!hasDeployed)
        {
            BeginOnlineEffectSyncBatch(ownerType);
            WithZoneSyncSuppressed(() => DestroyDeployedBaseLayerForOwner(enemy));
            QueueOnlineDestroyDeployedBase(enemy);
            FlushOnlineEffectSyncBatch();
            if (enemy == PlayerType.Enemy)
            {
                NotifyLocalDestroyEnemyDeployedBaseSynced();
            }

            Debug.Log($"[Effect] Destroy enemy EX Base owner:{ownerType} target:{enemy}");
            return;
        }

        gundamRule.SetExBasePoints(enemySide, 0);
        CardGameRule enemyRule = GetCardRuleForRuleSide(enemySide);
        if (enemyRule != null)
        {
            enemyRule.SetExBaseDisplay(0);
        }

        SyncBaseZoneHeaderDisplay(enemySide);
        SyncResourceViewsFromRule(enemySide);
        RefreshAllFieldOwnerTurnPassives();
        if (enemySide == Gundam2024RuleScript.PlayerSide.Enemy)
        {
            TryNotifyOnlineDefenderAreaStateAfterEffectDamage(enemySide, shieldBefore, exBefore);
        }
        else
        {
            NotifyLocalDeployExBaseSynced(PlayerType.Player);
        }

        Debug.Log($"[Effect] Destroy enemy EX Base only owner:{ownerType} target:{enemy}");
    }

    /// <summary>相手プレイヤーの配備ベース／EX ベース層を破壊する（GD06-049 等）。</summary>
    private bool TryApplyDestroyEnemyDeployedBase(EffectData effect, PlayerType ownerType)
    {
        if (effect == null || effect.type != EffectType.DestroyEnemyDeployedBase)
        {
            return false;
        }

        PlayerType enemy = ownerType == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
        // 先に ZoneSync AddTrash すると相手は墓地だけ増え、配備枠が残る。ゴミ箱同期は相手側の破壊に任せる。
        WithZoneSyncSuppressed(() => DestroyDeployedBaseLayerForOwner(enemy));
        QueueOnlineDestroyDeployedBase(enemy);
        FlushOnlineEffectSyncBatch();
        NotifyLocalDestroyEnemyDeployedBaseSynced();
        Debug.Log($"[Effect] DestroyEnemyDeployedBase owner:{ownerType} target:{enemy}");
        return true;
    }

    /// <summary>相手クライアントの自分側ベース枠を破壊する PlayCard を送る。</summary>
    private void NotifyLocalDestroyEnemyDeployedBaseSynced()
    {
        if (_applyingRemoteBattleAction || !IsOnlineBattle())
        {
            return;
        }

        bool sent = SendOnlineBattleMessage(
            EosOnlineBattleMessage.CreatePlayCard(
                OnlineBattleActionPayload.CreateDestroyEnemyDeployedBase()));
        Debug.Log($"[OnlineBattle] DestroyEnemyDeployedBase PlayCard sent={sent}");
    }

    /// <summary>指定オーナーの配備ベースカードと EX ベース層を破壊する。</summary>
    private void DestroyDeployedBaseLayerForOwner(PlayerType ownerType)
    {
        Gundam2024RuleScript.PlayerSide side = ToRuleSide(ownerType);
        CardGameRule ownerRule = GetCardRuleForRuleSide(side);
        DestroyExistingBaseLayerBeforeDeploy(ownerType, ownerRule, incomingCard: null);
        HideBaseSlotOccupantsImmediately(ownerRule);
        if (ownerRule != null)
        {
            ownerRule.ClearDeployedBaseCard();
            ownerRule.SetExBaseDisplay(0);
        }

        SyncBaseZoneHeaderDisplay(side);
        SyncResourceViewsFromRule(side);
        RefreshAllFieldOwnerTurnPassives();
    }

    /// <summary>トラッシュ非同期完了前に、ベース枠の見た目だけ先に消す。</summary>
    private static void HideBaseSlotOccupantsImmediately(CardGameRule ownerRule)
    {
        if (ownerRule == null || ownerRule.BaseSlotContent == null)
        {
            return;
        }

        for (int i = ownerRule.BaseSlotContent.childCount - 1; i >= 0; i--)
        {
            Transform child = ownerRule.BaseSlotContent.GetChild(i);
            if (child != null)
            {
                child.gameObject.SetActive(false);
            }
        }
    }

    /// <summary>オンライン受信：送信側視点の破壊対象サイドをローカル視点へ反転してベース層を破壊する。</summary>
    private void ApplyRemoteDestroyDeployedBase(PlayerType senderDestroyedOwner)
    {
        PlayerType localSide = MirrorOnlineZoneOwner(senderDestroyedOwner);
        DestroyDeployedBaseLayerForOwner(localSide);
        Debug.Log(
            $"[EffectSync][ApplyDestroyDeployedBase] senderOwner:{senderDestroyedOwner} → localOwner:{localSide}");
    }

    private void SendDeployedBaseToTrash(
        CardController baseCard,
        PlayerType ownerType,
        CardGameRule ownerRule,
        bool resolveOnDestroyed = true)
    {
        if (baseCard == null)
        {
            return;
        }

        Gundam2024RuleScript.PlayerSide side = ToRuleSide(ownerType);
        // 配備ベース破壊後に EX が残っていると「ベースあり」扱いのままになるため、レイヤーごと消す。
        if (gundamRule != null)
        {
            gundamRule.SetExBasePoints(side, 0);
        }

        if (ownerRule != null)
        {
            ownerRule.ClearDeployedBaseCard();
            ownerRule.SetExBaseDisplay(0);
        }

        if (resolveOnDestroyed)
        {
            TryPrepareOnlineWaitForEnemyDeployedBaseOnDestroyed(baseCard, ownerType);
            SendCardToTrash(baseCard, ownerType);
        }
        else
        {
            FinishSendCardToTrash(baseCard, ownerType);
        }

        SyncBaseZoneHeaderDisplay(side);
        SyncResourceViewsFromRule(side);
        // 端白星等：トラッシュ完了を待たず《ブロッカー》を落とす。
        RefreshAllFieldOwnerTurnPassives();
    }

    private bool TryApplyEffectDamageToDeployedBase(
        Gundam2024RuleScript.PlayerSide targetSide,
        int baseMagnitude,
        out string logMessage,
        out bool destroyed,
        CardController sourceUnit = null)
    {
        logMessage = null;
        destroyed = false;
        if (baseMagnitude <= 0)
        {
            return false;
        }

        CardController defenderBase = GetDeployedBaseForRuleSide(targetSide);
        if (defenderBase == null || defenderBase.Data == null || defenderBase.CurrentHp <= 0)
        {
            return false;
        }

        // ST02-013 等：配備ベースも相手ユニット Lv 以下ダメージ無効
        if (ShouldIgnoreShieldAreaDamageFromEnemyUnit(targetSide, sourceUnit))
        {
            logMessage =
                $"[EffectDamage] Deployed Base immune to unit damage "
                + $"({sourceUnit?.Data?.cardName} vs {defenderBase.Data.cardName}).";
            return true;
        }

        if (ShouldIgnoreThisDeployedBaseDamageFromEnemyNonTokenUnitLevelOrLess(
                defenderBase,
                sourceUnit,
                targetSide,
                isBattleDamage: false))
        {
            logMessage =
                $"[EffectDamage] Deployed Base ignores non-token Lv-or-less unit damage "
                + $"({sourceUnit?.Data?.cardName} vs {defenderBase.Data.cardName}).";
            return true;
        }

        if (ShouldIgnoreFriendlyBaseDamageFromLinkedRestedUnitLevelOrLess(
                defenderBase,
                sourceUnit,
                targetSide))
        {
            logMessage =
                $"[EffectDamage] Deployed Base ignores Lv-or-less unit damage "
                + $"(linked rested source vs {defenderBase.Data.cardName}).";
            return true;
        }

        // 先頭の配備ベースが効果ダメージ無効なら、ここでダメージ全体を消費する（EX/シールドへ抜けない）。
        // 戦闘ダメージ（シールド攻撃）は TryApplyShieldAttackDamageToDeployedBase 側で別途受ける。
        if (DoesCardIgnoreEffectDamage(defenderBase))
        {
            logMessage =
                $"[EffectDamage] Ignored by Base {defenderBase.Data.cardName} (EffectDamageImmunity) — no damage to EX/shield.";
            return true;
        }

        int amount = ResolveEffectDamageAmount(baseMagnitude, defenderBase);
        if (amount <= 0)
        {
            return false;
        }

        int hpBefore = defenderBase.CurrentHp;
        defenderBase.ApplyDamage(amount);
        MarkPendingDefenderDeployedBaseHpForOnlineSync(defenderBase.CurrentHp);
        PlayerType defenderOwner = targetSide == Gundam2024RuleScript.PlayerSide.Player
            ? PlayerType.Player
            : PlayerType.Enemy;
        CardGameRule defenderRule = GetCardRuleForRuleSide(targetSide);

        logMessage =
            $"[EffectDamage] Dealt {amount} to Base {defenderBase.Data.cardName} HP:{hpBefore}→{defenderBase.CurrentHp}";

        SyncBaseZoneHeaderDisplay(targetSide);

        if (defenderBase.CurrentHp <= 0)
        {
            MarkPendingDefenderDeployedBaseHpForOnlineSync(0);
            SendDeployedBaseToTrash(defenderBase, defenderOwner, defenderRule);
            SyncResourceViewsFromRule(targetSide);
            logMessage += " (destroyed)";
            destroyed = true;
        }

        return true;
    }

    /// <summary>
    /// 配備ベース、次いでEXベースにだけ効果ダメージを与える。シールドには波及させない。
    /// </summary>
    private bool ApplyEffectDamageToBaseAreaOnly(
        Gundam2024RuleScript.PlayerSide targetSide,
        int baseMagnitude,
        CardController sourceUnit = null)
    {
        if (baseMagnitude <= 0 || gundamRule == null)
        {
            return false;
        }

        // ST02-013 等：シールドエリア（配備ベース／EXベース）も Lv 以下ユニットダメージ無効
        if (ShouldIgnoreShieldAreaDamageFromEnemyUnit(targetSide, sourceUnit))
        {
            Debug.Log(
                $"[EffectDamage] Base/EX immune to unit damage (side:{targetSide}, source:"
                + $"{(sourceUnit?.Data != null ? sourceUnit.Data.cardName : "-")}).");
            return true;
        }

        baseMagnitude = ApplyShieldAreaEnemyEffectDamageReductionIfNeeded(
            targetSide,
            baseMagnitude,
            sourceUnit);
        if (baseMagnitude <= 0)
        {
            Debug.Log(
                $"[EffectDamage] Base-only damage fully reduced (side:{targetSide}, source:"
                + $"{(sourceUnit?.Data != null ? sourceUnit.Data.cardName : "-")}).");
            return true;
        }

        Gundam2024RuleScript.PlayerState target = targetSide == Gundam2024RuleScript.PlayerSide.Player
            ? gundamRule.Player
            : gundamRule.Enemy;
        int shieldBefore = target != null ? target.shield : 0;
        int exBaseBefore = target != null ? target.exBase : 0;

        if (TryApplyEffectDamageToDeployedBase(
                targetSide, baseMagnitude, out string baseLog, out _, sourceUnit))
        {
            Debug.Log(baseLog);
            SyncResourceViewsFromRule(targetSide);
            TryNotifyOnlineDefenderAreaStateAfterEffectDamage(targetSide, shieldBefore, exBaseBefore);
            return true;
        }

        // 配備ベース無し → EX。無効化を再確認（先頭チェックの取りこぼし防止）
        if (ShouldIgnoreShieldAreaDamageFromEnemyUnit(targetSide, sourceUnit)
            || ShouldIgnoreFriendlyBaseDamageFromLinkedRestedUnitLevelOrLess(
                null,
                sourceUnit,
                targetSide))
        {
            Debug.Log(
                $"[EffectDamage] EX Base immune to unit damage (side:{targetSide}, source:"
                + $"{(sourceUnit?.Data != null ? sourceUnit.Data.cardName : "-")}).");
            return true;
        }

        int exDamage = ResolveEffectDamageAmount(baseMagnitude);
        if (target == null || target.exBase <= 0 || exDamage <= 0)
        {
            return false;
        }

        gundamRule.DamageExBaseOnly(targetSide, exDamage);
        RefreshConditionalBlockerAbilities();
        Debug.Log($"[EffectDamage] Dealt {exDamage} to EX Base (now {target.exBase}).");
        SyncResourceViewsFromRule(targetSide);
        SyncBaseZoneHeaderDisplay(targetSide);
        TryNotifyOnlineDefenderAreaStateAfterEffectDamage(targetSide, shieldBefore, exBaseBefore);
        return true;
    }

    /// <summary>
    /// ランタイム付与、またはカード定義（自身への EffectDamageImmunity Buff）による効果ダメージ無効。
    /// </summary>
    private static bool DoesCardIgnoreEffectDamage(CardController card)
    {
        if (card == null)
        {
            return false;
        }

        if (card.HasEffectDamageImmunity)
        {
            return true;
        }

        return CardDataDeclaresSelfEffectDamageImmunity(card.Data);
    }

    /// <summary>
    /// Argama 等：OnBaseDeployed の自身 EffectDamageImmunity をカード定義から判定する。
    /// オンラインミラー配備で Buff 未付与でも同じ挙動にする。
    /// </summary>
    private static bool CardDataDeclaresSelfEffectDamageImmunity(CardData data)
    {
        if (data?.timedEffects == null)
        {
            return false;
        }

        for (int i = 0; i < data.timedEffects.Count; i++)
        {
            TimedEffectData timed = data.timedEffects[i];
            if (timed == null || !timed.HasResolvedEffects())
            {
                continue;
            }

            IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
            for (int j = 0; j < resolved.Count; j++)
            {
                EffectData effect = resolved[j];
                if (effect == null)
                {
                    continue;
                }

                if (effect.type == EffectType.Buff
                    && effect.statTarget == EffectStatTarget.EffectDamageImmunity
                    && effect.target == TargetType.Self)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// このユニットが相手プレイヤー領域とバトル中なら、シールド攻撃中のシールド破壊抑止を一時解除する。
    /// GD02-011 等「バトルしている相手のベース／シールドへ効果ダメージ」。
    /// </summary>
    private bool ShouldAllowEffectDamageToBattlingPlayerArea(CardController sourceUnit)
    {
        CardController host = ResolveEffectSourceBattleHost(sourceUnit);
        if (host == null)
        {
            host = sourceUnit;
        }

        return IsSourceAttackingEnemyPlayer(host) && ResolveBattlingEnemyUnitFor(host) == null;
    }

    private void ApplyEffectDamageToPlayerAreaAllowBattlingShield(
        Gundam2024RuleScript.PlayerSide targetSide,
        int baseMagnitude,
        CardController sourceUnit = null)
    {
        bool prevAllow = _allowOnAttackEffectShieldAreaDamage;
        if (ShouldAllowEffectDamageToBattlingPlayerArea(sourceUnit))
        {
            _allowOnAttackEffectShieldAreaDamage = true;
        }

        try
        {
            ApplyEffectDamageToPlayerArea(targetSide, baseMagnitude, sourceUnit);
        }
        finally
        {
            _allowOnAttackEffectShieldAreaDamage = prevAllow;
        }
    }

    /// <summary>
    /// 効果ダメージによるプレイヤー領域へのダメージ。
    /// 配備ベース → EXベース（いずれも value 分）→ シールド1枚のみの順。戦闘交換ダメージとは別経路。
    /// 先頭の配備ベースが効果ダメージ無効ならダメージをそこで消費し、後ろへは抜けない。
    /// baseMagnitude は生の効果量。配備ベースは自身の修飾のみ適用、EX/シールドは修飾なし。
    /// sourceUnit があるとき、シールドエリアのカード破壊で OnOpponentShieldAreaCardDestroyed を発火する。
    /// </summary>
    private void ApplyEffectDamageToPlayerArea(
        Gundam2024RuleScript.PlayerSide targetSide,
        int baseMagnitude,
        CardController sourceUnit = null)
    {
        if (baseMagnitude <= 0 || gundamRule == null)
        {
            return;
        }

        if (ShouldIgnoreShieldAreaDamageFromEnemyUnit(targetSide, sourceUnit))
        {
            Debug.Log(
                $"[EffectDamage] Shield-area immune to unit damage (side:{targetSide}, source:"
                + $"{(sourceUnit?.Data != null ? sourceUnit.Data.cardName : "-")}"
                + $" Lv:{(ResolveUnitSourceForShieldAreaDamage(sourceUnit)?.CurrentLevel ?? -1)}).");
            return;
        }

        baseMagnitude = ApplyShieldAreaEnemyEffectDamageReductionIfNeeded(targetSide, baseMagnitude, sourceUnit);
        if (baseMagnitude <= 0)
        {
            Debug.Log(
                $"[EffectDamage] Shield-area damage fully reduced (side:{targetSide}, source:"
                + $"{(sourceUnit?.Data != null ? sourceUnit.Data.cardName : "-")}).");
            return;
        }

        Gundam2024RuleScript.PlayerState target = targetSide == Gundam2024RuleScript.PlayerSide.Player
            ? gundamRule.Player
            : gundamRule.Enemy;
        int shieldBefore = target != null ? target.shield : 0;
        int exBaseBefore = target != null ? target.exBase : 0;
        bool destroyedShieldAreaCard = false;

        if (TryApplyEffectDamageToDeployedBase(
                targetSide, baseMagnitude, out string baseLog, out bool baseDestroyed, sourceUnit))
        {
            Debug.Log(baseLog);
            destroyedShieldAreaCard = baseDestroyed;
            SyncResourceViewsFromRule(targetSide);
            TryNotifyOnlineDefenderAreaStateAfterEffectDamage(targetSide, shieldBefore, exBaseBefore);
            TryNotifyOpponentShieldAreaCardDestroyedFromEffectDamage(sourceUnit, destroyedShieldAreaCard);
            return;
        }

        // 配備ベース無し → EX／シールド。ST02-013 はシールドも含む。デュオはベース（EX）のみ。
        if (ShouldIgnoreShieldAreaDamageFromEnemyUnit(targetSide, sourceUnit))
        {
            Debug.Log(
                $"[EffectDamage] EX/Shield immune to unit damage (side:{targetSide}, source:"
                + $"{(sourceUnit?.Data != null ? sourceUnit.Data.cardName : "-")}).");
            return;
        }

        int exDamage = ResolveEffectDamageAmount(baseMagnitude);
        if (target != null && target.exBase > 0 && exDamage > 0)
        {
            if (ShouldIgnoreFriendlyBaseDamageFromLinkedRestedUnitLevelOrLess(
                    null,
                    sourceUnit,
                    targetSide))
            {
                Debug.Log(
                    $"[EffectDamage] EX Base ignores Lv-or-less unit damage "
                    + $"(linked rested Duo vs {(sourceUnit?.Data != null ? sourceUnit.Data.cardName : "-")}).");
                return;
            }

            gundamRule.DamageExBaseOnly(targetSide, exDamage);
            RefreshConditionalBlockerAbilities();
            Debug.Log($"[EffectDamage] Dealt {exDamage} to EX Base (now {target.exBase}).");
            destroyedShieldAreaCard = exBaseBefore > 0 && target.exBase <= 0;
            SyncResourceViewsFromRule(targetSide);
            SyncBaseZoneHeaderDisplay(targetSide);
            TryNotifyOnlineDefenderAreaStateAfterEffectDamage(targetSide, shieldBefore, exBaseBefore);
            TryNotifyOpponentShieldAreaCardDestroyedFromEffectDamage(sourceUnit, destroyedShieldAreaCard);
            return;
        }

        // シールド攻撃の打撃／OnAction 中の溢れ防止。OnAttack 効果ダメージ（Master Gundam 等）は除外。
        if (blockShieldFlowDuringShieldAttack
            && targetSide == blockedShieldFlowSide
            && !_allowOnAttackEffectShieldAreaDamage
            && _pendingOnAttackPreCombatResolvedAttacker == null)
        {
            Debug.Log(
                $"[EffectDamage] Shield-attack flow — skipped shield break (side:{targetSide}, amount:{baseMagnitude}).");
            return;
        }

        if (target != null && target.shield > 0)
        {
            gundamRule.DamageShield(targetSide, 1, simultaneousReveal: false);
            Debug.Log($"[EffectDamage] Broke 1 shield (effect value:{baseMagnitude} does not multiply shield breaks).");
            destroyedShieldAreaCard = true;
            SyncResourceViewsFromRule(targetSide);
            TryNotifyOnlineDefenderAreaStateAfterEffectDamage(targetSide, shieldBefore, exBaseBefore);
            TryNotifyOpponentShieldAreaCardDestroyedFromEffectDamage(sourceUnit, destroyedShieldAreaCard);
        }
    }

    private void TryNotifyOpponentShieldAreaCardDestroyedFromEffectDamage(
        CardController sourceUnit,
        bool destroyedShieldAreaCard)
    {
        if (ShouldSkipAutomaticEffectsInTestPlay())
        {
            return;
        }

        if (!destroyedShieldAreaCard || sourceUnit == null || sourceUnit.Data == null || !sourceUnit.Data.IsUnitLike())
        {
            return;
        }

        PlayerType ownerType = ResolveCardOwner(sourceUnit.transform);
        StartCoroutine(WaitOnOpponentShieldAreaCardDestroyedCoroutine(
            sourceUnit,
            ownerType,
            destroyedByBattleDamage: false));
    }

    private static CardController ResolveUnitSourceForShieldAreaDamage(CardController sourceCard)
    {
        if (sourceCard == null || sourceCard.Data == null)
        {
            return null;
        }

        if (sourceCard.Data.IsUnitLike())
        {
            return sourceCard;
        }

        if (sourceCard.MountedUnit != null && sourceCard.MountedUnit.Data != null
            && sourceCard.MountedUnit.Data.IsUnitLike())
        {
            return sourceCard.MountedUnit;
        }

        return null;
    }

    private void TryNotifyOnlineDefenderAreaStateAfterEffectDamage(
        Gundam2024RuleScript.PlayerSide targetSide,
        int shieldBefore,
        int exBaseBefore)
    {
        if (_suppressOnlineDefenderAreaStateNotify)
        {
            return;
        }

        if (!IsOnlineBattle()
            || currentPlayerType != PlayerType.Player
            || _applyingRemoteBattleAction
            || targetSide != Gundam2024RuleScript.PlayerSide.Enemy)
        {
            return;
        }

        Gundam2024RuleScript.PlayerState defender = gundamRule.Enemy;
        if (defender.shield == shieldBefore
            && defender.exBase == exBaseBefore
            && _pendingDefenderDeployedBaseHpForOnlineSync < 0)
        {
            return;
        }

        NotifyLocalDefenderAreaStateSync();
    }

    private bool TryApplyShieldAttackDamageToDeployedBase(
        CardController attacker,
        Gundam2024RuleScript.PlayerSide targetSide,
        int strikeAp,
        out string logMessage,
        out bool destroyedDeployedBase,
        PlayerType? attackerOwnerHint = null)
    {
        logMessage = null;
        destroyedDeployedBase = false;
        CardController defenderBase = GetDeployedBaseForRuleSide(targetSide);
        if (defenderBase == null || defenderBase.Data == null || defenderBase.CurrentHp <= 0)
        {
            return false;
        }

        // ST02-013 等：シールドエリアの配備ベースも相手ユニット Lv 以下ダメージを受けない
        if (ShouldIgnoreShieldAreaDamageFromEnemyUnit(targetSide, attacker, attackerOwnerHint))
        {
            logMessage =
                $"[Attack] Deployed Base immune to unit damage "
                + $"({attacker?.Data?.cardName} vs {defenderBase.Data.cardName}).";
            return true;
        }

        if (ShouldIgnoreThisDeployedBaseDamageFromEnemyNonTokenUnitLevelOrLess(
                defenderBase,
                attacker,
                targetSide,
                attackerOwnerHint,
                isBattleDamage: true))
        {
            logMessage =
                $"[Attack] Deployed Base ignores non-token Lv-or-less unit damage "
                + $"({attacker?.Data?.cardName} vs {defenderBase.Data.cardName}).";
            return true;
        }

        if (ShouldIgnoreFriendlyBaseDamageFromLinkedRestedUnitLevelOrLess(
                defenderBase,
                attacker,
                targetSide,
                attackerOwnerHint))
        {
            logMessage =
                $"[Attack] Deployed Base ignores Lv-or-less unit damage "
                + $"(linked rested source vs {defenderBase.Data.cardName}).";
            return true;
        }

        int power = Mathf.Max(0, strikeAp);
        if (power <= 0)
        {
            return false;
        }

        int hpBefore = defenderBase.CurrentHp;
        defenderBase.ApplyDamage(power);
        NotifyThisBaseReceivedBattleDamageIfNeeded(defenderBase, hpBefore, attacker);
        MarkPendingDefenderDeployedBaseHpForOnlineSync(defenderBase.CurrentHp);
        PlayerType defenderOwner = targetSide == Gundam2024RuleScript.PlayerSide.Player
            ? PlayerType.Player
            : PlayerType.Enemy;
        CardGameRule defenderRule = GetCardRuleForRuleSide(targetSide);

        logMessage =
            $"[Attack] Shield attack dealt {power} to Base {defenderBase.Data.cardName} HP:{hpBefore}→{defenderBase.CurrentHp}";

        SyncBaseZoneHeaderDisplay(targetSide);

        if (defenderBase.CurrentHp <= 0)
        {
            MarkPendingDefenderDeployedBaseHpForOnlineSync(0);
            destroyedDeployedBase = true;
            logMessage += " (destroyed)";
            if (_argamaAfterDamageStep.HasValue)
            {
                ArgamaAfterDamageStep queued = _argamaAfterDamageStep.Value;
                queued.DestroyAfterPick = true;
                _argamaAfterDamageStep = queued;
                RefreshConditionalBlockerAbilities();
            }
            else
            {
                SendDeployedBaseToTrash(defenderBase, defenderOwner, defenderRule);
                SyncResourceViewsFromRule(targetSide);
            }
        }

        return true;
    }

    /// <summary>
    /// 【配備時】相手のベース1つに効果ダメージ（GD04-043）。配備ベースと EXベースの両方を選べる。
    /// </summary>
    private static bool IsDamageEnemyBaseSelectEffect(EffectData effect)
    {
        return effect != null
            && effect.type == EffectType.Damage
            && effect.target == TargetType.EnemyUnit
            && effect.filterByTargetCardType
            && effect.targetCardType == Type.Base;
    }

    /// <summary>
    /// 相手の配備ベース／EXベースへ効果ダメージを選んで与える。
    /// 候補が無ければ false（通常の対象不足処理へ）。
    /// </summary>
    private bool TryBeginSelectEnemyBaseOrExDamage(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect,
        Action onDone,
        Action skipAction)
    {
        if (!IsDamageEnemyBaseSelectEffect(effect) || gundamRule == null)
        {
            return false;
        }

        PlayerType enemy = ownerType == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
        Gundam2024RuleScript.PlayerSide enemySide = ToRuleSide(enemy);
        CardController deployed = GetDeployedBaseForRuleSide(enemySide);
        bool hasDeployed = deployed != null && deployed.Data != null && deployed.CurrentHp > 0;
        Gundam2024RuleScript.PlayerState enemyState = enemy == PlayerType.Player
            ? gundamRule.Player
            : gundamRule.Enemy;
        bool hasEx = enemyState != null && enemyState.exBase > 0;
        if (!hasDeployed && !hasEx)
        {
            return false;
        }

        int amount = effect.value > 0 ? effect.value : 1;
        if (!RequiresInteractiveManualUnitSelectionUi(ownerType))
        {
            if (hasEx && (!hasDeployed || enemyState.exBase <= amount))
            {
                ApplyChosenEnemyExBaseEffectDamage(sourceCard, enemySide, amount);
            }
            else
            {
                ApplyChosenEnemyDeployedBaseEffectDamage(sourceCard, enemySide, amount, deployed);
            }

            onDone?.Invoke();
            return true;
        }

        if (hasDeployed && !hasEx)
        {
            ApplyChosenEnemyDeployedBaseEffectDamage(sourceCard, enemySide, amount, deployed);
            onDone?.Invoke();
            return true;
        }

        if (hasEx && !hasDeployed)
        {
            ApplyChosenEnemyExBaseEffectDamage(sourceCard, enemySide, amount);
            onDone?.Invoke();
            return true;
        }

        _ = skipAction;
        OpenEnemyBaseOrExDamageChoiceUi(
            sourceCard,
            ownerType,
            enemySide,
            amount,
            deployed,
            enemyState.exBase,
            onDone);
        return true;
    }

    private void ApplyChosenEnemyDeployedBaseEffectDamage(
        CardController sourceCard,
        Gundam2024RuleScript.PlayerSide targetSide,
        int amount,
        CardController deployed)
    {
        if (amount <= 0 || deployed == null)
        {
            return;
        }

        PlayerType owner = targetSide == Gundam2024RuleScript.PlayerSide.Player
            ? PlayerType.Player
            : PlayerType.Enemy;
        Gundam2024RuleScript.PlayerState targetState = targetSide == Gundam2024RuleScript.PlayerSide.Player
            ? gundamRule.Player
            : gundamRule.Enemy;
        int shieldBefore = targetState != null ? targetState.shield : 0;
        int exBefore = targetState != null ? targetState.exBase : 0;

        BeginOnlineEffectSyncBatch(ResolveCardOwner(sourceCard != null ? sourceCard.transform : null));
        if (TryApplyEffectDamageToDeployedBase(
                targetSide,
                amount,
                out string logMessage,
                out bool destroyed,
                sourceCard))
        {
            if (!string.IsNullOrEmpty(logMessage))
            {
                Debug.Log(logMessage);
            }

            if (destroyed)
            {
                QueueOnlineDestroyDeployedBase(owner);
            }
            else
            {
                CardController live = GetDeployedBaseForRuleSide(targetSide);
                if (live != null)
                {
                    QueueOnlineUnitDamage(live, sourceCard);
                    live.SetBattleStatOverlayVisible(true);
                    RefreshDeployedBaseHpOverlay(live);
                }
            }
        }

        FlushOnlineEffectSyncBatch();
        SyncAllResourceViewsFromRule();
        TryNotifyOnlineDefenderAreaStateAfterEffectDamage(targetSide, shieldBefore, exBefore);
    }

    private void ApplyChosenEnemyExBaseEffectDamage(
        CardController sourceCard,
        Gundam2024RuleScript.PlayerSide targetSide,
        int amount)
    {
        if (amount <= 0 || gundamRule == null)
        {
            return;
        }

        Gundam2024RuleScript.PlayerState target = targetSide == Gundam2024RuleScript.PlayerSide.Player
            ? gundamRule.Player
            : gundamRule.Enemy;
        int shieldBefore = target != null ? target.shield : 0;
        int exBefore = target != null ? target.exBase : 0;

        if (ShouldIgnoreShieldAreaDamageFromEnemyUnit(targetSide, sourceCard)
            || ShouldIgnoreFriendlyBaseDamageFromLinkedRestedUnitLevelOrLess(
                null,
                sourceCard,
                targetSide))
        {
            Debug.Log(
                $"[EffectDamage] EX Base immune to unit damage (side:{targetSide}, source:"
                + $"{(sourceCard?.Data != null ? sourceCard.Data.cardName : "-")}).");
            return;
        }

        int exDamage = ResolveEffectDamageAmount(amount);
        if (target == null || target.exBase <= 0 || exDamage <= 0)
        {
            return;
        }

        BeginOnlineEffectSyncBatch(ResolveCardOwner(sourceCard != null ? sourceCard.transform : null));
        gundamRule.DamageExBaseOnly(targetSide, exDamage);
        RefreshConditionalBlockerAbilities();
        Debug.Log($"[EffectDamage] Dealt {exDamage} to EX Base (now {target.exBase}).");
        SyncResourceViewsFromRule(targetSide);
        SyncBaseZoneHeaderDisplay(targetSide);
        if (targetSide == Gundam2024RuleScript.PlayerSide.Player)
        {
            NotifyLocalDeployExBaseSynced(PlayerType.Player);
        }

        FlushOnlineEffectSyncBatch();
        SyncAllResourceViewsFromRule();
        if (targetSide == Gundam2024RuleScript.PlayerSide.Enemy)
        {
            TryNotifyOnlineDefenderAreaStateAfterEffectDamage(targetSide, shieldBefore, exBefore);
        }
        else if (target != null && target.exBase != exBefore)
        {
            NotifyLocalDeployExBaseSynced(PlayerType.Player);
        }
    }

    private void OpenEnemyBaseOrExDamageChoiceUi(
        CardController sourceCard,
        PlayerType ownerType,
        Gundam2024RuleScript.PlayerSide enemySide,
        int amount,
        CardController deployed,
        int exHp,
        Action onDone)
    {
        DestroyActiveOnActionPopupIfAny();
        Canvas canvas = ResolveBattleCanvas();
        if (canvas == null)
        {
            ApplyChosenEnemyDeployedBaseEffectDamage(sourceCard, enemySide, amount, deployed);
            onDone?.Invoke();
            return;
        }

        GameObject root = new GameObject(
            "EnemyBaseOrExDamageChoice",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        activeOnActionPopupRoot = root;
        isOnActionPopupOpen = true;
        root.transform.SetParent(canvas.transform, false);
        root.transform.SetAsLastSibling();
        root.SetFullSize();
        Canvas overlayCanvas = root.GetComponent<Canvas>();
        if (overlayCanvas == null)
        {
            overlayCanvas = root.AddComponent<Canvas>();
        }

        overlayCanvas.overrideSorting = true;
        overlayCanvas.sortingOrder = 520;
        if (root.GetComponent<GraphicRaycaster>() == null)
        {
            root.AddComponent<GraphicRaycaster>();
        }

        Image dim = root.GetComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.62f);
        dim.raycastTarget = true;

        TextMeshProUGUI title = root.CreateChildTextCustom("Title", UIAnchor.TopCenter, 720, 56);
        title.SetLocalizedText(
            "ダメージを与える相手のベースを選択",
            "Choose an opponent Base to damage");
        title.fontSize = 26;
        title.fontStyle = FontStyles.Bold;
        title.color = Color.white;
        title.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -90f);

        string deployedName = deployed != null && deployed.Data != null
            ? deployed.Data.cardName
            : GameLocale.T("配備ベース", "Deployed Base");
        int deployedHp = deployed != null ? deployed.CurrentHp : 0;
        Button deployedBtn = root.CreateChildButton(
            GameLocale.T(
                $"{deployedName}（HP {deployedHp}）",
                $"{deployedName} (HP {deployedHp})"));
        RectTransform deployedRt = deployedBtn.GetComponent<RectTransform>();
        deployedRt.anchorMin = new Vector2(0.5f, 1f);
        deployedRt.anchorMax = new Vector2(0.5f, 1f);
        deployedRt.pivot = new Vector2(0.5f, 1f);
        deployedRt.sizeDelta = new Vector2(520f, 56f);
        deployedRt.anchoredPosition = new Vector2(0f, -180f);

        Button exBtn = root.CreateChildButton(
            GameLocale.T($"EXベース（HP {exHp}）", $"EX Base (HP {exHp})"));
        RectTransform exRt = exBtn.GetComponent<RectTransform>();
        exRt.anchorMin = new Vector2(0.5f, 1f);
        exRt.anchorMax = new Vector2(0.5f, 1f);
        exRt.pivot = new Vector2(0.5f, 1f);
        exRt.sizeDelta = new Vector2(520f, 56f);
        exRt.anchoredPosition = new Vector2(0f, -250f);

        deployedBtn.onClick.AddListener(() =>
        {
            DestroyActiveOnActionPopupIfAny();
            ApplyChosenEnemyDeployedBaseEffectDamage(sourceCard, enemySide, amount, deployed);
            onDone?.Invoke();
        });
        exBtn.onClick.AddListener(() =>
        {
            DestroyActiveOnActionPopupIfAny();
            ApplyChosenEnemyExBaseEffectDamage(sourceCard, enemySide, amount);
            onDone?.Invoke();
        });
    }
}
