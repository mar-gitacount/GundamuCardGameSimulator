using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// カード効果の発動条件（フィールド走査・Feature 参照）を評価する。
/// </summary>
public sealed class EffectActivationContext
{
    public BattleGameMain.PlayerType OwnerType { get; }
    public CardController SourceCard { get; }
    public IReadOnlyList<CardController> PlayerBattleZone { get; }
    public IReadOnlyList<CardController> EnemyBattleZone { get; }
    public IReadOnlyList<CardController> PlayerHand { get; }
    public IReadOnlyList<CardController> EnemyHand { get; }
    public bool IsOwnerTurn { get; }

    /// <summary>OnPilotMounted 時の搭乗先ユニット（未設定時は Source が Unit ならそれを使用）。OnLink でも同様。</summary>
    public CardController MountHostUnit { get; }

    /// <summary>OnPilotMounted / OnLink 時に載せたパイロット（未設定時は MountHostUnit.MountedPilot）。</summary>
    public CardController MountedPilot { get; }

    /// <summary>同一チェーン内で MillTopToTrash / ExileFromDeck 等が観測したカード。</summary>
    public IReadOnlyList<CardData> ObservedCards { get; }

    public IReadOnlyList<int> OwnerTrashCardIds { get; }
    public IReadOnlyList<int> OpponentTrashCardIds { get; }

    /// <summary>
    /// OnMain 等の同一チェーン内で CompareFieldUnitCount を評価するとき、
    /// 発動開始時点のオーナーバトルゾーン生存ユニット数（-1 なら未固定で都度カウント）。
    /// </summary>
    public int FrozenOwnerBattleAliveUnitCount { get; }

    public bool HasFrozenOwnerBattleAliveUnitCount => FrozenOwnerBattleAliveUnitCount >= 0;

    /// <summary>同一チェーン内で直前までに実ダメージが1以上入ったか。</summary>
    public bool PriorChainDealtDamage { get; }

    /// <summary>直前チェーンで手動選択したユニット（PriorChainPickedHasFeature 等）。</summary>
    public IReadOnlyList<CardController> PriorChainPickedUnits { get; }

    /// <summary>破壊時効果用。このカードを破壊したカード（未設定可）。</summary>
    public CardController DestroyingCard { get; }

    /// <summary>破壊者のオーナー。DestroyingCard があるときのみ意味を持つ。</summary>
    public BattleGameMain.PlayerType DestroyingCardOwner { get; }

    /// <summary>破壊者オーナーが解決済みか。</summary>
    public bool HasDestroyingCardOwner { get; }

    /// <summary>ユニット戦闘ダメージで破壊されたか（OnEnemyUnitDestroyed のバトル破壊限定条件用）。</summary>
    public bool DestroyedByBattleDamage { get; }

    /// <summary>効果ダメージで破壊されたか（OnEnemyUnitDestroyed の効果ダメージ破壊限定条件用）。</summary>
    public bool DestroyedByEffectDamage { get; }

    /// <summary>このターン中にオーナーが〔必殺技〕コマンドのメイン／アクションを発動済みか。</summary>
    public bool OwnerActivatedSpecialMoveCommandThisTurn { get; }

    /// <summary>このターン中にオーナーが効果で自分のリソースをアクティブにしたか。</summary>
    public bool OwnerActivatedResourceByEffectThisTurn { get; }

    /// <summary>オーナーのシールドエリアに配備ベースカードまたは EX ベースがある。</summary>
    public bool OwnerHasDeployedBase { get; }

    /// <summary>相手のシールドエリアに配備ベースカードがある（EXベースは含まない）。</summary>
    public bool OpponentHasDeployedBase { get; }

    /// <summary>オーナーの配備ベース本体（特徴判定用。未配備なら null）。</summary>
    public CardController OwnerDeployedBase { get; }

    /// <summary>効果オーナーの TotalLevel（level + exResource）。-1 なら未設定。</summary>
    public int OwnerTotalLevel { get; }

    /// <summary>効果オーナーの EX リソース枚数。-1 なら未設定。</summary>
    public int OwnerExResource { get; }

    /// <summary>相手の EX リソース枚数。-1 なら未設定。</summary>
    public int OpponentExResource { get; }

    /// <summary>
    /// このターン中、オーナーがユニット効果に支払ったコスト合計。-1 なら未設定。
    /// </summary>
    public int OwnerPaidUnitEffectCostThisTurn { get; }

    /// <summary>このターン中、オーナーが効果で1枚以上ドローしたか。</summary>
    public bool OwnerDrewWithEffectThisTurn { get; }

    /// <summary>このターン中、相手ユニットが1度以上アタック宣言したか。</summary>
    public bool OpponentUnitsHaveAttackedThisTurn { get; }

    /// <summary>相手のシールド枚数。未設定は -1。</summary>
    public int OpponentShieldCount { get; }

    /// <summary>OnAttack 時、攻撃先が敵ユニット（シールド攻撃ではない）。</summary>
    public bool SourceAttackingEnemyUnit { get; }

    /// <summary>OnAttack 時、攻撃先が相手プレイヤー（シールド攻撃）。</summary>
    public bool SourceAttackingEnemyPlayer { get; }

    /// <summary>現在バトル中の相手ユニット（ブロック後の最終対戦相手）。</summary>
    public CardController BattlingEnemyUnit { get; }

    /// <summary>
    /// OnEnemyUnitDestroyed 時、破壊されたユニットがリンク中だったか
    /// （パイロット切り離し前に確定した値）。
    /// </summary>
    public bool DestroyedUnitWasLinked { get; }

    /// <summary>
    /// OnEnemyUnitDestroyed 時、破壊されたユニットにセットされていたパイロットの CardData
    /// （切り離し・トラッシュ送付後も ScriptableObject として参照できる）。
    /// </summary>
    public CardData DestroyedUnitMountedPilotData { get; }

    /// <summary>
    /// このターン中、オーナーの味方ユニットがバトルダメージで相手ユニットを破壊したとき、
    /// そのキル元ユニットが持っていた Feature ID。
    /// </summary>
    public IReadOnlyList<int> OwnerAllyBattleDamageKillFeatureIdsThisTurn { get; }

    public EffectActivationContext(
        BattleGameMain.PlayerType ownerType,
        CardController sourceCard,
        IReadOnlyList<CardController> playerBattleZone,
        IReadOnlyList<CardController> enemyBattleZone,
        IReadOnlyList<CardController> playerHand,
        IReadOnlyList<CardController> enemyHand,
        bool isOwnerTurn,
        CardController mountHostUnit = null,
        CardController mountedPilot = null,
        IReadOnlyList<CardData> observedCards = null,
        IReadOnlyList<int> ownerTrashCardIds = null,
        IReadOnlyList<int> opponentTrashCardIds = null,
        int frozenOwnerBattleAliveUnitCount = -1,
        bool priorChainDealtDamage = false,
        IReadOnlyList<CardController> priorChainPickedUnits = null,
        CardController destroyingCard = null,
        bool hasDestroyingCardOwner = false,
        BattleGameMain.PlayerType destroyingCardOwner = default,
        bool destroyedByBattleDamage = false,
        bool destroyedByEffectDamage = false,
        bool ownerActivatedSpecialMoveCommandThisTurn = false,
        bool ownerHasDeployedBase = false,
        bool sourceAttackingEnemyUnit = false,
        bool destroyedUnitWasLinked = false,
        bool sourceAttackingEnemyPlayer = false,
        CardController battlingEnemyUnit = null,
        int ownerTotalLevel = -1,
        int ownerExResource = -1,
        bool ownerActivatedResourceByEffectThisTurn = false,
        int ownerPaidUnitEffectCostThisTurn = -1,
        bool ownerDrewWithEffectThisTurn = false,
        CardController ownerDeployedBase = null,
        bool opponentUnitsHaveAttackedThisTurn = false,
        int opponentShieldCount = -1,
        CardData destroyedUnitMountedPilotData = null,
        bool opponentHasDeployedBase = false,
        int opponentExResource = -1,
        IReadOnlyList<int> ownerAllyBattleDamageKillFeatureIdsThisTurn = null)
    {
        OwnerType = ownerType;
        SourceCard = sourceCard;
        PlayerBattleZone = playerBattleZone ?? System.Array.Empty<CardController>();
        EnemyBattleZone = enemyBattleZone ?? System.Array.Empty<CardController>();
        PlayerHand = playerHand ?? System.Array.Empty<CardController>();
        EnemyHand = enemyHand ?? System.Array.Empty<CardController>();
        IsOwnerTurn = isOwnerTurn;
        MountHostUnit = mountHostUnit;
        MountedPilot = mountedPilot;
        ObservedCards = observedCards ?? System.Array.Empty<CardData>();
        OwnerTrashCardIds = ownerTrashCardIds ?? System.Array.Empty<int>();
        OpponentTrashCardIds = opponentTrashCardIds ?? System.Array.Empty<int>();
        FrozenOwnerBattleAliveUnitCount = frozenOwnerBattleAliveUnitCount;
        PriorChainDealtDamage = priorChainDealtDamage;
        PriorChainPickedUnits = priorChainPickedUnits ?? System.Array.Empty<CardController>();
        DestroyingCard = destroyingCard;
        HasDestroyingCardOwner = hasDestroyingCardOwner;
        DestroyingCardOwner = destroyingCardOwner;
        DestroyedByBattleDamage = destroyedByBattleDamage;
        DestroyedByEffectDamage = destroyedByEffectDamage;
        OwnerActivatedSpecialMoveCommandThisTurn = ownerActivatedSpecialMoveCommandThisTurn;
        OwnerHasDeployedBase = ownerHasDeployedBase;
        SourceAttackingEnemyUnit = sourceAttackingEnemyUnit;
        DestroyedUnitWasLinked = destroyedUnitWasLinked;
        SourceAttackingEnemyPlayer = sourceAttackingEnemyPlayer;
        BattlingEnemyUnit = battlingEnemyUnit;
        OwnerTotalLevel = ownerTotalLevel;
        OwnerExResource = ownerExResource;
        OwnerActivatedResourceByEffectThisTurn = ownerActivatedResourceByEffectThisTurn;
        OwnerPaidUnitEffectCostThisTurn = ownerPaidUnitEffectCostThisTurn;
        OwnerDrewWithEffectThisTurn = ownerDrewWithEffectThisTurn;
        OwnerDeployedBase = ownerDeployedBase;
        OpponentUnitsHaveAttackedThisTurn = opponentUnitsHaveAttackedThisTurn;
        OpponentShieldCount = opponentShieldCount;
        DestroyedUnitMountedPilotData = destroyedUnitMountedPilotData;
        OpponentHasDeployedBase = opponentHasDeployedBase;
        OpponentExResource = opponentExResource;
        OwnerAllyBattleDamageKillFeatureIdsThisTurn =
            ownerAllyBattleDamageKillFeatureIdsThisTurn ?? System.Array.Empty<int>();
    }

    /// <summary>いま発動したコマンド。〔シャッフル同盟〕コマンド発動時の監視条件用。</summary>
    public CardData ActivatedCommand { get; set; }

    /// <summary>攻撃宣言中のユニット。コマンドの「アタック中のユニット」判定用。</summary>
    public CardController CurrentAttackingUnit { get; set; }

    /// <summary>
    /// このターン、効果源以外の〔ミリシャ〕または〔ディアナ・カウンター〕ユニットの効果に①以上支払った。
    /// GD04-069。ソースごとに Build 側がセットする。
    /// </summary>
    public bool OwnerPaidOtherMilitiaOrDianaCounterUnitEffectThisTurn { get; set; }

    public EffectActivationContext WithFrozenOwnerBattleAliveUnitCount(int count)
    {
        if (count < 0 || count == FrozenOwnerBattleAliveUnitCount)
        {
            return this;
        }

        return CloneWith(
            frozenOwnerBattleAliveUnitCount: count);
    }

    /// <summary>チェーン途中で増えた観測カードを反映する（援護バフ対象の Feature 判定など）。</summary>
    public EffectActivationContext WithObservedCards(IReadOnlyList<CardData> observedCards)
    {
        return CloneWith(observedCards: observedCards ?? System.Array.Empty<CardData>());
    }

    public EffectActivationContext WithPriorChainDealtDamage(bool priorChainDealtDamage)
    {
        if (priorChainDealtDamage == PriorChainDealtDamage)
        {
            return this;
        }

        return CloneWith(priorChainDealtDamage: priorChainDealtDamage);
    }

    public EffectActivationContext WithPriorChainPickedUnits(IReadOnlyList<CardController> priorChainPickedUnits)
    {
        return CloneWith(priorChainPickedUnits: priorChainPickedUnits ?? System.Array.Empty<CardController>());
    }

    private EffectActivationContext CloneWith(
        IReadOnlyList<CardData> observedCards = null,
        int? frozenOwnerBattleAliveUnitCount = null,
        bool? priorChainDealtDamage = null,
        IReadOnlyList<CardController> priorChainPickedUnits = null)
    {
        EffectActivationContext clone = new EffectActivationContext(
            OwnerType,
            SourceCard,
            PlayerBattleZone,
            EnemyBattleZone,
            PlayerHand,
            EnemyHand,
            IsOwnerTurn,
            MountHostUnit,
            MountedPilot,
            observedCards ?? ObservedCards,
            OwnerTrashCardIds,
            OpponentTrashCardIds,
            frozenOwnerBattleAliveUnitCount ?? FrozenOwnerBattleAliveUnitCount,
            priorChainDealtDamage ?? PriorChainDealtDamage,
            priorChainPickedUnits ?? PriorChainPickedUnits,
            DestroyingCard,
            HasDestroyingCardOwner,
            DestroyingCardOwner,
            DestroyedByBattleDamage,
            DestroyedByEffectDamage,
            OwnerActivatedSpecialMoveCommandThisTurn,
            OwnerHasDeployedBase,
            SourceAttackingEnemyUnit,
            DestroyedUnitWasLinked,
            SourceAttackingEnemyPlayer,
            BattlingEnemyUnit,
            OwnerTotalLevel,
            OwnerExResource,
            OwnerActivatedResourceByEffectThisTurn,
            OwnerPaidUnitEffectCostThisTurn,
            OwnerDrewWithEffectThisTurn,
            OwnerDeployedBase,
            OpponentUnitsHaveAttackedThisTurn,
            OpponentShieldCount,
            DestroyedUnitMountedPilotData,
            OpponentHasDeployedBase,
            OpponentExResource,
            OwnerAllyBattleDamageKillFeatureIdsThisTurn);
        clone.ActivatedCommand = ActivatedCommand;
        clone.CurrentAttackingUnit = CurrentAttackingUnit;
        return clone;
    }
}

public static class EffectActivationEvaluator
{
    public static bool ContainsObservedCardCondition(IList<EffectActivationCondition> conditions)
    {
        if (conditions == null || conditions.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < conditions.Count; i++)
        {
            EffectActivationCondition c = conditions[i];
            if (c != null && (c.checkKind == EffectActivationCheckKind.ObservedCardHasFeature
                || c.checkKind == EffectActivationCheckKind.ObservedCardIsType))
            {
                return true;
            }
        }

        return false;
    }

    public static bool ContainsPriorChainPickedCondition(IList<EffectActivationCondition> conditions)
    {
        if (conditions == null || conditions.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < conditions.Count; i++)
        {
            EffectActivationCondition c = conditions[i];
            if (c != null
                && (c.checkKind == EffectActivationCheckKind.PriorChainPickedHasFeature
                    || c.checkKind == EffectActivationCheckKind.PriorChainPickedIsLinked))
            {
                return true;
            }
        }

        return false;
    }

    public static bool AreAllConditionsMet(IList<EffectActivationCondition> conditions, EffectActivationContext ctx)
    {
        if (conditions == null || conditions.Count == 0)
        {
            return true;
        }

        if (ctx == null)
        {
            return false;
        }

        for (int i = 0; i < conditions.Count; i++)
        {
            EffectActivationCondition c = conditions[i];
            if (c == null)
            {
                continue;
            }

            if (!EvaluateSingle(c, ctx))
            {
                return false;
            }
        }

        return true;
    }

    public static bool AreAllConditionsMet(
        IList<EffectActivationCondition> conditions,
        EffectActivationContext ctx,
        bool ignoreOpponentUnitsAttackedCheck)
    {
        if (conditions == null || conditions.Count == 0)
        {
            return true;
        }

        if (ctx == null)
        {
            return false;
        }

        for (int i = 0; i < conditions.Count; i++)
        {
            EffectActivationCondition c = conditions[i];
            if (c == null)
            {
                continue;
            }

            if (ignoreOpponentUnitsAttackedCheck
                && c.checkKind == EffectActivationCheckKind.EnemyUnitsHaveNotAttackedThisTurn)
            {
                continue;
            }

            if (!EvaluateSingle(c, ctx))
            {
                return false;
            }
        }

        return true;
    }

    public static bool AreTimedConditionsMet(TimedEffectData timed, EffectActivationContext ctx)
    {
        return AreTimedConditionsMet(timed, ctx, ignoreOpponentUnitsAttackedCheck: false);
    }

    public static bool AreTimedConditionsMet(
        TimedEffectData timed,
        EffectActivationContext ctx,
        bool ignoreOpponentUnitsAttackedCheck)
    {
        if (timed == null || !timed.HasActivationConditions())
        {
            return true;
        }

        return AreAllConditionsMet(timed.activationConditions, ctx, ignoreOpponentUnitsAttackedCheck);
    }

    private static bool EvaluateSingle(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c.turnCheck != EffectTurnCheckKind.Unset)
        {
            bool expectOwnerTurn = c.turnCheck == EffectTurnCheckKind.OwnerTurn;
            if (ctx.IsOwnerTurn != expectOwnerTurn)
            {
                return false;
            }
        }

        // 未指定なら、この条件ブロックはターン条件以外を無視して通す。
        if (c.checkKind == EffectActivationCheckKind.Unset)
        {
            return true;
        }

        if (c.checkKind == EffectActivationCheckKind.MountedPilot)
        {
            return EvaluateMountedPilot(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.SourceUnitStat)
        {
            return EvaluateSourceUnitStat(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.SourceUnitDamaged)
        {
            return EvaluateSourceUnitDamaged(ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.SourceUnitIsLinked)
        {
            return EvaluateSourceUnitLinked(ctx, expectLinked: true);
        }

        if (c.checkKind == EffectActivationCheckKind.SourceUnitIsNotLinked)
        {
            return EvaluateSourceUnitLinked(ctx, expectLinked: false);
        }

        if (c.checkKind == EffectActivationCheckKind.SourceUnitIsRest)
        {
            return EvaluateSourceUnitIsRest(ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.SourceUnitIsNotRest)
        {
            return EvaluateSourceUnitIsNotRest(ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.SourcePilotMountedThisTurn)
        {
            return EvaluateSourcePilotMountedThisTurn(ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.OwnerAllyFeatureUnitDestroyedEnemyByBattleDamageThisTurn)
        {
            return EvaluateOwnerAllyFeatureUnitDestroyedEnemyByBattleDamageThisTurn(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.SourceHasOwnerEffectDestroyArmed)
        {
            return EvaluateSourceHasOwnerEffectDestroyArmed(ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.DestroyingOwnerIsAlly)
        {
            return EvaluateDestroyingOwnerIsAlly(ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.SourceHasFeature)
        {
            return EvaluateSourceHasFeature(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.SourceHasBreach)
        {
            return EvaluateSourceHasBreach(ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.SourceMountHostHasRepair)
        {
            return EvaluateSourceMountHostHasRepair(ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.SourceUnitIsColor)
        {
            return EvaluateSourceUnitIsColor(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.MountHostIsSelfOrOwnerWhiteUnit)
        {
            return EvaluateMountHostIsSelfOrOwnerWhiteUnit(ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.OpponentHandCountAtLeast)
        {
            return EvaluateOpponentHandCountAtLeast(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.OwnerHandCount)
        {
            return EvaluateOwnerHandCount(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.OpponentShieldCount)
        {
            return EvaluateOpponentShieldCount(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.OwnerHasLinkedUnit)
        {
            return EvaluateOwnerHasLinkedUnit(c, ctx, excludeSource: false);
        }

        if (c.checkKind == EffectActivationCheckKind.OwnerHasOtherLinkedUnit)
        {
            return EvaluateOwnerHasLinkedUnit(c, ctx, excludeSource: true);
        }

        if (c.checkKind == EffectActivationCheckKind.OwnerHasOtherUnitWithFeature)
        {
            return EvaluateOwnerHasOtherUnitWithFeature(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.OwnerHasMountedPilotWithFeature)
        {
            return EvaluateOwnerHasMountedPilotWithFeature(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.OwnerTotalLevel)
        {
            return EvaluateOwnerTotalLevel(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.OwnerExResource)
        {
            return EvaluateOwnerExResource(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.OpponentExResource)
        {
            return EvaluateOpponentExResource(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.DestroyedByBattleDamage)
        {
            return ctx.DestroyedByBattleDamage;
        }

        if (c.checkKind == EffectActivationCheckKind.DestroyedByEffectDamage)
        {
            return ctx.DestroyedByEffectDamage;
        }

        if (c.checkKind == EffectActivationCheckKind.DestroyedByDamage)
        {
            return ctx.DestroyedByBattleDamage || ctx.DestroyedByEffectDamage;
        }

        if (c.checkKind == EffectActivationCheckKind.TrashHasCardNameContains)
        {
            return EvaluateTrashHasCardNameContains(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.PriorChainPickedHasFeature)
        {
            return EvaluatePriorChainPickedHasFeature(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.PriorChainPickedIsLinked)
        {
            return EvaluatePriorChainPickedIsLinked(ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.EnemyUnitsHaveNotAttackedThisTurn)
        {
            return ctx != null && !ctx.OpponentUnitsHaveAttackedThisTurn;
        }

        if (c.checkKind == EffectActivationCheckKind.OwnerActivatedSpecialMoveCommandThisTurn)
        {
            return ctx.OwnerActivatedSpecialMoveCommandThisTurn;
        }

        if (c.checkKind == EffectActivationCheckKind.OwnerHasNotActivatedResourceByEffectThisTurn)
        {
            return ctx != null && !ctx.OwnerActivatedResourceByEffectThisTurn;
        }

        if (c.checkKind == EffectActivationCheckKind.OwnerBattleUnitNameContains)
        {
            return EvaluateOwnerBattleUnitNameContains(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.OwnerHasLinkedUnitWithFeature)
        {
            return EvaluateOwnerHasLinkedUnitWithFeature(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.TrashHasColor)
        {
            return EvaluateTrashHasColor(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.OpponentHasNoBase)
        {
            return ctx != null && !ctx.OpponentHasDeployedBase;
        }

        if (c.checkKind == EffectActivationCheckKind.OwnerHasDeployedBase)
        {
            CardController deployedBase = ctx != null ? ctx.OwnerDeployedBase : null;
            bool hasBase = ctx != null
                && (ctx.OwnerHasDeployedBase
                    || (deployedBase != null && deployedBase.Data != null && deployedBase.CurrentHp > 0));
            if (!hasBase)
            {
                return false;
            }

            if (c.compareOp == EffectCompareOperator.Equal)
            {
                if (deployedBase?.Data == null
                    || !deployedBase.Data.HasColor((CardColor)c.compareValue))
                {
                    return false;
                }
            }

            if (!c.HasActivationFeatureFilter())
            {
                return true;
            }

            return UnitMatchesActivationFeature(deployedBase, c);
        }

        if (c.checkKind == EffectActivationCheckKind.SourceDeployedFromTrash)
        {
            return ctx != null && ctx.SourceCard != null && ctx.SourceCard.WasDeployedFromTrash;
        }

        if (c.checkKind == EffectActivationCheckKind.SourceNotDeployedFromTrash)
        {
            return ctx == null || ctx.SourceCard == null || !ctx.SourceCard.WasDeployedFromTrash;
        }

        if (c.checkKind == EffectActivationCheckKind.BattlingEnemyUnitDamaged)
        {
            return EvaluateBattlingEnemyUnitDamaged(ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.OwnerHasFeaturedUnitWithMountedPilotLevel)
        {
            return EvaluateOwnerHasFeaturedUnitWithMountedPilotLevel(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.SourceAttackingEnemyUnit)
        {
            return ctx != null && ctx.SourceAttackingEnemyUnit;
        }

        if (c.checkKind == EffectActivationCheckKind.SourceAttackingEnemyPlayer)
        {
            return ctx != null && ctx.SourceAttackingEnemyPlayer;
        }

        if (c.checkKind == EffectActivationCheckKind.SourceBattlingEnemyPlayerArea)
        {
            return ctx != null
                && ctx.SourceAttackingEnemyPlayer
                && ctx.BattlingEnemyUnit == null;
        }

        if (c.checkKind == EffectActivationCheckKind.MountedPilotIsColor)
        {
            return EvaluateMountedPilotIsColor(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.ContextMountedPilotHasFeature)
        {
            return EvaluateContextMountedPilotHasFeature(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.MountHostUnitIsColor)
        {
            return EvaluateMountHostUnitIsColor(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.MountHostHasFeature)
        {
            return EvaluateMountHostHasFeature(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.MountHostIsNotSource)
        {
            return ctx?.MountHostUnit != null
                && ctx.SourceCard != null
                && ctx.MountHostUnit != ctx.SourceCard;
        }

        if (c.checkKind == EffectActivationCheckKind.OpponentHasDamagedUnit)
        {
            return EvaluateOpponentHasDamagedUnit(ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.OwnerPaidUnitEffectCostThisTurn)
        {
            return EvaluateOwnerPaidUnitEffectCostThisTurn(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.OwnerPaidOtherMilitiaOrDianaCounterUnitEffectThisTurn)
        {
            return ctx != null && ctx.OwnerPaidOtherMilitiaOrDianaCounterUnitEffectThisTurn;
        }

        if (c.checkKind == EffectActivationCheckKind.OwnerDrewWithEffectThisTurn)
        {
            return ctx != null && ctx.OwnerDrewWithEffectThisTurn;
        }

        if (c.checkKind == EffectActivationCheckKind.SourceIsAttacking)
        {
            return ctx != null
                && (ctx.SourceAttackingEnemyUnit || ctx.SourceAttackingEnemyPlayer);
        }

        if (c.checkKind == EffectActivationCheckKind.ActivatedCommandHasFeature)
        {
            return EvaluateActivatedCommandHasFeature(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.OwnerHasAttackingUnitWithFeatureAndName)
        {
            return EvaluateOwnerHasAttackingUnitWithFeatureAndName(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.BattlingEnemyUnitStat)
        {
            return EvaluateBattlingEnemyUnitStat(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.DestroyedUnitIsLinked)
        {
            return ctx != null && ctx.DestroyedUnitWasLinked;
        }

        if (c.checkKind == EffectActivationCheckKind.DestroyedUnitHasMountedPilotWithFeature)
        {
            return EvaluateDestroyedUnitHasMountedPilotWithFeature(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.PriorChainDealtDamage)
        {
            return ctx.PriorChainDealtDamage;
        }

        if (c.checkKind == EffectActivationCheckKind.UnitStatOnField)
        {
            if (c.boardSide == EffectBoardSide.Unset)
            {
                return false;
            }

            return EvaluateUnitStatOnField(ResolveZone(ctx, c.boardSide), c);
        }

        if (c.checkKind == EffectActivationCheckKind.ObservedCardHasFeature)
        {
            return EvaluateObservedCardHasFeature(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.ObservedCardIsType)
        {
            return EvaluateObservedCardIsType(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.TrashHasCardType)
        {
            return EvaluateTrashHasCardType(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.TrashHasFeature)
        {
            return EvaluateTrashHasFeature(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.DestroyedByHasFeature)
        {
            return EvaluateDestroyedByHasFeature(c, ctx);
        }

        if (c.checkKind == EffectActivationCheckKind.TrashHasCardId)
        {
            return EvaluateTrashHasCardId(c, ctx, expectPresent: true);
        }

        if (c.checkKind == EffectActivationCheckKind.TrashLacksCardId)
        {
            return EvaluateTrashHasCardId(c, ctx, expectPresent: false);
        }

        if (c.checkKind == EffectActivationCheckKind.CompareFieldUnitCount)
        {
            if (c.boardSide == EffectBoardSide.Unset)
            {
                return false;
            }

            int count = ResolveFieldUnitCountForCondition(c, ctx);
            return CompareInts(count, c.unitCountThreshold, c.unitCountCompareOp);
        }

        if (c.checkKind == EffectActivationCheckKind.CompareTrashCardCount)
        {
            IReadOnlyList<int> trashIds = ResolveTrashZone(ctx, c.boardSide);
            int trashCount;
            if (c.observedCardType == Type.Command || c.observedCardType == Type.CommandPilot)
            {
                trashCount = TrashCardQuery.CountCommands(trashIds);
            }
            else
            {
                trashCount = trashIds != null ? trashIds.Count : 0;
            }

            return CompareInts(trashCount, c.unitCountThreshold, c.unitCountCompareOp);
        }

        if (c.checkKind == EffectActivationCheckKind.CompareFieldUnitTokenCount)
        {
            EffectBoardSide tokenSide = c.boardSide == EffectBoardSide.Unset
                ? EffectBoardSide.OwnerBattleZone
                : c.boardSide;
            int tokenCount = CountAliveUnitTokensMatchingFeature(ResolveZone(ctx, tokenSide), c);
            return CompareInts(tokenCount, c.unitCountThreshold, c.unitCountCompareOp);
        }

        // boardSide 未指定は「この checkKind のゾーン側判定をスキップ」扱い。
        if (c.boardSide == EffectBoardSide.Unset)
        {
            return true;
        }

        IReadOnlyList<CardController> zone = ResolveZone(ctx, c.boardSide);
        switch (c.checkKind)
        {
            case EffectActivationCheckKind.HasFeature:
                return CountCardsWithFeature(zone, c, ctx) >= Mathf.Max(1, c.minimumCount);
            case EffectActivationCheckKind.UnitCountAtLeast:
                return CountAliveUnits(zone) >= Mathf.Max(0, c.minimumCount);
            case EffectActivationCheckKind.RestedUnitCountAtLeast:
                return CountRestedAliveUnits(zone, c) >= Mathf.Max(1, c.minimumCount);
            case EffectActivationCheckKind.UnitLevelOnField:
                return EvaluateUnitLevel(zone, c);
            case EffectActivationCheckKind.CountUnitsAtExactLevel:
            {
                int count = CountUnitsWithExactLevel(zone, c.compareValue);
                return CompareInts(count, c.unitCountThreshold, c.unitCountCompareOp);
            }
            default:
                return false;
        }
    }

    private static bool EvaluateObservedCardHasFeature(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx == null)
        {
            return false;
        }

        IReadOnlyList<CardFeatureData> requiredFeatures = c.GetActivationFeatures();
        if (requiredFeatures.Count == 0)
        {
            return false;
        }

        IReadOnlyList<CardData> observed = ctx.ObservedCards;
        if (observed == null || observed.Count == 0)
        {
            return false;
        }

        int need = Mathf.Max(1, c.minimumCount);
        int matched = 0;
        for (int i = 0; i < observed.Count; i++)
        {
            CardData data = observed[i];
            if (data != null && data.HasAnyFeature(requiredFeatures))
            {
                matched++;
            }
        }

        return matched >= need;
    }

    private static bool EvaluateObservedCardIsType(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx == null)
        {
            return false;
        }

        IReadOnlyList<CardData> observed = ctx.ObservedCards;
        if (observed == null || observed.Count == 0)
        {
            return false;
        }

        int need = Mathf.Max(1, c.minimumCount);
        int matched = 0;
        for (int i = 0; i < observed.Count; i++)
        {
            CardData data = observed[i];
            if (data == null)
            {
                continue;
            }

            if (c.observedCardType == Type.Command || c.observedCardType == Type.CommandPilot)
            {
                if (data.IsCommand())
                {
                    matched++;
                }

                continue;
            }

            if (data.type == c.observedCardType
                || CardTypeExtensions.MatchesTypeFilter(c.observedCardType, data.type))
            {
                matched++;
            }
        }

        return matched >= need;
    }

    private static int ResolveTrashConditionCardId(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null)
        {
            return 0;
        }

        if (c.trashCardId > 0)
        {
            return c.trashCardId;
        }

        if (c.pilotCardId > 0)
        {
            return c.pilotCardId;
        }

        // 未指定時は発動元カード ID（「墓地にこのカードが N 枚」）
        if (ctx?.SourceCard?.Data != null)
        {
            return ctx.SourceCard.Data.id;
        }

        return 0;
    }

    private static bool EvaluateTrashHasCardId(
        EffectActivationCondition c,
        EffectActivationContext ctx,
        bool expectPresent)
    {
        if (c == null || ctx == null)
        {
            return false;
        }

        int cardId = ResolveTrashConditionCardId(c, ctx);
        if (cardId <= 0)
        {
            return false;
        }

        IReadOnlyList<int> trashIds = ResolveTrashZone(ctx, c.boardSide);
        int need = Mathf.Max(1, c.minimumCount);
        if (expectPresent)
        {
            return TrashCardQuery.HasAtLeast(trashIds, cardId, need);
        }

        return TrashCardQuery.HasFewerThan(trashIds, cardId, need);
    }

    private static bool EvaluateTrashHasCardType(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx == null)
        {
            return false;
        }

        IReadOnlyList<int> trashIds = ResolveTrashZone(ctx, c.boardSide);
        int need = Mathf.Max(1, c.minimumCount);
        if (c.observedCardType == Type.Command || c.observedCardType == Type.CommandPilot)
        {
            return TrashCardQuery.CountCommands(trashIds) >= need;
        }

        return TrashCardQuery.HasCardTypeAtLeast(trashIds, c.observedCardType, need);
    }

    private static bool EvaluateTrashHasColor(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx == null)
        {
            return false;
        }

        IReadOnlyList<int> trashIds = ResolveTrashZone(ctx, c.boardSide);
        int need = Mathf.Max(1, c.minimumCount);
        CardColor color = (CardColor)c.compareValue;
        return TrashCardQuery.HasColorAtLeast(trashIds, color, need);
    }

    private static bool EvaluateTrashHasFeature(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx == null)
        {
            return false;
        }

        IReadOnlyList<CardFeatureData> required = c.GetActivationFeatures();
        if (required.Count == 0)
        {
            return false;
        }

        IReadOnlyList<int> trashIds = ResolveTrashZone(ctx, c.boardSide);
        int count = c.filterTrashByCardType
            ? CountTrashByAnyFeatureAndCardType(trashIds, required, c.observedCardType)
            : TrashCardQuery.CountByAnyFeature(trashIds, required);

        // Less / LessOrEqual は「N枚未満／以下」（刹那の「かわりに」用）。既存カードは AtLeast + minimumCount。
        if (c.unitCountCompareOp == EffectCompareOperator.Less
            || c.unitCountCompareOp == EffectCompareOperator.LessOrEqual)
        {
            int threshold = c.unitCountThreshold > 0 ? c.unitCountThreshold : Mathf.Max(0, c.minimumCount);
            return EffectCompareHelper.Compare(count, threshold, c.unitCountCompareOp);
        }

        int need = Mathf.Max(1, c.minimumCount);
        return count >= need;
    }

    private static bool EvaluateDestroyedByHasFeature(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx == null)
        {
            return false;
        }

        IReadOnlyList<CardFeatureData> required = c.GetActivationFeatures();
        if (required.Count == 0)
        {
            return false;
        }

        CardController destroyer = ctx.DestroyingCard;
        if (destroyer == null || destroyer.Data == null)
        {
            return false;
        }

        // 破壊者の所属（味方 / 敵 / 両方）
        if (c.destroyedByOwnerRelation == EffectDestroyedByOwnerRelation.Ally)
        {
            if (!ctx.HasDestroyingCardOwner || ctx.DestroyingCardOwner != ctx.OwnerType)
            {
                return false;
            }
        }
        else if (c.destroyedByOwnerRelation == EffectDestroyedByOwnerRelation.Enemy)
        {
            if (!ctx.HasDestroyingCardOwner || ctx.DestroyingCardOwner == ctx.OwnerType)
            {
                return false;
            }
        }

        if (CardMatchesAnyActivationFeature(destroyer.Data, required))
        {
            return true;
        }

        // 搭乗パイロットが条件 Feature を持つ場合も「そのカードに破壊された」とみなす
        CardController pilot = destroyer.MountedPilot;
        return pilot != null
            && pilot.Data != null
            && CardMatchesAnyActivationFeature(pilot.Data, required);
    }

    private static bool EvaluateActivatedCommandHasFeature(
        EffectActivationCondition c,
        EffectActivationContext ctx)
    {
        CardData command = ctx != null ? ctx.ActivatedCommand : null;
        if (command == null)
        {
            return false;
        }

        IReadOnlyList<CardFeatureData> required = c.GetActivationFeatures();
        return required != null && required.Count > 0 && command.HasAnyFeature(required);
    }

    /// <summary>攻撃中の自分のユニットが、特徴とカード名を満たすか。</summary>
    private static bool EvaluateOwnerHasAttackingUnitWithFeatureAndName(
        EffectActivationCondition c,
        EffectActivationContext ctx)
    {
        CardController attacker = ctx != null ? ctx.CurrentAttackingUnit : null;
        if (c == null
            || ctx == null
            || attacker == null
            || attacker.Data == null
            || !attacker.Data.IsUnitLike()
            || attacker.CurrentHp <= 0)
        {
            return false;
        }

        IReadOnlyList<CardController> zone = ctx.OwnerType == BattleGameMain.PlayerType.Player
            ? ctx.PlayerBattleZone
            : ctx.EnemyBattleZone;
        bool owned = false;
        if (zone != null)
        {
            for (int i = 0; i < zone.Count; i++)
            {
                if (ReferenceEquals(zone[i], attacker))
                {
                    owned = true;
                    break;
                }
            }
        }

        if (!owned)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(c.cardNameContains)
            && !UnitCardNameContains(attacker.Data.cardName, c.cardNameContains.Trim()))
        {
            return false;
        }

        IReadOnlyList<CardFeatureData> required = c.GetActivationFeatures();
        if (required != null && required.Count > 0
            && !attacker.HasAnyFeature(required)
            && !attacker.Data.HasAnyFeature(required))
        {
            return false;
        }

        return true;
    }

    private static bool EvaluateOwnerBattleUnitNameContains(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx == null || string.IsNullOrWhiteSpace(c.cardNameContains))
        {
            return false;
        }

        string needle = c.cardNameContains.Trim();
        int need = Mathf.Max(1, c.minimumCount);
        IReadOnlyList<CardController> zone = ctx.OwnerType == BattleGameMain.PlayerType.Player
            ? ctx.PlayerBattleZone
            : ctx.EnemyBattleZone;
        if (zone == null || zone.Count == 0)
        {
            return false;
        }

        int matched = 0;
        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || unit.CurrentHp <= 0)
            {
                continue;
            }

            if (!UnitCardNameContains(unit.Data.cardName, needle))
            {
                continue;
            }

            matched++;
            if (matched >= need)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// オーナーのバトルゾーンに、リンク中かつ指定 Feature を持つユニットが minimumCount 体以上いるか。
    /// </summary>
    private static bool EvaluateOwnerHasLinkedUnitWithFeature(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx == null)
        {
            return false;
        }

        int need = Mathf.Max(1, c.minimumCount);
        int matched = 0;
        matched += CountOwnerLinkedUnitsMatchingFeature(c, ctx.PlayerBattleZone, ctx, BattleGameMain.PlayerType.Player);
        if (matched >= need)
        {
            return true;
        }

        matched += CountOwnerLinkedUnitsMatchingFeature(c, ctx.EnemyBattleZone, ctx, BattleGameMain.PlayerType.Enemy);
        return matched >= need;
    }

    private static int CountOwnerLinkedUnitsMatchingFeature(
        EffectActivationCondition c,
        IReadOnlyList<CardController> zone,
        EffectActivationContext ctx,
        BattleGameMain.PlayerType zoneOwner)
    {
        if (c == null || ctx == null || zone == null || zone.Count == 0)
        {
            return 0;
        }

        if (zoneOwner != ctx.OwnerType)
        {
            return 0;
        }

        int n = 0;
        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || unit.CurrentHp <= 0)
            {
                continue;
            }

            if (!UnitMatchesActivationFeature(unit, c))
            {
                continue;
            }

            if (!UnitLinkExtensions.HasValidLinkPilot(unit.Data, unit.MountedPilot))
            {
                continue;
            }

            n++;
        }

        return n;
    }

    /// <summary>feature SO / featureId / featureKey / 既知カード ID のいずれかで Feature 一致。</summary>
    private static bool UnitMatchesActivationFeature(CardController unit, EffectActivationCondition c)
    {
        if (unit == null || unit.Data == null || c == null)
        {
            return false;
        }

        IReadOnlyList<CardFeatureData> required = c.GetActivationFeatures();
        if (required != null && required.Count > 0 && unit.HasAnyFeature(required))
        {
            return true;
        }

        if (c.featureId > 0 && unit.HasFeatureId(c.featureId))
        {
            return true;
        }

        if (c.featureIds != null)
        {
            for (int i = 0; i < c.featureIds.Length; i++)
            {
                if (c.featureIds[i] > 0 && unit.HasFeatureId(c.featureIds[i]))
                {
                    return true;
                }
            }
        }

        if (required != null)
        {
            for (int i = 0; i < required.Count; i++)
            {
                CardFeatureData feature = required[i];
                if (feature == null)
                {
                    continue;
                }

                if (unit.HasFeatureId(feature.id)
                    || (unit.Data != null && unit.Data.HasFeatureKey(feature.featureKey)))
                {
                    return true;
                }
            }
        }

        // GD06-017 GQuuuuuux：Addressables で Feature SO が欠ける場合の〔アルファサイド〕補完
        if (c.featureId == 78 || FeatureListContainsId(required, 78))
        {
            if (unit.Data.HasFeatureKey("Alphacide") || unit.Data.id == 1000801)
            {
                return true;
            }
        }

        return false;
    }

    private static bool FeatureListContainsId(IReadOnlyList<CardFeatureData> features, int featureId)
    {
        if (features == null || featureId <= 0)
        {
            return false;
        }

        for (int i = 0; i < features.Count; i++)
        {
            if (features[i] != null && features[i].id == featureId)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>カード名部分一致。Master Gundam / マスターガンダム や Shining Gundam 等を相互に許容。</summary>
    private static bool UnitCardNameContains(string unitName, string needle)
    {
        return CardNameContainsMatcher.Matches(unitName, needle);
    }

    private static bool CardMatchesAnyActivationFeature(
        CardData card,
        IReadOnlyList<CardFeatureData> required)
    {
        if (card == null || required == null || required.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < required.Count; i++)
        {
            CardFeatureData feature = required[i];
            if (feature == null)
            {
                continue;
            }

            if (card.HasFeature(feature)
                || card.HasFeatureId(feature.id)
                || card.HasFeatureKey(feature.featureKey))
            {
                return true;
            }
        }

        return false;
    }

    private static IReadOnlyList<int> ResolveTrashZone(EffectActivationContext ctx, EffectBoardSide side)
    {
        if (ctx == null)
        {
            return System.Array.Empty<int>();
        }

        bool ownerIsPlayer = ctx.OwnerType == BattleGameMain.PlayerType.Player;
        switch (side)
        {
            case EffectBoardSide.OpponentTrash:
                return ownerIsPlayer ? ctx.OpponentTrashCardIds : ctx.OwnerTrashCardIds;
            case EffectBoardSide.OwnerTrash:
                return ownerIsPlayer ? ctx.OwnerTrashCardIds : ctx.OpponentTrashCardIds;
            case EffectBoardSide.Unset:
            default:
                return ownerIsPlayer ? ctx.OwnerTrashCardIds : ctx.OpponentTrashCardIds;
        }
    }

    private static bool EvaluateSourceUnitStat(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx == null)
        {
            return false;
        }

        CardController statUnit = ResolveSourceUnitStatCard(ctx);
        if (statUnit == null || statUnit.Data == null)
        {
            return false;
        }

        int statValue = GetActivationStatValue(statUnit, c.activationStatTarget);
        return CompareInts(statValue, c.compareValue, c.compareOp);
    }

    private static CardController ResolveSourceUnitStatCard(EffectActivationContext ctx)
    {
        if (ctx?.SourceCard?.Data == null)
        {
            return null;
        }

        if (ctx.SourceCard.Data.type == Type.Base
            && ctx.MountHostUnit != null
            && ctx.MountHostUnit.Data != null
            && ctx.MountHostUnit.Data.IsUnitLike())
        {
            return ctx.MountHostUnit;
        }

        return ctx.SourceCard;
    }

    private static bool EvaluateTrashHasCardNameContains(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx == null || string.IsNullOrWhiteSpace(c.cardNameContains))
        {
            return false;
        }

        IReadOnlyList<int> trashIds = ResolveTrashZone(ctx, c.boardSide);
        List<int> combined = trashIds != null ? new List<int>(trashIds) : new List<int>();
        TryIncludeResolvingCommandInOwnerTrashCount(ctx, c, combined);
        int need = Mathf.Max(1, c.minimumCount);
        return TrashCardQuery.HasCardNameContainsAtLeast(combined, c.cardNameContains, need);
    }

    /// <summary>
    /// 手札コマンド解決中はまだトラッシュ未送付のため、オーナー・トラッシュ条件に発動元自身を1枚含める。
    /// </summary>
    private static void TryIncludeResolvingCommandInOwnerTrashCount(
        EffectActivationContext ctx,
        EffectActivationCondition c,
        List<int> trashIds)
    {
        if (ctx?.SourceCard?.Data == null || c == null || trashIds == null)
        {
            return;
        }

        if (!ctx.SourceCard.Data.IsCommand())
        {
            return;
        }

        if (c.boardSide == EffectBoardSide.OpponentTrash)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(c.cardNameContains)
            || !CardNameContainsMatcher.Matches(ctx.SourceCard.Data.cardName, c.cardNameContains))
        {
            return;
        }

        int cardId = ctx.SourceCard.Data.id;
        if (cardId > 0)
        {
            trashIds.Add(cardId);
        }
    }

    private static bool EvaluatePriorChainPickedHasFeature(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx == null)
        {
            return false;
        }

        IReadOnlyList<CardFeatureData> required = c.GetActivationFeatures();
        if (required.Count == 0)
        {
            return false;
        }

        IReadOnlyList<CardController> picks = ctx.PriorChainPickedUnits;
        if (picks == null || picks.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < picks.Count; i++)
        {
            CardController unit = picks[i];
            if (unit?.Data != null && CardMatchesAnyActivationFeature(unit.Data, required))
            {
                return true;
            }
        }

        return false;
    }

    private static bool EvaluatePriorChainPickedIsLinked(EffectActivationContext ctx)
    {
        IReadOnlyList<CardController> picks = ctx?.PriorChainPickedUnits;
        if (picks == null || picks.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < picks.Count; i++)
        {
            CardController unit = picks[i];
            if (unit?.Data != null
                && unit.Data.IsUnitLike()
                && UnitLinkExtensions.HasValidLinkPilot(unit.Data, unit.MountedPilot))
            {
                return true;
            }
        }

        return false;
    }

    private static bool EvaluateBattlingEnemyUnitStat(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx?.BattlingEnemyUnit == null || ctx.BattlingEnemyUnit.Data == null)
        {
            return false;
        }

        if (!ctx.BattlingEnemyUnit.Data.IsUnitLike() || ctx.BattlingEnemyUnit.CurrentHp <= 0)
        {
            return false;
        }

        int statValue = GetActivationStatValue(ctx.BattlingEnemyUnit, c.activationStatTarget);
        return CompareInts(statValue, c.compareValue, c.compareOp);
    }

    private static bool EvaluateBattlingEnemyUnitDamaged(EffectActivationContext ctx)
    {
        if (ctx?.BattlingEnemyUnit == null || ctx.BattlingEnemyUnit.Data == null)
        {
            return false;
        }

        CardController enemy = ctx.BattlingEnemyUnit;
        if (!enemy.Data.IsUnitLike() || enemy.CurrentHp <= 0)
        {
            return false;
        }

        return enemy.CurrentHp < enemy.GetRepairHpCap();
    }

    /// <summary>
    /// 指定 Feature を持つ搭乗パイロットがオーナーのバトルゾーンにいるか。
    /// </summary>
    private static bool EvaluateOwnerHasMountedPilotWithFeature(
        EffectActivationCondition c,
        EffectActivationContext ctx)
    {
        if (c == null || ctx == null)
        {
            return false;
        }

        IReadOnlyList<CardController> zone = ctx.OwnerType == BattleGameMain.PlayerType.Player
            ? ctx.PlayerBattleZone
            : ctx.EnemyBattleZone;
        if (zone == null || zone.Count == 0)
        {
            return false;
        }

        int need = Mathf.Max(1, c.minimumCount);
        int matched = 0;
        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (!IsAliveUnit(unit))
            {
                continue;
            }

            CardController pilot = unit.MountedPilot;
            if (pilot == null || pilot.Data == null || !pilot.Data.IsPilot())
            {
                continue;
            }

            if (!UnitMatchesActivationFeature(pilot, c))
            {
                continue;
            }

            // Equal のとき compareValue は CardColor（未指定 GreaterOrEqual は色を見ない）
            if (c.compareOp == EffectCompareOperator.Equal
                && (int)pilot.Data.color != c.compareValue)
            {
                continue;
            }

            matched++;
            if (matched >= need)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 破壊されたユニットにセットされていたパイロットが指定 Feature を持つか。
    /// Feature 未指定なら、パイロットがセットされていたこと自体を見る。
    /// </summary>
    private static bool EvaluateDestroyedUnitHasMountedPilotWithFeature(
        EffectActivationCondition c,
        EffectActivationContext ctx)
    {
        if (ctx == null)
        {
            return false;
        }

        CardData pilotData = ctx.DestroyedUnitMountedPilotData;
        if (pilotData == null)
        {
            return false;
        }

        return PilotDataMatchesActivationFeatures(pilotData, c);
    }

    /// <summary>
    /// 破壊時スナップショットのパイロット CardData が条件 Feature を持つか。
    /// id 不一致でも featureKey（Newtype 等）で一致させる。
    /// </summary>
    private static bool PilotDataMatchesActivationFeatures(
        CardData pilotData,
        EffectActivationCondition c)
    {
        if (pilotData == null || c == null)
        {
            return false;
        }

        pilotData.EnsureFeaturesResolved();

        IReadOnlyList<CardFeatureData> required = c.GetActivationFeatures();
        bool hasFeatureFilter = (required != null && required.Count > 0)
            || c.featureId > 0
            || (c.featureIds != null && c.featureIds.Length > 0);
        if (!hasFeatureFilter)
        {
            return pilotData.IsPilot();
        }

        if (required != null && required.Count > 0 && pilotData.HasAnyFeature(required))
        {
            return true;
        }

        if (c.featureId > 0
            && (pilotData.HasFeatureId(c.featureId)
                || CardMatchesFeatureIdOrKey(pilotData, c.featureId)))
        {
            return true;
        }

        if (c.featureIds != null)
        {
            for (int i = 0; i < c.featureIds.Length; i++)
            {
                int id = c.featureIds[i];
                if (id > 0
                    && (pilotData.HasFeatureId(id) || CardMatchesFeatureIdOrKey(pilotData, id)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool CardMatchesFeatureIdOrKey(CardData card, int featureId)
    {
        if (card == null || featureId <= 0)
        {
            return false;
        }

        if (card.HasFeatureId(featureId))
        {
            return true;
        }

        CardFeatureData byId = CardFeatureRegistry.GetById(featureId);
        if (byId != null && card.HasFeatureKey(byId.featureKey))
        {
            return true;
        }

        if (featureId == 19 && card.HasFeatureKey("Newtype"))
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// ホストが指定 Feature を持ち、搭乗パイロットのレベル条件を満たす生存ユニットがいるか。
    /// </summary>
    private static bool EvaluateOwnerHasFeaturedUnitWithMountedPilotLevel(
        EffectActivationCondition c,
        EffectActivationContext ctx)
    {
        if (c == null || ctx == null)
        {
            return false;
        }

        EffectBoardSide side = c.boardSide == EffectBoardSide.Unset
            ? EffectBoardSide.OwnerBattleZone
            : c.boardSide;
        IReadOnlyList<CardController> zone = ResolveZone(ctx, side);
        if (zone == null)
        {
            return false;
        }

        int need = Mathf.Max(1, c.minimumCount);
        int matched = 0;
        int levelThreshold = ResolveMountedPilotLevelThreshold(c);
        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (!IsAliveUnit(unit) || !UnitMatchesActivationFeature(unit, c))
            {
                continue;
            }

            CardController pilot = unit.MountedPilot;
            if (pilot == null || pilot.Data == null || !pilot.Data.IsPilot())
            {
                continue;
            }

            if (levelThreshold > 0 && !CompareInts(pilot.CurrentLevel, levelThreshold, c.compareOp))
            {
                continue;
            }

            matched++;
            if (matched >= need)
            {
                return true;
            }
        }

        return matched >= need;
    }

    private static CardController ResolveOnAttackConditionUnit(EffectActivationContext ctx)
    {
        if (ctx == null)
        {
            return null;
        }

        if (ctx.MountHostUnit != null && ctx.MountHostUnit.Data != null && ctx.MountHostUnit.Data.IsUnitLike())
        {
            return ctx.MountHostUnit;
        }

        if (ctx.SourceCard != null && ctx.SourceCard.Data != null && ctx.SourceCard.Data.IsUnitLike())
        {
            return ctx.SourceCard;
        }

        return ctx.SourceCard;
    }

    private static bool EvaluateSourceUnitDamaged(EffectActivationContext ctx)
    {
        CardController unit = ResolveOnAttackConditionUnit(ctx);
        if (unit == null || unit.Data == null || !unit.Data.IsUnitLike())
        {
            return false;
        }

        if (unit.CurrentHp <= 0)
        {
            return false;
        }

        return unit.CurrentHp < unit.GetRepairHpCap();
    }

    /// <summary>リンク判定用ユニット（MountHost → ユニット本体 → パイロットの搭乗先）。</summary>
    private static CardController ResolveLinkConditionUnit(EffectActivationContext ctx)
    {
        if (ctx == null)
        {
            return null;
        }

        if (ctx.MountHostUnit != null
            && ctx.MountHostUnit.Data != null
            && ctx.MountHostUnit.Data.IsUnitLike())
        {
            return ctx.MountHostUnit;
        }

        if (ctx.SourceCard == null || ctx.SourceCard.Data == null)
        {
            return null;
        }

        if (ctx.SourceCard.Data.IsUnitLike())
        {
            return ctx.SourceCard;
        }

        if (ctx.SourceCard.Data.IsPilot() && ctx.SourceCard.MountedUnit != null)
        {
            return ctx.SourceCard.MountedUnit;
        }

        return null;
    }

    private static bool EvaluateSourceUnitLinked(EffectActivationContext ctx, bool expectLinked)
    {
        // 【破壊時】は切り離し後に評価する。切り離し前にリンク成立していればそれを優先する
        // （GD06-088 ジュドー等。ホスト参照が既に null でも落とさない）。
        if (expectLinked && ctx != null && ctx.DestroyedUnitWasLinked)
        {
            return true;
        }

        CardController unit = ResolveLinkConditionUnit(ctx);
        if (unit == null || unit.Data == null || !unit.Data.IsUnitLike())
        {
            return !expectLinked;
        }

        CardController pilot = unit.MountedPilot != null ? unit.MountedPilot : ctx.MountedPilot;
        bool linked = UnitLinkExtensions.HasValidLinkPilot(unit.Data, pilot);
        if (!linked && ctx.DestroyedUnitWasLinked)
        {
            linked = true;
        }

        return linked == expectLinked;
    }

    private static bool EvaluateSourceUnitIsRest(EffectActivationContext ctx)
    {
        CardController card = ResolveRestConditionCard(ctx);
        return card != null && card.IsRestState;
    }

    private static bool EvaluateSourceUnitIsNotRest(EffectActivationContext ctx)
    {
        CardController card = ResolveRestConditionCard(ctx);
        return card != null && !card.IsRestState;
    }

    private static bool EvaluateSourcePilotMountedThisTurn(EffectActivationContext ctx)
    {
        CardController unit = ResolveLinkConditionUnit(ctx);
        return unit != null && unit.HasPilotMountedThisTurn;
    }

    /// <summary>
    /// このターン中のバトルダメージ撃破キル元 Feature が、条件の Feature（OR）と重なるか。
    /// </summary>
    private static bool EvaluateOwnerAllyFeatureUnitDestroyedEnemyByBattleDamageThisTurn(
        EffectActivationCondition c,
        EffectActivationContext ctx)
    {
        if (ctx == null)
        {
            return false;
        }

        IReadOnlyList<int> recorded = ctx.OwnerAllyBattleDamageKillFeatureIdsThisTurn;
        if (recorded == null || recorded.Count == 0)
        {
            return false;
        }

        IReadOnlyList<CardFeatureData> required = c.GetActivationFeatures();
        if (required == null || required.Count == 0)
        {
            return true;
        }

        HashSet<int> recordedSet = new HashSet<int>();
        for (int i = 0; i < recorded.Count; i++)
        {
            if (recorded[i] > 0)
            {
                recordedSet.Add(recorded[i]);
            }
        }

        for (int i = 0; i < required.Count; i++)
        {
            CardFeatureData feature = required[i];
            if (feature != null && feature.id > 0 && recordedSet.Contains(feature.id))
            {
                return true;
            }
        }

        return false;
    }

    private static bool EvaluateSourceHasOwnerEffectDestroyArmed(EffectActivationContext ctx)
    {
        return ctx?.SourceCard != null && ctx.SourceCard.HasOwnerEffectDestroyArmed;
    }

    private static bool EvaluateDestroyingOwnerIsAlly(EffectActivationContext ctx)
    {
        return ctx != null
            && ctx.HasDestroyingCardOwner
            && ctx.DestroyingCardOwner == ctx.OwnerType;
    }

    private static bool EvaluateSourceHasFeature(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx?.SourceCard?.Data == null)
        {
            return false;
        }

        IReadOnlyList<CardFeatureData> required = c.GetActivationFeatures();
        if (required == null || required.Count == 0)
        {
            return false;
        }

        // パイロットの When Paired 等: 搭乗ホスト側の Feature を参照する（例: 〔League Militaire〕Unit へのセット時）。
        CardController featureHost = ctx.SourceCard;
        if (ctx.SourceCard.Data.IsPilot()
            && ctx.MountHostUnit != null
            && ctx.MountHostUnit.Data != null
            && ctx.MountHostUnit.Data.IsUnitLike())
        {
            featureHost = ctx.MountHostUnit;
        }

        return featureHost.Data.HasAnyFeature(required);
    }

    private static bool EvaluateSourceUnitIsColor(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx?.SourceCard?.Data == null)
        {
            return false;
        }

        CardColor required = (CardColor)c.compareValue;
        return ctx.SourceCard.Data.color == required;
    }

    /// <summary>
    /// オーナーのバトルゾーンにリンク中の生存ユニットが minimumCount 体以上いるか。
    /// </summary>
    public static bool OwnerHasAnyLinkedUnit(EffectActivationContext ctx)
    {
        if (ctx == null)
        {
            return false;
        }

        IReadOnlyList<CardController> zone = ctx.OwnerType == BattleGameMain.PlayerType.Player
            ? ctx.PlayerBattleZone
            : ctx.EnemyBattleZone;
        if (zone == null || zone.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || unit.CurrentHp <= 0)
            {
                continue;
            }

            if (UnitLinkExtensions.HasValidLinkPilot(unit.Data, unit.MountedPilot))
            {
                return true;
            }
        }

        return false;
    }

    private static bool EvaluateOwnerHasLinkedUnit(
        EffectActivationCondition c,
        EffectActivationContext ctx,
        bool excludeSource)
    {
        if (c == null || ctx == null)
        {
            return false;
        }

        int need = Mathf.Max(1, c.minimumCount);
        IReadOnlyList<CardController> zone = ctx.OwnerType == BattleGameMain.PlayerType.Player
            ? ctx.PlayerBattleZone
            : ctx.EnemyBattleZone;
        if (zone == null || zone.Count == 0)
        {
            return false;
        }

        int matched = 0;
        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || unit.CurrentHp <= 0)
            {
                continue;
            }

            if (excludeSource && IsOwnerHasLinkedUnitSourceOrHost(unit, ctx))
            {
                continue;
            }

            if (!UnitLinkExtensions.HasValidLinkPilot(unit.Data, unit.MountedPilot))
            {
                continue;
            }

            if ((c.HasActivationFeatureFilter() || c.featureId > 0)
                && !UnitMatchesActivationFeature(unit, c))
            {
                continue;
            }

            matched++;
            if (matched >= need)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>発動元ユニット／搭乗ホストは「このユニット以外」から除外する。</summary>
    private static bool IsOwnerHasLinkedUnitSourceOrHost(CardController unit, EffectActivationContext ctx)
    {
        if (unit == null || ctx == null)
        {
            return false;
        }

        if (ctx.SourceCard != null && ReferenceEquals(unit, ctx.SourceCard))
        {
            return true;
        }

        return ctx.MountHostUnit != null && ReferenceEquals(unit, ctx.MountHostUnit);
    }

    /// <summary>
    /// レジストリ解決に失敗しても featureId 指定があればフィルタありとみなす。
    /// </summary>
    private static bool HasOtherUnitWithFeatureFilter(EffectActivationCondition c)
    {
        if (c == null)
        {
            return false;
        }

        if (c.HasActivationFeatureFilter() || c.featureId > 0)
        {
            return true;
        }

        if (c.featureIds == null)
        {
            return false;
        }

        for (int i = 0; i < c.featureIds.Length; i++)
        {
            if (c.featureIds[i] > 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>発動元以外の、指定 Feature を持つ生存味方ユニットが minimumCount 体以上か。</summary>
    private static bool EvaluateOwnerHasOtherUnitWithFeature(
        EffectActivationCondition c,
        EffectActivationContext ctx)
    {
        if (c == null || ctx == null || !HasOtherUnitWithFeatureFilter(c))
        {
            return false;
        }

        int need = Mathf.Max(1, c.minimumCount);
        IReadOnlyList<CardController> zone = ctx.OwnerType == BattleGameMain.PlayerType.Player
            ? ctx.PlayerBattleZone
            : ctx.EnemyBattleZone;
        if (zone == null || zone.Count == 0)
        {
            return false;
        }

        int matched = 0;
        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || unit.CurrentHp <= 0)
            {
                continue;
            }

            if (IsOwnerHasLinkedUnitSourceOrHost(unit, ctx))
            {
                continue;
            }

            if (!UnitMatchesActivationFeature(unit, c))
            {
                continue;
            }

            matched++;
            if (matched >= need)
            {
                return true;
            }
        }

        return false;
    }

    private static bool EvaluateOwnerTotalLevel(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx == null || ctx.OwnerTotalLevel < 0)
        {
            return false;
        }

        return CompareInts(ctx.OwnerTotalLevel, c.compareValue, c.compareOp);
    }

    /// <summary>相手バトルゾーンに、HPが最大未満の生存ユニットがいるか。</summary>
    private static bool EvaluateOpponentHasDamagedUnit(EffectActivationContext ctx)
    {
        if (ctx == null)
        {
            return false;
        }

        IReadOnlyList<CardController> zone = ResolveZone(ctx, EffectBoardSide.OpponentBattleZone);
        if (zone == null)
        {
            return false;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (unit == null || unit.Data == null || unit.CurrentHp <= 0)
            {
                continue;
            }

            if (unit.IsDamagedForWhileDamagedEffects())
            {
                return true;
            }
        }

        return false;
    }

    private static bool EvaluateOwnerExResource(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx == null || ctx.OwnerExResource < 0)
        {
            return false;
        }

        return CompareInts(ctx.OwnerExResource, c.compareValue, c.compareOp);
    }

    private static bool EvaluateOpponentExResource(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx == null || ctx.OpponentExResource < 0)
        {
            return false;
        }

        return CompareInts(ctx.OpponentExResource, c.compareValue, c.compareOp);
    }

    private static bool EvaluateOpponentHandCountAtLeast(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx == null)
        {
            return false;
        }

        IReadOnlyList<CardController> hand = ResolveZone(ctx, EffectBoardSide.OpponentHand);
        int count = 0;
        if (hand != null)
        {
            for (int i = 0; i < hand.Count; i++)
            {
                if (hand[i] != null)
                {
                    count++;
                }
            }
        }

        return CompareInts(count, c.unitCountThreshold, c.unitCountCompareOp);
    }

    private static bool EvaluateOwnerHandCount(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx == null)
        {
            return false;
        }

        IReadOnlyList<CardController> hand = ResolveZone(ctx, EffectBoardSide.OwnerHand);
        int count = 0;
        if (hand != null)
        {
            for (int i = 0; i < hand.Count; i++)
            {
                if (hand[i] != null)
                {
                    count++;
                }
            }
        }

        return CompareInts(count, c.unitCountThreshold, c.unitCountCompareOp);
    }

    private static bool EvaluateOpponentShieldCount(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx == null || ctx.OpponentShieldCount < 0)
        {
            return false;
        }

        return CompareInts(ctx.OpponentShieldCount, c.unitCountThreshold, c.unitCountCompareOp);
    }

    private static bool EvaluateMountHostIsSelfOrOwnerWhiteUnit(EffectActivationContext ctx)
    {
        if (ctx?.SourceCard == null || ctx.MountHostUnit?.Data == null)
        {
            return false;
        }

        CardController host = ctx.MountHostUnit;
        CardController watcher = ctx.SourceCard;
        if (host == watcher
            || (host.BattleInstanceId > 0
                && watcher.BattleInstanceId > 0
                && host.BattleInstanceId == watcher.BattleInstanceId))
        {
            return true;
        }

        return host.Data.color == CardColor.White;
    }

    private static bool EvaluateSourceHasBreach(EffectActivationContext ctx)
    {
        CardController unit = ctx?.SourceCard;
        if (unit == null || unit.Data == null || !unit.Data.IsUnitLike())
        {
            return false;
        }

        return unit.GetBreachAmount() > 0;
    }

    private const string GrantRepair1WhileMountedOnBlueHostEffectName = "GrantRepair1_WhileMountedOnBlueHost";
    private const string GrantRepair1WhileLinkedEffectName = "GrantRepair1_WhileLinked";
    private const string GrantRepair2WhileLinkedEffectName = "GrantRepair2_WhileLinked";
    private const string GrantRepair2WhilePairedEffectName = "GrantRepair2_WhilePaired";
    private const string GrantRepair2WhilePairedAsunoFamilyEffectName = "GrantRepair2_WhilePairedAsunoFamily";
    private const int AsunoFamilyFeatureId = 69;
    private const string GrantRepair1WhileOtherUnitWithFeatureEffectName = "GrantRepair1_WhileOtherUnitWithFeature";

    private static bool EvaluateSourceMountHostHasRepair(EffectActivationContext ctx)
    {
        CardController host = ctx?.MountHostUnit;
        if (host == null && ctx?.SourceCard?.Data != null && ctx.SourceCard.Data.IsPilot())
        {
            host = ctx.MountHostUnit;
        }

        if (host == null)
        {
            host = ctx?.SourceCard;
        }

        return HostUnitHasRepairKeyword(host, ctx);
    }

    private static bool HostUnitHasRepairKeyword(CardController host, EffectActivationContext ctx = null)
    {
        if (host == null || !host.IsRepairEligibleUnit())
        {
            return false;
        }

        if (host.GetTurnEndRepairAmount() > 0)
        {
            return true;
        }

        if (host.Data != null
            && UnitLinkExtensions.HasValidLinkPilot(host.Data, host.MountedPilot)
            && (HostCardDataHasNamedRepairEffect(host.Data, GrantRepair1WhileLinkedEffectName)
                || HostCardDataHasNamedRepairEffect(host.Data, GrantRepair2WhileLinkedEffectName)
                || (host.MountedPilot?.Data != null
                    && (PilotHasNamedRepairEffect(host.MountedPilot.Data, GrantRepair1WhileLinkedEffectName)
                        || PilotHasNamedRepairEffect(host.MountedPilot.Data, GrantRepair2WhileLinkedEffectName)))))
        {
            return true;
        }

        if (host.Data != null
            && host.Data.color == CardColor.Blue
            && host.MountedPilot?.Data?.timedEffects != null
            && PilotHasNamedRepairEffect(host.MountedPilot.Data, GrantRepair1WhileMountedOnBlueHostEffectName))
        {
            return true;
        }

        if (host.Data != null
            && host.MountedPilot?.Data != null
            && host.MountedPilot.Data.IsPilot()
            && HostCardDataHasNamedRepairEffect(host.Data, GrantRepair2WhilePairedEffectName))
        {
            return true;
        }

        if (host.Data != null
            && host.MountedPilot?.Data != null
            && host.MountedPilot.Data.IsPilot()
            && HostCardDataHasNamedRepairEffect(host.Data, GrantRepair2WhilePairedAsunoFamilyEffectName)
            && host.MountedPilot.Data.HasFeatureId(AsunoFamilyFeatureId))
        {
            return true;
        }

        if (host.Data != null
            && HostCardDataHasNamedRepairEffect(host.Data, GrantRepair1WhileOtherUnitWithFeatureEffectName)
            && HostMeetsGrantRepair1WhileOtherUnitWithFeature(host, ctx))
        {
            return true;
        }

        return false;
    }

    private static bool HostMeetsGrantRepair1WhileOtherUnitWithFeature(
        CardController host,
        EffectActivationContext ctx)
    {
        if (host?.Data?.timedEffects == null || ctx == null)
        {
            return false;
        }

        for (int i = 0; i < host.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = host.Data.timedEffects[i];
            if (timed == null
                || !string.Equals(
                    timed.effectsName?.Trim(),
                    GrantRepair1WhileOtherUnitWithFeatureEffectName,
                    System.StringComparison.Ordinal))
            {
                continue;
            }

            if (AreTimedConditionsMet(timed, ctx))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HostCardDataHasNamedRepairEffect(CardData data, string effectName)
    {
        if (data?.timedEffects == null || string.IsNullOrWhiteSpace(effectName))
        {
            return false;
        }

        for (int i = 0; i < data.timedEffects.Count; i++)
        {
            TimedEffectData timed = data.timedEffects[i];
            if (timed != null
                && string.Equals(timed.effectsName?.Trim(), effectName, System.StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool PilotHasNamedRepairEffect(CardData pilotData, string effectName)
    {
        if (pilotData?.timedEffects == null || string.IsNullOrWhiteSpace(effectName))
        {
            return false;
        }

        for (int i = 0; i < pilotData.timedEffects.Count; i++)
        {
            TimedEffectData timed = pilotData.timedEffects[i];
            if (timed != null
                && string.Equals(timed.effectsName?.Trim(), effectName, System.StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>REST 判定用。リンク条件のユニット解決に加え、Base 自身も対象にする。</summary>
    private static CardController ResolveRestConditionCard(EffectActivationContext ctx)
    {
        CardController unit = ResolveLinkConditionUnit(ctx);
        if (unit != null)
        {
            return unit;
        }

        if (ctx?.SourceCard?.Data != null
            && (ctx.SourceCard.Data.IsUnitLike() || ctx.SourceCard.Data.type == Type.Base))
        {
            return ctx.SourceCard;
        }

        return null;
    }

    private static bool EvaluateUnitStatOnField(IReadOnlyList<CardController> zone, EffectActivationCondition c)
    {
        if (c == null || zone == null)
        {
            return false;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (!IsAliveUnit(unit))
            {
                continue;
            }

            int statValue = GetActivationStatValue(unit, c.activationStatTarget);
            if (CompareInts(statValue, c.compareValue, c.compareOp))
            {
                return true;
            }
        }

        return false;
    }

    private static int GetActivationStatValue(CardController card, EffectTargetUnitFilterStat stat)
    {
        if (card == null)
        {
            return 0;
        }

        EffectTargetUnitFilterStat resolved = stat == EffectTargetUnitFilterStat.Unset
            ? EffectTargetUnitFilterStat.AP
            : stat;
        return EffectDataExtensions.GetTargetUnitFilterStatValue(card, resolved);
    }

    private static bool EvaluateMountedPilot(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx == null)
        {
            return false;
        }

        int need = Mathf.Max(1, c.minimumCount);
        if (c.boardSide != EffectBoardSide.Unset)
        {
            IReadOnlyList<CardController> zone = ResolveZone(ctx, c.boardSide);
            int matched = CountUnitsWithMatchingMountedPilot(zone, c);
            // 破壊時に Detach 済みの搭乗パイロットはゾーン走査に出ないため、コンテキスト分を加算する。
            if (ShouldCountContextMountedPilotForZone(c, ctx, zone))
            {
                matched++;
            }

            return matched >= need;
        }

        CardController host;
        if (ctx.SourceCard != null && ctx.SourceCard.Data != null && ctx.SourceCard.Data.IsUnitLike()
            && ctx.SourceCard != ctx.MountHostUnit)
        {
            // OnAllyUnitAttack 等: 効果源ユニット自身の During Pair（The-O 本体にパイロットがいるか）。
            host = ctx.SourceCard;
        }
        else
        {
            host = ctx.MountHostUnit;
            if (host == null && ctx.SourceCard != null && ctx.SourceCard.Data != null
                && ctx.SourceCard.Data.IsUnitLike())
            {
                host = ctx.SourceCard;
            }
        }

        if (host == null)
        {
            return false;
        }

        CardController pilot = ctx.MountedPilot ?? host.MountedPilot;
        return PilotMeetsMountedPilotCondition(pilot, c);
    }

    private static bool EvaluateMountedPilotIsColor(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx == null)
        {
            return false;
        }

        CardController host = ctx.MountHostUnit;
        if (host == null && ctx.SourceCard != null && ctx.SourceCard.Data != null && ctx.SourceCard.Data.IsUnitLike())
        {
            host = ctx.SourceCard;
        }

        if (host == null)
        {
            return false;
        }

        CardController pilot = ctx.MountedPilot ?? host.MountedPilot;
        if (pilot == null || pilot.Data == null || !pilot.Data.IsPilot())
        {
            return false;
        }

        return (int)pilot.Data.color == c.compareValue;
    }

    /// <summary>コンテキストの搭乗パイロット（いまセットされた側）が Feature 条件を満たすか。</summary>
    private static bool EvaluateContextMountedPilotHasFeature(
        EffectActivationCondition c,
        EffectActivationContext ctx)
    {
        if (c == null || ctx == null)
        {
            return false;
        }

        CardController pilot = ctx.MountedPilot;
        if (pilot == null && ctx.MountHostUnit != null)
        {
            pilot = ctx.MountHostUnit.MountedPilot;
        }

        return PilotMeetsMountedPilotCondition(pilot, c);
    }

    /// <summary>搭乗ホストの色が compareValue と一致するか。</summary>
    private static bool EvaluateMountHostUnitIsColor(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx?.MountHostUnit?.Data == null)
        {
            return false;
        }

        return (int)ctx.MountHostUnit.Data.color == c.compareValue;
    }

    private static bool EvaluateMountHostHasFeature(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx?.MountHostUnit == null)
        {
            return false;
        }

        CardController host = ctx.MountHostUnit;
        if (host.Data == null)
        {
            return false;
        }

        IReadOnlyList<CardFeatureData> required = c.GetActivationFeatures();
        if (required != null && required.Count > 0 && host.HasAnyFeature(required))
        {
            return true;
        }

        if (c.featureId > 0 && host.HasFeatureId(c.featureId))
        {
            return true;
        }

        if (SourceGrantsFeatureToAlliesWhileLinked(ctx, c, required))
        {
            return true;
        }

        return (required == null || required.Count == 0) && c.featureId <= 0;
    }

    /// <summary>
    /// 効果源ユニットがリンク中で、味方全体へその Feature を付与している。
    /// 配備直後のランタイム付与より前でも、【リンク中】テキストどおりに判定する。
    /// SourceUnitIsLinked は MountHost 優先のため、ここでは SourceCard を直接見る。
    /// </summary>
    private static bool SourceGrantsFeatureToAlliesWhileLinked(
        EffectActivationContext ctx,
        EffectActivationCondition c,
        IReadOnlyList<CardFeatureData> required)
    {
        CardController source = ctx?.SourceCard;
        if (source?.Data?.timedEffects == null || !source.Data.IsUnitLike())
        {
            return false;
        }

        if (!UnitLinkExtensions.HasValidLinkPilot(source.Data, source.MountedPilot))
        {
            return false;
        }

        for (int i = 0; i < source.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = source.Data.timedEffects[i];
            if (timed == null || !timed.IsDuringLinkFeatureGrantBlock())
            {
                continue;
            }

            IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
            for (int ei = 0; ei < resolved.Count; ei++)
            {
                EffectData effect = resolved[ei];
                if (effect == null
                    || effect.type != EffectType.GrantFeature
                    || effect.value <= 0)
                {
                    continue;
                }

                if (c != null && c.featureId > 0 && effect.value == c.featureId)
                {
                    return true;
                }

                if (required == null)
                {
                    continue;
                }

                for (int ri = 0; ri < required.Count; ri++)
                {
                    if (required[ri] != null && required[ri].id == effect.value)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static int CountUnitsWithMatchingMountedPilot(IReadOnlyList<CardController> zone, EffectActivationCondition c)
    {
        int n = 0;
        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (!IsAliveUnit(unit))
            {
                continue;
            }

            if (PilotMeetsMountedPilotCondition(unit.MountedPilot, c))
            {
                n++;
            }
        }

        return n;
    }

    /// <summary>
    /// ゾーン走査に含まれないコンテキスト搭乗パイロット（破壊直前に Detach された等）を数えるか。
    /// </summary>
    private static bool ShouldCountContextMountedPilotForZone(
        EffectActivationCondition c,
        EffectActivationContext ctx,
        IReadOnlyList<CardController> zone)
    {
        if (ctx?.MountedPilot == null || !PilotMeetsMountedPilotCondition(ctx.MountedPilot, c))
        {
            return false;
        }

        if (zone == null)
        {
            return true;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (unit != null && unit.MountedPilot == ctx.MountedPilot)
            {
                return false;
            }
        }

        return true;
    }

    private static bool PilotMeetsMountedPilotCondition(CardController pilot, EffectActivationCondition c)
    {
        if (pilot == null || pilot.Data == null || !pilot.Data.IsPilot())
        {
            return false;
        }

        CardData data = pilot.Data;
        data.EnsureFeaturesResolved();
        if (c.pilotCardId > 0 && data.id != c.pilotCardId)
        {
            return false;
        }

        IReadOnlyList<CardFeatureData> requiredFeatures = c.GetActivationFeatures();
        bool featureOk = requiredFeatures.Count == 0;
        if (!featureOk)
        {
            featureOk = data.HasAnyFeature(requiredFeatures);
        }

        if (!featureOk && c.featureId > 0)
        {
            featureOk = data.HasFeatureId(c.featureId);
        }

        if (!featureOk && (requiredFeatures.Count > 0 || c.featureId > 0))
        {
            return false;
        }

        int levelThreshold = ResolveMountedPilotLevelThreshold(c);
        if (levelThreshold > 0)
        {
            if (!CompareInts(pilot.CurrentLevel, levelThreshold, c.compareOp))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>MountedPilot のレベル閾値。pilotLevelThreshold 優先、未設定時は compareValue。</summary>
    private static int ResolveMountedPilotLevelThreshold(EffectActivationCondition c)
    {
        if (c == null)
        {
            return 0;
        }

        if (c.pilotLevelThreshold > 0)
        {
            return c.pilotLevelThreshold;
        }

        return c.compareValue;
    }

    private static bool EvaluateUnitLevel(IReadOnlyList<CardController> zone, EffectActivationCondition c)
    {
        List<int> levels = CollectAliveUnitLevels(zone);
        // 場が空でも「Lv.N以上が0体」を正しく数える（空ゾーンを compareValue と比較しない）
        if (c != null && c.levelAggregate == EffectLevelAggregate.CountUnitsWithLevelAtLeast)
        {
            int thr = c.compareValue;
            int cnt = 0;
            for (int i = 0; i < levels.Count; i++)
            {
                if (levels[i] >= thr)
                {
                    cnt++;
                }
            }

            if (c.minimumCount <= 0)
            {
                return CompareInts(cnt, c.unitCountThreshold, c.unitCountCompareOp);
            }

            return cnt >= Mathf.Max(1, c.minimumCount);
        }

        if (levels.Count == 0)
        {
            return CompareInts(0, c.compareValue, c.compareOp);
        }

        switch (c.levelAggregate)
        {
            case EffectLevelAggregate.MaxLevel:
                return CompareInts(MaxInt(levels), c.compareValue, c.compareOp);
            case EffectLevelAggregate.MinLevel:
                return CompareInts(MinInt(levels), c.compareValue, c.compareOp);
            case EffectLevelAggregate.SumLevel:
            {
                int sum = 0;
                for (int i = 0; i < levels.Count; i++)
                {
                    sum += levels[i];
                }

                return CompareInts(sum, c.compareValue, c.compareOp);
            }
            case EffectLevelAggregate.AnyUnitLevelCompare:
            {
                for (int i = 0; i < levels.Count; i++)
                {
                    if (CompareInts(levels[i], c.compareValue, c.compareOp))
                    {
                        return true;
                    }
                }

                return false;
            }
            default:
                return false;
        }
    }

    private static IReadOnlyList<CardController> ResolveZone(EffectActivationContext ctx, EffectBoardSide side)
    {
        bool ownerIsPlayer = ctx.OwnerType == BattleGameMain.PlayerType.Player;
        switch (side)
        {
            case EffectBoardSide.OwnerBattleZone:
                return ownerIsPlayer ? ctx.PlayerBattleZone : ctx.EnemyBattleZone;
            case EffectBoardSide.OpponentBattleZone:
                return ownerIsPlayer ? ctx.EnemyBattleZone : ctx.PlayerBattleZone;
            case EffectBoardSide.OwnerHand:
                return ownerIsPlayer ? ctx.PlayerHand : ctx.EnemyHand;
            case EffectBoardSide.OpponentHand:
                return ownerIsPlayer ? ctx.EnemyHand : ctx.PlayerHand;
            default:
                return System.Array.Empty<CardController>();
        }
    }

    private static int CountUnitsWithExactLevel(IReadOnlyList<CardController> cards, int exactLevel)
    {
        int n = 0;
        for (int i = 0; i < cards.Count; i++)
        {
            CardController c = cards[i];
            if (!IsAliveUnit(c) || c.Data == null)
            {
                continue;
            }

            if (c.Data.level == exactLevel)
            {
                n++;
            }
        }

        return n;
    }

    public static int CountAliveUnitsInZone(IReadOnlyList<CardController> cards)
    {
        return CountAliveUnits(cards);
    }

    private static int ResolveFieldUnitCountForCondition(EffectActivationCondition c, EffectActivationContext ctx)
    {
        if (c == null || ctx == null)
        {
            return 0;
        }

        if (c.boardSide == EffectBoardSide.OwnerBattleZone && ctx.HasFrozenOwnerBattleAliveUnitCount)
        {
            return ctx.FrozenOwnerBattleAliveUnitCount;
        }

        return CountAliveUnits(ResolveZone(ctx, c.boardSide));
    }

    private static int CountAliveUnits(IReadOnlyList<CardController> cards)
    {
        int n = 0;
        for (int i = 0; i < cards.Count; i++)
        {
            CardController c = cards[i];
            if (IsAliveUnit(c))
            {
                n++;
            }
        }

        return n;
    }

    private static int CountRestedAliveUnits(
        IReadOnlyList<CardController> cards,
        EffectActivationCondition featureFilter = null)
    {
        int n = 0;
        IReadOnlyList<CardFeatureData> required = featureFilter != null && featureFilter.HasActivationFeatureFilter()
            ? featureFilter.GetActivationFeatures()
            : null;
        for (int i = 0; i < cards.Count; i++)
        {
            CardController c = cards[i];
            if (!IsAliveUnit(c) || !c.IsRestState)
            {
                continue;
            }

            if (required != null && required.Count > 0 && !c.HasAnyFeature(required))
            {
                continue;
            }

            n++;
        }

        return n;
    }

    private static bool EvaluateOwnerPaidUnitEffectCostThisTurn(
        EffectActivationCondition c,
        EffectActivationContext ctx)
    {
        if (c == null || ctx == null || ctx.OwnerPaidUnitEffectCostThisTurn < 0)
        {
            return false;
        }

        return CompareInts(ctx.OwnerPaidUnitEffectCostThisTurn, c.compareValue, c.compareOp);
    }

    private static List<int> CollectAliveUnitLevels(IReadOnlyList<CardController> cards)
    {
        List<int> levels = new List<int>();
        for (int i = 0; i < cards.Count; i++)
        {
            CardController c = cards[i];
            if (!IsAliveUnit(c) || c.Data == null)
            {
                continue;
            }

            levels.Add(c.Data.level);
        }

        return levels;
    }

    private static bool IsAliveUnit(CardController c)
    {
        return c != null
            && c.Data != null
            && c.Data.IsUnitLike()
            && c.CurrentHp > 0;
    }

    private static int CountCardsWithFeature(
        IReadOnlyList<CardController> cards,
        EffectActivationCondition c,
        EffectActivationContext ctx)
    {
        IReadOnlyList<CardFeatureData> requiredFeatures = c != null
            ? c.GetActivationFeatures()
            : System.Array.Empty<CardFeatureData>();
        if (requiredFeatures.Count == 0 && (c == null || c.featureId <= 0))
        {
            return 0;
        }

        int n = 0;
        for (int i = 0; i < cards.Count; i++)
        {
            CardController card = cards[i];
            if (card?.Data == null)
            {
                continue;
            }

            if (c.excludeSourceCard && ctx != null && ctx.SourceCard != null
                && ReferenceEquals(card, ctx.SourceCard))
            {
                continue;
            }

            if (CardMatchesActivationFeature(card, c, requiredFeatures))
            {
                n++;
            }
        }

        return n;
    }

    private static bool CardMatchesActivationFeature(
        CardController card,
        EffectActivationCondition c,
        IReadOnlyList<CardFeatureData> requiredFeatures)
    {
        if (card == null)
        {
            return false;
        }

        if (requiredFeatures != null && requiredFeatures.Count > 0 && card.HasAnyFeature(requiredFeatures))
        {
            return true;
        }

        if (c != null && c.featureId > 0 && card.HasFeatureId(c.featureId))
        {
            return true;
        }

        if (requiredFeatures == null)
        {
            return false;
        }

        for (int i = 0; i < requiredFeatures.Count; i++)
        {
            CardFeatureData required = requiredFeatures[i];
            if (required != null && card.Data.HasFeatureKey(required.featureKey))
            {
                return true;
            }
        }

        return false;
    }

    private static int CountTrashByAnyFeatureAndCardType(
        IReadOnlyList<int> trashIds,
        IReadOnlyList<CardFeatureData> required,
        Type cardType)
    {
        if (trashIds == null || trashIds.Count == 0 || required == null || required.Count == 0)
        {
            return 0;
        }

        int n = 0;
        for (int i = 0; i < trashIds.Count; i++)
        {
            CardData data = TrashCardQuery.GetCardData(trashIds[i]);
            if (data == null || !data.HasAnyFeature(required))
            {
                continue;
            }

            if (!CardTypeExtensions.MatchesTypeFilter(cardType, data.type))
            {
                continue;
            }

            n++;
        }

        return n;
    }

    /// <summary>
    /// 生存ユニットトークンを数える。Feature 指定時はその Feature を持つトークンのみ。
    /// </summary>
    private static int CountAliveUnitTokensMatchingFeature(
        IReadOnlyList<CardController> cards,
        EffectActivationCondition c)
    {
        if (cards == null)
        {
            return 0;
        }

        IReadOnlyList<CardFeatureData> requiredFeatures = c != null
            ? c.GetActivationFeatures()
            : System.Array.Empty<CardFeatureData>();
        bool requireFeature = requiredFeatures != null && requiredFeatures.Count > 0;

        int n = 0;
        for (int i = 0; i < cards.Count; i++)
        {
            CardController unit = cards[i];
            if (!IsAliveUnit(unit) || unit.Data == null || !unit.Data.IsUnitToken())
            {
                continue;
            }

            if (requireFeature && !unit.HasAnyFeature(requiredFeatures))
            {
                continue;
            }

            n++;
        }

        return n;
    }

    private static int MaxInt(List<int> values)
    {
        int m = int.MinValue;
        for (int i = 0; i < values.Count; i++)
        {
            if (values[i] > m)
            {
                m = values[i];
            }
        }

        return m;
    }

    private static int MinInt(List<int> values)
    {
        int m = int.MaxValue;
        for (int i = 0; i < values.Count; i++)
        {
            if (values[i] < m)
            {
                m = values[i];
            }
        }

        return m;
    }

    private static bool CompareInts(int value, int threshold, EffectCompareOperator op)
    {
        switch (op)
        {
            case EffectCompareOperator.GreaterOrEqual:
                return value >= threshold;
            case EffectCompareOperator.Greater:
                return value > threshold;
            case EffectCompareOperator.Equal:
                return value == threshold;
            case EffectCompareOperator.LessOrEqual:
                return value <= threshold;
            case EffectCompareOperator.Less:
                return value < threshold;
            default:
                return false;
        }
    }
}
