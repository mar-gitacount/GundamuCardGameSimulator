using System.Collections.Generic;
using UnityEngine;

/// <summary>ベース配備・シールドゾーン配備のオンライン同期。</summary>
public partial class BattleGameMain
{
    /// <summary>リモート攻撃適用中に配備したベースは、フラグ解除後に PlayCard する。</summary>
    private CardController _pendingNotifyDeployBaseCard;

    private void NotifyLocalDeployBaseSynced(CardController baseCard, PlayerType ownerType)
    {
        if (!IsOnlineBattle()
            || ownerType != PlayerType.Player
            || baseCard == null
            || baseCard.Data == null)
        {
            return;
        }

        if (_applyingRemoteBattleAction)
        {
            _pendingNotifyDeployBaseCard = baseCard;
            Debug.Log(
                $"[OnlineBattle] DeployBase sync deferred until remote apply ends. "
                + $"card={baseCard.Data.cardName}(id:{baseCard.Data.id})");
            return;
        }

        SendLocalDeployBaseSyncedNow(baseCard);
    }

    private void FlushPendingNotifyDeployBaseSynced()
    {
        CardController pending = _pendingNotifyDeployBaseCard;
        _pendingNotifyDeployBaseCard = null;
        if (pending == null || pending.Data == null)
        {
            return;
        }

        if (cardGameRule != null && !ReferenceEquals(cardGameRule.DeployedBase, pending))
        {
            return;
        }

        SendLocalDeployBaseSyncedNow(pending);
    }

    private void SendLocalDeployBaseSyncedNow(CardController baseCard)
    {
        if (baseCard == null || baseCard.Data == null || !IsOnlineBattle())
        {
            return;
        }

        Gundam2024RuleScript.PlayerSide ruleSide = Gundam2024RuleScript.PlayerSide.Player;
        Gundam2024RuleScript.PlayerState state = GetRuleState(ruleSide);
        CardGameRule rule = cardGameRule;
        int[] shieldIds = CollectShieldZoneCardIds(rule);
        Gundam2024RuleScript.PlayerState payState = gundamRule != null ? gundamRule.Player : null;

        SendOnlineBattleMessage(EosOnlineBattleMessage.CreatePlayCard(
            OnlineBattleActionPayload.CreateDeployBase(
                baseCard.Data.id,
                baseCard.CurrentHp,
                state.exBase,
                state.shield,
                shieldIds,
                includeResourceSnapshot: payState != null,
                resourceAfter: payState != null ? payState.resource : 0,
                exResourceAfter: payState != null ? payState.exResource : 0,
                levelAfter: payState != null ? payState.level : 0)));

        Debug.Log(
            $"[OnlineBattle] DeployBase sync sent. card={baseCard.Data.cardName}(id:{baseCard.Data.id}) "
            + $"hp:{baseCard.CurrentHp} exBase:{state.exBase} shield:{state.shield} zone:{shieldIds.Length} "
            + $"resource:{(payState != null ? payState.resource : -1)}");
    }

    /// <summary>出資者等：EXベースのみ配備したときの相手同期（cardId=0）。</summary>
    private void NotifyLocalDeployExBaseSynced(PlayerType ownerType)
    {
        if (_applyingRemoteBattleAction
            || !IsOnlineBattle()
            || ownerType != PlayerType.Player
            || gundamRule == null)
        {
            return;
        }

        Gundam2024RuleScript.PlayerState state = gundamRule.Player;
        if (state == null)
        {
            return;
        }

        int[] shieldIds = CollectShieldZoneCardIds(cardGameRule);
        Gundam2024RuleScript.PlayerState payState = state;
        SendOnlineBattleMessage(EosOnlineBattleMessage.CreatePlayCard(
            OnlineBattleActionPayload.CreateDeployBase(
                cardId: 0,
                baseHpAfter: 0,
                exBaseAfter: state.exBase,
                shieldCountAfter: state.shield,
                shieldZoneCardIds: shieldIds,
                includeResourceSnapshot: true,
                resourceAfter: payState.resource,
                exResourceAfter: payState.exResource,
                levelAfter: payState.level)));

        Debug.Log(
            $"[OnlineBattle] DeployExBase sync sent. exBase:{state.exBase} shield:{state.shield}");
    }

    private void NotifyLocalDeployShieldSynced(CardController shieldCard, PlayerType ownerType)
    {
        if (_applyingRemoteBattleAction
            || !IsOnlineBattle()
            || ownerType != PlayerType.Player
            || shieldCard == null
            || shieldCard.Data == null)
        {
            return;
        }

        Gundam2024RuleScript.PlayerSide ruleSide = ToRuleSide(ownerType);
        Gundam2024RuleScript.PlayerState state = GetRuleState(ruleSide);
        CardGameRule rule = cardGameRule;
        int[] shieldIds = CollectShieldZoneCardIds(rule);
        Gundam2024RuleScript.PlayerState payState = gundamRule != null ? gundamRule.Player : null;

        SendOnlineBattleMessage(EosOnlineBattleMessage.CreatePlayCard(
            OnlineBattleActionPayload.CreateDeployShield(
                shieldCard.Data.id,
                state.shield,
                shieldIds,
                includeResourceSnapshot: payState != null,
                resourceAfter: payState != null ? payState.resource : 0,
                exResourceAfter: payState != null ? payState.exResource : 0,
                levelAfter: payState != null ? payState.level : 0)));

        Debug.Log(
            $"[OnlineBattle] DeployShield sync sent. card={shieldCard.Data.cardName}(id:{shieldCard.Data.id}) "
            + $"shield:{state.shield} zone:{shieldIds.Length} "
            + $"resource:{(payState != null ? payState.resource : -1)}");
    }

    private static int[] CollectShieldZoneCardIds(CardGameRule rule)
    {
        if (rule == null)
        {
            return System.Array.Empty<int>();
        }

        IReadOnlyList<int> ids = rule.GetShieldCardIds();
        int[] result = new int[ids.Count];
        for (int i = 0; i < ids.Count; i++)
        {
            result[i] = ids[i];
        }

        return result;
    }

    private void ApplyRemoteDeployBase(OnlineBattleActionPayload action)
    {
        if (action == null)
        {
            return;
        }

        // cardId=0：EXベース／シールドエリアのみの同期（出資者の DeployExBase 等）
        if (action.cardId <= 0)
        {
            ApplyRemoteDeployExBaseOnly(action);
            return;
        }

        if (DeckSettinObject.Instance == null)
        {
            return;
        }

        CardData cardData = DeckSettinObject.Instance.GetCardDataById(action.cardId);
        if (cardData == null)
        {
            Debug.LogWarning($"[OnlineBattle] Unknown base card id for remote deploy: {action.cardId}");
            return;
        }

        Gundam2024RuleScript.PlayerSide ruleSide = Gundam2024RuleScript.PlayerSide.Enemy;
        CardGameRule rule = enemyCardGameRule;
        _applyingRemoteBattleAction = true;
        try
        {
            CardController existing = rule != null ? rule.DeployedBase : null;
            if (existing != null && existing.Data != null && existing.Data.id == action.cardId)
            {
                if (action.baseHpAfter > 0)
                {
                    existing.SetCurrentHpForSync(action.baseHpAfter);
                }

                RefreshDeployedBaseHpOverlay(existing);
                if (action.includeResourceSnapshot)
                {
                    ApplyRemoteDeployCostResourceSnapshotIfPresent(action);
                }

                Debug.Log(
                    $"[OnlineBattle] Remote base deploy matched existing {cardData.cardName}({action.cardId}) — HP refresh only");
                return;
            }

            ClearRemoteMirrorDeployedBaseVisual(rule);

            gundamRule.SetExBasePoints(ruleSide, Mathf.Max(0, action.defenderExBaseAfter));

            rule.ApplyShieldZoneSnapshotFromCardIds(
                CardImagePrefab,
                OnCardClicked,
                action.shieldZoneCardIds);

            GameObject cardObject = Instantiate(CardImagePrefab, rule.BaseSlotContent);
            CardController controller = cardObject.GetComponent<CardController>();
            controller.SetUp(cardData, OnCardClicked);
            controller.ResetRuntimeStatsFromData();
            if (action.baseHpAfter > 0)
            {
                controller.SetCurrentHpForSync(action.baseHpAfter);
            }

            controller.RevealShieldFace();
            rule.AttachDeployedBaseCard(controller);
            RefreshDeployedBaseHpOverlay(controller);

            Gundam2024RuleScript.PlayerState enemyState = gundamRule.Enemy;
            if (action.defenderShieldAfter >= 0)
            {
                enemyState.shield = action.defenderShieldAfter;
            }
            else
            {
                gundamRule.SyncShieldCountFromZone(ruleSide, rule.GetShieldZoneCardCount());
            }

            if (action.includeResourceSnapshot)
            {
                ApplyRemoteDeployCostResourceSnapshotIfPresent(action);
            }
            else
            {
                SyncResourceViewsFromRule(ruleSide);
            }

            Debug.Log(
                $"[OnlineBattle] Remote base deployed on opponent zone: {cardData.cardName}({action.cardId}) "
                + $"hp:{controller.CurrentHp} exBase:{enemyState.exBase} shield:{enemyState.shield} "
                + $"includeRes:{action.includeResourceSnapshot} resource:{action.resourceAfter}");
        }
        finally
        {
            _applyingRemoteBattleAction = false;
        }
    }

    private void ApplyRemoteDeployExBaseOnly(OnlineBattleActionPayload action)
    {
        if (action == null || gundamRule == null)
        {
            return;
        }

        Gundam2024RuleScript.PlayerSide ruleSide = Gundam2024RuleScript.PlayerSide.Enemy;
        CardGameRule rule = enemyCardGameRule;
        _applyingRemoteBattleAction = true;
        try
        {
            // 出資者等：相手に既存ベースカードがあればミラー側も除去してから EX を反映
            ClearRemoteMirrorDeployedBaseVisual(rule);

            gundamRule.SetExBasePoints(ruleSide, Mathf.Max(0, action.defenderExBaseAfter));
            Gundam2024RuleScript.PlayerState enemyState = gundamRule.Enemy;
            if (action.defenderShieldAfter >= 0)
            {
                enemyState.shield = action.defenderShieldAfter;
            }

            if (action.shieldZoneCardIds != null && enemyCardGameRule != null)
            {
                enemyCardGameRule.ApplyShieldZoneSnapshotFromCardIds(
                    CardImagePrefab,
                    OnCardClicked,
                    action.shieldZoneCardIds);
            }

            SyncBaseZoneHeaderDisplay(ruleSide);
            if (action.includeResourceSnapshot)
            {
                ApplyRemoteDeployCostResourceSnapshotIfPresent(action);
            }
            else
            {
                SyncResourceViewsFromRule(ruleSide);
            }

            Debug.Log(
                $"[OnlineBattle] Remote EX Base deployed. exBase:{enemyState.exBase} shield:{enemyState.shield}");
        }
        finally
        {
            _applyingRemoteBattleAction = false;
        }
    }

    private void ApplyRemoteDeployShield(OnlineBattleActionPayload action)
    {
        if (DeckSettinObject.Instance == null || action == null || action.cardId <= 0)
        {
            return;
        }

        Gundam2024RuleScript.PlayerSide ruleSide = Gundam2024RuleScript.PlayerSide.Enemy;
        CardGameRule rule = enemyCardGameRule;
        _applyingRemoteBattleAction = true;
        try
        {
            rule.ApplyShieldZoneSnapshotFromCardIds(
                CardImagePrefab,
                OnCardClicked,
                action.shieldZoneCardIds);

            Gundam2024RuleScript.PlayerState enemyState = gundamRule.Enemy;
            if (action.defenderShieldAfter >= 0)
            {
                enemyState.shield = action.defenderShieldAfter;
            }
            else
            {
                gundamRule.SyncShieldCountFromZone(ruleSide, rule.GetShieldZoneCardCount());
            }

            if (action.includeResourceSnapshot)
            {
                ApplyRemoteDeployCostResourceSnapshotIfPresent(action);
            }
            else
            {
                SyncResourceViewsFromRule(ruleSide);
            }

            Debug.Log(
                $"[OnlineBattle] Remote shield zone synced. addedCardId={action.cardId} "
                + $"shield:{enemyState.shield} zone:{rule.GetShieldZoneCardCount()} "
                + $"includeRes:{action.includeResourceSnapshot} resource:{action.resourceAfter}");
        }
        finally
        {
            _applyingRemoteBattleAction = false;
        }
    }

    private static void ClearRemoteMirrorDeployedBaseVisual(CardGameRule rule)
    {
        if (rule == null)
        {
            return;
        }

        CardController registered = rule.DeployedBase;
        if (registered != null)
        {
            Object.Destroy(registered.gameObject);
            rule.ClearDeployedBaseCard();
        }

        if (rule.BaseSlotContent == null)
        {
            return;
        }

        for (int i = rule.BaseSlotContent.childCount - 1; i >= 0; i--)
        {
            CardController occupant = rule.BaseSlotContent.GetChild(i).GetComponent<CardController>();
            if (occupant != null)
            {
                Object.Destroy(occupant.gameObject);
            }
        }

        rule.ClearDeployedBaseCard();
    }

    private void ApplyRemoteDeployedBaseHpUpdate(
        Gundam2024RuleScript.PlayerSide defenderSide,
        int defenderDeployedBaseHpAfter,
        int baseOnDestroyedRequestId = 0)
    {
        if (defenderDeployedBaseHpAfter < 0)
        {
            return;
        }

        CardGameRule rule = GetCardRuleForRuleSide(defenderSide);
        if (rule == null)
        {
            return;
        }

        PlayerType ownerType = defenderSide == Gundam2024RuleScript.PlayerSide.Player
            ? PlayerType.Player
            : PlayerType.Enemy;
        CardController baseCard = rule.DeployedBase;

        if (defenderDeployedBaseHpAfter <= 0)
        {
            if (baseCard != null)
            {
                int hpBeforeDestroy = baseCard.CurrentHp;
                baseCard.SetCurrentHpForSync(0);
                NotifyThisBaseReceivedBattleDamageIfNeeded(baseCard, hpBeforeDestroy);
                if (_argamaAfterDamageStep.HasValue)
                {
                    ArgamaAfterDamageStep queued = _argamaAfterDamageStep.Value;
                    queued.DestroyAfterPick = true;
                    _argamaAfterDamageStep = queued;
                }
                else if (TryBeginOwnerDeployedBaseOnDestroyedResolution(baseCard, baseOnDestroyedRequestId))
                {
                    Debug.Log(
                        $"[OnDestroyed][Online] owner resolve deployed base "
                        + $"{baseCard.Data.cardName} request:{baseOnDestroyedRequestId}");
                }
                else
                {
                    SendDeployedBaseToTrash(baseCard, ownerType, rule);
                }

                SyncResourceViewsFromRule(defenderSide);
            }

            SyncBaseZoneHeaderDisplay(defenderSide);
            RefreshConditionalBlockerAbilities();
            return;
        }

        if (baseCard == null)
        {
            Debug.LogWarning(
                $"[OnlineBattle] Remote base HP sync ignored — no deployed base on side:{defenderSide} "
                + $"(hpAfter:{defenderDeployedBaseHpAfter}).");
            return;
        }

        int hpBefore = baseCard.CurrentHp;
        baseCard.SetCurrentHpForSync(defenderDeployedBaseHpAfter);
        NotifyThisBaseReceivedBattleDamageIfNeeded(baseCard, hpBefore);

        RefreshDeployedBaseHpOverlay(baseCard);
        SyncBaseZoneHeaderDisplay(defenderSide);
        Debug.Log(
            $"[OnlineBattle] Remote deployed base HP applied. side:{defenderSide} hp:{defenderDeployedBaseHpAfter}");
    }

    /// <summary>
    /// 攻撃側が受け取る ShieldBreakComplete 付属の防御側領域スナップショットを相手ミラーへ反映する。
    /// </summary>
    private void ApplyRemoteDefenderAreaSnapshotFromBurst(OnlineBattleActionPayload action)
    {
        if (action == null || !IsOnlineBattle() || DeckSettinObject.Instance == null)
        {
            return;
        }

        Gundam2024RuleScript.PlayerSide mirrorSide = Gundam2024RuleScript.PlayerSide.Enemy;
        CardGameRule rule = enemyCardGameRule;
        if (rule == null || gundamRule == null)
        {
            return;
        }

        _applyingRemoteBattleAction = true;
        try
        {
            Gundam2024RuleScript.PlayerState enemyState = gundamRule.Enemy;
            if (action.defenderExBaseAfter >= 0)
            {
                enemyState.exBase = Mathf.Max(0, action.defenderExBaseAfter);
            }

            if (action.defenderShieldAfter >= 0)
            {
                enemyState.shield = Mathf.Max(0, action.defenderShieldAfter);
            }

            if (action.shieldZoneCardIds != null)
            {
                rule.ApplyShieldZoneSnapshotFromCardIds(
                    CardImagePrefab,
                    OnCardClicked,
                    action.shieldZoneCardIds);
            }

            ApplyRemoteMirrorDeployedBaseFromSnapshot(action, rule, mirrorSide);

            ApplyRemoteBurstDeployedUnitsFromShieldBreakSnapshot(action, rule);

            if (action.defenderShieldAfter < 0 && action.shieldZoneCardIds != null)
            {
                gundamRule.SyncShieldCountFromZone(mirrorSide, rule.GetShieldZoneCardCount());
            }

            SyncResourceViewsFromRule(mirrorSide);
            ReconcileShieldStateWithZone(mirrorSide, force: true);
            SyncBaseZoneHeaderDisplay(mirrorSide);
            int burstUnitCount = action.burstDeployedUnits?.cardIds != null
                ? action.burstDeployedUnits.cardIds.Length
                : 0;
            Debug.Log(
                $"[OnlineBattle] Remote burst aftermath applied. shield={enemyState.shield} exBase={enemyState.exBase} "
                + $"baseId={action.cardId} baseHp={action.defenderDeployedBaseHpAfter} zone={action.shieldZoneCardIds?.Length ?? 0} "
                + $"burstUnits={burstUnitCount}");
        }
        finally
        {
            _applyingRemoteBattleAction = false;
        }
    }

    /// <summary>
    /// ShieldBreakComplete に含まれるバースト配備ユニットを相手ミラーのバトルゾーンへ反映する。
    /// </summary>
    private void ApplyRemoteBurstDeployedUnitsFromShieldBreakSnapshot(
        OnlineBattleActionPayload action,
        CardGameRule rule)
    {
        OnlineBurstDeployedUnitsSnapshot snap = action?.burstDeployedUnits;
        if (snap?.cardIds == null
            || snap.cardIds.Length == 0
            || rule?.PlayerDeployPanel == null
            || DeckSettinObject.Instance == null
            || CardImagePrefab == null)
        {
            return;
        }

        int count = snap.cardIds.Length;
        for (int i = 0; i < count; i++)
        {
            int cardId = snap.cardIds[i];
            if (cardId <= 0)
            {
                continue;
            }

            int instanceId = snap.instanceIds != null && i < snap.instanceIds.Length
                ? snap.instanceIds[i]
                : 0;
            int overrideAp = snap.ap != null && i < snap.ap.Length ? snap.ap[i] : 0;
            int overrideHp = snap.hp != null && i < snap.hp.Length ? snap.hp[i] : 0;
            int printedTypeInt = snap.printedType != null && i < snap.printedType.Length
                ? snap.printedType[i]
                : (int)Type.Pilot;

            if (instanceId > 0 && FindUnitByInstanceIdEitherZone(instanceId) != null)
            {
                Debug.Log(
                    $"[OnlineBattle] Burst deploy unit already present inst:{instanceId} — skip");
                continue;
            }

            CardData printed = DeckSettinObject.Instance.GetCardDataById(cardId);
            if (printed == null)
            {
                Debug.LogWarning($"[OnlineBattle] Unknown burst deploy card id:{cardId}");
                continue;
            }

            CardData unitData = Instantiate(printed);
            unitData.name = printed.cardName + " (BattleUnit)";
            unitData.type = Type.Unit;
            unitData.link = new List<UnitLinkPilotSlot>();
            if (overrideAp > 0)
            {
                unitData.power = overrideAp;
            }

            if (overrideHp > 0)
            {
                unitData.hp = overrideHp;
            }

            GameObject cardObject = Instantiate(CardImagePrefab, rule.PlayerDeployPanel);
            CardController controller = cardObject.GetComponent<CardController>();
            if (controller == null)
            {
                Destroy(cardObject);
                Destroy(unitData);
                continue;
            }

            controller.SetUp(unitData, OnCardClicked);
            Type printedType = printedTypeInt >= 0 ? (Type)printedTypeInt : Type.Pilot;
            controller.MarkTemporaryBurstBattleUnit(
                printedType,
                printed.power,
                printed.hp);

            rule.TryPlaceUnitInBattleZone(controller);

            if (!enemyBattleZoneCards.Contains(controller))
            {
                enemyBattleZoneCards.Add(controller);
            }

            controller.SetEligibleForShieldZoneDeploy(false);
            controller.ResetRuntimeStatsFromData();
            ApplyUnitDeployFieldAttackState(controller);
            if (instanceId > 0)
            {
                AssignBattleInstanceIdFromNetwork(controller, instanceId);
            }
            else
            {
                AssignBattleInstanceIdIfNeeded(controller);
            }

            ApplyPilotMountFieldAurasToDeployedUnit(controller, PlayerType.Enemy);
            Debug.Log(
                $"[OnlineBattle] Burst deploy unit mirrored: {unitData.cardName}(id:{cardId}) "
                + $"inst:{controller.BattleInstanceId} AP:{unitData.power} HP:{unitData.hp}");
        }

        RefreshAllFieldOwnerTurnPassives();
    }

    private void ApplyRemoteMirrorDeployedBaseFromSnapshot(
        OnlineBattleActionPayload action,
        CardGameRule rule,
        Gundam2024RuleScript.PlayerSide mirrorSide)
    {
        if (action == null || rule == null)
        {
            return;
        }

        if (action.defenderDeployedBaseHpAfter < 0)
        {
            return;
        }

        if (action.defenderDeployedBaseHpAfter <= 0 || action.cardId <= 0)
        {
            ClearRemoteMirrorDeployedBaseVisual(rule);
            return;
        }

        CardData cardData = DeckSettinObject.Instance.GetCardDataById(action.cardId);
        if (cardData == null)
        {
            Debug.LogWarning($"[OnlineBattle] Unknown base card id in burst snapshot: {action.cardId}");
            return;
        }

        CardController existing = rule.DeployedBase;
        if (existing != null && existing.Data != null && existing.Data.id == action.cardId)
        {
            existing.SetCurrentHpForSync(action.defenderDeployedBaseHpAfter);
            RefreshDeployedBaseHpOverlay(existing);
            return;
        }

        ClearRemoteMirrorDeployedBaseVisual(rule);
        GameObject cardObject = Object.Instantiate(CardImagePrefab, rule.BaseSlotContent);
        CardController controller = cardObject.GetComponent<CardController>();
        controller.SetUp(cardData, OnCardClicked);
        controller.ResetRuntimeStatsFromData();
        controller.SetCurrentHpForSync(action.defenderDeployedBaseHpAfter);
        controller.RevealShieldFace();
        rule.AttachDeployedBaseCard(controller);
        RefreshDeployedBaseHpOverlay(controller);
    }
}
