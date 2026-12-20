using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>コスト支払い・1ターン1回の能動効果発動。</summary>
public partial class BattleGameMain
{
    private readonly struct PaidActivationUseKey : System.IEquatable<PaidActivationUseKey>
    {
        public PaidActivationUseKey(PlayerType owner, EntityId cardEntityId, int timedBlockIndex)
        {
            Owner = owner;
            CardEntityId = cardEntityId;
            TimedBlockIndex = timedBlockIndex;
        }

        public PlayerType Owner { get; }
        public EntityId CardEntityId { get; }
        public int TimedBlockIndex { get; }

        public bool Equals(PaidActivationUseKey other)
        {
            return Owner == other.Owner
                && CardEntityId == other.CardEntityId
                && TimedBlockIndex == other.TimedBlockIndex;
        }

        public override bool Equals(object obj)
        {
            return obj is PaidActivationUseKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            return System.HashCode.Combine(Owner, CardEntityId, TimedBlockIndex);
        }
    }

    private readonly struct OnMainExecutableBlock
    {
        public OnMainExecutableBlock(TimedEffectData timed, int blockIndex)
        {
            Timed = timed;
            BlockIndex = blockIndex;
        }

        public TimedEffectData Timed { get; }
        public int BlockIndex { get; }
    }

    private PaidActivationBlockContext _activeOnMainPaidBlock;
    private readonly HashSet<PaidActivationUseKey> _paidActivationUsesThisTurn = new HashSet<PaidActivationUseKey>();

    private readonly struct PaidActivationBlockContext
    {
        public PaidActivationBlockContext(
            PlayerType side,
            CardController source,
            TimedEffectData timed,
            int blockIndex)
        {
            Side = side;
            Source = source;
            Timed = timed;
            BlockIndex = blockIndex;
        }

        public PlayerType Side { get; }
        public CardController Source { get; }
        public TimedEffectData Timed { get; }
        public int BlockIndex { get; }
    }

    private bool NeedsDeferredOnMainPayment(TimedEffectData timed, PlayerType side, CardController source)
    {
        if (timed == null || source == null)
        {
            return false;
        }

        IReadOnlyList<EffectData> effects = timed.GetResolvedEffects();
        if (effects.Count == 0)
        {
            return false;
        }

        return IsDeferredOnMainDestroyCost(timed)
            || IsDeferredOnMainRestAllyCost(timed)
            || (side != PlayerType.Enemy
                && (effects[0].type == EffectType.ExileFromTrash
                    || effects[0].type == EffectType.ReturnFromTrashToDeckAndShuffle));
    }

    /// <summary>
    /// 起動・メインの先頭にある「味方（他ユニット／トークン）を選んで破壊」を発動コストとして扱う。
    /// 対象を選ぶ前にターン1回を消費せず、実際に選択して破壊する直前に確定する。
    /// </summary>
    private static bool IsDeferredOnMainDestroyCost(TimedEffectData timed)
    {
        IReadOnlyList<EffectData> effects = timed?.GetResolvedEffects();
        if (effects == null || effects.Count == 0)
        {
            return false;
        }

        EffectData first = effects[0];
        if (first == null
            || first.type != EffectType.Destroy
            || !first.selectionMode.RequiresManualUnitPick())
        {
            return false;
        }

        return first.target == TargetType.AllyOtherUnit
            || first.target == TargetType.TokenUnit;
    }

    /// <summary>
    /// 起動・メインの先頭にある「味方ユニットを選んで REST」を発動コストとして扱う（V2 等）。
    /// 選択確定前にターン1回を消費しない。
    /// </summary>
    private static bool IsDeferredOnMainRestAllyCost(TimedEffectData timed)
    {
        IReadOnlyList<EffectData> effects = timed?.GetResolvedEffects();
        if (effects == null || effects.Count == 0)
        {
            return false;
        }

        EffectData first = effects[0];
        if (first == null
            || first.type != EffectType.Rest
            || !first.selectionMode.RequiresManualUnitPick())
        {
            return false;
        }

        return first.target == TargetType.AllyOtherUnit
            || first.target == TargetType.AllyUnit;
    }

    private bool TryFinalizeOnMainPaidActivation(PaidActivationBlockContext context)
    {
        if (context.Timed == null || context.Source == null)
        {
            return false;
        }

        int cost = GetOnMainActivationCost(context.Source, context.Timed, context.Side);
        int exToUse = 0;
        if (cost > 0)
        {
            Gundam2024RuleScript.PlayerState resourceState = context.Side == PlayerType.Player
                ? gundamRule.Player
                : gundamRule.Enemy;
            exToUse = Gundam2024RuleScript.GetExNeededForCost(resourceState, cost);
        }

        return TryFinalizeOnMainPaidActivation(context, exToUse);
    }

    private bool TryFinalizeOnMainPaidActivation(PaidActivationBlockContext context, int exToUse)
    {
        if (context.Timed == null || context.Source == null)
        {
            return false;
        }

        if (!TryConsumeOnMainActivationCost(context.Side, context.Source, context.Timed, exToUse))
        {
            return false;
        }

        if (context.Timed.oncePerTurn)
        {
            if (IsSt13001Qubeley(context.Source) && TimedHasEffectBattle(context.Timed))
            {
                MarkSt13001TokenBattleUsedThisTurn(context.Side, context.Source);
            }
            else
            {
                MarkPaidActivationUsedThisTurn(context.Side, context.Source, context.BlockIndex);
            }
        }

        return true;
    }

    private void BeginOnMainPaidBlock(PlayerType side, CardController source, TimedEffectData timed, int blockIndex)
    {
        _activeOnMainPaidBlock = new PaidActivationBlockContext(side, source, timed, blockIndex);
    }

    private void ClearOnMainPaidBlock()
    {
        _activeOnMainPaidBlock = default;
    }

    private bool TryCommitOnMainPaidBlockBeforeExile()
    {
        if (_activeOnMainPaidBlock.Timed == null)
        {
            return true;
        }

        return TryFinalizeOnMainPaidActivation(_activeOnMainPaidBlock);
    }

    private void ClearPaidActivationUsesForSide(PlayerType side)
    {
        List<PaidActivationUseKey> remove = new List<PaidActivationUseKey>();
        foreach (PaidActivationUseKey key in _paidActivationUsesThisTurn)
        {
            if (key.Owner == side)
            {
                remove.Add(key);
            }
        }

        for (int i = 0; i < remove.Count; i++)
        {
            _paidActivationUsesThisTurn.Remove(remove[i]);
        }

        ClearQubeleyFieldActionUsesForSide(side);
    }

    private bool HasUsedPaidActivationThisTurn(PlayerType side, CardController card, int blockIndex)
    {
        if (card == null)
        {
            return false;
        }

        return _paidActivationUsesThisTurn.Contains(
            new PaidActivationUseKey(side, card.GetEntityId(), blockIndex));
    }

    private void MarkPaidActivationUsedThisTurn(PlayerType side, CardController card, int blockIndex)
    {
        if (card == null)
        {
            return;
        }

        _paidActivationUsesThisTurn.Add(
            new PaidActivationUseKey(side, card.GetEntityId(), blockIndex));
    }

    /// <summary>
    /// 効果単位の oncePerTurn 用キー（timed ブロック index と衝突しない負値）。
    /// </summary>
    private static int EffectOncePerTurnUseIndex(int effectIndexInChain)
    {
        return -1 - Mathf.Max(0, effectIndexInChain);
    }

    private bool HasUsedEffectOncePerTurnThisTurn(PlayerType side, CardController card, int effectIndexInChain)
    {
        return HasUsedPaidActivationThisTurn(side, card, EffectOncePerTurnUseIndex(effectIndexInChain));
    }

    private void MarkEffectOncePerTurnUsedThisTurn(PlayerType side, CardController card, int effectIndexInChain)
    {
        MarkPaidActivationUsedThisTurn(side, card, EffectOncePerTurnUseIndex(effectIndexInChain));
    }

    /// <summary>
    /// チェーン内の個別効果 oncePerTurn。未使用なら false（実行可）。使用済みなら true（スキップ）。
    /// 条件未達でスキップする場合は呼ばないこと。
    /// </summary>
    private bool ShouldSkipChainedEffectOncePerTurn(
        PlayerType side,
        CardController source,
        EffectData effect,
        int effectIndexInChain)
    {
        if (effect == null || !effect.oncePerTurn)
        {
            return false;
        }

        if (!HasUsedEffectOncePerTurnThisTurn(side, source, effectIndexInChain))
        {
            return false;
        }

        Debug.Log(
            $"[Effect] oncePerTurn 済のためスキップ ({effect.type} cardId:{source?.Data?.id} idx:{effectIndexInChain})");
        return true;
    }

    private void TryMarkChainedEffectOncePerTurn(
        PlayerType side,
        CardController source,
        EffectData effect,
        int effectIndexInChain)
    {
        if (effect == null || !effect.oncePerTurn)
        {
            return;
        }

        MarkEffectOncePerTurnUsedThisTurn(side, source, effectIndexInChain);
    }

    private void ClearPaidActivationUseThisTurn(PlayerType side, CardController card, int blockIndex)
    {
        if (card == null)
        {
            return;
        }

        _paidActivationUsesThisTurn.Remove(
            new PaidActivationUseKey(side, card.GetEntityId(), blockIndex));
    }

    private static bool IsOnMainActivatedFromHand(CardController card, PlayerType ownerType, BattleGameMain host)
    {
        if (card?.Data == null || host == null)
        {
            return false;
        }

        // コマンドは手札スクロール上の実体で判定する（Data 参照比較だと手札扱い漏れで【メイン】だけ落ちる）。
        if (card.Data.IsCommand() && host.IsCardInOwnerHandScroll(card, ownerType))
        {
            return true;
        }

        // 場のユニット／ベース【メイン】は手札コスト・レベル要件を課さない
        // 手札リストに同名 CardData があるだけでは手札扱いしない（別コピーが場にいる）
        if (card.Data.IsUnitLike()
            && (host.IsCardOnBattleZone(card) || host.IsUnitAliveOnAnyDeployField(card)))
        {
            return false;
        }

        if (card.Data.type == Type.Base && host.IsCardInBaseSlot(card))
        {
            return false;
        }

        // 搭乗中パイロットは手札扱いしない（同名カードが手札にあっても場起動）
        if (card.Data.IsPilot()
            && (card.MountedUnit != null || host.FindHostUnitMountingPilot(card) != null))
        {
            return false;
        }

        List<CardData> hand = ownerType == PlayerType.Player
            ? host.playerHandCards
            : host.enemyHandCards;
        return hand.Contains(card.Data);
    }

    private bool IsOnMainActivatedFromHand(CardController card, PlayerType ownerType)
    {
        return IsOnMainActivatedFromHand(card, ownerType, this);
    }

    private static int GetOnMainActivationCost(CardController source, TimedEffectData timed, PlayerType ownerType, BattleGameMain host)
    {
        if (timed != null && timed.activationCost > 0)
        {
            return timed.activationCost;
        }

        if (source != null && host.IsOnActionActivatedFromField(source, ownerType))
        {
            return 0;
        }

        if (source != null && IsOnMainActivatedFromHand(source, ownerType, host))
        {
            return source.CurrentCost;
        }

        return 0;
    }

    private int GetOnMainActivationCost(CardController source, TimedEffectData timed, PlayerType ownerType)
    {
        return GetOnMainActivationCost(source, timed, ownerType, this);
    }

    /// <summary>手札スクロール上の実体か（同名カードの Data 比較は使わない）。</summary>
    private bool IsCardInOwnerHandScroll(CardController card, PlayerType ownerType)
    {
        if (card == null)
        {
            return false;
        }

        RectTransform hand = ownerType == PlayerType.Player
            ? cardGameRule?.HandScrollContent
            : enemyCardGameRule?.HandScrollContent;
        return hand != null && card.transform != null && card.transform.IsChildOf(hand);
    }

    /// <summary>場のユニット／ベース等から OnAction を起動しているか（手札コマンドではない）。</summary>
    private bool IsOnActionActivatedFromField(CardController card, PlayerType ownerType)
    {
        if (card?.Data == null)
        {
            return false;
        }

        if (card.Data.IsCommand())
        {
            return false;
        }

        if (IsCardInOwnerHandScroll(card, ownerType))
        {
            return false;
        }

        // 搭乗中パイロットの【起動・アクション】はホストが場にいれば場起動扱い（ST12-011 等）
        if (card.Data.IsPilot())
        {
            CardController hostUnit = card.MountedUnit != null
                ? card.MountedUnit
                : FindHostUnitMountingPilot(card);
            if (hostUnit != null
                && hostUnit.Data != null
                && hostUnit.Data.IsUnitLike()
                && hostUnit.CurrentHp > 0
                && (IsCardOnBattleZone(hostUnit) || IsUnitAliveOnAnyDeployField(hostUnit)))
            {
                return true;
            }
        }

        if (IsCardOnBattleZone(card)
            || IsCardInBaseSlot(card)
            || (card.Data.IsUnitLike() && IsUnitAliveOnAnyDeployField(card))
            || ReferenceEquals(card, attackFlowDeclaredDefenderUnit)
            || ReferenceEquals(card, attackFlowBlockRedirectUnit)
            || ReferenceEquals(card, attackFlowAttackerUnit))
        {
            return true;
        }

        // 手札実体でなければ場起動（手札の同名 Data では判定しない）
        return true;
    }

    /// <summary>OnAction 用コスト。activationCost 優先。場起動で未設定なら 0、手札コマンドはカードコスト。</summary>
    private int GetOnActionPlayCost(CardController source, PlayerType ownerType)
    {
        if (source?.Data == null)
        {
            return 0;
        }

        TimedEffectData timed = FindFirstOnActionTimedBlock(source, out _);
        if (timed != null && timed.activationCost > 0)
        {
            return timed.activationCost;
        }

        if (!IsOnActionActivatedFromField(source, ownerType))
        {
            return source.CurrentCost;
        }

        return 0;
    }

    /// <summary>支払い UI／可否判定用レベル。場起動は 0（レベルゲートなし）。</summary>
    private int GetOnActionRequiredLevelForAfford(CardController source, PlayerType ownerType)
    {
        if (source == null || IsOnActionActivatedFromField(source, ownerType))
        {
            return 0;
        }

        return source.CurrentLevel;
    }

    /// <summary>消費時のレベル。場起動は -1（レベルゲートなし）。</summary>
    private int GetOnActionRequiredLevelForConsume(CardController source, PlayerType ownerType)
    {
        if (source == null || IsOnActionActivatedFromField(source, ownerType))
        {
            return -1;
        }

        return source.CurrentLevel;
    }

    private static TimedEffectData FindFirstOnActionTimedBlock(CardController source, out int blockIndex)
    {
        blockIndex = -1;
        if (source?.Data?.timedEffects == null)
        {
            return null;
        }

        for (int i = 0; i < source.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = source.Data.timedEffects[i];
            if (timed == null || timed.timing != EffectTiming.OnAction || !timed.HasResolvedEffects())
            {
                continue;
            }

            blockIndex = i;
            return timed;
        }

        return null;
    }

    /// <summary>
    /// コマンドパイロットの【アクション】は手札からのコマンドとして発動する。
    /// 搭乗中はアクションステップの起動対象にしない。
    /// シュピーゲル等の「セットカードの【アクション】を発動」は ActivateMountedCardOnAction 経由のため対象外。
    /// </summary>
    private static bool ShouldSuppressMountedCommandPilotOnAction(CardController source)
    {
        return source != null
            && source.Data != null
            && source.Data.type == Type.CommandPilot
            && source.MountedUnit != null;
    }

    private TimedEffectData FindFirstAvailableOnActionTimedBlock(
        PlayerType side,
        CardController source,
        out int blockIndex,
        bool ignoreOpponentAttackCheck = false)
    {
        blockIndex = -1;
        if (source?.Data?.timedEffects == null)
        {
            return null;
        }

        if (ShouldSuppressMountedCommandPilotOnAction(source))
        {
            return null;
        }

        EffectActivationContext activationContext = BuildOnActionActivationContext(side, source);
        for (int i = 0; i < source.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = source.Data.timedEffects[i];
            if (timed == null || timed.timing != EffectTiming.OnAction || !timed.HasResolvedEffects())
            {
                continue;
            }

            if (!IsOnActionTimedBlockAvailableNow(
                    side,
                    source,
                    timed,
                    i,
                    activationContext,
                    ignoreOpponentAttackCheck))
            {
                continue;
            }

            blockIndex = i;
            return timed;
        }

        return null;
    }

    private bool IsOnActionTimedBlockAvailableNow(
        PlayerType side,
        CardController source,
        TimedEffectData timed,
        int blockIndex,
        EffectActivationContext activationContext,
        bool ignoreOpponentAttackCheck = false)
    {
        if (timed == null || !timed.HasResolvedEffects())
        {
            return false;
        }

        if (IsQubeleyOnActionFieldUnit(source))
        {
            if (HasUsedQubeleyFieldActionThisTurn(side, source)
                || HasUsedSt13001TokenBattleThisTurn(side, source))
            {
                return false;
            }

            return OwnerHasBitFunnelOrUnitTokenNow(side) || OwnerHasNeoZeonBaseNow(side);
        }

        if (IsGd06102AMiracle(source))
        {
            if (timed.timing != EffectTiming.OnAction || !CanActivateGd06102AMiracleNow(side))
            {
                return false;
            }

            int miracleCost = timed.activationCost > 0 ? timed.activationCost : source.CurrentCost;
            if (miracleCost <= 0)
            {
                return true;
            }

            return gundamRule != null
                && gundamRule.CanPlayCardWithAnyEx(ToRuleSide(side), source.CurrentLevel, miracleCost);
        }

        if (timed.oncePerTurn)
        {
            CardController onceKeyCard = source?.Data?.id == 1000664
                ? ResolveMilliardoOncePerTurnKeyCard(source)
                : source;
            if (HasUsedPaidActivationThisTurn(side, onceKeyCard, blockIndex))
            {
                return false;
            }
        }

        // ST12-011: ユニットバトル中のダメージ済み相手がいるときのみ【起動・アクション】可
        if (source?.Data?.id == 1000664 && !CanActivateMilliardoPeacecraftOnAction(source))
        {
            return false;
        }

        // GD06-112: 味方〔エゥーゴ〕とバトル中の相手ユニットがいるときのみアクション可
        if (source?.Data?.id == 1000857 && !CanActivateGd06112RivalryOnAction(side, source, timed))
        {
            return false;
        }

        // 相手ユニットとバトル中の味方を選ぶ【アクション】（GD03-102 特権階級等）
        if (TimedRequiresBattlingEnemyUnitSelect(timed)
            && !CanActivateOnActionBattlingEnemyUnitSelect(side, source, timed))
        {
            return false;
        }

        // 味方ブロッカーとバトル中の相手を選ぶ【アクション】（GD02-118 仇討ちの決意等）
        if (TimedRequiresBattlingFriendlyBlockerSelect(timed)
            && !CanActivateOnActionBattlingFriendlyBlockerSelect(side, source, timed))
        {
            return false;
        }

        // ST07-013 武力介入：相手の攻撃アクション中かつ REST〔CB〕がいるときのみ
        if (IsOnActionAttackTargetRedirectCard(source?.Data) && !CanPlayAttackTargetRedirectCommandNow(side, source))
        {
            return false;
        }

        if (source?.Data?.id == 1000659)
        {
            CardGameRule ownerRule = side == PlayerType.Player ? cardGameRule : enemyCardGameRule;
            if (ownerRule == null || ownerRule.GetTrashCardIds().Count < 4)
            {
                return false;
            }
        }

        if (source?.Data?.id == 1000668)
        {
            IReadOnlyList<EffectData> resolvedEffects = timed.GetResolvedEffects();
            EffectData chooseEffect = null;
            for (int i = 0; i < resolvedEffects.Count; i++)
            {
                if (resolvedEffects[i]?.type == EffectType.ChooseOne)
                {
                    chooseEffect = resolvedEffects[i];
                    break;
                }
            }

            if (chooseEffect == null
                || CollectAvailableChoiceBranchIndices(side, source, chooseEffect).Count == 0)
            {
                return false;
            }
        }

        if (!EffectActivationEvaluator.AreTimedConditionsMet(
                timed,
                activationContext,
                ignoreOpponentAttackCheck))
        {
            return false;
        }

        if (IsRestSelfBlockedByCurrentState(source, timed))
        {
            return false;
        }

        // 場の起動／手札コマンドとも、必須の単体選択対象が無いときは起動不可
        if (IsOnActionActivatedFromField(source, side)
            || source.Data.IsCommand()
            || source.Data.id == PoorlyPlannedOffensiveCardId)
        {
            IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
            int startIndex = TimedStartsWithRestSelf(timed) ? 1 : 0;
            for (int i = startIndex; i < resolved.Count; i++)
            {
                EffectData effectData = resolved[i];
                if (effectData == null)
                {
                    continue;
                }

                // 「選んでもよい」効果は候補0でも発動可（シャイニングフィンガー等）
                if (effectData.optionalPlayerConfirm)
                {
                    continue;
                }

                // 発動条件つきの後続選択は、先行効果のあとで対象が決まる
                // （GD07-122：AP-3 のあと、条件を満たせば AP0 を破壊）。
                // いま候補が無くても【アクション】自体は出せる。
                if (i > startIndex && effectData.HasEffectActivationConditions())
                {
                    continue;
                }

                // ST12-011 は CanActivateMilliardo で可否判定済み。汎用 AttackedTargetOnly ゲートは使わない。
                // selectionMode 0 は JSON 既定値でもある。自分へのドロー等は攻撃対象がいなくても【アクション】可。
                // 攻撃対象限定の事前ゲートは、相手ユニットを狙う効果だけにかける（ダークネスフィンガー等）。
                bool attackedTargetNeedsEnemyUnit = effectData.selectionMode.IsAttackedTargetOnlyMode()
                    && effectData.target.IsOpponentUnitTarget();
                bool needsTargetGate = source?.Data?.id != 1000664
                    && source?.Data?.id != St13001QubeleyCardId
                    && (attackedTargetNeedsEnemyUnit
                        || EffectRequiresManualUnitSelection(effectData));
                if (!needsTargetGate)
                {
                    continue;
                }

                if (ResolveSelectableEffectTargets(source, side, effectData).Count == 0)
                {
                    return false;
                }
            }
        }

        int cost = timed.activationCost > 0
            ? timed.activationCost
            : (IsOnActionActivatedFromField(source, side) ? 0 : source.CurrentCost);
        if (cost <= 0)
        {
            return true;
        }

        int requiredLevel = IsOnActionActivatedFromField(source, side) ? 0 : source.CurrentLevel;
        return gundamRule != null
            && gundamRule.CanPlayCardWithAnyEx(ToRuleSide(side), requiredLevel, cost);
    }

    /// <summary>味方ブロッカーとバトル中の相手ユニットを選ぶ効果があるか（GD02-118 等）。</summary>
    private static bool TimedRequiresBattlingFriendlyBlockerSelect(TimedEffectData timed)
    {
        IReadOnlyList<EffectData> resolved = timed?.GetResolvedEffects();
        if (resolved == null)
        {
            return false;
        }

        for (int i = 0; i < resolved.Count; i++)
        {
            if (resolved[i] != null && resolved[i].requireTargetBattlingFriendlyBlocker)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>味方ブロッカーとユニットバトル中で、他条件も満たす選択対象が1体以上いるか。</summary>
    private bool CanActivateOnActionBattlingFriendlyBlockerSelect(
        PlayerType side,
        CardController source,
        TimedEffectData timed)
    {
        CardController attacking = _actionStepSession != null
            ? _actionStepSession.AttackingUnit
            : attackFlowAttackerUnit;
        PrepareOnActionCombatContextForUi(attacking);

        IReadOnlyList<EffectData> resolved = timed != null ? timed.GetResolvedEffects() : null;
        if (resolved == null || resolved.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < resolved.Count; i++)
        {
            EffectData effect = resolved[i];
            if (effect == null || !effect.requireTargetBattlingFriendlyBlocker)
            {
                continue;
            }

            if (ResolveSelectableEffectTargets(source, side, effect).Count > 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>相手ユニットとバトル中のユニットを選ぶ効果があるか（特権階級等）。</summary>
    private static bool TimedRequiresBattlingEnemyUnitSelect(TimedEffectData timed)
    {
        IReadOnlyList<EffectData> resolved = timed?.GetResolvedEffects();
        if (resolved == null)
        {
            return false;
        }

        for (int i = 0; i < resolved.Count; i++)
        {
            if (resolved[i] != null
                && (resolved[i].requireTargetBattlingEnemyUnit
                    || resolved[i].requireTargetBattlingEnemyHasBlocker
                    || resolved[i].requireTargetBattlingSourceUnit))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>相手ユニットとバトル中で、他条件も満たす選択対象が1体以上いるか。</summary>
    private bool CanActivateOnActionBattlingEnemyUnitSelect(
        PlayerType side,
        CardController source,
        TimedEffectData timed)
    {
        CardController attacking = _actionStepSession != null
            ? _actionStepSession.AttackingUnit
            : attackFlowAttackerUnit;
        PrepareOnActionCombatContextForUi(attacking);

        IReadOnlyList<EffectData> resolved = timed != null ? timed.GetResolvedEffects() : null;
        if (resolved == null || resolved.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < resolved.Count; i++)
        {
            EffectData effect = resolved[i];
            if (effect == null
                || (!effect.requireTargetBattlingEnemyUnit
                    && !effect.requireTargetBattlingEnemyHasBlocker
                    && !effect.requireTargetBattlingSourceUnit))
            {
                continue;
            }

            if (ResolveSelectableEffectTargets(source, side, effect).Count > 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>GD06-112: 味方〔エゥーゴ〕とユニットバトル中の相手が1体以上いるか。</summary>
    private bool CanActivateGd06112RivalryOnAction(PlayerType side, CardController source, TimedEffectData timed)
    {
        CardController attacking = _actionStepSession != null ? _actionStepSession.AttackingUnit : attackFlowAttackerUnit;
        PrepareOnActionCombatContextForUi(attacking);

        IReadOnlyList<EffectData> resolved = timed != null ? timed.GetResolvedEffects() : null;
        if (resolved == null || resolved.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < resolved.Count; i++)
        {
            EffectData effect = resolved[i];
            if (effect == null || effect.type != EffectType.Damage)
            {
                continue;
            }

            return ResolveSelectableEffectTargets(source, side, effect).Count > 0;
        }

        return false;
    }

    private bool IsOnActionOncePerTurnAvailable(PlayerType side, CardController source)
    {
        if (IsQubeleyOnActionFieldUnit(source) && HasUsedQubeleyFieldActionThisTurn(side, source))
        {
            return false;
        }

        TimedEffectData timed = FindFirstOnActionTimedBlock(source, out int blockIndex);
        if (timed == null || !timed.oncePerTurn || blockIndex < 0)
        {
            return true;
        }

        if (IsSt13001Qubeley(source) && TimedHasEffectBattle(timed))
        {
            return !HasUsedSt13001TokenBattleThisTurn(side, source);
        }

        CardController onceKeyCard = source?.Data?.id == 1000664
            ? ResolveMilliardoOncePerTurnKeyCard(source)
            : source;
        return !HasUsedPaidActivationThisTurn(side, onceKeyCard, blockIndex);
    }

    private void MarkOnActionOncePerTurnUsedIfNeeded(PlayerType side, CardController source)
    {
        if (IsQubeleyOnActionFieldUnit(source))
        {
            MarkQubeleyFieldActionUsedThisTurn(side, source);
        }

        TimedEffectData timed = FindFirstOnActionTimedBlock(source, out int blockIndex);
        if (timed == null || blockIndex < 0)
        {
            return;
        }

        if (IsSt13001Qubeley(source) && TimedHasEffectBattle(timed))
        {
            MarkSt13001TokenBattleUsedThisTurn(side, source);
            return;
        }

        if (!timed.oncePerTurn)
        {
            return;
        }

        CardController onceKeyCard = source?.Data?.id == 1000664
            ? ResolveMilliardoOncePerTurnKeyCard(source)
            : source;
        MarkPaidActivationUsedThisTurn(side, onceKeyCard, blockIndex);
    }

    private bool CanAffordOnMainActivation(PlayerType side, CardController source, TimedEffectData timed)
    {
        if (source == null || source.Data == null || gundamRule == null)
        {
            return false;
        }

        if (IsOnMainActivatedFromHand(source, side))
        {
            Gundam2024RuleScript.PlayerState state = side == PlayerType.Player
                ? gundamRule.Player
                : gundamRule.Enemy;
            if (state.TotalLevel < source.CurrentLevel)
            {
                return false;
            }
        }

        int cost = GetOnMainActivationCost(source, timed, side);
        if (cost <= 0)
        {
            return true;
        }

        Gundam2024RuleScript.PlayerState resourceState = side == PlayerType.Player
            ? gundamRule.Player
            : gundamRule.Enemy;
        int requiredLevel = IsOnMainActivatedFromHand(source, side) ? source.CurrentLevel : 0;
        return gundamRule.CanPlayCardWithAnyEx(ToRuleSide(side), requiredLevel, cost);
    }

    private bool TryConsumeOnMainActivationCost(PlayerType side, CardController source, TimedEffectData timed)
    {
        int cost = GetOnMainActivationCost(source, timed, side);
        int exToUse = 0;
        if (cost > 0 && gundamRule != null)
        {
            Gundam2024RuleScript.PlayerState resourceState = side == PlayerType.Player
                ? gundamRule.Player
                : gundamRule.Enemy;
            exToUse = Gundam2024RuleScript.GetExNeededForCost(resourceState, cost);
        }

        return TryConsumeOnMainActivationCost(side, source, timed, exToUse);
    }

    private bool TryConsumeOnMainActivationCost(
        PlayerType side,
        CardController source,
        TimedEffectData timed,
        int exToUse)
    {
        if (source == null || source.Data == null)
        {
            return false;
        }

        int cost = GetOnMainActivationCost(source, timed, side);
        if (cost <= 0)
        {
            NoteCommandPlayedWithExResource(source, 0);
            return true;
        }

        if (IsResolvingBurstEffect && IsOnMainActivatedFromHand(source, side))
        {
            Debug.LogWarning(
                $"[OnMain] Skipped resource consume during burst (cardId:{source.Data.id}).");
            return false;
        }

        Gundam2024RuleScript.PlayerSide ruleSide = ToRuleSide(side);
        int requiredLevel = IsOnMainActivatedFromHand(source, side) ? source.CurrentLevel : -1;
        if (!gundamRule.TryConsumeResource(
                ruleSide,
                cost,
                exToUse,
                source.Data.id,
                requiredLevel))
        {
            Debug.Log("OnMain: リソース不足で実行できません。");
            return false;
        }

        AfterLocalResourceConsumed(ruleSide, exToUse, source.Data);
        NoteCommandPlayedWithExResource(source, exToUse);
        RecordPaidUnitEffectCostIfApplicable(side, source, cost);
        return true;
    }

    private bool IsOnMainTimedBlockAvailableNow(
        PlayerType side,
        CardController source,
        TimedEffectData timed,
        int blockIndex,
        EffectActivationContext activationContext)
    {
        if (timed == null || !timed.HasResolvedEffects())
        {
            return false;
        }

        // 配備前破壊の履歴があれば、判定直前にアーム（ResetRuntime 後でも復旧）
        TryArmCardFromOwnEffectDestroyHistory(source, side);

        if (IsSt13001Qubeley(source) && TimedHasEffectBattle(timed))
        {
            if (HasUsedSt13001TokenBattleThisTurn(side, source)
                || !HasQubeleyTokenBattleTargetsNow(side))
            {
                return false;
            }
        }
        else if (timed.oncePerTurn && HasUsedPaidActivationThisTurn(side, source, blockIndex))
        {
            return false;
        }

        if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, activationContext))
        {
            return false;
        }

        if (source?.Data?.id == 1000666
            && (GetAliveUnitsForEffectBattle(side).Count == 0
                || GetAliveUnitsForEffectBattle(
                    side == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player).Count == 0))
        {
            return false;
        }

        if (IsDeferredOnMainDestroyCost(timed))
        {
            EffectData destroyCost = timed.GetResolvedEffects()[0];
            if (ResolveSelectableEffectTargets(source, side, destroyCost).Count == 0)
            {
                return false;
            }
        }

        if (IsDeferredOnMainRestAllyCost(timed))
        {
            EffectData restCost = timed.GetResolvedEffects()[0];
            int need = restCost != null ? restCost.GetSelectMinCount() : 1;
            if (ResolveSelectableEffectTargets(source, side, restCost).Count < need)
            {
                return false;
            }
        }

        if (IsRestSelfBlockedByCurrentState(source, timed))
        {
            return false;
        }

        // 手札からの【メイン】はコマンド／コマンドパイロットのみ。
        // ユニット・ベースの【起動・メイン】（ガザC 等）は場からのみ起動する。
        if (IsOnMainActivatedFromHand(source, side)
            && source.Data != null
            && !source.Data.IsCommand())
        {
            return false;
        }

        // 手札コマンドは原則として対象不足を事前ゲートしない。
        // 「選んでそうしたなら」の必須対象（abortRemainingChainOnSkip）と
        // 場のユニット起動【メイン】／PoorlyPlanned だけ候補を事前確認する。
        bool isHandCommand = source.Data != null && source.Data.IsCommand();
        IReadOnlyList<EffectData> resolvedOnMainForGate = timed.GetResolvedEffects();
        if (isHandCommand)
        {
            for (int i = 0; i < resolvedOnMainForGate.Count; i++)
            {
                EffectData requiredPick = resolvedOnMainForGate[i];
                if (requiredPick == null
                    || !requiredPick.abortRemainingChainOnSkip
                    || requiredPick.optionalPlayerConfirm
                    || !EffectRequiresManualUnitSelection(requiredPick))
                {
                    continue;
                }

                if (requiredPick.HasEffectActivationConditions()
                    && !EffectActivationEvaluator.AreAllConditionsMet(
                        requiredPick.effectActivationConditions,
                        activationContext))
                {
                    continue;
                }

                List<CardController> requiredSelectable = ResolveSelectableEffectTargets(source, side, requiredPick);
                if (requiredSelectable.Count < requiredPick.GetSelectMinCount())
                {
                    return false;
                }
            }
        }

        if ((!IsOnMainActivatedFromHand(source, side) && !isHandCommand)
            || source.Data.id == PoorlyPlannedOffensiveCardId)
        {
            IReadOnlyList<EffectData> resolvedOnMain = timed.GetResolvedEffects();
            int manualTargetStartIndex = TimedStartsWithRestSelf(timed) ? 1 : 0;
            for (int i = manualTargetStartIndex; i < resolvedOnMain.Count; i++)
            {
                EffectData effectData = resolvedOnMain[i];
                if (!EffectRequiresManualUnitSelection(effectData))
                {
                    continue;
                }

                if (effectData.HasEffectActivationConditions()
                    && !EffectActivationEvaluator.AreAllConditionsMet(
                        effectData.effectActivationConditions,
                        activationContext))
                {
                    continue;
                }

                // 「選んでもよい」効果は候補0でも発動可
                if (effectData.optionalPlayerConfirm)
                {
                    continue;
                }

                List<CardController> selectable = ResolveSelectableEffectTargets(source, side, effectData);
                int need = effectData.GetSelectMinCount();
                if (selectable.Count < need
                    || (effectData.requireDistinctCardNames && CountDistinctCardNames(selectable) < need))
                {
                    // 条件付き手動効果は候補0でも他効果があれば発動可
                    if (!effectData.HasEffectActivationConditions())
                    {
                        return false;
                    }

                    continue;
                }
            }
        }

        if (!HasOnMainDeployZoneCandidatesIfRequired(side, timed))
        {
            return false;
        }

        if (!HasOnMainExactTrashExileCandidatesIfRequired(side, timed))
        {
            return false;
        }

        if (!HasMeaningfulOnMainEffectsIncludingChooseOne(side, source, timed))
        {
            return false;
        }

        return CanAffordOnMainActivation(side, source, timed);
    }

    /// <summary>
    /// 先頭が「自身 REST」のとき、搭乗ホストが既に REST なら起動不可。
    /// パイロット効果の自身はユニット側として解決する。
    /// </summary>
    private bool IsRestSelfBlockedByCurrentState(CardController source, TimedEffectData timed)
    {
        if (!TimedStartsWithRestSelf(timed))
        {
            return false;
        }

        CardController host = ResolveEffectSourceBattleHost(source) ?? source;
        return host != null && host.IsRestState;
    }

    /// <summary>OnMain の先頭が「自身を REST」のとき true（Axis 等）。</summary>
    private static bool TimedStartsWithRestSelf(TimedEffectData timed)
    {
        IReadOnlyList<EffectData> effects = timed?.GetResolvedEffects();
        if (effects == null || effects.Count == 0)
        {
            return false;
        }

        EffectData first = effects[0];
        return first != null
            && first.type == EffectType.Rest
            && first.target == TargetType.Self;
    }

    /// <summary>手札／トラッシュ配備（選択必須）を含む OnMain は、候補が1枚以上あるときだけ発動可。</summary>
    private bool HasOnMainDeployZoneCandidatesIfRequired(PlayerType side, TimedEffectData timed)
    {
        IReadOnlyList<EffectData> effects = timed?.GetResolvedEffects();
        if (effects == null)
        {
            return true;
        }

        bool hasHandDeploySelect = false;
        bool hasTrashDeploySelect = false;
        for (int i = 0; i < effects.Count; i++)
        {
            EffectData effect = effects[i];
            if (effect == null || effect.type != EffectType.DeployUnit)
            {
                continue;
            }

            if (effect.deployUnitSource == DeployUnitSource.Hand)
            {
                if (!effect.RequiresDeployUnitZoneSelection())
                {
                    continue;
                }

                hasHandDeploySelect = true;
                if (CollectHandDeployCandidates(side, effect).Count > 0)
                {
                    return true;
                }
            }
            else if (effect.deployUnitSource == DeployUnitSource.Trash)
            {
                hasTrashDeploySelect = true;
                CardGameRule trashRule = ResolveTrashRuleForEffect(side, effect);
                if (trashRule != null)
                {
                    List<TrashExileCandidate> trashCandidates = CollectTrashDeployCandidates(trashRule, effect);
                    if (effect.deployUnitPayCost)
                    {
                        trashCandidates = FilterAffordableTrashDeployCandidates(side, trashCandidates);
                    }

                    if (trashCandidates.Count > 0)
                    {
                        return true;
                    }
                }
            }
        }

        return !hasHandDeploySelect && !hasTrashDeploySelect;
    }

    /// <summary>
    /// 正確枚数のトラッシュ除外（決戦の切り札等）は、候補が足りないときは【メイン】発動不可。
    /// </summary>
    private bool HasOnMainExactTrashExileCandidatesIfRequired(PlayerType side, TimedEffectData timed)
    {
        IReadOnlyList<EffectData> effects = timed?.GetResolvedEffects();
        if (effects == null)
        {
            return true;
        }

        for (int i = 0; i < effects.Count; i++)
        {
            EffectData effect = effects[i];
            if (effect == null
                || effect.type != EffectType.ExileFromTrash
                || !effect.requireExactExileCount)
            {
                continue;
            }

            int need = Mathf.Max(1, effect.value);
            CardGameRule trashRule = ResolveTrashRuleForEffect(side, effect);
            if (trashRule == null)
            {
                return false;
            }

            List<TrashExileCandidate> candidates = CollectTrashExileCandidates(trashRule, effect);
            if (candidates.Count < need)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>搭乗パイロットの【起動・メイン】用ブロック index（本体 timedEffects と衝突しない値）。</summary>
    private const int MountedPilotOnMainBlockIndexBase = 810000;

    private List<OnMainExecutableBlock> CollectExecutableOnMainBlocks(PlayerType side, CardController source)
    {
        List<OnMainExecutableBlock> blocks = new List<OnMainExecutableBlock>();
        if (source == null || source.Data == null)
        {
            return blocks;
        }

        AbsorbDeployedFieldUnitsIntoBattleZoneLists();
        EffectActivationContext activationContext = BuildActivationContext(side, source);
        if (source.Data.timedEffects != null)
        {
            for (int i = 0; i < source.Data.timedEffects.Count; i++)
            {
                TimedEffectData timed = source.Data.timedEffects[i];
                if (timed == null || timed.timing != EffectTiming.OnMain)
                {
                    continue;
                }

                if (!IsOnMainTimedBlockAvailableNow(side, source, timed, i, activationContext))
                {
                    continue;
                }

                blocks.Add(new OnMainExecutableBlock(timed, i));
            }
        }

        TryAppendMountedPilotOnMainBlocks(side, source, blocks, activationContext);
        TryAppendCopiedSupportOnMainBlock(side, source, blocks);

        return blocks;
    }

    /// <summary>
    /// 搭乗パイロットの【起動・メイン】（《援護》等）はホストユニットから起動する。
    /// 自身 REST と「他の味方」除外をユニット側で解決する。
    /// </summary>
    private void TryAppendMountedPilotOnMainBlocks(
        PlayerType side,
        CardController source,
        List<OnMainExecutableBlock> blocks,
        EffectActivationContext activationContext)
    {
        if (blocks == null
            || source == null
            || source.Data == null
            || !source.Data.IsUnitLike())
        {
            return;
        }

        CardController pilot = source.MountedPilot;
        if (pilot == null || pilot.Data == null || !pilot.Data.IsPilot() || pilot.Data.timedEffects == null)
        {
            return;
        }

        for (int i = 0; i < pilot.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = pilot.Data.timedEffects[i];
            if (timed == null || timed.timing != EffectTiming.OnMain)
            {
                continue;
            }

            int blockIndex = MountedPilotOnMainBlockIndexBase + i;
            if (!IsOnMainTimedBlockAvailableNow(side, source, timed, blockIndex, activationContext))
            {
                continue;
            }

            blocks.Add(new OnMainExecutableBlock(timed, blockIndex));
        }
    }

    private List<EffectData> BuildOnMainExecutableEffects(PlayerType side, CardController source)
    {
        List<EffectData> list = new List<EffectData>();
        List<OnMainExecutableBlock> blocks = CollectExecutableOnMainBlocks(side, source);
        for (int i = 0; i < blocks.Count; i++)
        {
            IReadOnlyList<EffectData> resolved = blocks[i].Timed.GetResolvedEffects();
            for (int j = 0; j < resolved.Count; j++)
            {
                if (resolved[j] != null)
                {
                    list.Add(resolved[j]);
                }
            }
        }

        return list;
    }

    private string FormatOnMainActivationButtonLabel(CardController source, PlayerType ownerType)
    {
        List<OnMainExecutableBlock> blocks = CollectExecutableOnMainBlocks(ownerType, source);
        if (blocks.Count == 0)
        {
            return GameLocale.T("効果発動", "Activate effect");
        }

        int cost = GetOnMainActivationCost(source, blocks[0].Timed, ownerType);
        if (cost > 0)
        {
            return GameLocale.T($"効果発動 ({cost})", $"Activate effect ({cost})");
        }

        return GameLocale.T("メイン効果を発動", "Activate Main effect");
    }
}
