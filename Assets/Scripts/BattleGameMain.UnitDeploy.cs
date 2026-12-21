using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>効果によるユニット配備（トークン／手札／トラッシュ）と OnAttack 非戦闘効果チェーン。</summary>
public partial class BattleGameMain
{
    private CardController _pendingOnAttackPreCombatResolvedAttacker;
    /// <summary>OnAttack のプレイヤー領域ダメージ中はシールド攻撃溢れ防止を無視する。</summary>
    private bool _allowOnAttackEffectShieldAreaDamage;

    /// <summary>
    /// OnAttack の DiscardFromHand が Skip／枚数不足のとき、同攻撃内の ReturnUnitToDeckBottom を抑止する。
    /// </summary>
    private bool _suppressOnAttackReturnToDeckBottomAfterFailedDiscard;
    /// <summary>同一攻撃宣言内で OnAttack 非戦闘効果（GrantAttackFlag 等）を解決済みか。</summary>
    private CardController _onAttackPreCombatCompletedAttacker;
    /// <summary>OnAttack プレコンバットチェーン実行中の攻撃者。Reset で二重起動しない。</summary>
    private EntityId _onAttackPreCombatChainInProgressAttackerId;

    /// <summary>1攻撃中のトラッシュ→山札返却（バンシー等）の進行フラグ。</summary>
    private struct OnAttackTrashReturnAttackState
    {
        public EntityId AttackerId;
        /// <summary>トラッシュ返却済み（返却成功で ON）。</summary>
        public bool TrashReturned;
        public int ReturnedCount;
        public int BatchSize;
        /// <summary>返却に伴う Activate を適用済み。</summary>
        public bool ActivateFollowUpApplied;
        /// <summary>返却に伴う FirstStrike を適用済み。</summary>
        public bool FirstStrikeFollowUpApplied;
    }

    private OnAttackTrashReturnAttackState _onAttackTrashReturnAttackState;

    /// <summary>同一攻撃セッションでトラッシュ返却 Activate を1回だけ（ClearAttackFlowContext 複数回対策）。</summary>
    private bool _onAttackTrashReturnActivateConsumed;

    /// <summary>【アタック時】任意コストを支払済みの timed キー。</summary>
    private readonly HashSet<string> _onAttackOptionalActivationCostPaid = new HashSet<string>();

    /// <summary>【アタック時】任意コストを辞退した timed キー。</summary>
    private readonly HashSet<string> _onAttackOptionalActivationCostDeclined = new HashSet<string>();

    private void BeginOnAttackTrashReturnAttackTracking(CardController attacker)
    {
        if (attacker == null)
        {
            return;
        }

        if (IsOnAttackTrashReturnAttackTracking(attacker))
        {
            return;
        }

        _onAttackTrashReturnActivateConsumed = false;
        _onAttackTrashReturnAttackState = new OnAttackTrashReturnAttackState
        {
            AttackerId = attacker.GetEntityId()
        };
    }

    private bool IsOnAttackTrashReturnEffectConsumedForAttack(CardController attacker)
    {
        return IsOnAttackTrashReturnAttackTracking(attacker)
            && _onAttackTrashReturnAttackState.TrashReturned;
    }

    private static bool TimedBlockContainsReturnFromTrash(TimedEffectData timed)
    {
        if (timed == null || !timed.HasResolvedEffects())
        {
            return false;
        }

        IReadOnlyList<EffectData> effects = timed.GetResolvedEffects();
        for (int i = 0; i < effects.Count; i++)
        {
            if (effects[i]?.type == EffectType.ReturnFromTrashToDeckAndShuffle)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsOnAttackPreCombatSourceSelectable(
        CardController attacker,
        PlayerType attackerOwner,
        CardController source,
        List<TimedEffectData> blocks)
    {
        if (attacker == null || source == null || blocks == null || blocks.Count == 0)
        {
            return false;
        }

        if (IsOnAttackTrashReturnEffectConsumedForAttack(attacker))
        {
            for (int i = 0; i < blocks.Count; i++)
            {
                if (TimedBlockContainsReturnFromTrash(blocks[i]))
                {
                    return false;
                }
            }
        }

        for (int i = 0; i < blocks.Count; i++)
        {
            TimedEffectData timed = blocks[i];
            if (timed == null)
            {
                continue;
            }

            if (TimedBlockContainsReturnFromTrash(timed))
            {
                if (ShouldOfferOnAttackReturnFromTrashBlock(attacker, attackerOwner, timed))
                {
                    return true;
                }

                continue;
            }

            return true;
        }

        return false;
    }

    private void ClearOnAttackTrashReturnAttackTracking()
    {
        _onAttackTrashReturnAttackState = default;
    }

    /// <summary>トラッシュ返却フォローアップ（Activate 等）とチェーン観測の返却枚数をリセット。</summary>
    private void ClearOnAttackTrashReturnFollowUpState()
    {
        ClearOnAttackTrashReturnAttackTracking();
        SetEffectChainLastReturnFromTrashCount(0);
        SetEffectChainReturnFromTrashBatchSize(0);
    }

    /// <summary>攻撃セッション終了／キャンセル時。次の攻撃でトラッシュ返却フェーズから再開。</summary>
    private void ResetOnAttackTrashReturnSession()
    {
        _onAttackTrashReturnActivateConsumed = false;
        _onAttackPreCombatChainInProgressAttackerId = default;
        ClearOnAttackTrashReturnFollowUpState();
        ResetOnAttackPreCombatEffectsAppliedGuard();
        ClearOnAttackPreCombatCompletedForNewAttack();
        ClearOnAttackPreCombatResolvedState();
        _onAttackOptionalActivationCostPaid.Clear();
        _onAttackOptionalActivationCostDeclined.Clear();
    }

    private bool IsOnAttackPreCombatChainInProgress(CardController attacker)
    {
        return attacker != null
            && _onAttackPreCombatChainInProgressAttackerId != default
            && _onAttackPreCombatChainInProgressAttackerId == attacker.GetEntityId();
    }

    private bool IsOnAttackTrashReturnChainSelfActivateBlocked(CardController unit, EffectData effect)
    {
        if (effect == null
            || effect.type != EffectType.Activate
            || effect.target != TargetType.Self
            || unit == null)
        {
            return false;
        }

        if (_onAttackTrashReturnActivateConsumed)
        {
            return true;
        }

        return IsOnAttackTrashReturnAttackTracking(unit);
    }

    private bool IsOnAttackTrashReturnAttackTracking(CardController attacker)
    {
        return attacker != null
            && _onAttackTrashReturnAttackState.AttackerId != default
            && _onAttackTrashReturnAttackState.AttackerId == attacker.GetEntityId();
    }

    private void MarkOnAttackTrashReturnedForCurrentAttack(int returnedCount, int batchSize)
    {
        if (returnedCount <= 0 || batchSize <= 0 || _onAttackTrashReturnAttackState.AttackerId == default)
        {
            return;
        }

        _onAttackTrashReturnAttackState.TrashReturned = true;
        _onAttackTrashReturnAttackState.ReturnedCount = returnedCount;
        _onAttackTrashReturnAttackState.BatchSize = batchSize;
        SetEffectChainLastReturnFromTrashCount(returnedCount);
        SetEffectChainReturnFromTrashBatchSize(batchSize);
    }

    /// <summary>アタック時効果選択で ReturnFromTrash 付きブロックを出してよいか（未返却かつ候補十分）。</summary>
    private bool ShouldOfferOnAttackReturnFromTrashBlock(
        CardController attacker,
        PlayerType attackerOwner,
        TimedEffectData timed)
    {
        if (attacker == null || timed == null || !timed.HasResolvedEffects())
        {
            return false;
        }

        if (IsOnAttackTrashReturnAttackTracking(attacker)
            && _onAttackTrashReturnAttackState.TrashReturned)
        {
            return false;
        }

        IReadOnlyList<EffectData> effects = timed.GetResolvedEffects();
        for (int i = 0; i < effects.Count; i++)
        {
            EffectData effect = effects[i];
            if (effect == null || effect.type != EffectType.ReturnFromTrashToDeckAndShuffle)
            {
                continue;
            }

            int batchSize = effect.value > 0 ? effect.value : 1;
            CardController source = ResolveOnAttackBlockSource(attacker, attackerOwner, timed) ?? attacker;
            CardGameRule trashRule = ResolveTrashRuleForEffect(attackerOwner, effect);
            if (trashRule == null)
            {
                return false;
            }

            List<TrashExileCandidate> candidates = CollectTrashExileCandidates(trashRule, effect);
            return candidates.Count >= batchSize;
        }

        return true;
    }

    private bool TryApplyOnAttackTrashReturnFollowUpEffect(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect)
    {
        if (effect == null
            || (effect.type != EffectType.Activate && effect.type != EffectType.FirstStrike)
            || effect.target != TargetType.Self)
        {
            return false;
        }

        CardController attackHost = _pendingOnAttackPreCombatResolvedAttacker ?? sourceCard;
        if (!IsOnAttackTrashReturnAttackTracking(attackHost))
        {
            return false;
        }

        if (!_onAttackTrashReturnAttackState.TrashReturned)
        {
            return true;
        }

        int batchSize = _onAttackTrashReturnAttackState.BatchSize;
        int returned = _onAttackTrashReturnAttackState.ReturnedCount;
        if (batchSize <= 0 || returned < batchSize)
        {
            return true;
        }

        if (effect.type == EffectType.Activate)
        {
            // 攻撃宣言の REST より前／途中で起こすと、後続の Commit が再度レストする。
            // 攻撃セッション終了時に1回だけ適用する。
            return true;
        }

        if (_onAttackTrashReturnAttackState.FirstStrikeFollowUpApplied)
        {
            return true;
        }

        ApplyEffect(sourceCard, ownerType, effect);
        _onAttackTrashReturnAttackState.FirstStrikeFollowUpApplied = true;
        return true;
    }

    /// <summary>トラッシュ返却済みなら攻撃フロー完了時に REST→ACTIVE を1回だけ適用する。</summary>
    private void ApplyDeferredOnAttackTrashReturnActivate()
    {
        if (_onAttackTrashReturnActivateConsumed)
        {
            return;
        }

        OnAttackTrashReturnAttackState state = _onAttackTrashReturnAttackState;
        if (state.AttackerId == default
            || !state.TrashReturned
            || state.ActivateFollowUpApplied)
        {
            return;
        }

        int batchSize = state.BatchSize;
        int returned = state.ReturnedCount;
        if (batchSize <= 0 || returned < batchSize)
        {
            return;
        }

        CardController attacker = ResolveOnAttackTrashReturnAttackerUnit(state.AttackerId);
        if (attacker == null || attacker.CurrentHp <= 0)
        {
            _onAttackTrashReturnActivateConsumed = true;
            _onAttackTrashReturnAttackState.ActivateFollowUpApplied = true;
            ClearOnAttackTrashReturnFollowUpState();
            return;
        }

        if (!attacker.IsRestState)
        {
            return;
        }

        _onAttackTrashReturnActivateConsumed = true;
        _onAttackTrashReturnAttackState.ActivateFollowUpApplied = true;

        PlayerType attackerOwner = ResolveBattleZoneOwner(attacker);
        if (TryApplyActivateByCardEffect(attackerOwner, attacker))
        {
            bool nestedBatch = _onlineEffectSyncActive;
            if (!nestedBatch)
            {
                BeginOnlineEffectSyncBatch(PlayerType.Player);
            }

            QueueOnlineUnitActivate(attacker);
            if (!nestedBatch)
            {
                FlushOnlineEffectSyncBatch();
            }

            SyncAllResourceViewsFromRule();
            Debug.Log(
                "[OnAttackTrashReturn] Deferred Activate (once) "
                + $"attacker:{attacker.Data?.cardName}(id:{attacker.Data?.id}) returned:{returned} batch:{batchSize}");
        }

        ClearOnAttackTrashReturnFollowUpState();
    }

    private CardController ResolveOnAttackTrashReturnAttackerUnit(EntityId attackerEntityId)
    {
        if (attackerEntityId == default)
        {
            return null;
        }

        if (IsCardControllerInstanceValid(attackFlowAttackerUnit)
            && attackFlowAttackerUnit.GetEntityId() == attackerEntityId)
        {
            return attackFlowAttackerUnit;
        }

        CardController fromPlayer = FindBattleUnitByEntityId(playerBattleZoneCards, attackerEntityId);
        if (fromPlayer != null)
        {
            return fromPlayer;
        }

        return FindBattleUnitByEntityId(enemyBattleZoneCards, attackerEntityId);
    }

    private static CardController FindBattleUnitByEntityId(List<CardController> units, EntityId entityId)
    {
        if (units == null || entityId == default)
        {
            return null;
        }

        for (int i = 0; i < units.Count; i++)
        {
            CardController unit = units[i];
            if (unit != null && unit.CurrentHp > 0 && unit.GetEntityId() == entityId)
            {
                return unit;
            }
        }

        return null;
    }

    private bool IsPendingOnAttackEffectResolvedForAttacker(CardController attacker)
    {
        if (attacker == null || pendingOnAttackEffectResolvedAttacker == null)
        {
            return false;
        }

        return IsSameBattleUnit(attacker, pendingOnAttackEffectResolvedAttacker);
    }

    private PlayerType ResolveDeployRecipientPlayerType(PlayerType sourceOwner, EffectData effect)
    {
        if (effect != null && effect.target == TargetType.EnemyPlayer)
        {
            return sourceOwner == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
        }

        return sourceOwner;
    }

    private CardGameRule ResolveDeployRecipientRule(PlayerType recipient)
    {
        return recipient == PlayerType.Player ? cardGameRule : enemyCardGameRule;
    }

    private List<CardController> CollectHandDeployCandidates(PlayerType owner, EffectData effect)
    {
        List<CardController> result = new List<CardController>();
        CardGameRule rule = owner == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        if (rule?.HandScrollContent == null || effect == null)
        {
            return result;
        }

        for (int i = 0; i < rule.HandScrollContent.childCount; i++)
        {
            CardController cc = rule.HandScrollContent.GetChild(i).GetComponent<CardController>();
            if (cc == null || cc.Data == null || !effect.MatchesDeployCandidateFilter(cc.Data))
            {
                continue;
            }

            // LV 等の実効ステータス条件（手札コントローラ基準）
            if (effect.HasTargetUnitFilter() && !effect.MatchesTargetUnitFilter(cc, null))
            {
                continue;
            }

            result.Add(cc);
        }

        return result;
    }

    private static string FormatDeployUnitFromHandSelectionTitle(EffectData effect)
    {
        if (effect == null)
        {
            return GameLocale.T("手札から配備するユニットを選択", "Choose a Unit from hand to deploy");
        }

        string detail = effect.FormatTargetUnitFilterDescription();
        if (!string.IsNullOrEmpty(detail))
        {
            return GameLocale.T($"手札から配備（{detail}）", $"Deploy from hand ({detail})");
        }

        return GameLocale.T("手札から配備するユニットを選択", "Choose a Unit from hand to deploy");
    }

    private List<TrashExileCandidate> CollectTrashDeployCandidates(CardGameRule trashRule, EffectData effect)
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
            if (!effect.MatchesDeployCandidateFilter(data))
            {
                continue;
            }

            result.Add(new TrashExileCandidate(i, cardId, data));
        }

        return result;
    }

    private CardController InstantiateBattleUnit(CardData data, Transform parent)
    {
        if (data == null || CardImagePrefab == null || parent == null)
        {
            return null;
        }

        GameObject go = Instantiate(CardImagePrefab, parent);
        CardController cc = go.GetComponent<CardController>();
        if (cc != null)
        {
            cc.SetUp(data, OnCardClicked);
        }

        return cc;
    }

    /// <summary>バトルゾーンへ配備（手札／トラッシュ／トークン共通のフィールド反映）。</summary>
    /// <param name="bypassBattleZoneCap">true のとき 6 体上限チェックをスキップ（枠確保済み／リモート適用向け）。</param>
    /// <param name="replacedUnitInstanceId">満杯置換で外したユニットの instanceId。未指定は -1（pending を消費）。</param>
    private bool DeployUnitToBattleZone(
        CardController unit,
        PlayerType recipient,
        CardGameRule rule,
        bool triggerOnPlayed,
        bool fromHand,
        bool deployAsRested = false,
        bool fromTrash = false,
        bool bypassBattleZoneCap = false,
        int replacedUnitInstanceId = -1,
        Action onSettled = null)
    {
        if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || rule == null)
        {
            return false;
        }

        if (!bypassBattleZoneCap
            && !_applyingRemoteBattleAction
            && IsBattleZoneAtCapacity(recipient))
        {
            Debug.LogWarning(
                $"[DeployUnit] バトルゾーン満杯のため配備拒否: {unit.Data.cardName} → {recipient}");
            return false;
        }

        unit.transform.SetParent(rule.PlayerDeployPanel, false);

        if (!rule.TryPlaceUnitInBattleZone(unit))
        {
            Debug.LogWarning(
                $"[DeployUnit] バトル枠への配置に失敗: {unit.Data.cardName} → {recipient}");
            return false;
        }

        if (recipient == PlayerType.Player)
        {
            if (fromHand)
            {
                playerHandCards.Remove(unit.Data);
                NotifyLocalPlayerHandDeckSnapshotAfterHandListChange();
            }

            if (!playerBattleZoneCards.Contains(unit))
            {
                playerBattleZoneCards.Add(unit);
            }
        }
        else
        {
            if (fromHand)
            {
                enemyHandCards.Remove(unit.Data);
            }

            if (!enemyBattleZoneCards.Contains(unit))
            {
                enemyBattleZoneCards.Add(unit);
            }
        }

        unit.SetEligibleForShieldZoneDeploy(false);
        unit.ResetRuntimeStatsFromData();
        unit.SetDeployedFromTrash(fromTrash);
        AssignBattleInstanceIdIfNeeded(unit);
        ApplyUnitDeployFieldAttackState(unit);
        ApplyPilotMountFieldAurasToDeployedUnit(unit, recipient);
        // トークン等の効果配置直後にも、ガンダム等の自ターン盤面バフをかけ直す
        RefreshAllFieldOwnerTurnPassives();

        void FinishDeploySettle()
        {
            NotifyAllyUnitDeployed(recipient, unit, () =>
            {
                RefreshAllHandsConditionalOnHandAuto();
                onSettled?.Invoke();
            });
        }

        if (triggerOnPlayed)
        {
            TriggerOnPlayedEffects(unit, recipient, FinishDeploySettle);
        }
        else
        {
            FinishDeploySettle();
        }

        if (!deployAsRested && ShouldForceNonTokenLowLevelUnitDeployRested(unit))
        {
            deployAsRested = true;
        }

        if (IsOnlineBattle() && !_applyingRemoteBattleAction)
        {
            // 破壊時トークン配備などは相手ターン中でも PlayCard 同期する
            bool allowOffTurn = IsResolvingBurstEffect
                || unit.IsTemporaryBurstBattleUnit
                || IsResolvingLocalOwnerOnDestroyedEffects();
            if (allowOffTurn || currentPlayerType == PlayerType.Player)
            {
                // REST は PlayCard.extras.deployAsRested で同期（EffectSync Rest の到着順レースを避ける）
                NotifyLocalPlayCardDeployed(
                    unit,
                    recipient,
                    allowOffTurnDeploy: allowOffTurn,
                    deployAsRested: deployAsRested,
                    replacedUnitInstanceId: replacedUnitInstanceId);
            }
        }

        if (deployAsRested)
        {
            ApplyDeployedUnitRestedState(unit);
        }

        Debug.Log(
            $"[DeployUnit] {unit.Data.cardName}(id:{unit.Data.id}) → {recipient} battle zone "
            + $"(triggerOnPlayed:{triggerOnPlayed} rested:{deployAsRested} "
            + $"replacedInst:{replacedUnitInstanceId})");
        return true;
    }

    /// <summary>配備直後に REST（アタック不可）にする。</summary>
    private static void ApplyDeployedUnitRestedState(CardController unit)
    {
        if (unit == null || unit.Data == null || !unit.Data.IsUnitLike())
        {
            return;
        }

        unit.SetUnitRestVisual(true);
        unit.SetAttackFlg(AttackFlg.False);
    }

    /// <summary>
    /// 【配備時】先頭が自身 REST なら、配備パケットに REST を載せる／ローカルも REST で出す。
    /// ガルスJ 等。後続のリンク時アクティブは EffectSync で上書きする。
    /// </summary>
    private bool ShouldApplyOnPlayedRestSelfAtDeploy(CardController unit, PlayerType ownerType)
    {
        if (unit == null || unit.Data == null || unit.Data.timedEffects == null)
        {
            return false;
        }

        EffectActivationContext activationContext = BuildActivationContext(ownerType, unit);
        for (int i = 0; i < unit.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = unit.Data.timedEffects[i];
            if (timed == null || !timed.IsOnFieldPlayedResolutionBlock() || !timed.HasResolvedEffects())
            {
                continue;
            }

            if (!timed.ShouldDeferActivationToRunTime()
                && !EffectActivationEvaluator.AreTimedConditionsMet(timed, activationContext))
            {
                continue;
            }

            IReadOnlyList<EffectData> effects = timed.GetResolvedEffects();
            if (effects == null)
            {
                continue;
            }

            for (int j = 0; j < effects.Count; j++)
            {
                EffectData effect = effects[j];
                if (effect == null)
                {
                    continue;
                }

                // 「レストしてもよい」は配備時点ではアクティブのまま。Yes 後に REST する。
                if (effect.optionalPlayerConfirm)
                {
                    return false;
                }

                return effect.type == EffectType.Rest && effect.target == TargetType.Self;
            }
        }

        return false;
    }

    private bool TryDeployTokenUnit(
        EffectData effect,
        int resolvedMagnitude,
        PlayerType sourceOwner,
        CardController sourceCard)
    {
        // 同期フォールバック（枠が空いているときのみ）。満杯時は CoDeployTokenUnitsWithCap を使う。
        if (effect == null || effect.deployUnitSource != DeployUnitSource.Token)
        {
            return false;
        }

        PlayerType recipient = ResolveDeployRecipientPlayerType(sourceOwner, effect);
        if (IsBattleZoneAtCapacity(recipient))
        {
            return false;
        }

        return TryDeployTokenUnitImmediate(effect, resolvedMagnitude, sourceOwner, sourceCard, recipient);
    }

    /// <summary>
    /// トークン配備先。内部 id 一致の UnitToken を優先し、同名ユニット（91 Sazabi 等）へ落とさない。
    /// Inspector で T-006 を 6 と入れた場合は公式 ID でも解決する。
    /// </summary>
    private static CardData ResolveDeployTokenCardData(int cardId)
    {
        if (cardId <= 0)
        {
            return null;
        }

        CardData[] all = Resources.LoadAll<CardData>("Data/Cards");
        if (all == null || all.Length == 0)
        {
            CardData fallback = DeckSettinObject.Instance != null
                ? DeckSettinObject.Instance.GetCardDataById(cardId)
                : null;
            return fallback != null && fallback.IsUnitLike() ? fallback : null;
        }

        CardData exactToken = null;
        CardData exactUnit = null;
        CardData officialToken = null;
        string paddedOfficial = cardId > 0 && cardId < 1000
            ? "T-" + cardId.ToString("000")
            : null;

        for (int i = 0; i < all.Length; i++)
        {
            CardData card = all[i];
            if (card == null || !card.IsUnitLike())
            {
                continue;
            }

            if (card.id == cardId)
            {
                if (card.IsUnitToken())
                {
                    exactToken = card;
                }
                else if (exactUnit == null)
                {
                    exactUnit = card;
                }
            }

            if (paddedOfficial != null
                && card.IsUnitToken()
                && string.Equals(card.gcgOfficialId, paddedOfficial, StringComparison.OrdinalIgnoreCase))
            {
                officialToken = card;
            }
        }

        CardData resolved = exactToken ?? officialToken ?? exactUnit;
        if (resolved == null)
        {
            return null;
        }

        resolved.EnsureFeaturesResolved();
        return resolved;
    }

    private bool TryDeployTokenUnitImmediate(
        EffectData effect,
        int resolvedMagnitude,
        PlayerType sourceOwner,
        CardController sourceCard,
        PlayerType recipient)
    {
        if (effect == null || effect.deployUnitSource != DeployUnitSource.Token)
        {
            return false;
        }

        int cardId = effect.deployCardId;
        if (cardId <= 0 && sourceCard?.Data != null && sourceCard.Data.type == Type.UnitToken)
        {
            cardId = sourceCard.Data.id;
        }

        CardData tokenData = ResolveDeployTokenCardData(cardId);
        if (tokenData == null || !tokenData.IsUnitLike())
        {
            Debug.LogWarning($"[DeployUnit] Unknown or non-unit token id:{cardId}");
            return false;
        }

        CardGameRule rule = ResolveDeployRecipientRule(recipient);
        if (rule?.PlayerDeployPanel == null)
        {
            return false;
        }

        int deployCount = effect.GetDeployUnitCount(resolvedMagnitude);
        int applied = 0;
        BeginOnlineEffectSyncBatch(sourceOwner);
        for (int i = 0; i < deployCount; i++)
        {
            if (IsBattleZoneAtCapacity(recipient))
            {
                break;
            }

            CardController spawned = InstantiateBattleUnit(tokenData, rule.PlayerDeployPanel);
            if (spawned == null)
            {
                break;
            }

            if (DeployUnitToBattleZone(
                    spawned,
                    recipient,
                    rule,
                    effect.deployUnitTriggerOnPlayed,
                    fromHand: false,
                    deployAsRested: effect.deployUnitAsRested,
                    bypassBattleZoneCap: true))
            {
                applied++;
            }
            else
            {
                Destroy(spawned.gameObject);
            }
        }

        FlushOnlineEffectSyncBatch();
        if (applied > 0)
        {
            RefreshSyncTurnEndRepairBonusesForSide(recipient);
        }

        Debug.Log(
            $"[Effect] DeployUnit Token x{applied}/{deployCount} id:{cardId} target:{effect.target} "
            + $"by cardId:{sourceCard?.Data?.id}");
        return applied > 0;
    }

    /// <summary>満杯時は置換 UI を挟み、Cancel ならそのトークン以降を出さない。</summary>
    /// <summary>味方ユニットトークン1体を選び、同種配備の元カードにする。</summary>
    private IEnumerator CoPickSingleAllyTokenForCopy(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect,
        System.Action<CardController> onPicked)
    {
        List<CardController> candidates = ResolveSelectableEffectTargets(sourceCard, ownerType, effect);
        if (candidates == null || candidates.Count == 0)
        {
            onPicked?.Invoke(null);
            yield break;
        }

        if (ownerType == PlayerType.Enemy && !RequiresInteractiveManualUnitSelectionUi(ownerType))
        {
            EnemyAiEffectPickContext pickCtx = BuildEnemyAiEffectPickContext(ownerType, sourceCard, null, null);
            onPicked?.Invoke(PickEnemyAiEffectTarget(effect, pickCtx, candidates) ?? candidates[0]);
            yield break;
        }

        bool done = false;
        CardController picked = null;
        OpenManualUnitTargetSelectionUI(
            sourceCard,
            ownerType,
            effect,
            candidates,
            attackingUnitInAttackFlow: null,
            chosen =>
            {
                picked = chosen;
                done = true;
            });

        while (!done)
        {
            yield return null;
        }

        onPicked?.Invoke(picked);
    }

    private IEnumerator CoDeployTokenUnitsWithCap(
        EffectData effect,
        int resolvedMagnitude,
        PlayerType sourceOwner,
        CardController sourceCard,
        Action onComplete)
    {
        if (effect == null || effect.deployUnitSource != DeployUnitSource.Token)
        {
            onComplete?.Invoke();
            yield break;
        }

        int cardId = effect.deployCardId;
        if (cardId <= 0 && effect.IsCopySelectedAllyTokenDeploy())
        {
            CardController pickedToken = null;
            yield return CoPickSingleAllyTokenForCopy(
                sourceCard,
                sourceOwner,
                effect,
                picked => pickedToken = picked);

            if (pickedToken?.Data == null || !pickedToken.Data.IsUnitToken())
            {
                Debug.Log("[DeployUnit] 同種トークン配備：選択なし");
                onComplete?.Invoke();
                yield break;
            }

            cardId = pickedToken.Data.id;
            SetEffectChainLastPickedTargets(new List<CardController> { pickedToken });
        }

        if (cardId <= 0 && sourceCard?.Data != null && sourceCard.Data.type == Type.UnitToken)
        {
            cardId = sourceCard.Data.id;
        }

        CardData tokenData = ResolveDeployTokenCardData(cardId);
        if (tokenData == null || !tokenData.IsUnitLike())
        {
            Debug.LogWarning($"[DeployUnit] Unknown or non-unit token id:{cardId}");
            onComplete?.Invoke();
            yield break;
        }

        PlayerType recipient = ResolveDeployRecipientPlayerType(sourceOwner, effect);
        CardGameRule rule = ResolveDeployRecipientRule(recipient);
        if (rule?.PlayerDeployPanel == null)
        {
            onComplete?.Invoke();
            yield break;
        }

        int deployCount = effect.GetDeployUnitCount(resolvedMagnitude);
        int applied = 0;
        BeginOnlineEffectSyncBatch(sourceOwner);
        for (int i = 0; i < deployCount; i++)
        {
            // 複数トークン連続配備は、前の相手確認待ちを潰さないよう完了を待つ
            if (IsOnlineBattle() && !_applyingRemoteBattleAction)
            {
                yield return CoInvokeAfterOnlineDeployConfirm(() => { });
            }

            bool slotReady = false;
            bool cancelled = false;
            yield return CoEnsureBattleZoneDeploySlot(
                recipient,
                sourceCard != null ? sourceCard : null,
                () => slotReady = true,
                () => cancelled = true);

            if (cancelled || !slotReady)
            {
                Debug.Log(
                    $"[DeployUnit] Token deploy cancelled at {i + 1}/{deployCount} "
                    + $"(battle zone cap) by cardId:{sourceCard?.Data?.id}");
                break;
            }

            int replacedUnitInstanceId = PeekPendingBattleZoneReplaceVictimInstanceId();

            // プレビュー用に一時スポーンせず、枠確保後に生成
            CardController spawned = InstantiateBattleUnit(tokenData, rule.PlayerDeployPanel);
            if (spawned == null)
            {
                break;
            }

            if (DeployUnitToBattleZone(
                    spawned,
                    recipient,
                    rule,
                    effect.deployUnitTriggerOnPlayed,
                    fromHand: false,
                    deployAsRested: effect.deployUnitAsRested,
                    bypassBattleZoneCap: true,
                    replacedUnitInstanceId: replacedUnitInstanceId))
            {
                applied++;
                if (IsOnlineBattle() && !_applyingRemoteBattleAction)
                {
                    yield return CoInvokeAfterOnlineDeployConfirm(() => { });
                }

                // ローカル側も Destroy 解放を1フレーム待ち、次の枠確保を安定させる
                yield return null;
                if (effect.deployUnitAsRested)
                {
                    ApplyDeployedUnitRestedState(spawned);
                }
            }
            else
            {
                Destroy(spawned.gameObject);
            }
        }

        FlushOnlineEffectSyncBatch();
        if (applied > 0)
        {
            RefreshSyncTurnEndRepairBonusesForSide(recipient);
        }

        SyncAllResourceViewsFromRule();
        Debug.Log(
            $"[Effect] DeployUnit Token x{applied}/{deployCount} id:{cardId} target:{effect.target} "
            + $"by cardId:{sourceCard?.Data?.id}");
        onComplete?.Invoke();
    }

    private bool TryDeployUnitFromTrashIndex(
        CardGameRule trashRule,
        PlayerType trashOwner,
        PlayerType recipient,
        int trashIndex,
        CardData data,
        bool triggerOnPlayed,
        bool deployAsRested,
        bool payCost = false,
        PlayerType payCostOwner = PlayerType.Player,
        Action onSettled = null,
        CardController effectSource = null)
    {
        if (trashRule == null)
        {
            return false;
        }

        IReadOnlyList<int> trashIds = trashRule.GetTrashCardIds();
        if (trashIndex < 0 || trashIndex >= trashIds.Count)
        {
            return false;
        }

        CardData resolved = data ?? DeckSettinObject.Instance.GetCardDataById(trashIds[trashIndex]);
        if (resolved == null || !resolved.IsUnitLike())
        {
            return false;
        }

        if (payCost && !TryPayCardDataDeployCost(payCostOwner, resolved))
        {
            return false;
        }

        if (payCost)
        {
            NotifyGd04129PaidToDeployUnitByEffect(payCostOwner, effectSource, resolved);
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

        CardGameRule deployRule = ResolveDeployRecipientRule(recipient);
        CardController spawned = InstantiateBattleUnit(resolved, deployRule.PlayerDeployPanel);
        if (spawned == null)
        {
            trashRule.AddCardToTrash(removedId);
            return false;
        }

        return DeployUnitToBattleZone(
            spawned,
            recipient,
            deployRule,
            triggerOnPlayed,
            fromHand: false,
            fromTrash: true,
            deployAsRested: deployAsRested,
            bypassBattleZoneCap: true,
            onSettled: onSettled);
    }

    private IEnumerator CoTryDeployUnitFromTrashIndexWithCap(
        CardController sourcePreview,
        CardGameRule trashRule,
        PlayerType trashOwner,
        PlayerType recipient,
        int trashIndex,
        CardData data,
        bool triggerOnPlayed,
        bool deployAsRested,
        bool payCost,
        PlayerType payCostOwner,
        Action<bool> onDone)
    {
        bool slotReady = false;
        bool cancelled = false;
        yield return CoEnsureBattleZoneDeploySlot(
            recipient,
            sourcePreview,
            () => slotReady = true,
            () => cancelled = true);
        if (cancelled || !slotReady)
        {
            onDone?.Invoke(false);
            yield break;
        }

        bool settled = false;
        bool ok = TryDeployUnitFromTrashIndex(
            trashRule,
            trashOwner,
            recipient,
            trashIndex,
            data,
            triggerOnPlayed,
            deployAsRested,
            payCost,
            payCostOwner,
            () => settled = true,
            sourcePreview);
        if (!ok)
        {
            onDone?.Invoke(false);
            yield break;
        }

        yield return new WaitUntil(() => settled);
        onDone?.Invoke(true);
    }

    private void ApplyDeployUnitFromTrashAuto(
        CardGameRule trashRule,
        PlayerType trashOwner,
        PlayerType recipient,
        List<TrashExileCandidate> candidates,
        int pickCount,
        bool triggerOnPlayed,
        bool deployAsRested,
        bool payCost,
        PlayerType payCostOwner,
        CardController effectSource = null)
    {
        List<TrashExileCandidate> ordered = new List<TrashExileCandidate>(candidates);
        ordered.Sort((a, b) => b.TrashIndex.CompareTo(a.TrashIndex));
        int deployed = 0;
        for (int i = 0; i < ordered.Count && deployed < pickCount; i++)
        {
            if (IsBattleZoneAtCapacity(recipient))
            {
                break;
            }

            TrashExileCandidate candidate = ordered[i];
            if (TryDeployUnitFromTrashIndex(
                trashRule,
                trashOwner,
                recipient,
                candidate.TrashIndex,
                candidate.Data,
                triggerOnPlayed,
                deployAsRested,
                payCost,
                payCostOwner,
                effectSource: effectSource))
            {
                deployed++;
            }
        }
    }

    private IEnumerator CoApplyDeployUnitFromTrashAutoWithCap(
        CardController sourcePreview,
        CardGameRule trashRule,
        PlayerType trashOwner,
        PlayerType recipient,
        List<TrashExileCandidate> candidates,
        int pickCount,
        bool triggerOnPlayed,
        bool deployAsRested,
        bool payCost,
        PlayerType payCostOwner,
        Action onComplete)
    {
        List<TrashExileCandidate> ordered = new List<TrashExileCandidate>(candidates);
        ordered.Sort((a, b) => b.TrashIndex.CompareTo(a.TrashIndex));
        int deployed = 0;
        for (int i = 0; i < ordered.Count && deployed < pickCount; i++)
        {
            TrashExileCandidate candidate = ordered[i];
            bool ok = false;
            yield return CoTryDeployUnitFromTrashIndexWithCap(
                sourcePreview,
                trashRule,
                trashOwner,
                recipient,
                candidate.TrashIndex,
                candidate.Data,
                triggerOnPlayed,
                deployAsRested,
                payCost,
                payCostOwner,
                result => ok = result);
            if (!ok)
            {
                break;
            }

            deployed++;
        }

        onComplete?.Invoke();
    }

    private void ApplyDeployUnitEffect(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect,
        Action onComplete = null)
    {
        if (effect == null || effect.type != EffectType.DeployUnit)
        {
            onComplete?.Invoke();
            return;
        }

        int magnitude = ResolveEffectMagnitude(effect, ownerType, sourceCard);
        int deployCount = effect.GetDeployUnitCount(magnitude);
        if (deployCount <= 0)
        {
            onComplete?.Invoke();
            return;
        }

        switch (effect.deployUnitSource)
        {
            case DeployUnitSource.Token:
                StartCoroutine(CoDeployTokenUnitsWithCap(
                    effect,
                    magnitude,
                    ownerType,
                    sourceCard,
                    () =>
                    {
                        SyncAllResourceViewsFromRule();
                        onComplete?.Invoke();
                    }));
                return;

            case DeployUnitSource.Hand:
                ApplyDeployUnitFromHandEffect(sourceCard, ownerType, effect, deployCount, onComplete);
                return;

            case DeployUnitSource.Trash:
                ApplyDeployUnitFromTrashEffect(sourceCard, ownerType, effect, deployCount, onComplete);
                return;

            default:
                onComplete?.Invoke();
                return;
        }
    }

    private void ApplyDeployUnitFromHandEffect(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect,
        int deployCount,
        Action onComplete)
    {
        PlayerType recipient = ResolveDeployRecipientPlayerType(ownerType, effect);
        List<CardController> candidates = CollectHandDeployCandidates(recipient, effect);
        if (candidates.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        if (ownerType == PlayerType.Enemy)
        {
            StartCoroutine(CoDeployUnitsFromHandWithCap(
                sourceCard,
                ownerType,
                recipient,
                effect,
                candidates,
                deployCount,
                onComplete));
            return;
        }

        // 「してもよい」は候補1枚でも選択／スキップ UI を出す
        if (!effect.RequiresDeployUnitZoneSelection()
            && candidates.Count == 1
            && !effect.optionalPlayerConfirm)
        {
            StartCoroutine(CoDeployUnitsFromHandWithCap(
                sourceCard,
                ownerType,
                recipient,
                effect,
                new List<CardController> { candidates[0] },
                1,
                onComplete));
            return;
        }

        StartCoroutine(ShowDeployUnitFromHandSelectionCoroutine(
            sourceCard,
            ownerType,
            recipient,
            effect,
            candidates,
            deployCount,
            onComplete));
    }

    private IEnumerator CoDeployUnitsFromHandWithCap(
        CardController sourceCard,
        PlayerType ownerType,
        PlayerType recipient,
        EffectData effect,
        List<CardController> orderedCandidates,
        int deployCount,
        Action onComplete)
    {
        if (orderedCandidates == null || orderedCandidates.Count == 0 || effect == null)
        {
            onComplete?.Invoke();
            yield break;
        }

        CardGameRule rule = ResolveDeployRecipientRule(recipient);
        int deployed = 0;
        BeginOnlineEffectSyncBatch(ownerType);
        for (int i = 0; i < orderedCandidates.Count && deployed < deployCount; i++)
        {
            CardController pick = orderedCandidates[i];
            if (pick == null)
            {
                continue;
            }

            bool slotReady = false;
            bool cancelled = false;
            yield return CoEnsureBattleZoneDeploySlot(
                recipient,
                pick,
                () => slotReady = true,
                () => cancelled = true);
            if (cancelled || !slotReady)
            {
                break;
            }

            bool settled = false;
            if (DeployUnitToBattleZone(
                    pick,
                    recipient,
                    rule,
                    effect.deployUnitTriggerOnPlayed,
                    fromHand: true,
                    bypassBattleZoneCap: true,
                    onSettled: () => settled = true))
            {
                yield return new WaitUntil(() => settled);
                deployed++;
            }
        }

        FlushOnlineEffectSyncBatch();
        SyncAllResourceViewsFromRule();
        onComplete?.Invoke();
    }

    private void ApplyDeployUnitFromTrashEffect(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect,
        int deployCount,
        Action onComplete)
    {
        CardGameRule trashRule = ResolveTrashRuleForEffect(ownerType, effect);
        if (trashRule == null)
        {
            onComplete?.Invoke();
            return;
        }

        PlayerType trashOwner = effect.target == TargetType.EnemyPlayer
            ? (ownerType == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player)
            : ownerType;
        PlayerType recipient = ResolveDeployRecipientPlayerType(ownerType, effect);
        List<TrashExileCandidate> candidates = CollectTrashDeployCandidates(trashRule, effect);
        if (effect.deployUnitPayCost)
        {
            candidates = FilterAffordableTrashDeployCandidates(ownerType, candidates);
        }

        if (candidates.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        int pickCount = Mathf.Min(deployCount, candidates.Count);
        bool payCost = effect.deployUnitPayCost;
        if (ownerType == PlayerType.Enemy)
        {
            BeginOnlineEffectSyncBatch(ownerType);
            StartCoroutine(CoApplyDeployUnitFromTrashAutoWithCap(
                sourceCard,
                trashRule,
                trashOwner,
                recipient,
                candidates,
                pickCount,
                effect.deployUnitTriggerOnPlayed,
                effect.deployUnitAsRested,
                payCost,
                ownerType,
                () =>
                {
                    FlushOnlineEffectSyncBatch();
                    SyncAllResourceViewsFromRule();
                    InvokeAfterOnlineDeployConfirmIfNeeded(onComplete);
                }));
            return;
        }

        void BeginTrashSelection()
        {
            // 「してもよい」は候補1枚でも選択／スキップ UI を出す（自動配備しない）
            if (!effect.optionalPlayerConfirm && candidates.Count == 1 && pickCount == 1)
            {
                BeginOnlineEffectSyncBatch(ownerType);
                StartCoroutine(CoTryDeployUnitFromTrashIndexWithCap(
                    sourceCard,
                    trashRule,
                    trashOwner,
                    recipient,
                    candidates[0].TrashIndex,
                    candidates[0].Data,
                    effect.deployUnitTriggerOnPlayed,
                    effect.deployUnitAsRested,
                    payCost,
                    ownerType,
                    _ =>
                    {
                        FlushOnlineEffectSyncBatch();
                        SyncAllResourceViewsFromRule();
                        InvokeAfterOnlineDeployConfirmIfNeeded(onComplete);
                    }));
                return;
            }

            StartCoroutine(ShowDeployUnitFromTrashSelectionCoroutine(
                sourceCard,
                trashRule,
                ownerType,
                trashOwner,
                recipient,
                effect,
                candidates,
                pickCount,
                () => InvokeAfterOnlineDeployConfirmIfNeeded(onComplete)));
        }

        if (effect.optionalPlayerConfirm)
        {
            TryBeginOptionalConfirmedEffect(
                sourceCard,
                ownerType,
                effect,
                onAccepted: BeginTrashSelection,
                onDeclined: () => onComplete?.Invoke());
            return;
        }

        BeginTrashSelection();
    }

    /// <summary>
    /// オンライン配備の「カード確認待ち」が終わるまで onComplete を遅延する。
    /// OnAttack → アクションステップへ進む前に確認を完了させ、フリーズを防ぐ。
    /// </summary>
    private void InvokeAfterOnlineDeployConfirmIfNeeded(Action onComplete)
    {
        if (onComplete == null)
        {
            return;
        }

        if (!IsOnlineBattle()
            || _applyingRemoteBattleAction
            || (!isOnlineOpponentCardConfirmWaitOpen
                && _pendingCommandPlayRevealRequestId <= 0))
        {
            onComplete.Invoke();
            return;
        }

        StartCoroutine(CoInvokeAfterOnlineDeployConfirm(onComplete));
    }

    private IEnumerator CoInvokeAfterOnlineDeployConfirm(Action onComplete)
    {
        int requestId = _pendingCommandPlayRevealRequestId;
        const float timeoutSeconds = 45f;
        float deadline = Time.realtimeSinceStartup + timeoutSeconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            bool stillWaiting = isOnlineOpponentCardConfirmWaitOpen
                || (requestId > 0
                    && _pendingCommandPlayRevealRequestId == requestId
                    && !_commandPlayRevealRemoteCompleteReceived);
            if (!stillWaiting)
            {
                break;
            }

            yield return null;
        }

        if (isOnlineOpponentCardConfirmWaitOpen
            || (requestId > 0
                && _pendingCommandPlayRevealRequestId == requestId
                && !_commandPlayRevealRemoteCompleteReceived))
        {
            Debug.LogWarning(
                $"[DeployUnit] Opponent card confirm timeout ({timeoutSeconds}s) — continue attack flow. "
                + $"requestId:{requestId}");
            CloseOnlineOpponentCardConfirmWaitOverlay();
            ClearPendingOpponentCardConfirmRequest();
        }

        onComplete?.Invoke();
    }

    private List<TrashExileCandidate> FilterAffordableTrashDeployCandidates(
        PlayerType ownerType,
        List<TrashExileCandidate> candidates)
    {
        List<TrashExileCandidate> result = new List<TrashExileCandidate>();
        if (candidates == null)
        {
            return result;
        }

        for (int i = 0; i < candidates.Count; i++)
        {
            TrashExileCandidate c = candidates[i];
            if (c.Data != null && CanAffordCardDataDeployCost(ownerType, c.Data))
            {
                result.Add(c);
            }
        }

        return result;
    }

    private IEnumerator ShowDeployUnitFromHandSelectionCoroutine(
        CardController sourceCard,
        PlayerType ownerType,
        PlayerType recipient,
        EffectData effect,
        List<CardController> candidates,
        int deployCount,
        Action onComplete)
    {
        if (candidates == null || candidates.Count == 0 || CardImagePrefab == null)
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

        bool resolved = false;
        DestroyActiveOnActionPopupIfAny();
        GameObject root = new GameObject(
            "DeployUnitFromHandSelect",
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

        TextMeshProUGUI title = root.CreateChildTextCustom("DeployHandTitle", UIAnchor.TopCenter, 760, 48);
        title.text = FormatDeployUnitFromHandSelectionTitle(effect);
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
            for (int i = 0; i < candidates.Count; i++)
            {
                CardController candidate = candidates[i];
                if (candidate?.Data == null)
                {
                    continue;
                }

                GameObject go = Instantiate(CardImagePrefab, content);
                CardController display = go.GetComponent<CardController>();
                if (display != null)
                {
                    display.SetUp(candidate.Data, _ => { });
                    display.ApplyFieldUnitPickPreview(candidate);
                    go.transform.localScale = new Vector3(0.4f, 0.4f, 1f);
                }

                Button pickBtn = go.GetComponent<Button>();
                if (pickBtn == null)
                {
                    pickBtn = go.AddComponent<Button>();
                }

                CardController pickedRef = candidate;
                pickBtn.onClick.AddListener(() =>
                {
                    if (resolved)
                    {
                        return;
                    }

                    resolved = true;
                    Destroy(root);
                    activeOnActionPopupRoot = null;
                    isOnActionPopupOpen = false;

                    EnsureBattleZoneDeploySlotThen(
                        recipient,
                        pickedRef,
                        () =>
                        {
                            BeginOnlineEffectSyncBatch(ownerType);
                            bool placed = DeployUnitToBattleZone(
                                pickedRef,
                                recipient,
                                ResolveDeployRecipientRule(recipient),
                                effect.deployUnitTriggerOnPlayed,
                                fromHand: true,
                                bypassBattleZoneCap: true,
                                onSettled: () =>
                                {
                                    FlushOnlineEffectSyncBatch();
                                    SyncAllResourceViewsFromRule();
                                    onComplete?.Invoke();
                                });
                            if (!placed)
                            {
                                FlushOnlineEffectSyncBatch();
                                SyncAllResourceViewsFromRule();
                                onComplete?.Invoke();
                            }
                        },
                        () => onComplete?.Invoke());
                });
            }
        }

        Button cancel = root.CreateChildButton(GameLocale.T("キャンセル", "Cancel"));
        RectTransform cancelRt = cancel.GetComponent<RectTransform>();
        cancelRt.sizeDelta = new Vector2(160f, 44f);
        cancelRt.anchorMin = new Vector2(0.5f, 0f);
        cancelRt.anchorMax = new Vector2(0.5f, 0f);
        cancelRt.pivot = new Vector2(0.5f, 0f);
        cancelRt.anchoredPosition = new Vector2(0f, 36f);
        cancel.onClick.AddListener(() =>
        {
            if (resolved)
            {
                return;
            }

            resolved = true;
            Destroy(root);
            activeOnActionPopupRoot = null;
            isOnActionPopupOpen = false;
            onComplete?.Invoke();
        });

        yield return new WaitUntil(() => resolved || root == null);
        if (!resolved)
        {
            onComplete?.Invoke();
        }
    }

    private IEnumerator ShowDeployUnitFromTrashSelectionCoroutine(
        CardController sourceCard,
        CardGameRule trashRule,
        PlayerType ownerType,
        PlayerType trashOwner,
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

            // optionalPlayerConfirm 時は1枚でも UI（スキップ可）を出す
            if (available.Count == 1 && (effect == null || !effect.optionalPlayerConfirm))
            {
                TrashExileCandidate only = available[0];
                bool autoDone = false;
                bool autoOk = false;
                yield return CoTryDeployUnitFromTrashIndexWithCap(
                    sourceCard,
                    trashRule,
                    trashOwner,
                    recipient,
                    only.TrashIndex,
                    only.Data,
                    effect.deployUnitTriggerOnPlayed,
                    effect.deployUnitAsRested,
                    effect.deployUnitPayCost,
                    ownerType,
                    ok =>
                    {
                        autoOk = ok;
                        autoDone = true;
                    });
                yield return new WaitUntil(() => autoDone);
                if (autoOk)
                {
                    usedTrashIndices.Add(only.TrashIndex);
                    remaining--;
                }
                else
                {
                    remaining = 0;
                }

                SyncAllResourceViewsFromRule();
                continue;
            }

            bool pickedThisRound = false;
            bool trashCapResolved = false;
            DestroyActiveOnActionPopupIfAny();
            GameObject root = new GameObject(
                "DeployUnitFromTrashSelect",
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

            TextMeshProUGUI title = root.CreateChildTextCustom("DeployTrashTitle", UIAnchor.TopCenter, 760, 48);
            if (effect != null && effect.optionalPlayerConfirm)
            {
                title.SetLocalizedText(
                    $"トラッシュから配備（してもよい・残り{remaining}枚）",
                    $"Deploy from Trash (optional, {remaining} left)");
            }
            else
            {
                title.SetLocalizedText(
                    $"トラッシュから配備 ({remaining}枚)",
                    $"Deploy from Trash ({remaining} left)");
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
                    CardData dataRef = data;
                    pickBtn.onClick.AddListener(() =>
                    {
                        if (pickedThisRound)
                        {
                            return;
                        }

                        pickedThisRound = true;
                        Destroy(root);
                        activeOnActionPopupRoot = null;
                        isOnActionPopupOpen = false;

                        StartCoroutine(CoTryDeployUnitFromTrashIndexWithCap(
                            sourceCard,
                            trashRule,
                            trashOwner,
                            recipient,
                            trashIndex,
                            dataRef,
                            effect.deployUnitTriggerOnPlayed,
                            effect.deployUnitAsRested,
                            effect.deployUnitPayCost,
                            ownerType,
                            ok =>
                            {
                                if (ok)
                                {
                                    usedTrashIndices.Add(trashIndex);
                                    remaining--;
                                }
                                else
                                {
                                    // 満杯置換 Cancel → この配備は行わない
                                    remaining = 0;
                                }

                                SyncAllResourceViewsFromRule();
                                trashCapResolved = true;
                            }));
                    });
                }
            }

            if (effect != null && effect.optionalPlayerConfirm)
            {
                Button skip = root.CreateChildButton(GameLocale.T("スキップ", "Skip"));
                RectTransform skipRt = skip.GetComponent<RectTransform>();
                skipRt.sizeDelta = new Vector2(160f, 44f);
                skipRt.anchorMin = new Vector2(0.5f, 0f);
                skipRt.anchorMax = new Vector2(0.5f, 0f);
                skipRt.pivot = new Vector2(0.5f, 0f);
                skipRt.anchoredPosition = new Vector2(0f, 36f);
                skip.onClick.AddListener(() =>
                {
                    if (pickedThisRound)
                    {
                        return;
                    }

                    pickedThisRound = true;
                    remaining = 0;
                    trashCapResolved = true;
                    Destroy(root);
                    activeOnActionPopupRoot = null;
                    isOnActionPopupOpen = false;
                });
            }

            yield return new WaitUntil(() => pickedThisRound);
            yield return new WaitUntil(() => trashCapResolved);
        }

        onComplete?.Invoke();
    }

    private static bool IsOnAttackNonCombatEffect(EffectData effect)
    {
        if (effect == null)
        {
            return false;
        }

        // 戦闘中の AP/HP 修飾:
        // - UntilEndOfBattle Self → ストライク加算のみ（ComputeOnAttackSelfApBonus）
        // - UntilEndOfTurn Self → 盤面付与（プレコンバット）。このターン中の AP+1 等。
        // - UntilEndOfTurn AllyUnit → 選択 UI 付き盤面付与（GD06-026 等）。
        if (effect.type == EffectType.Buff || effect.type == EffectType.Debuff)
        {
            if (effect.duration == EffectDuration.UntilEndOfTurn
                && (effect.target == TargetType.Self || effect.target.IsAllyUnitPickTarget()))
            {
                return true;
            }

            // GD06-096 等: このバトル中の敵全体デバフは攻撃前チェーンで解決する
            if (effect.duration == EffectDuration.UntilEndOfBattle
                && (effect.target == TargetType.EnemyAllUnits || effect.target == TargetType.AllyAllUnits))
            {
                return true;
            }

            return false;
        }

        // 《リペア》付与は戦闘交換ではなく攻撃前に解決する。
        if (effect.type == EffectType.GrantTurnEndRepair)
        {
            return true;
        }

        // 【アタック時】《高機動》はブロック判定の前に攻撃ユニットへ付与する（ST03-011 等）。
        if (effect.type == EffectType.HighMobility
            && (effect.duration == EffectDuration.UntilEndOfTurn
                || effect.duration == EffectDuration.UntilEndOfBattle))
        {
            return true;
        }

        if ((effect.type == EffectType.Damage || effect.type == EffectType.GrantBreach)
            && effect.target == TargetType.Self)
        {
            return true;
        }

        if (effect.type == EffectType.DeployUnit
            || effect.type == EffectType.ExileFromTrash
            || effect.type == EffectType.ReturnFromTrashToDeckAndShuffle
            || effect.type == EffectType.ReturnFromTrashToDeckAndShuffle
            || effect.type == EffectType.Draw
            || effect.type == EffectType.MillTopToTrash
            || effect.type == EffectType.ExileFromDeck
            || effect.type == EffectType.Look
            || effect.type == EffectType.ActivateMountedCardOnMain
            || effect.type == EffectType.ActivateMountedCardOnAction
            || effect.type == EffectType.ActivateResource
            || effect.type == EffectType.ActivateTrashSpecialMoveThenExile
            // 自分のセットパイロットを戻す効果だけ攻撃前チェーン。相手パイロット指定は選択 UI へ。
            || (effect.type == EffectType.ReturnMountedPilotToHand
                && !effect.target.IsOpponentUnitTarget())
            || ((effect.type == EffectType.Damage)
                && (effect.target == TargetType.EnemyPlayer || effect.target == TargetType.SelfPlayer)))
        {
            return true;
        }

        // 条件付き《先制攻撃》は戦闘交換時に再評価（ZnO 等）。OnAttack 付与経路に載せない。
        if (effect.type == EffectType.FirstStrike)
        {
            return false;
        }

        // GrantAttackFlag は TryOpenOnAttackAllyGrantAttackFlagSelection で攻撃前に解決。
        if (effect.type == EffectType.GrantAttackFlag)
        {
            return false;
        }

        return !effect.target.IsOpponentUnitTarget() && !effect.type.UsesTargetCountValue();
    }

    private static bool TimedBlockNeedsOnAttackPreCombatResolution(TimedEffectData timed)
    {
        if (timed == null || !timed.HasResolvedEffects())
        {
            return false;
        }

        IReadOnlyList<EffectData> effects = timed.GetResolvedEffects();
        for (int i = 0; i < effects.Count; i++)
        {
            // 相手ユニット選択の後続（自身ダメージ等）は敵選択パネルで解決する。
            if (IsOnAttackNonCombatEffect(effects[i])
                && !IsOnAttackFollowUpAfterOpponentUnitEffect(effects, i))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 同一 OnAttack ブロックで、相手ユニット対象より後にある Self 等の効果か。
    /// GD04-052 のように「選んでもよい。それと自身にダメージ」を、選択後に解決するために使う。
    /// </summary>
    private static bool IsOnAttackFollowUpAfterOpponentUnitEffect(
        IReadOnlyList<EffectData> effects,
        int index)
    {
        if (effects == null || index <= 0 || index >= effects.Count)
        {
            return false;
        }

        EffectData current = effects[index];
        if (current == null
            || current.target.IsOpponentUnitTarget()
            || current.type.UsesTargetCountValue())
        {
            return false;
        }

        for (int i = 0; i < index; i++)
        {
            EffectData prior = effects[i];
            if (prior != null
                && (prior.target.IsOpponentUnitTarget() || prior.type.UsesTargetCountValue()))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 相手ユニットを選んだ直後に、同じ OnAttack の自身ダメージ後続を解決する。
    /// GD04-052：選んだ相手と、このユニットの両方へダメージする。
    /// </summary>
    private void ApplyOnAttackSelfDamageFollowUpsAfterEnemyPick(
        CardController sourceCard,
        CardController attacker,
        PlayerType attackerOwner,
        EffectData pickedEffect)
    {
        if (sourceCard?.Data?.timedEffects == null || attacker == null || pickedEffect == null)
        {
            return;
        }

        EffectActivationContext activationContext = BuildOnAttackActivationContext(attackerOwner, attacker);
        bool appliedAny = false;
        for (int i = 0; i < sourceCard.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = sourceCard.Data.timedEffects[i];
            if (timed == null || timed.timing != EffectTiming.OnAttack || !timed.HasResolvedEffects())
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, activationContext))
            {
                continue;
            }

            IReadOnlyList<EffectData> effects = timed.GetResolvedEffects();
            int pickedIndex = -1;
            for (int j = 0; j < effects.Count; j++)
            {
                if (effects[j] == pickedEffect)
                {
                    pickedIndex = j;
                    break;
                }
            }

            if (pickedIndex < 0)
            {
                continue;
            }

            for (int j = pickedIndex + 1; j < effects.Count; j++)
            {
                EffectData followUp = effects[j];
                if (followUp == null
                    || followUp.type != EffectType.Damage
                    || followUp.target != TargetType.Self
                    || !IsOnAttackFollowUpAfterOpponentUnitEffect(effects, j))
                {
                    continue;
                }

                if (!ShouldApplyChainedEffect(followUp, activationContext, "OnAttackSelfDamageFollowUp"))
                {
                    continue;
                }

                ApplyEffect(sourceCard, attackerOwner, followUp);
                appliedAny = true;
                Debug.Log(
                    $"[OnAttack] 相手ユニット選択直後に自身ダメージを解決 "
                    + $"({attacker.Data?.cardName} HP:{attacker.CurrentHp})");
            }
        }

        if (appliedAny)
        {
            _onAttackSelfDamageFollowUpAppliedAttacker = attacker;
            attacker.RefreshBattleStatOverlayAfterEffectDamage();
        }
    }

    private readonly struct OnAttackEffectSource
    {
        public OnAttackEffectSource(CardController source, PlayerType owner)
        {
            Source = source;
            Owner = owner;
        }

        public CardController Source { get; }
        public PlayerType Owner { get; }
    }

    private List<OnAttackEffectSource> BuildOnAttackEffectSources(CardController attacker, PlayerType attackerOwner)
    {
        List<OnAttackEffectSource> list = new List<OnAttackEffectSource>();
        if (attacker != null && attacker.Data != null)
        {
            list.Add(new OnAttackEffectSource(attacker, attackerOwner));
        }

        if (attacker?.MountedPilot != null && attacker.MountedPilot.Data != null)
        {
            list.Add(new OnAttackEffectSource(attacker.MountedPilot, attackerOwner));
        }

        return list;
    }

    private List<TimedEffectData> CollectOnAttackPreCombatBlocksForSource(
        CardController source,
        CardController attacker,
        PlayerType attackerOwner)
    {
        List<TimedEffectData> blocks = new List<TimedEffectData>();
        if (source?.Data?.timedEffects == null || attacker == null)
        {
            return blocks;
        }

        // Master Gundam 本体の timedEffects だけ専用パスへ（搭乗パイロットは収集する）
        if (ShouldSkipMasterGundamInGenericOnAttack(source))
        {
            return blocks;
        }

        EffectActivationContext ctx = BuildOnAttackActivationContext(attackerOwner, attacker);
        for (int i = 0; i < source.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = source.Data.timedEffects[i];
            if (timed == null || timed.timing != EffectTiming.OnAttack || !timed.HasResolvedEffects())
            {
                continue;
            }

            if (!TimedBlockNeedsOnAttackPreCombatResolution(timed))
            {
                continue;
            }

            if (timed.oncePerTurn && HasUsedPaidActivationThisTurn(attackerOwner, source, i))
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, ctx))
            {
                continue;
            }

            if (!ShouldOfferOnAttackReturnFromTrashBlock(attacker, attackerOwner, timed))
            {
                continue;
            }

            blocks.Add(timed);
        }

        return blocks;
    }

    private List<TimedEffectData> CollectOnAttackPreCombatBlocks(
        CardController attacker,
        PlayerType attackerOwner)
    {
        List<TimedEffectData> blocks = new List<TimedEffectData>();
        List<OnAttackEffectSource> sources = BuildOnAttackEffectSources(attacker, attackerOwner);
        for (int si = 0; si < sources.Count; si++)
        {
            blocks.AddRange(CollectOnAttackPreCombatBlocksForSource(
                sources[si].Source,
                attacker,
                attackerOwner));
        }

        return blocks;
    }

    /// <summary>攻撃宣言時に DeployUnit 等の非戦闘 OnAttack 効果を解決する。解決が必要なら true。</summary>
    private bool TryBeginOnAttackPreCombatEffectChain(
        CardController attacker,
        PlayerType attackerOwner,
        Action onResolved)
    {
        if (attacker == null)
        {
            return false;
        }

        if (HasOnAttackPreCombatEffectsBeenApplied(attacker))
        {
            return false;
        }

        if (IsOnAttackPreCombatChainInProgress(attacker))
        {
            Debug.Log(
                "[OnAttackPreCombat] Chain already in progress — skip duplicate "
                + $"(cardId:{attacker.Data?.id})");
            return true;
        }

        if (IsOnAttackTrashReturnEffectConsumedForAttack(attacker))
        {
            Debug.Log(
                "[OnAttackPreCombat] Trash-return effect already consumed this attack — skip chain "
                + $"(cardId:{attacker.Data?.id})");
            return false;
        }

        if (IsOnAttackTrashReturnAttackTracking(attacker)
            && !HasOnAttackPreCombatEffectsBeenApplied(attacker))
        {
            Debug.Log(
                "[OnAttackPreCombat] OnAttack chain already in progress — skip duplicate "
                + $"(cardId:{attacker.Data?.id})");
            return true;
        }

        _suppressOnAttackReturnToDeckBottomAfterFailedDiscard = false;
        List<TimedEffectData> unitBlocks = CollectOnAttackPreCombatBlocksForSource(
            attacker,
            attacker,
            attackerOwner);
        CardController pilot = attacker.MountedPilot;
        List<TimedEffectData> pilotBlocks = CollectOnAttackPreCombatBlocksForSource(
            pilot,
            attacker,
            attackerOwner);
        if (unitBlocks.Count == 0 && pilotBlocks.Count == 0)
        {
            return false;
        }

        Debug.Log(
            $"[OnAttackPreCombat] Start unitBlocks:{unitBlocks.Count} pilotBlocks:{pilotBlocks.Count} "
            + $"attacker:{attacker.Data?.cardName}(id:{attacker.Data?.id}) "
            + $"pilot:{pilot?.Data?.cardName ?? "none"}");

        BeginOnAttackTrashReturnAttackTracking(attacker);
        _onAttackPreCombatChainInProgressAttackerId = attacker.GetEntityId();
        _pendingOnAttackPreCombatResolvedAttacker = attacker;
        // 前攻撃の観測リークで「除外しなくてもダメージ」が他ユニット／翌ターンへ残らないようルートを毎回新規にする。
        BeginEffectChainObservationScope(forceNewRoot: true);

        void FinishPreCombat()
        {
            EndEffectChainObservationScope();
            MarkOnAttackPreCombatEffectsApplied(attacker);
            _onAttackPreCombatCompletedAttacker = attacker;
            _onAttackPreCombatChainInProgressAttackerId = default;
            // 打撃／OnAction 中の溢れ防止判定に影響しないよう、プレコンバット終了時にクリア
            ClearOnAttackPreCombatResolvedState();
            onResolved?.Invoke();
        }

        ResolveUnitPilotEffectOrder(
            attackerOwner,
            attacker,
            pilot,
            unitBlocks,
            pilotBlocks,
            attacker.Data,
            ordered =>
            {
                if (ordered == null || ordered.Count == 0)
                {
                    FinishPreCombat();
                    return;
                }

                RunOrderedOnAttackPreCombatEntries(
                    attacker,
                    attackerOwner,
                    ordered,
                    0,
                    FinishPreCombat);
            },
            autoPilotFirst: false,
            titleJa: "アタック時効果の解決順を選択",
            titleEn: "Choose On Attack effect order",
            entrySelectable: (source, blocks) =>
                IsOnAttackPreCombatSourceSelectable(attacker, attackerOwner, source, blocks));
        return true;
    }

    private void RunOrderedOnAttackPreCombatEntries(
        CardController attacker,
        PlayerType attackerOwner,
        List<UnitPilotEffectOrderEntry> ordered,
        int index,
        Action onComplete)
    {
        if (ordered == null || index >= ordered.Count)
        {
            onComplete?.Invoke();
            return;
        }

        UnitPilotEffectOrderEntry entry = ordered[index];
        if (entry == null || entry.Source == null || entry.Blocks == null || entry.Blocks.Count == 0)
        {
            RunOrderedOnAttackPreCombatEntries(attacker, attackerOwner, ordered, index + 1, onComplete);
            return;
        }

        RunOnAttackPreCombatTimedBlocks(
            attacker,
            attackerOwner,
            entry.Blocks,
            0,
            () => RunOrderedOnAttackPreCombatEntries(
                attacker,
                attackerOwner,
                ordered,
                index + 1,
                onComplete));
    }

    private void RunOnAttackPreCombatTimedBlocks(
        CardController attacker,
        PlayerType attackerOwner,
        List<TimedEffectData> blocks,
        int blockIndex,
        Action onComplete)
    {
        if (blocks == null || blockIndex >= blocks.Count)
        {
            onComplete?.Invoke();
            return;
        }

        TimedEffectData block = blocks[blockIndex];
        CardController source = ResolveOnAttackBlockSource(attacker, attackerOwner, block);
        if (source == null)
        {
            RunOnAttackPreCombatTimedBlocks(attacker, attackerOwner, blocks, blockIndex + 1, onComplete);
            return;
        }

        EffectActivationContext ctx = BuildOnAttackActivationContext(attackerOwner, attacker);
        if (!CanRunTimedBlockAtChainTime(block, ctx, "OnAttack"))
        {
            RunOnAttackPreCombatTimedBlocks(attacker, attackerOwner, blocks, blockIndex + 1, onComplete);
            return;
        }

        if (block.oncePerTurn)
        {
            int timedIndex = IndexOfTimedEffectOnCard(source, block);
            if (timedIndex >= 0)
            {
                MarkPaidActivationUsedThisTurn(attackerOwner, source, timedIndex);
            }
        }

        System.Action runChain = () => TryExecuteOnAttackPreCombatEffectChain(
            source,
            attackerOwner,
            block.GetResolvedEffects(),
            0,
            () => RunOnAttackPreCombatTimedBlocks(attacker, attackerOwner, blocks, blockIndex + 1, onComplete));

        if (block.activationCost > 0)
        {
            TryPayOptionalOnAttackActivationCost(
                source,
                attackerOwner,
                block.activationCost,
                runChain,
                () => RunOnAttackPreCombatTimedBlocks(
                    attacker, attackerOwner, blocks, blockIndex + 1, onComplete));
            return;
        }

        runChain.Invoke();
    }

    private static string MakeOnAttackOptionalActivationCostKey(CardController source, int timedIndex)
    {
        if (source == null)
        {
            return string.Empty;
        }

        return source.GetEntityId() + ":" + timedIndex;
    }

    private bool CanAffordOnAttackOptionalActivationCost(PlayerType ownerType, int cost)
    {
        if (cost <= 0)
        {
            return true;
        }

        if (gundamRule == null)
        {
            return false;
        }

        return gundamRule.CanPlayCardWithAnyEx(ToRuleSide(ownerType), 0, cost);
    }

    /// <summary>【アタック時】②支払ってもよい。支払わなければ後続をスキップする。</summary>
    private void TryPayOptionalOnAttackActivationCost(
        CardController source,
        PlayerType ownerType,
        int cost,
        System.Action onPaid,
        System.Action onSkipped)
    {
        if (cost <= 0)
        {
            onPaid?.Invoke();
            return;
        }

        Gundam2024RuleScript.PlayerSide ruleSide = ToRuleSide(ownerType);
        if (!CanAffordOnAttackOptionalActivationCost(ownerType, cost))
        {
            onSkipped?.Invoke();
            return;
        }

        Gundam2024RuleScript.PlayerState resourceState = ownerType == PlayerType.Player
            ? gundamRule.Player
            : gundamRule.Enemy;
        int exToUse = Gundam2024RuleScript.GetExNeededForCost(resourceState, cost);
        int cardId = source != null && source.Data != null ? source.Data.id : -1;

        if (ownerType == PlayerType.Enemy)
        {
            if (!gundamRule.TryConsumeResource(ruleSide, cost, exToUse, cardId, -1))
            {
                onSkipped?.Invoke();
                return;
            }

            AfterLocalResourceConsumed(ruleSide, exToUse, source != null ? source.Data : null);
            onPaid?.Invoke();
            return;
        }

        EffectData prompt = new EffectData
        {
            type = EffectType.Destroy,
            optionalPlayerConfirm = true,
            value = cost,
            choicePromptJa = $"{cost}支払って効果を発動しますか？",
            choicePromptEn = $"Pay {cost} to activate this effect?"
        };
        TryBeginOptionalConfirmedEffect(
            source,
            ownerType,
            prompt,
            () =>
            {
                Gundam2024RuleScript.PlayerState paidState = gundamRule.Player;
                int paidEx = Gundam2024RuleScript.GetExNeededForCost(paidState, cost);
                if (!gundamRule.TryConsumeResource(ruleSide, cost, paidEx, cardId, -1))
                {
                    onSkipped?.Invoke();
                    return;
                }

                AfterLocalResourceConsumed(ruleSide, paidEx, source != null ? source.Data : null);
                onPaid?.Invoke();
            },
            onSkipped);
    }

    private static int IndexOfTimedEffectOnCard(CardController source, TimedEffectData block)
    {
        if (source?.Data?.timedEffects == null || block == null)
        {
            return -1;
        }

        for (int i = 0; i < source.Data.timedEffects.Count; i++)
        {
            if (ReferenceEquals(source.Data.timedEffects[i], block))
            {
                return i;
            }
        }

        return -1;
    }

    private CardController ResolveOnAttackBlockSource(
        CardController attacker,
        PlayerType attackerOwner,
        TimedEffectData block)
    {
        if (attacker?.Data?.timedEffects != null && attacker.Data.timedEffects.Contains(block))
        {
            return attacker;
        }

        if (attacker?.MountedPilot?.Data?.timedEffects != null
            && attacker.MountedPilot.Data.timedEffects.Contains(block))
        {
            return attacker.MountedPilot;
        }

        return attacker;
    }

    private void TryExecuteOnAttackPreCombatEffectChain(
        CardController sourceCard,
        PlayerType ownerType,
        IReadOnlyList<EffectData> effects,
        int index,
        Action onDone)
    {
        if (effects == null || index >= effects.Count)
        {
            onDone?.Invoke();
            return;
        }

        if ((HasPendingLocalApReducedWatch || HasPendingLocalEffectDamageTakenWatch)
            && !_apReducedWatchFlushRunning
            && !_effectDamageTakenWatchFlushRunning)
        {
            ContinueAfterApReducedByOpponentWatch(
                () => TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index, onDone));
            return;
        }

        EffectData effect = effects[index];
        if (effect == null)
        {
            TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
            return;
        }

        // 相手ユニット選択の後続は、選択が成立してから敵選択パネルで解決する。
        if (IsOnAttackFollowUpAfterOpponentUnitEffect(effects, index))
        {
            TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
            return;
        }

        if (effect.type == EffectType.ReturnMountedPilotToHand)
        {
            // GD04-099：相手のセットパイロットを選んで戻す。自分自身は戻さない。
            if (effect.target.IsOpponentUnitTarget())
            {
                CardController attackHost = _pendingOnAttackPreCombatResolvedAttacker ?? sourceCard;
                TryExecuteManualUnitSelectionEffect(
                    sourceCard,
                    ownerType,
                    effect,
                    attackHost,
                    () => TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone));
                return;
            }

            CardController unusedHost;
            if (ResolveReturnMountedPilotCandidate(sourceCard, effect, out unusedHost) == null)
            {
                TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                return;
            }

            System.Action applyReturn = () =>
            {
                ApplyReturnMountedPilotToHandEffect(sourceCard, ownerType, effect);
                TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
            };

            if (effect.optionalPlayerConfirm)
            {
                TryBeginOptionalConfirmedEffect(
                    sourceCard,
                    ownerType,
                    effect,
                    onAccepted: applyReturn,
                    onDeclined: () =>
                    {
                        if (effect.abortRemainingChainOnSkip)
                        {
                            onDone?.Invoke();
                            return;
                        }

                        TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                    });
                return;
            }

            applyReturn();
            return;
        }

        // CombatPair 経路では Activate（UsesTargetCountValue）がスキップされるため、自身対象はここで解決
        // 【リンク中・攻撃時】任意の自身ダメージ→突破付与など
        if (effect.optionalPlayerConfirm
            && effect.target == TargetType.Self
            && (effect.type == EffectType.Damage || effect.type == EffectType.GrantBreach))
        {
            TryBeginOptionalConfirmedEffect(
                sourceCard,
                ownerType,
                effect,
                onAccepted: () =>
                {
                    ApplyEffect(sourceCard, ownerType, effect);
                    TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                },
                onDeclined: () =>
                {
                    if (effect.abortRemainingChainOnSkip)
                    {
                        onDone?.Invoke();
                        return;
                    }

                    TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                });
            return;
        }

        if ((effect.type == EffectType.Activate || effect.type == EffectType.FirstStrike)
            && effect.target == TargetType.Self)
        {
            CardController attackHost = _pendingOnAttackPreCombatResolvedAttacker ?? sourceCard;
            EffectActivationContext selfActivationContext = BuildOnAttackActivationContext(
                ownerType,
                attackHost);
            if (!ShouldApplyChainedEffect(effect, selfActivationContext, "OnAttackPreCombat"))
            {
                TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                return;
            }

            if (TryApplyOnAttackTrashReturnFollowUpEffect(sourceCard, ownerType, effect))
            {
                TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                return;
            }

            // バンシー等：トラッシュ返却チェーン内の Self Activate/FirstStrike は専用経路のみ（二重適用防止）
            if (IsOnAttackTrashReturnAttackTracking(attackHost))
            {
                TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                return;
            }

            ApplyEffect(sourceCard, ownerType, effect);
            TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
            return;
        }

        if (!IsOnAttackNonCombatEffect(effect)
            && !ShouldAllowMasterGundamPairEnemyUnitOnAttackEffect(effect)
            && !(effect.AllowsEnemyUnitOrBaseAsBattleTarget() && effect.type == EffectType.Destroy))
        {
            TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
            return;
        }

        EffectActivationContext activationContext = BuildOnAttackActivationContext(
            ownerType,
            _pendingOnAttackPreCombatResolvedAttacker ?? sourceCard);
        if (!ShouldApplyChainedEffect(effect, activationContext, "OnAttackPreCombat"))
        {
            TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
            return;
        }

        if (TryExecutePriorChainPickedTargetEffect(
            sourceCard,
            ownerType,
            effect,
            () => TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone)))
        {
            return;
        }

        if (effect.type == EffectType.DeployUnit && effect.RequiresDeployUnitZoneSelection())
        {
            ApplyDeployUnitEffect(
                sourceCard,
                ownerType,
                effect,
                () => TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone));
            return;
        }

        if (effect.type == EffectType.ActivateMountedCardOnMain)
        {
            ApplyActivateMountedCardOnMain(
                sourceCard,
                ownerType,
                () => TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone));
            return;
        }

        if (effect.type == EffectType.ActivateMountedCardOnAction)
        {
            ApplyActivateMountedCardOnAction(
                sourceCard,
                ownerType,
                () => TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone));
            return;
        }

        // 「してもよい。そうしたなら…」除外：Cancel／候補不足は後続ダメージを打ち切る
        if (effect.type == EffectType.ReturnFromTrashToDeckAndShuffle)
        {
            CardController attackHost = _pendingOnAttackPreCombatResolvedAttacker ?? sourceCard;
            if (IsOnAttackTrashReturnAttackTracking(attackHost)
                && _onAttackTrashReturnAttackState.TrashReturned)
            {
                TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                return;
            }

            bool abortRemainingOnSkip = effect.abortRemainingChainOnSkip;
            ApplyReturnFromTrashToDeckAndShuffleEffect(
                sourceCard,
                ownerType,
                effect,
                onComplete: () => TryExecuteOnAttackPreCombatEffectChain(
                    sourceCard,
                    ownerType,
                    effects,
                    index + 1,
                    onDone),
                onSkipped: () =>
                {
                    if (abortRemainingOnSkip)
                    {
                        Debug.Log(
                            "[OnAttackPreCombat] ReturnFromTrashToDeck skipped — abort remaining chain "
                            + $"(cardId:{sourceCard?.Data?.id})");
                        onDone?.Invoke();
                    }
                    else
                    {
                        TryExecuteOnAttackPreCombatEffectChain(
                            sourceCard,
                            ownerType,
                            effects,
                            index + 1,
                            onDone);
                    }
                });
            return;
        }

        if (effect.type == EffectType.ActivateTrashSpecialMoveThenExile)
        {
            ApplyActivateTrashSpecialMoveThenExile(
                sourceCard,
                ownerType,
                effect,
                () => TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone));
            return;
        }

        if (effect.type == EffectType.ExileFromTrash)
        {
            bool abortRemainingOnSkip = effect.abortRemainingChainOnSkip;
            ApplyExileFromTrashEffect(
                sourceCard,
                ownerType,
                effect,
                onComplete: () => TryExecuteOnAttackPreCombatEffectChain(
                    sourceCard,
                    ownerType,
                    effects,
                    index + 1,
                    onDone),
                onSkipped: () =>
                {
                    if (abortRemainingOnSkip)
                    {
                        Debug.Log(
                            "[OnAttackPreCombat] ExileFromTrash skipped — abort remaining chain "
                            + $"(cardId:{sourceCard?.Data?.id})");
                        onDone?.Invoke();
                    }
                    else
                    {
                        TryExecuteOnAttackPreCombatEffectChain(
                            sourceCard,
                            ownerType,
                            effects,
                            index + 1,
                            onDone);
                    }
                });
            return;
        }

        // プレイヤー領域ダメージ（Master Gundam 等）はシールド破壊 UI 完了後にチェーン続行する。
        if (effect.type == EffectType.Damage
            && (effect.target == TargetType.EnemyPlayer || effect.target == TargetType.SelfPlayer))
        {
            _allowOnAttackEffectShieldAreaDamage = true;
            try
            {
                ApplyEffect(sourceCard, ownerType, effect);
            }
            finally
            {
                _allowOnAttackEffectShieldAreaDamage = false;
            }

            StartCoroutine(CoContinueOnAttackPreCombatAfterPlayerAreaDamage(
                () => TryExecuteOnAttackPreCombatEffectChain(
                    sourceCard,
                    ownerType,
                    effects,
                    index + 1,
                    onDone)));
            return;
        }

        if (EffectRequiresManualHandSelection(effect))
        {
            PlayerType handOwner = ResolveHandDiscardOwner(ownerType, effect);
            List<CardController> handCandidates = CollectSelectableHandCards(
                handOwner,
                excludeSource: sourceCard);
            FilterHandCandidatesByEffect(handCandidates, effect);
            if (handCandidates.Count == 0)
            {
                Debug.Log("[OnAttackPreCombat] 対象の手札がありません。");
                if (effect.abortRemainingChainOnSkip)
                {
                    onDone?.Invoke();
                    return;
                }

                _suppressOnAttackReturnToDeckBottomAfterFailedDiscard = effect.type == EffectType.DiscardFromHand;
                TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                return;
            }

            TryExecuteManualHandSelectionEffect(
                sourceCard,
                ownerType,
                effect,
                success =>
                {
                    if (!success)
                    {
                        if (effect.abortRemainingChainOnSkip)
                        {
                            Debug.Log(
                                "[OnAttackPreCombat] 手札選択未完了 — abortRemainingChainOnSkip のため後続を打ち切り "
                                + $"(cardId:{sourceCard?.Data?.id})");
                            onDone?.Invoke();
                            return;
                        }

                        if (effect.type == EffectType.DiscardFromHand)
                        {
                            _suppressOnAttackReturnToDeckBottomAfterFailedDiscard = true;
                            Debug.Log(
                                "[OnAttackPreCombat] DiscardFromHand 未完了（Skip または枚数不足）。"
                                + " ReturnUnitToDeckBottom を抑止。");
                        }
                    }

                    TryExecuteOnAttackPreCombatEffectChain(
                        sourceCard,
                        ownerType,
                        effects,
                        index + 1,
                        onDone);
                });
            return;
        }

        if (effect.optionalPlayerConfirm
            && !EffectRequiresManualUnitSelection(effect))
        {
            TryBeginOptionalConfirmedEffect(
                sourceCard,
                ownerType,
                effect,
                onAccepted: () => ApplyEffectRespectingLookAsync(
                    sourceCard,
                    ownerType,
                    effect,
                    () => TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone)),
                onDeclined: () =>
                {
                    if (effect.abortRemainingChainOnSkip)
                    {
                        onDone?.Invoke();
                        return;
                    }

                    TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                });
            return;
        }

        if (effect.type == EffectType.HighMobility
            && (effect.duration == EffectDuration.UntilEndOfTurn
                || effect.duration == EffectDuration.UntilEndOfBattle))
        {
            CardController host = _pendingOnAttackPreCombatResolvedAttacker;
            if (host == null || host.Data == null || !host.Data.IsUnitLike())
            {
                host = ResolveEffectSourceBattleHost(sourceCard);
            }

            if (host != null && host.Data != null && host.Data.IsUnitLike() && host.CurrentHp > 0)
            {
                host.AddHighMobilityUntilEndOfTurnGrant();
                Debug.Log(
                    $"[HighMobility] OnAttack grant {host.Data.cardName}(id:{host.Data.id}) "
                    + $"source:{sourceCard?.Data?.cardName}");
            }

            TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
            return;
        }

        if (EffectRequiresManualUnitSelection(effect))
        {
            CardController attackHost = _pendingOnAttackPreCombatResolvedAttacker ?? sourceCard;
            TryExecuteManualUnitSelectionEffect(
                sourceCard,
                ownerType,
                effect,
                attackHost,
                () => TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone));
            return;
        }

        ApplyEffectRespectingLookAsync(
            sourceCard,
            ownerType,
            effect,
            () => TryExecuteOnAttackPreCombatEffectChain(sourceCard, ownerType, effects, index + 1, onDone));
    }

    /// <summary>
    /// OnAttack のプレイヤー領域ダメージ後、シールド破壊／バースト UI が終わってからチェーンを進める。
    /// </summary>
    private IEnumerator CoContinueOnAttackPreCombatAfterPlayerAreaDamage(Action onContinue)
    {
        yield return null;
        yield return WaitForShieldBreakFlowCompleteCoroutine(45f);
        yield return WaitUntilBlockingChoiceOrTrashUiCleared(8f);
        onContinue?.Invoke();
    }

    private void ClearOnAttackPreCombatResolvedState()
    {
        _pendingOnAttackPreCombatResolvedAttacker = null;
    }

    private void ClearOnAttackPreCombatCompletedForNewAttack()
    {
        _onAttackPreCombatCompletedAttacker = null;
    }

    private EntityId _onAttackPreCombatEffectsAppliedAttackerId;

    private void ResetOnAttackPreCombatEffectsAppliedGuard()
    {
        _onAttackPreCombatEffectsAppliedAttackerId = default;
    }

    private void MarkOnAttackPreCombatEffectsApplied(CardController attacker)
    {
        if (attacker != null)
        {
            _onAttackPreCombatEffectsAppliedAttackerId = attacker.GetEntityId();
        }
    }

    private bool HasOnAttackPreCombatEffectsBeenApplied(CardController attacker)
    {
        return attacker != null
            && _onAttackPreCombatEffectsAppliedAttackerId == attacker.GetEntityId();
    }

    /// <summary>
    /// Draw / DeployUnit 等の非戦闘 OnAttack 効果を同期的に適用（敵 AI や pre-combat チェーン未経由時のフォールバック）。
    /// </summary>
    private void ApplyOnAttackPreCombatEffectsImmediately(CardController attacker, PlayerType attackerOwner)
    {
        if (attacker == null
            || HasOnAttackPreCombatEffectsBeenApplied(attacker)
            || IsOnAttackPreCombatChainInProgress(attacker))
        {
            return;
        }

        List<TimedEffectData> blocks = CollectOnAttackPreCombatBlocks(attacker, attackerOwner);
        if (blocks.Count == 0)
        {
            return;
        }

        BeginOnAttackTrashReturnAttackTracking(attacker);
        EffectActivationContext ctx = BuildOnAttackActivationContext(attackerOwner, attacker);
        BeginEffectChainObservationScope(forceNewRoot: true);
        try
        {
            for (int bi = 0; bi < blocks.Count; bi++)
            {
                TimedEffectData block = blocks[bi];
                CardController source = ResolveOnAttackBlockSource(attacker, attackerOwner, block);
                if (source == null || !CanRunTimedBlockAtChainTime(block, ctx, "OnAttackPreCombatSync"))
                {
                    continue;
                }

                IReadOnlyList<EffectData> effects = block.GetResolvedEffects();
                for (int ei = 0; ei < effects.Count; ei++)
                {
                    EffectData effect = effects[ei];
                    if (effect == null || !IsOnAttackNonCombatEffect(effect))
                    {
                        continue;
                    }

                    // 相手ユニット選択の後続は敵選択パネル専任。ここで先に自身ダメージしない。
                    if (IsOnAttackFollowUpAfterOpponentUnitEffect(effects, ei))
                    {
                        continue;
                    }

                    if (!ShouldApplyChainedEffect(effect, ctx, "OnAttackPreCombatSync"))
                    {
                        continue;
                    }

                    if (EffectRequiresManualUnitSelection(effect))
                    {
                        continue;
                    }

                    // 直前選択なしの UsePrior は全味方へ誤適用しない（GD06-026 リペア2 等）。
                    if (effect.selectionMode.IsUsePriorChainPickedTargetMode())
                    {
                        List<CardController> priorTargets = GetAliveEffectChainLastPickedTargets();
                        if (priorTargets.Count == 0)
                        {
                            continue;
                        }

                        ApplyEffectToSpecificTargets(source, attackerOwner, effect, priorTargets);
                        continue;
                    }

                    // プレイヤー向け同期経路でも「除外スキップ後のダメージ」を落とす
                    if (effect.type == EffectType.ExileFromTrash && effect.abortRemainingChainOnSkip)
                    {
                        bool exileCompleted = false;
                        ApplyExileFromTrashEffect(
                            source,
                            attackerOwner,
                            effect,
                            onComplete: () => exileCompleted = true,
                            onSkipped: () => exileCompleted = false);
                        // 同期 UI 無し（Enemy）なら onComplete 即時。プレイヤー UI は非同期のためここでは完了想定外。
                        if (!exileCompleted)
                        {
                            break;
                        }

                        continue;
                    }

                    if (effect.type == EffectType.ReturnFromTrashToDeckAndShuffle)
                    {
                        ApplyReturnFromTrashToDeckAndShuffleEffect(source, attackerOwner, effect);
                        continue;
                    }

                    ApplyEffect(source, attackerOwner, effect);
                }
            }
        }
        finally
        {
            EndEffectChainObservationScope();
        }

        MarkOnAttackPreCombatEffectsApplied(attacker);
        Debug.Log(
            $"[OnAttackPreCombat] Sync applied blocks:{blocks.Count} attacker:{attacker.Data?.cardName}(id:{attacker.Data?.id})");
    }

    /// <summary>
    /// キラデバフと同様、TryUnitVsUnitAttack の前に OnAttack 効果 UI を解決する。
    /// 1) Draw 等の非戦闘 OnAttack → 2) GrantAttackFlag → 3) 敵ユニット向け OnAttack 効果。
    /// </summary>
    /// <returns>非同期 UI 表示中なら true（onResolved は UI 完了後に呼ばれる）。</returns>
    private bool TryOpenOnAttackEffectSelectionBeforeCombat(
        CardController attacker,
        PlayerType attackerOwner,
        CardController attackedTarget,
        Action onResolved)
    {
        if (attacker == null)
        {
            onResolved?.Invoke();
            return false;
        }

        // Master Gundam は専用パス（除外→シールド5→本体攻撃）。汎用チェーンは使わない。
        if (TryBeginMasterGundamOnAttackEffect(attacker, attackerOwner, onResolved))
        {
            return true;
        }

        void AfterAllyGrantAttackFlag()
        {
            _onAttackPreCombatCompletedAttacker = attacker;
            if (TryOpenOnAttackEnemySelectionPanel(attacker, attackerOwner, attackedTarget, onResolved))
            {
                return;
            }

            onResolved?.Invoke();
        }

        void AfterTheOWatch()
        {
            if (TryOpenOnAttackAllyGrantAttackFlagSelection(attacker, attackerOwner, AfterAllyGrantAttackFlag))
            {
                return;
            }

            AfterAllyGrantAttackFlag();
        }

        void AfterPreCombatOnAttackChain()
        {
            NotifyAllyUnitAttack(attackerOwner, attacker, AfterTheOWatch);
        }

        if (_onAttackPreCombatCompletedAttacker == attacker)
        {
            NotifyAllyUnitAttack(attackerOwner, attacker, AfterTheOWatch);
            return true;
        }

        if (HasOnAttackPreCombatEffectsBeenApplied(attacker))
        {
            AfterPreCombatOnAttackChain();
            return true;
        }

        if (TryBeginOnAttackPreCombatEffectChain(attacker, attackerOwner, AfterPreCombatOnAttackChain))
        {
            return true;
        }

        AfterPreCombatOnAttackChain();
        return true;
    }

    /// <summary>攻撃対象確定後：OnAttack 効果 UI → ユニット戦へ。</summary>
    private void BeginUnitAttackAfterTargetDeclared(
        CardController attacker,
        CardController defender,
        PlayerType attackerOwner,
        PlayerType defenderOwner)
    {
        // 新規のアタック先選択時のみ拒否。宣言後の Action で保護されてもこの攻撃は続行する。
        if (DoesUnitPreventBeingChosenAsAttackTarget(defender))
        {
            Debug.Log(
                $"[UnitAttack] Target rejected — {defender?.Data?.cardName} cannot be chosen as attack target this turn.");
            pendingUnitAttackAttacker = null;
            return;
        }

        // OnAttack 条件（SourceAttackingEnemyUnit / AP 等）評価のため、ユニット攻撃コンテキストを先に登録する。
        RegisterAttackFlowContextForOnAction(
            attacker,
            attackerOwner,
            AttackFlowStrikeKind.UnitVsUnit,
            defender,
            null);

        // OnAttack は TryUnitVsUnitAttack 先頭で1回だけ解決（二重起動防止）
        TryUnitVsUnitAttack(attacker, defender, attackerOwner, defenderOwner);
    }

    private void ResumeUnitVsUnitAttackAfterOnAttackPreCombat(
        CardController attacker,
        PlayerType attackerOwner,
        CardController defender,
        bool skipOnActionPause,
        bool skipAttackedSidePanelPause)
    {
        if (attacker == null)
        {
            return;
        }

        if (!IsPendingOnAttackEffectResolvedForAttacker(attacker))
        {
            if (TryOpenOnAttackEnemySelectionPanel(
                attacker,
                attackerOwner,
                defender,
                () => ContinueUnitAttackAfterOnAttackEffects(attacker, attackerOwner, defender, skipOnActionPause)))
            {
                return;
            }

            pendingOnAttackEffectResolvedAttacker = attacker;
        }

        ContinueUnitAttackAfterOnAttackEffects(attacker, attackerOwner, defender, skipOnActionPause);
    }

    /// <summary>
    /// OnAttack（Sazabi 等）完了後の続行。
    /// ブロッカーがいればブロック → アクションの順（アクションを先に始めない）。
    /// </summary>
    private void ContinueUnitAttackAfterOnAttackEffects(
        CardController attacker,
        PlayerType attackerOwner,
        CardController defender,
        bool skipOnActionPause)
    {
        if (attacker == null)
        {
            return;
        }

        pendingOnAttackEffectResolvedAttacker = attacker;
        _onAttackPreCombatCompletedAttacker = attacker;

        if (attackFlowBlockSelectionResolved)
        {
            if (attackFlowPostBlockPassOnActionDone)
            {
                CardController resumeAttacker = attackFlowAttackerUnit != null ? attackFlowAttackerUnit : attacker;
                CardController resumeDefender = attackFlowDeclaredDefenderUnit != null
                    ? attackFlowDeclaredDefenderUnit
                    : defender;
                if (!IsUnitAliveOnAnyDeployField(resumeDefender))
                {
                    CancelPendingUnitAttackFlow();
                    return;
                }

                ExecuteUnitVsUnitDeclaredCombat(
                    resumeAttacker,
                    resumeDefender,
                    attackFlowAttackerOwner,
                    ResolveCardOwner(resumeDefender.transform));
                return;
            }

            RunOnActionStepsImmediatelyAfterBlockPass(
                attackFlowAttackerUnit != null ? attackFlowAttackerUnit : attacker,
                attackFlowDeclaredDefenderUnit != null ? attackFlowDeclaredDefenderUnit : defender,
                attackFlowAttackerOwner,
                ResolveCardOwner((attackFlowDeclaredDefenderUnit != null
                    ? attackFlowDeclaredDefenderUnit
                    : defender).transform),
                AttackFlowStrikeKind.UnitVsUnit);
            return;
        }

        PlayerType defenderOwner = defender != null
            ? ResolveCardOwner(defender.transform)
            : (attackerOwner == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player);

        Debug.Log(
            $"[AttackFlow] OnAttack 完了 → ブロック→アクションへ "
            + $"attacker:{attacker.Data?.cardName}");
        // 戦前 OnAttack は解決済み。宣言→ブロック→OnAction→戦闘のみ再開（先頭からの再入で二重処理しない）。
        TryUnitVsUnitAttack(
            attacker,
            defender,
            attackerOwner,
            defenderOwner,
            skipOnActionPause,
            skipAttackedSidePanelPause: false,
            resumeAfterPreCombatOnAttack: true);
    }
}
