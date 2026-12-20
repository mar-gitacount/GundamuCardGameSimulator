using UnityEngine;

/// <summary>バトルセッションの破棄・再開（ホーム復帰後のやり直し用）。</summary>
public partial class BattleGameMain
{
    public void TeardownBattleSessionForMainMenu()
    {
        StopAllCoroutines();
        UnregisterNetworkBattleHooksIfNeeded();
        CloseAllBattleMenuOverlays();
        DestroyActiveOnActionPopupIfAny();
        DestroyActiveLookDeckPopupIfAny();
        DestroyActiveAttackFlowDebugPanelIfAny();
        DetachPersistentButtonsBeforeFieldClear();
        ClearBattleFieldPanels();
        DestroyTransientBattleCanvasUi();
        ClearBattleRuntimeCollections();
        ResetBattleFlowFlags();
    }

    public void RestartBattleFromBeginning()
    {
        TeardownBattleSessionForMainMenu();
        RecreateRuleEngines();
        StartCoroutine(BattleSetupCoroutine());
    }

    private void RecreateRuleEngines()
    {
        if (gundamRule != null)
        {
            gundamRule.OnShieldDamaged -= OnGundamShieldDamaged;
        }

        cardGameRule = new CardGameRule();
        enemyCardGameRule = new CardGameRule();
        gundamRule = new Gundam2024RuleScript();
        gundamRule.OnShieldDamaged += OnGundamShieldDamaged;
        RegisterBaseProtectionCallbacks();
    }

    private void DetachPersistentButtonsBeforeFieldClear()
    {
        Transform keepParent = PlayerFieldPanel != null ? PlayerFieldPanel.transform.parent : null;
        if (keepParent == null)
        {
            Canvas canvas = ResolveBattleCanvas();
            keepParent = canvas != null ? canvas.transform : null;
        }

        if (keepParent == null)
        {
            return;
        }

        if (EndTurnButton != null)
        {
            EndTurnButton.transform.SetParent(keepParent, false);
            EndTurnButton.gameObject.SetActive(false);
        }

        if (battleMenuButton != null)
        {
            Destroy(battleMenuButton.gameObject);
            battleMenuButton = null;
        }
    }

    private void ClearBattleFieldPanels()
    {
        DestroyAllDirectChildren(PlayerFieldPanel);
        DestroyAllDirectChildren(EnemyPlayerFieldPanel);
    }

    private void DestroyTransientBattleCanvasUi()
    {
        Canvas canvas = ResolveBattleCanvas();
        if (canvas == null)
        {
            return;
        }

        Transform canvasTransform = canvas.transform;
        for (int i = canvasTransform.childCount - 1; i >= 0; i--)
        {
            Transform child = canvasTransform.GetChild(i);
            if (IsPersistentBattleCanvasChild(child.gameObject))
            {
                continue;
            }

            Destroy(child.gameObject);
        }
    }

    private bool IsPersistentBattleCanvasChild(GameObject child)
    {
        if (child == null)
        {
            return true;
        }

        // BattleCanvasBoardLayout の盤面ルート（旧名 BattleBiardCanvas 等も含む）
        if (child.name == BattleCanvasBoardLayout.ContentRootName
            || child.name == "BattleBiardCanvas"
            || child.name == "BattleBoardCanvas")
        {
            return true;
        }

        if (PlayerFieldPanel != null &&
            (child == PlayerFieldPanel || PlayerFieldPanel.transform.IsChildOf(child.transform)))
        {
            return true;
        }

        if (EnemyPlayerFieldPanel != null &&
            (child == EnemyPlayerFieldPanel || EnemyPlayerFieldPanel.transform.IsChildOf(child.transform)))
        {
            return true;
        }

        if (EndTurnButton != null &&
            (child == EndTurnButton.gameObject || EndTurnButton.transform.IsChildOf(child.transform)))
        {
            return true;
        }

        return child.GetComponent<BattleGameMain>() != null;
    }

    private static void DestroyAllDirectChildren(GameObject root)
    {
        if (root == null)
        {
            return;
        }

        Transform t = root.transform;
        for (int i = t.childCount - 1; i >= 0; i--)
        {
            Destroy(t.GetChild(i).gameObject);
        }
    }

    private void ClearBattleRuntimeCollections()
    {
        UnbindEnemyAiPlayerTrashObservation();
        UnregisterTrashFieldPassiveWatchers();
        ResetOnlineBattleInstanceIds();
        playerBattleZoneCards.Clear();
        enemyBattleZoneCards.Clear();
        playerHandCards.Clear();
        enemyHandCards.Clear();
        onHandAutoProcessing.Clear();
        pendingShieldBreakBatches.Clear();
        copyCardController = null;
        pendingUnitAttackAttacker = null;
        pendingOnAttackEffectResolvedAttacker = null;
        _destinedBattleForcedTargets.Clear();
        ClearEnemyAiObservedPlayerCardMemory();
        ClearObservedUnitWatches();
    }

    private void ResetBattleFlowFlags()
    {
        isMatchFinished = false;
        isEndTurnFlowRunning = false;
        isEndPhaseHandLimitDiscardInProgress = false;
        isOnActionPopupOpen = false;
        isShieldBreakFlowOpen = false;
        shieldBreakQueueRunning = false;
        isAttackedSidePanelOpen = false;
        isActionThinkPauseOpen = false;
        isMulliganPromptOpen = false;
        isMulliganThinkPauseOpen = false;
        ResetOnlineOnDestroyedWaitState();
        ResetOnlineOpponentUnitPickState();
        CloseOnlineOnActionOpponentWaitOverlay();
        CloseOnlineShieldBreakThinkOverlay();
        _onlineDeferredEnemyShieldBreak = null;
        isShieldAttackResolving = false;
        isTurnPhaseSequenceRunning = false;
        _turnPhaseSequenceGeneration++;
        isEnemyMainPhaseCoroutineRunning = false;
        _onlineLocalTurnSequenceStarted = false;
        blockShieldFlowDuringShieldAttack = false;
        deferredShieldBlockRedirectWait = false;
        shieldStrikeAbortedAfterBlockInterrupt = false;
        blockExchangeCancelledForCurrentAttack = false;
        burstDeployBasePreferSourceCard = false;
        burstEffectResolutionDepth = 0;
        _burstRetainedControllers.Clear();
        ClearAttackFlowContext();
        _armedInterventionCancelOriginalStrike = false;
        _armedInterventionCombatResolvedThisAttack = false;
        _armedInterventionIgnoreRemoteShieldAttack = false;
        currentPhase = BattlePhase.StartTurn;
    }

    private void DestroyActiveAttackFlowDebugPanelIfAny()
    {
        if (activeAttackFlowDebugPanelRoot != null)
        {
            Destroy(activeAttackFlowDebugPanelRoot);
            activeAttackFlowDebugPanelRoot = null;
        }
    }
}
