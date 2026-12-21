using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro; // これを追加！

public partial class BattleGameMain : MonoBehaviour
{
    private const int PoorlyPlannedOffensiveCardId = 1000650;
    private const int FifthLunaCardId = 1000889;

    /// <summary>盤面スナップショット・仮想シミュレーション等の重い診断ログ。Editor の GPU TDR 原因になるため通常は false。</summary>
    private const bool EnableVerboseBattleDebugLogs = false;

    private readonly Dictionary<CardController, int> onRestActivatedTurnByCard = new Dictionary<CardController, int>();

    private const float MinEndTurnAreaWidth = 90f;
    private const float MaxEndTurnAreaWidth = 180f;
    // Start is called before the first frame update
    public bool isFirstPlayer;

    // 現在のバトルフェイズを管理する列挙型
    public enum BattlePhase
{
    StartTurn,   // ターン開始（ドローなど）
    ActivePhase,  // アクティブフェイズ（リソースの獲得、カードのドローなど）
    DrawPhase,        // ドローフェイズ（カードを引く）
    ResourcePhase, // リソースフェイズ（リソースの獲得や管理）
    MainPhase,    // メイン（カードを出す、攻撃する）
    EndTurn,     // ターン終了処理
    OpponentTurn // 相手のターン
}
    public BattlePhase currentPhase;
    // プレイヤーとエネミーのデッキデータを取得する。
    private Dictionary<int,int> playerDeckData =  new Dictionary<int, int>();
    private Dictionary<int,int> enemyDeckData = new Dictionary<int, int>();
    private CardGameRule cardGameRule = new CardGameRule();
    private CardGameRule enemyCardGameRule = new CardGameRule();
    private Gundam2024RuleScript gundamRule = new Gundam2024RuleScript();

    private CardGameRule CurrentPlayerCardGameRule
    {
        get
        {
            if (currentPlayerType == PlayerType.Player)
            {
                return cardGameRule;
            }
            else
            {
                return enemyCardGameRule;
            }
        }
    }

    //true = プレイヤー false =    エネミー
    public bool currentPlayer;

    [SerializeField]private Button EndTurnButton;


    // プレイヤーのフィールドパネル→これをCardGameRuleに渡して、子要素などを生成する。
    [SerializeField] private GameObject PlayerFieldPanel;
    [SerializeField] private GameObject EnemyPlayerFieldPanel;

    //! カード山札のパネル
    [SerializeField] private GameObject CardImagePrefab;

    [SerializeField] private Transform playerHandTransform;
    [SerializeField] private Transform PlayerBattleZoneTransform;

    [SerializeField] private GameObject FilterPanelPrefab;
    [SerializeField] private Canvas Filtercanvas;

    [SerializeField] private TextMeshProUGUI PlayerresourcePointText; // リソースポイント表示用のテキスト
    [SerializeField] private TextMeshProUGUI PlayerlevelText; // レベル表示用のテキスト
    [SerializeField] private TextMeshProUGUI ExresourcePointText; // エネミーのリソースポイント表示用のテキスト
    private Canvas FilterSetParentanvas;

    [Header("先攻・後攻アラート")]
    [Tooltip("未指定時はシーン内の Canvas を自動検索します。")]
    [SerializeField] private Canvas turnOrderAlertCanvas;
    [SerializeField] private float turnOrderAlertDurationSeconds = 1f;
    [Header("フェイズ表示")]
    [SerializeField] private float phasePauseDurationSeconds = 0.9f;
    [Header("敵アタック通知")]
    [SerializeField] private float enemyAttackNoticeSeconds = 1.0f;

    [Header("オープニング・シールド")]
    [Tooltip("未指定時は EX ベース 3 として扱います。Gundam_Rules.pdf に準拠。")]
    [SerializeField] private ExBaseData exBaseData;
    private const int OpeningShieldCardCount = 6;

    public enum PlayerType{Player,Enemy}

    public PlayerType currentPlayerType;
    // バトルゾーンのカードを管理するリスト
    private List<CardController> playerBattleZoneCards = new List<CardController>();
    // プレイヤーの手札を管理するリスト
    private List<CardData> playerHandCards = new List<CardData>();
    // エネミーの手札を管理するリスト
    private List<CardData> enemyHandCards = new List<CardData>();
    // エネミーのバトルゾーンのカードを管理するリスト
    private List<CardController> enemyBattleZoneCards = new List<CardController>();

    /// <summary>OnHandAuto の再入防止（同一 CardController）。</summary>
    private readonly HashSet<CardController> onHandAutoProcessing = new HashSet<CardController>();

    private CardController copyCardController;
    private bool isMatchFinished;

    /// <summary>「相手ユニットを攻撃」選択後、次にタップする相手ユニット。</summary>
    private CardController pendingUnitAttackAttacker;

    /// <summary>GD04-107: このターン、残っているあいだ敵のアタック先になるユニット。</summary>
    private readonly List<DestinedBattleAttackMark> _destinedBattleForcedTargets = new List<DestinedBattleAttackMark>(2);

    private sealed class DestinedBattleAttackMark
    {
        public CardController Unit;
        public PlayerType Owner;
    }
    private CardController pendingOnAttackEffectResolvedAttacker;
    /// <summary>相手ユニット選択直後に自身ダメージ後続を先に解決した攻撃ユニット。二重適用を防ぐ。</summary>
    private CardController _onAttackSelfDamageFollowUpAppliedAttacker;
    private bool isEndTurnFlowRunning;
    private bool isOnActionPopupOpen;
    /// <summary>ActionStep でカード確定後〜コスト支払い・効果解決が終わるまで。この間はカード選択 UI を差し込まない。</summary>
    private bool _isActionStepCommandResolving;
    /// <summary>配備時効果（OnPlayed）のネスト解決中。攻撃時アクションより先に完了させる。</summary>
    private int _onPlayedEffectResolveDepth;
    private GameObject _activeResourcePaymentOverlay;
    private bool isShieldBreakFlowOpen;
    private bool shieldBreakQueueRunning;
    private readonly Queue<PendingShieldBreakBatch> pendingShieldBreakBatches = new Queue<PendingShieldBreakBatch>();
    private GameObject activeOnActionPopupRoot;
    /// <summary>プレイヤーが手動選択 UI 経由で ApplyEffectToSpecificTargets している間だけ &gt; 0。</summary>
    private int _playerManualUnitSelectionApplyDepth;
    /// <summary>
    /// CannotBeChosenAsAttackTarget（UntilEndOfTurn）付与中の BattleInstanceId。
    /// CardController のランタイムがリセットされても攻撃対象判定が残るようにする。
    /// </summary>
    private readonly HashSet<int> _cannotBeChosenAsAttackUntilEotInstanceIds = new HashSet<int>();
    private GameObject activeAttackFlowDebugPanelRoot;
    private bool isAttackedSidePanelOpen;
    /// <summary>攻撃フロー中のテスト用「actionthink」表示中。true の間は進行を止める。</summary>
    private bool isActionThinkPauseOpen;
    /// <summary>攻撃後 OnAction の「プレイヤー手前」に actionthink を挟むテスト用フラグ。</summary>
    [SerializeField] private bool enableAttackFlowActionThinkTest = true;
    [SerializeField] private bool enableShieldAttackFlowDebugLog = true;
    [Tooltip("ブロック確定後にブロッカー破壊で交換戦闘が中断されるときの詳細ログ。")]
    [SerializeField] private bool enableBlockRedirectInterruptDebugLog = true;
    [Tooltip("アタック→ブロック→格闘戦 OnAction で他ユニット破壊時に攻撃者・ブロッカー・被害者の3体をログ。")]
    [SerializeField] private bool enableAttackBlockCloseCombatTrioDebugLog = true;
    [Tooltip("true のとき敵 OnAction はログ用ポップアップのみ。false で AI がコマンドを本番実行。")]
    [SerializeField] private bool enableEnemyOnActionDebugPopupOnly;
    private bool isShieldAttackResolving;
    private bool isTurnPhaseSequenceRunning;
    private int _turnPhaseSequenceGeneration;
    /// <summary>エネミー <see cref="EnemyActionCoroutine"/> 実行中。ターン進行を止める。</summary>
    private bool isEnemyMainPhaseCoroutineRunning;
    private bool blockShieldFlowDuringShieldAttack;
    private Gundam2024RuleScript.PlayerSide blockedShieldFlowSide;
    /// <summary>シールド攻撃宣言時点で EX／配備ベースがあったか（OnAttack 後も打撃ロジック用に保持）。</summary>
    private bool _shieldAttackHadExOrBaseAtDeclaration;
    private bool _shieldAttackHadExOrBaseAtDeclarationValid;
    /// <summary>シールド攻撃→ブロック OnAction 完了まで isShieldAttackResolving / blockShieldFlow を維持する。</summary>
    private bool deferredShieldBlockRedirectWait;

    private enum AttackFlowStrikeKind
    {
        None,
        Shield,
        UnitVsUnit,
    }

    /// <summary>OnAction ログ用：直近の攻撃フロー（シールド／ユニット先／ブロックリダイレクト）。</summary>
    private AttackFlowStrikeKind attackFlowStrikeKind;
    private CardController attackFlowAttackerUnit;
    private PlayerType attackFlowAttackerOwner;
    private CardController attackFlowDeclaredDefenderUnit;
    private CardController attackFlowBlockRedirectUnit;
    private int attackFlowDefenderShieldCountAtStrike = -1;
    /// <summary>ブロック確定後のユニット戦フロー中か（ブロッカー破壊後も OnAction 再開で通常攻撃へ落とさない）。</summary>
    private bool attackFlowBlockRedirectEngaged;
    /// <summary>SendCardToTrash 開始〜Finish まで。Destroy 等で HP 残りのまま非同期破棄中のユニット。</summary>
    private readonly HashSet<CardController> unitsPendingSendToTrash = new HashSet<CardController>();
    /// <summary>シールド攻撃からブロックへ移行したフロー（OnAction 後にシールドダメージへ再開しない）。</summary>
    private bool attackFlowBlockRedirectFromShieldStrike;
    /// <summary>OnAction 中にブロッカーが除去されたため交換戦闘を行わない。</summary>
    private bool attackFlowBlockRedirectCombatVoided;
    /// <summary>ブロック中断後、同一攻撃でシールドダメージを解決しない。</summary>
    private bool shieldStrikeAbortedAfterBlockInterrupt;
    /// <summary>ClearAttackFlowContext では消さない。ブロッカー喪失後の交換ダメージ／シールド strike を禁止。</summary>
    private bool blockExchangeCancelledForCurrentAttack;
    /// <summary>ブロック確定後の OnAction を一度完了したら、同一攻撃で OnAction を再実行しない。</summary>
    private bool attackFlowBlockOnActionCompleted;
    /// <summary>同一攻撃でブロック選択 UI を既に閉じた（ブロック有無問わず再表示しない）。</summary>
    private bool attackFlowBlockSelectionResolved;
    /// <summary>ブロックを行わずにブロック段階を通過した後の OnAction を完了済み。</summary>
    private bool attackFlowPostBlockPassOnActionDone;
    /// <summary>ブロックパス後の OnAction→戦闘継続処理が実行中（二重起動防止）。</summary>
    private bool attackFlowPostBlockPassInProgress;
    /// <summary>武力介入でアタック先を REST〔CB〕へ変えた。OnAction 完了後にユニット戦へ進む。</summary>
    private bool _armedInterventionRedirectPending;
    /// <summary>武力介入のエフェクトバトルを選択直後に解決済み。元のシールド／ユニット打撃は行わない。</summary>
    private bool _armedInterventionCombatResolvedThisAttack;
    /// <summary>
    /// 武力介入後の元アタック（シールド含む）禁止。
    /// ClearAttackFlowContext では消さない（OnAction 完了後のシールド再開を防ぐ）。
    /// </summary>
    private bool _armedInterventionCancelOriginalStrike;
    /// <summary>武力介入後に遅れて届く相手の ShieldAttack を捨てる。</summary>
    private bool _armedInterventionIgnoreRemoteShieldAttack;

    private enum AttackFlowPipelinePhase
    {
        None,
        AwaitingBlockUi,
        PostBlockOnAction,
    }

    private AttackFlowPipelinePhase attackFlowPipelinePhase = AttackFlowPipelinePhase.None;
    private Coroutine attackFlowAfterBlockPassCoroutine;

    private const int CloseCombatCardId = 28;

    /// <summary>配備ベース（Argama 等）ありのシールド攻撃→ブロック→Close Combat 調査用。</summary>
    private void LogArgamaShieldBlockCloseCombatDebug(
        string phase,
        string detail,
        CardController attacker = null,
        CardController blocker = null,
        CardController effectSource = null)
    {
        if (!attackFlowBlockRedirectFromShieldStrike)
        {
            return;
        }

        Gundam2024RuleScript.PlayerSide enemySide = Gundam2024RuleScript.PlayerSide.Enemy;
        CardController deployedBase = GetDeployedBaseForRuleSide(enemySide);
        string baseLabel = deployedBase != null && deployedBase.Data != null
            ? $"{deployedBase.Data.cardName}(id:{deployedBase.Data.id}) HP:{deployedBase.CurrentHp}"
            : "none";

        CardController logAttacker = attacker ?? attackFlowAttackerUnit;
        CardController logBlocker = blocker ?? attackFlowBlockRedirectUnit;
        string effectLabel = effectSource != null && effectSource.Data != null
            ? $"{effectSource.Data.cardName}(id:{effectSource.Data.id})"
            : "none";

        Debug.Log(
            $"[ArgamaShieldBlockCloseCombat] phase:{phase} {detail}\n"
            + $"  deployedBase:{baseLabel}\n"
            + $"  flags cancelled:{blockExchangeCancelledForCurrentAttack} voided:{attackFlowBlockRedirectCombatVoided} "
            + $"deferredWait:{deferredShieldBlockRedirectWait} shieldAborted:{shieldStrikeAbortedAfterBlockInterrupt}\n"
            + $"  attacker:{FormatUnitDebugSnap(logAttacker)} blocker:{FormatUnitDebugSnap(logBlocker)} "
            + $"blockerPendingTrash:{logBlocker != null && unitsPendingSendToTrash.Contains(logBlocker)}\n"
            + $"  effectSource:{effectLabel}");
    }

    private static string FormatUnitDebugSnap(CardController c)
    {
        if (c == null || c.Data == null)
        {
            return "null";
        }

        return $"{c.Data.cardName}(id:{c.Data.id}) HP:{c.CurrentHp} AP:{c.CurrentPower}";
    }

    /// <summary>ブロッカー破壊などでブロック交換が中断されるときの調査用ログ。</summary>
    private void LogDestroyedBlockerInterruptDetail(string phase, string reason, CardController blocker = null)
    {
        if (!enableBlockRedirectInterruptDebugLog)
        {
            return;
        }

        CardController logBlocker = blocker ?? attackFlowBlockRedirectUnit;
        bool onDeployPanel = logBlocker != null
            && (logBlocker.transform.IsChildOf(cardGameRule.PlayerDeployPanel)
                || logBlocker.transform.IsChildOf(enemyCardGameRule.PlayerDeployPanel));

        Debug.Log(
            $"[BlockCombat][DestroyedBlocker] phase:{phase} reason:{reason}\n"
            + $"  strike:{attackFlowStrikeKind} pipeline:{attackFlowPipelinePhase} "
            + $"blockOnActionDone:{attackFlowBlockOnActionCompleted} shieldOrigin:{attackFlowBlockRedirectFromShieldStrike}\n"
            + $"  flags engaged:{attackFlowBlockRedirectEngaged} cancelled:{blockExchangeCancelledForCurrentAttack} "
            + $"voided:{attackFlowBlockRedirectCombatVoided} pendingTrash:{logBlocker != null && unitsPendingSendToTrash.Contains(logBlocker)}\n"
            + $"  blocker:{FormatEffectDamageUnitDebugSnap(logBlocker)} onDeployPanel:{onDeployPanel} "
            + $"aliveOnField:{logBlocker != null && IsUnitAliveOnAnyDeployField(logBlocker)} "
            + $"exchangeAvailable:{logBlocker != null && IsUnitAvailableForAttackExchange(logBlocker)}\n"
            + $"  attacker:{FormatEffectDamageUnitDebugSnap(attackFlowAttackerUnit)} "
            + $"declaredDefender:{FormatEffectDamageUnitDebugSnap(attackFlowDeclaredDefenderUnit)}");
    }

    /// <summary>
    /// アタック→ブロック→格闘戦 OnAction で「攻撃者・ブロッカー以外」のユニットが破壊されたとき、3体分を1本でログ。
    /// </summary>
    private void TryLogAttackBlockCloseCombatTrioDestroy(
        string phase,
        CardController destroyedUnit,
        CardController effectSource = null)
    {
        if (!enableAttackBlockCloseCombatTrioDebugLog
            || destroyedUnit == null
            || !IsAttackBlockCloseCombatOnActionContext(effectSource))
        {
            return;
        }

        CardController attacker = attackFlowAttackerUnit;
        CardController blocker = attackFlowBlockRedirectUnit;
        if (!IsThirdPartyUnitInAttackBlockTrio(destroyedUnit, attacker, blocker))
        {
            return;
        }

        string victimRole = "other";
        if (IsSameBattleUnit(destroyedUnit, attackFlowDeclaredDefenderUnit))
        {
            victimRole = "declaredDefender";
        }

        Debug.Log(
            $"[AttackBlockCloseCombat][TrioDestroy] phase:{phase} victimRole:{victimRole}\n"
            + $"  context:{DescribeAttackBlockCloseCombatOnActionContext()}\n"
            + $"  effectSource:{FormatEffectDamageSourceDebugSnap(effectSource)}\n"
            + $"  attacker:{FormatEffectDamageUnitDebugSnap(attacker)}\n"
            + $"  blocker:{FormatEffectDamageUnitDebugSnap(blocker)}\n"
            + $"  destroyed:{FormatEffectDamageUnitDebugSnap(destroyedUnit)}");
    }

    private bool IsAttackBlockCloseCombatOnActionContext(CardController effectSource)
    {
        if (attackFlowStrikeKind == AttackFlowStrikeKind.None)
        {
            return false;
        }

        if (attackFlowBlockRedirectUnit == null && !attackFlowBlockRedirectEngaged)
        {
            return false;
        }

        if (effectSource != null && IsCloseCombatCard(effectSource))
        {
            return true;
        }

        return isOnActionPopupOpen
            || attackFlowPipelinePhase == AttackFlowPipelinePhase.PostBlockOnAction
            || (!attackFlowBlockOnActionCompleted && attackFlowBlockRedirectEngaged);
    }

    private static bool IsThirdPartyUnitInAttackBlockTrio(
        CardController destroyedUnit,
        CardController attacker,
        CardController blocker)
    {
        if (destroyedUnit == null)
        {
            return false;
        }

        if (attacker != null && IsSameBattleUnit(destroyedUnit, attacker))
        {
            return false;
        }

        if (blocker != null && IsSameBattleUnit(destroyedUnit, blocker))
        {
            return false;
        }

        return true;
    }

    private string DescribeAttackBlockCloseCombatOnActionContext()
    {
        return $"strike:{attackFlowStrikeKind} pipeline:{attackFlowPipelinePhase} "
            + $"blockEngaged:{attackFlowBlockRedirectEngaged} blockOnActionDone:{attackFlowBlockOnActionCompleted} "
            + $"shieldOrigin:{attackFlowBlockRedirectFromShieldStrike} onActionOpen:{isOnActionPopupOpen} "
            + $"context:{_onlineOnActionActiveContext ?? "local"}";
    }

    private string FormatEffectDamageUnitDebugSnap(CardController c)
    {
        if (c == null || c.Data == null)
        {
            return "null";
        }

        PlayerType owner = ResolveCardOwner(c.transform);
        PlayerType zoneOwner = ResolveBattleZoneSideForUnit(c);
        int zoneIndex = ResolveBattleZoneIndexForOnlineEffect(c, zoneOwner);
        return $"{c.Data.cardName}(id:{c.Data.id}, inst:{c.BattleInstanceId}, owner:{owner}, "
            + $"zone:{zoneOwner}[{zoneIndex}], HP:{c.CurrentHp}, AP:{c.CurrentPower}, "
            + $"{(c.IsRestState ? "REST" : "ACTIVE")})";
    }

    private static string FormatEffectDamageSourceDebugSnap(CardController sourceCard)
    {
        if (sourceCard == null || sourceCard.Data == null)
        {
            return "null";
        }

        return $"{sourceCard.Data.cardName}(id:{sourceCard.Data.id}, cost:{sourceCard.CurrentCost}, "
            + $"lv:{sourceCard.CurrentLevel})";
    }

    private static bool IsCloseCombatCard(CardController card)
    {
        return card != null && card.Data != null && card.Data.id == CloseCombatCardId;
    }

    private void ClearAttackFlowContext()
    {
        ClearAttackFlowContextCore();
    }

    /// <summary>ユニット／シールド攻撃の正常終了：Deferred Activate → セッションリセット → フローコンテキスト消去。</summary>
    private void FinishUnitAttackSessionAndClearFlowContext()
    {
        FlushPendingPostCombatRecovers();
        ApplyDeferredOnAttackTrashReturnActivate();
        ResetOnAttackTrashReturnSession();
        ClearAttackFlowContextCore();
    }

    private void ClearAttackFlowContextCore()
    {
        attackFlowStrikeKind = AttackFlowStrikeKind.None;
        attackFlowAttackerUnit = null;
        attackFlowAttackerOwner = PlayerType.Player;
        attackFlowDeclaredDefenderUnit = null;
        attackFlowBlockRedirectUnit = null;
        attackFlowDefenderShieldCountAtStrike = -1;
        attackFlowBlockRedirectEngaged = false;
        attackFlowBlockRedirectFromShieldStrike = false;
        attackFlowBlockRedirectCombatVoided = false;
        attackFlowBlockOnActionCompleted = false;
        attackFlowBlockSelectionResolved = false;
        attackFlowPostBlockPassOnActionDone = false;
        attackFlowPostBlockPassInProgress = false;
        attackFlowPipelinePhase = AttackFlowPipelinePhase.None;
        if (attackFlowAfterBlockPassCoroutine != null)
        {
            StopCoroutine(attackFlowAfterBlockPassCoroutine);
            attackFlowAfterBlockPassCoroutine = null;
        }

        isAttackedSidePanelOpen = false;
        _suppressOnAttackReturnToDeckBottomAfterFailedDiscard = false;
        ClearShieldAttackDeclarationLayerCache();
        _armedInterventionRedirectPending = false;
        _armedInterventionCombatResolvedThisAttack = false;
        // _armedInterventionCancelOriginalStrike は次の新規攻撃宣言まで残す
    }

    private void MarkAttackFlowBlockSelectionResolved()
    {
        attackFlowBlockSelectionResolved = true;
    }

    /// <summary>新しい攻撃宣言の直前に、前回攻撃のブロック／OnAction 再開フラグを消す。</summary>
    private void ResetAttackFlowBlockPassFlagsForNewDeclaration()
    {
        _armedInterventionCancelOriginalStrike = false;
        _armedInterventionCombatResolvedThisAttack = false;
        _armedInterventionIgnoreRemoteShieldAttack = false;
        attackFlowBlockSelectionResolved = false;
        attackFlowPostBlockPassOnActionDone = false;
        attackFlowPostBlockPassInProgress = false;
        attackFlowBlockOnActionCompleted = false;
        attackFlowPipelinePhase = AttackFlowPipelinePhase.None;
        ClearPendingBlockRedirectSelection();
    }

    /// <summary>ブロック UI をキャンセル／未選択で閉じた直後に呼ぶ。OnAction → 戦闘まで一気通貫で進める。</summary>
    private void CancelAttackFlowBlockSelectionAndContinue()
    {
        CardController attacker = attackFlowAttackerUnit != null
            ? attackFlowAttackerUnit
            : pendingUnitAttackAttacker;
        PlayerType attackerOwner = attackFlowAttackerOwner;
        if (attacker != null)
        {
            attackerOwner = ResolveCardOwner(attacker.transform);
        }

        if (attackFlowStrikeKind == AttackFlowStrikeKind.Shield)
        {
            PlayerType defenderSide = attackerOwner == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
            RunOnActionStepsImmediatelyAfterBlockPass(
                attacker,
                null,
                attackerOwner,
                defenderSide,
                AttackFlowStrikeKind.Shield);
            return;
        }

        CardController defender = attackFlowDeclaredDefenderUnit;
        if (attacker == null || defender == null)
        {
            Debug.LogWarning("[AttackFlow] Block cancel aborted — attack context missing.");
            CancelPendingUnitAttackFlow();
            return;
        }

        RunOnActionStepsImmediatelyAfterBlockPass(
            attacker,
            defender,
            attackerOwner,
            ResolveAttackDefenderSide(attacker, defender, attackerOwner),
            AttackFlowStrikeKind.UnitVsUnit);
    }

    /// <summary>ブロック Cancel／パス後にコルーチンで OnAction → 戦闘へ進める。</summary>
    private void RunOnActionStepsImmediatelyAfterBlockPass(
        CardController attacker,
        CardController declaredDefenderOrNull,
        PlayerType attackerOwner,
        PlayerType defenderSideForOnAction,
        AttackFlowStrikeKind strikeKind)
    {
        if (attackFlowAfterBlockPassCoroutine != null)
        {
            StopCoroutine(attackFlowAfterBlockPassCoroutine);
        }

        attackFlowAfterBlockPassCoroutine = StartCoroutine(
            CoAdvanceAttackFlowAfterBlockPass(attacker, declaredDefenderOrNull, attackerOwner, defenderSideForOnAction, strikeKind));
    }

    private IEnumerator CoAdvanceAttackFlowAfterBlockPass(
        CardController attacker,
        CardController declaredDefenderOrNull,
        PlayerType attackerOwner,
        PlayerType defenderSideForOnAction,
        AttackFlowStrikeKind strikeKind)
    {
        Debug.Log(
            $"[AttackFlow] Block pass/cancel → queue OnAction. strike:{strikeKind} "
            + $"attacker:{attacker?.Data?.cardName} defender:{declaredDefenderOrNull?.Data?.cardName}");

        attackFlowPipelinePhase = AttackFlowPipelinePhase.PostBlockOnAction;
        MarkAttackFlowBlockSelectionResolved();
        ClearPendingBlockRedirectSelection();
        attackFlowBlockRedirectEngaged = false;
        attackFlowBlockRedirectFromShieldStrike = false;
        attackFlowBlockOnActionCompleted = false;

        isAttackedSidePanelOpen = false;
        isOnActionPopupOpen = false;
        if (activeAttackFlowDebugPanelRoot != null)
        {
            Destroy(activeAttackFlowDebugPanelRoot);
            activeAttackFlowDebugPanelRoot = null;
        }

        DestroyActiveOnActionPopupIfAny();
        yield return null;

        if (!IsUnitAliveOnAnyDeployField(attacker))
        {
            CancelPendingUnitAttackFlow();
            attackFlowAfterBlockPassCoroutine = null;
            yield break;
        }

        if (strikeKind != AttackFlowStrikeKind.Shield
            && (declaredDefenderOrNull == null || !IsUnitAliveOnAnyDeployField(declaredDefenderOrNull)))
        {
            CancelPendingUnitAttackFlow();
            attackFlowAfterBlockPassCoroutine = null;
            yield break;
        }

        attackFlowStrikeKind = strikeKind;
        attackFlowAttackerUnit = attacker;
        attackFlowAttackerOwner = attackerOwner;
        attackFlowDeclaredDefenderUnit = declaredDefenderOrNull;
        attackFlowBlockRedirectUnit = null;
        if (attacker != null)
        {
            pendingUnitAttackAttacker = attacker;
            AssignBattleInstanceIdIfNeeded(attacker);
        }

        if (declaredDefenderOrNull != null)
        {
            AssignBattleInstanceIdIfNeeded(declaredDefenderOrNull);
        }

        pendingOnAttackEffectResolvedAttacker = attacker;

        if (attackFlowPostBlockPassOnActionDone)
        {
            CompleteAttackFlowAfterPostBlockOnAction(
                attacker,
                declaredDefenderOrNull,
                attackerOwner,
                defenderSideForOnAction,
                strikeKind);
            attackFlowAfterBlockPassCoroutine = null;
            yield break;
        }

        if (TrySettleAttackFlowAfterOnActionPhases())
        {
            attackFlowAfterBlockPassCoroutine = null;
            yield break;
        }

        bool onActionFinished = false;
        System.Action finishOnAction = () =>
        {
            if (onActionFinished)
            {
                return;
            }

            onActionFinished = true;
            attackFlowPostBlockPassOnActionDone = true;
            if (TrySettleAttackFlowAfterOnActionPhases())
            {
                return;
            }

            CompleteAttackFlowAfterPostBlockOnAction(
                attackFlowAttackerUnit != null ? attackFlowAttackerUnit : attacker,
                attackFlowDeclaredDefenderUnit != null ? attackFlowDeclaredDefenderUnit : declaredDefenderOrNull,
                attackFlowAttackerOwner,
                defenderSideForOnAction,
                strikeKind);
        };

        attackFlowPostBlockPassInProgress = true;
        TryRunAttackActionSteps(
            defenderSideForOnAction,
            attackerOwner,
            finishOnAction,
            attacker,
            declaredDefenderOrNull);

        // オフラインは同期的に onComplete が返るが、オンラインは P2P 待ちのため
        // isOnActionPopupOpen だけでは完了判定できない（待機オーバーレイのみの段階がある）。
        while (!onActionFinished)
        {
            yield return null;
        }

        attackFlowPostBlockPassInProgress = false;
        attackFlowAfterBlockPassCoroutine = null;
    }

    private void CompleteAttackFlowAfterPostBlockOnAction(
        CardController attacker,
        CardController declaredDefenderOrNull,
        PlayerType attackerOwner,
        PlayerType defenderSideForOnAction,
        AttackFlowStrikeKind strikeKind)
    {
        // 武力介入：選択直後にバトル済みなら元の打撃は行わない
        if (TryFinishArmedInterventionAlreadyResolvedCombat())
        {
            return;
        }

        if (TryResumeArmedInterventionUnitCombatAfterOnAction(attacker))
        {
            return;
        }

        if (strikeKind == AttackFlowStrikeKind.Shield)
        {
            TryUnitShieldAttackFromUnit(attacker, true, true, true, skipOnlineBlockPhase: true);
            return;
        }

        PlayerType defenderOwner = ResolveAttackDefenderSide(
            attacker,
            declaredDefenderOrNull,
            attackerOwner);
        ExecuteUnitVsUnitDeclaredCombat(attacker, declaredDefenderOrNull, attackerOwner, defenderOwner);
    }

    /// <summary>ブロックを行わずにブロック選択 UI を閉じたとき、誤って確定したブロック状態を破棄する。</summary>
    private void ClearPendingBlockRedirectSelection()
    {
        attackFlowBlockRedirectUnit = null;
        attackFlowBlockRedirectEngaged = false;
        attackFlowBlockRedirectFromShieldStrike = false;
    }

    /// <summary>ブロック確定後は交換戦闘が成立しなくてもブロッカーは必ずレストする（ルール準拠）。</summary>
    private void CommitBlockerRestIfBlockWasCommitted()
    {
        if (!attackFlowBlockRedirectEngaged || attackFlowBlockRedirectUnit == null)
        {
            return;
        }

        CardController blocker = attackFlowBlockRedirectUnit;
        if (!IsUnitAliveOnAnyDeployField(blocker))
        {
            LogDestroyedBlockerInterruptDetail(
                "CommitBlockerRestIfBlockWasCommitted",
                "blocker not alive on deploy field — skip rest without exchange",
                blocker);
            return;
        }

        RestBlockerThenNotifyActivated(blocker, syncOnlineRest: true);

        Debug.Log($"[BlockCombat] Blocker rested without exchange: {blocker.Data?.cardName}");
    }

    /// <summary>攻撃宣言済みの攻撃ユニットをレストし、相手画面へ同期する（交換戦闘不成立時の補完）。</summary>
    private void CommitAttackerRestIfAttackWasDeclared()
    {
        if (attackFlowStrikeKind == AttackFlowStrikeKind.None
            && attackFlowAttackerUnit == null
            && pendingUnitAttackAttacker == null)
        {
            return;
        }

        CardController attacker = attackFlowAttackerUnit ?? pendingUnitAttackAttacker;
        if (!IsUnitAliveOnAnyDeployField(attacker))
        {
            return;
        }

        if (!attacker.IsRestState)
        {
            TryApplyRestToUnit(attacker);
        }

        SyncOnlineRestFromAttackAuthority(attacker);
        Debug.Log($"[AttackFlow] Attacker rest ensured/synced: {attacker.Data?.cardName}");
    }

    private void FinalizeBlockInterruptWithoutExchange()
    {
        CommitBlockerRestIfBlockWasCommitted();
        CommitAttackerRestIfAttackWasDeclared();
        LogArgamaShieldBlockCloseCombatDebug("FinalizeBlockInterrupt", "attack flow ending without exchange");
        pendingUnitAttackAttacker = null;
        pendingOnAttackEffectResolvedAttacker = null;
        blockExchangeCancelledForCurrentAttack = false;
        shieldStrikeAbortedAfterBlockInterrupt = false;
        attackFlowBlockRedirectCombatVoided = false;
        FinishDeferredShieldAttackBlockFlow();
        FinishUnitAttackSessionAndClearFlowContext();
    }

    /// <summary>OnAction 等でブロッカーが消えた時点で交換戦闘を永久に禁止（同一攻撃内）。</summary>
    private void MarkBlockExchangeCancelled(string reason, bool finalizeFlowNow = false)
    {
        if (!blockExchangeCancelledForCurrentAttack)
        {
            blockExchangeCancelledForCurrentAttack = true;
            shieldStrikeAbortedAfterBlockInterrupt = true;
            attackFlowBlockRedirectCombatVoided = true;
            Debug.Log($"[BlockCombat] Exchange cancelled: {reason}");
            LogArgamaShieldBlockCloseCombatDebug("MarkBlockExchangeCancelled", $"reason:{reason} finalizeNow:{finalizeFlowNow}");
        }

        if (finalizeFlowNow)
        {
            FinalizeBlockInterruptWithoutExchange();
        }
    }

    private void RegisterAttackFlowContextForOnAction(
        CardController attacker,
        PlayerType attackerOwner,
        AttackFlowStrikeKind strike,
        CardController declaredDefenderOrNull,
        CardController blockRedirectUnitOrNull)
    {
        attackFlowStrikeKind = strike;
        attackFlowAttackerUnit = attacker;
        attackFlowAttackerOwner = attackerOwner;
        attackFlowDeclaredDefenderUnit = declaredDefenderOrNull;
        attackFlowBlockRedirectUnit = blockRedirectUnitOrNull;
        if (attacker != null)
        {
            pendingUnitAttackAttacker = attacker;
            AssignBattleInstanceIdIfNeeded(attacker);
        }

        if (declaredDefenderOrNull != null)
        {
            AssignBattleInstanceIdIfNeeded(declaredDefenderOrNull);
        }

        if (blockRedirectUnitOrNull != null)
        {
            AssignBattleInstanceIdIfNeeded(blockRedirectUnitOrNull);
        }

        if (strike == AttackFlowStrikeKind.UnitVsUnit || strike == AttackFlowStrikeKind.Shield)
        {
            MarkUnitAttackDeclaredThisTurn(attackerOwner);
        }

        attackFlowDefenderShieldCountAtStrike = -1;
        if (strike == AttackFlowStrikeKind.Shield && gundamRule != null)
        {
            Gundam2024RuleScript.PlayerSide targetSide = attackerOwner == PlayerType.Player
                ? Gundam2024RuleScript.PlayerSide.Enemy
                : Gundam2024RuleScript.PlayerSide.Player;
            Gundam2024RuleScript.PlayerState st = targetSide == Gundam2024RuleScript.PlayerSide.Player
                ? gundamRule.Player
                : gundamRule.Enemy;
            attackFlowDefenderShieldCountAtStrike = st.shield;
        }
    }

    private void AppendAttackFlowContextToSnapshot(System.Text.StringBuilder sb, PlayerType snapshotActiveSide)
    {
        if (attackFlowStrikeKind == AttackFlowStrikeKind.None)
        {
            sb.AppendLine("  === AttackContext === (none)");
            return;
        }

        sb.AppendLine("  === AttackContext (OnAction付近) ===");
        sb.Append("  strike:").Append(attackFlowStrikeKind);
        if (attackFlowStrikeKind == AttackFlowStrikeKind.Shield && attackFlowDefenderShieldCountAtStrike >= 0)
        {
            sb.Append(" | defenderShieldCountAtOnAction:").Append(attackFlowDefenderShieldCountAtStrike);
        }

        sb.AppendLine();
        AppendAttackFlowUnitLine(sb, "  Attacker(攻撃元ユニット)", attackFlowAttackerUnit, attackFlowAttackerOwner);

        if (attackFlowStrikeKind == AttackFlowStrikeKind.Shield)
        {
            sb.AppendLine("  AttackDestination: 相手シールド（シールド攻撃）");
        }
        else if (attackFlowStrikeKind == AttackFlowStrikeKind.UnitVsUnit)
        {
            PlayerType defOwner = attackFlowDeclaredDefenderUnit != null
                ? ResolveCardOwner(attackFlowDeclaredDefenderUnit.transform)
                : PlayerType.Player;
            AppendAttackFlowUnitLine(sb, "  AttackDestination(攻撃先RESTユニット)", attackFlowDeclaredDefenderUnit, defOwner);
        }

        if (attackFlowBlockRedirectUnit != null && attackFlowBlockRedirectUnit.Data != null)
        {
            PlayerType bo = ResolveCardOwner(attackFlowBlockRedirectUnit.transform);
            AppendAttackFlowUnitLine(sb, "  BlockRedirectUnit(ブロック/リダイレクト)", attackFlowBlockRedirectUnit, bo);
        }
        else
        {
            sb.AppendLine("  BlockRedirectUnit: (none)");
        }

        AppendBlockRedirectProbeLines(sb, snapshotActiveSide);
    }

    /// <summary>
    /// スナップショット閲覧者（OnAction の commandOwner / activeSide）から見たユニット・ブロック／リダイレクトの有無。
    /// </summary>
    private void AppendBlockRedirectProbeLines(System.Text.StringBuilder sb, PlayerType viewerSide)
    {
        if (attackFlowStrikeKind == AttackFlowStrikeKind.None)
        {
            return;
        }

        bool unitRedirectActive = attackFlowBlockRedirectUnit != null && attackFlowBlockRedirectUnit.Data != null;
        sb.Append("  BlockRedirectProbe: unitRedirectActive:").Append(unitRedirectActive);
        if (unitRedirectActive)
        {
            PlayerType bo = ResolveCardOwner(attackFlowBlockRedirectUnit.transform);
            int slot = TryGetUnitBattleZoneSlotIndex(attackFlowBlockRedirectUnit);
            sb.Append(" blockUnitOwner:").Append(bo).Append(" blockUnit:").Append(attackFlowBlockRedirectUnit.Data.cardName).Append("(id:")
                .Append(attackFlowBlockRedirectUnit.Data.id).Append(") zoneSlotIndex:#").Append(slot);
        }

        sb.AppendLine();
        bool opponentHostsBlocker = unitRedirectActive
            && ResolveCardOwner(attackFlowBlockRedirectUnit.transform) != viewerSide;
        bool selfHostsBlocker = unitRedirectActive
            && ResolveCardOwner(attackFlowBlockRedirectUnit.transform) == viewerSide;
        sb.Append("  FromViewer(viewerSide:").Append(viewerSide).Append("): opponentIsBlockingWithUnitRedirect:")
            .Append(opponentHostsBlocker).Append(" selfFieldHostsBlockRedirectUnit:").Append(selfHostsBlocker).AppendLine();
    }

    /// <summary>仮想／ヘッダ用の 1 行ブロック状態。</summary>
    private string FormatBlockRedirectProbeInline(PlayerType viewerSide)
    {
        if (attackFlowStrikeKind == AttackFlowStrikeKind.None)
        {
            return "blockProbe:attackContextNone";
        }

        bool unitRedirectActive = attackFlowBlockRedirectUnit != null && attackFlowBlockRedirectUnit.Data != null;
        if (!unitRedirectActive)
        {
            return "blockProbe:unitRedirectActive:False opponentIsBlockingWithUnitRedirect:False selfFieldHostsBlockRedirectUnit:False";
        }

        PlayerType bo = ResolveCardOwner(attackFlowBlockRedirectUnit.transform);
        bool opponentHosts = bo != viewerSide;
        return "blockProbe:unitRedirectActive:True blockUnitOwner:" + bo + " opponentIsBlockingWithUnitRedirect:" + opponentHosts
            + " selfFieldHostsBlockRedirectUnit:" + !opponentHosts;
    }

    private static void AppendAttackFlowUnitLine(System.Text.StringBuilder sb, string label, CardController unit, PlayerType owner)
    {
        sb.Append(label).Append(": ");
        if (unit == null || unit.Data == null)
        {
            sb.AppendLine("(none)");
            return;
        }

        sb.Append(unit.Data.cardName).Append("(id:").Append(unit.Data.id).Append(") AP=").Append(unit.CurrentPower).Append(" HP=").Append(unit.CurrentHp)
            .Append(" REST:").Append(unit.IsRestState).Append(" owner:").Append(owner).AppendLine();
    }

    private void Awake()
    {
        gundamRule.OnShieldDamaged += OnGundamShieldDamaged;
        RegisterBaseProtectionCallbacks();
    }

    private void OnDestroy()
    {
        UnregisterTrashFieldPassiveWatchers();
        if (gundamRule != null)
        {
            gundamRule.OnShieldDamaged -= OnGundamShieldDamaged;
        }
    }

    private void OnGundamShieldDamaged(Gundam2024RuleScript.PlayerSide side, int oldShield, int newShield, bool simultaneousReveal)
    {
        int broken = oldShield - newShield;
        if (broken <= 0)
        {
            return;
        }

        if (ShouldDeferEnemyShieldBreakToRemoteDefender(side))
        {
            _onlineDeferredEnemyShieldBreak = new OnlineDeferredEnemyShieldBreak
            {
                Count = broken,
                SimultaneousReveal = simultaneousReveal,
            };
            isShieldBreakFlowOpen = true;
            return;
        }

        isShieldBreakFlowOpen = true;
        pendingShieldBreakBatches.Enqueue(new PendingShieldBreakBatch
        {
            Side = side,
            Count = broken,
            SimultaneousReveal = simultaneousReveal,
        });
        if (!shieldBreakQueueRunning)
        {
            StartCoroutine(RunShieldBreakQueueCoroutine());
        }
    }

    private void Start()
    {
        if (DeckSettinObject.Instance != null && !DeckSettinObject.Instance.IsBattleCanvasVisible())
        {
            return;
        }

        RestartBattleFromBeginning();
    }

    /// <summary>
    /// デッキ構築・初期5枚・マリガン・ゲーム開始まで（コルーチンでUI待機を挟む）。
    /// </summary>
    private IEnumerator BattleSetupCoroutine()
    {
        Debug.Log("バトルゲームのメインシーン");
        CardFeatureRegistry.EnsureLoaded();
        CardPilotIdRegistry.EnsureLoaded();
        NamedEffectSetRegistry.Reload();
        ClearOwnEffectDestroyOfOwnUnitHistory();
        InitializeBattleOpponent();
        ResetOnlineBattleInstanceIds();
        isFirstPlayer = DecideTurnOrder();
        PlayerType firstPlayerThisGame = currentPlayerType;

        const int openingHandSize = 5;
        int minDeckTotalForOpening = openingHandSize + OpeningShieldCardCount;

        playerDeckData = DeckSettinObject.Instance.LoadDeckReturn();
        enemyDeckData = DeckSettinObject.Instance.LoadEnemyDeckReturn();
        // オンライン: ランダムマッチ等の開始押下時点デッキを優先（編集中バッファで差し替えない）
        if (IsOnlineBattle()
            && EosOnlineMatchState.TryGetLockedPlayerDeckCards(out Dictionary<int, int> lockedOnlineDeck))
        {
            playerDeckData = lockedOnlineDeck;
            Debug.Log(
                $"[OnlineBattle] Using locked match deck '{EosOnlineMatchState.LockedPlayerDeck?.Title}' "
                + $"cards={lockedOnlineDeck.Count}");
        }

        ConfigureOnlineBattleDecks(ref playerDeckData, ref enemyDeckData);
        ConfigureTestPlayDecks(ref playerDeckData, ref enemyDeckData);
        enemyDeckData = EnsureDeckHasMinimumCardsForOpening(enemyDeckData, playerDeckData, minDeckTotalForOpening, "Enemy");
        playerDeckData = EnsureDeckHasMinimumCardsForOpening(playerDeckData, enemyDeckData, minDeckTotalForOpening, "Player");

        cardGameRule.SetUp(PlayerFieldPanel);
        cardGameRule.CreateShuffledDeck(playerDeckData, GetOnlineDeckSeed(true));
        cardGameRule.ResourcAndLevelTextGet(PlayerresourcePointText, PlayerlevelText, ExresourcePointText);
        // 相手は自分と同じ配置を作り、盤面全体を 180° 回転（向かい合わせ）
        enemyCardGameRule.SetUp(EnemyPlayerFieldPanel);
        enemyCardGameRule.CreateShuffledDeck(enemyDeckData, GetOnlineDeckSeed(false));

        // 自分フィールドを大きめに取り、相手は上スクロールで見る（回転もここで設定）
        RectTransform boardCanvas = ResolveBattleBoardRoot();
        BattleBoardScrollLayout.Apply(
            boardCanvas,
            PlayerFieldPanel != null ? PlayerFieldPanel.GetComponent<RectTransform>() : null,
            EnemyPlayerFieldPanel != null ? EnemyPlayerFieldPanel.GetComponent<RectTransform>() : null);
        // 180° 後に相手リソースのレスト向きを合わせる
        cardGameRule.RefreshResourceBoardFlipState();
        enemyCardGameRule.RefreshResourceBoardFlipState();
        // レイアウト確定後にもう一度（eulerAngles が確定してから）
        Canvas.ForceUpdateCanvases();
        enemyCardGameRule.RefreshResourceBoardFlipState();

        cardGameRule.BindDiscardZoneToggleClick(() =>
        {
            cardGameRule.SetDiscardZoneViewMode(DiscardZoneViewMode.Trash);
            OpenDiscardZoneInspectionPanel(cardGameRule);
        });
        cardGameRule.BindDiscardZoneCountClick(() =>
        {
            cardGameRule.SetDiscardZoneViewMode(DiscardZoneViewMode.Trash);
            OpenDiscardZoneInspectionPanel(cardGameRule);
        });
        cardGameRule.BindExileZoneCountClick(() =>
        {
            cardGameRule.SetDiscardZoneViewMode(DiscardZoneViewMode.Exile);
            OpenDiscardZoneInspectionPanel(cardGameRule);
        });
        enemyCardGameRule.BindDiscardZoneToggleClick(() =>
        {
            enemyCardGameRule.SetDiscardZoneViewMode(DiscardZoneViewMode.Trash);
            OpenDiscardZoneInspectionPanel(enemyCardGameRule);
        });
        enemyCardGameRule.BindDiscardZoneCountClick(() =>
        {
            enemyCardGameRule.SetDiscardZoneViewMode(DiscardZoneViewMode.Trash);
            OpenDiscardZoneInspectionPanel(enemyCardGameRule);
        });
        enemyCardGameRule.BindExileZoneCountClick(() =>
        {
            enemyCardGameRule.SetDiscardZoneViewMode(DiscardZoneViewMode.Exile);
            OpenDiscardZoneInspectionPanel(enemyCardGameRule);
        });
        RegisterOnlineZoneSyncObservers();
        RegisterTrashFieldPassiveWatchers();

        if (!IsTestPlayBattle())
        {
            BindEnemyAiPlayerTrashObservation();
        }

        DeveloperModeAccess.ApplyStartingLevelOverride(gundamRule);
        gundamRule.InitializeGame(
            cardGameRule.GetRemainingCount(),
            enemyCardGameRule.GetRemainingCount(),
            ToRuleSide(firstPlayerThisGame));
        DeveloperModeAccess.ForceBothSidesStartingLevel(gundamRule);

        WithEffectDrawTurnFlagSuppressed(() =>
        {
        for (int i = 0; i < openingHandSize; i++)
        {
            CardAddtoHand(cardGameRule, PlayerType.Player);
        }
        });
        if (ShouldSkipEnemyOpeningHandOnline())
        {
            Debug.Log("[OnlineBattle] Skipped local opponent opening hand. Opponent hand is on their device.");
        }
        else
        {
            WithEffectDrawTurnFlagSuppressed(() =>
        {
            for (int i = 0; i < openingHandSize; i++)
            {
                CardAddtoHand(enemyCardGameRule, PlayerType.Enemy);
            }
            });
        }
        currentPlayerType = firstPlayerThisGame;
        int enemyHandCountForSync = ShouldSkipEnemyOpeningHandOnline() ? enemyHandCards.Count : openingHandSize;
        gundamRule.SyncOpeningHandState(
            openingHandSize,
            cardGameRule.GetRemainingCount(),
            enemyHandCountForSync,
            enemyCardGameRule.GetRemainingCount());
        cardGameRule.RefreshHandCountDisplay();
        enemyCardGameRule.RefreshHandCountDisplay();
        Debug.Log($"[ドロー] 初期手札: プレイヤー{openingHandSize}枚、エネミー{enemyHandCountForSync}枚を引きました。");
        if (IsOnlineBattle())
        {
            NotifyLocalPlayerHandDeckSnapshot();
        }

        int exBasePoints = exBaseData != null ? exBaseData.startingPoints : 3;

        // マリガン：プレイヤーは Yes/No、エネミーは 1/2（オンラインは P2P 同期）
        Canvas canvas = ResolveBattleCanvas();
        if (canvas != null)
        {
            if (IsOnlineBattle())
            {
                yield return RunOnlineMulliganAndBootstrapCoroutine(canvas, openingHandSize, exBasePoints);
            }
            else if (IsTestPlayBattle())
            {
                yield return RunTestPlayDualMulliganCoroutine(canvas, openingHandSize, exBasePoints);
            }
            else
            {
                isMulliganPromptOpen = true;
                bool playerPerformedMulligan = false;
                yield return RunPlayerMulliganDecisionCoroutine(
                    canvas,
                    openingHandSize,
                    value => playerPerformedMulligan = value);
                isMulliganPromptOpen = false;

                if (playerPerformedMulligan)
                {
                    Debug.Log("[マリガン] プレイヤー：マリガン終了。");
                }
                else
                {
                    Debug.Log("[マリガン] プレイヤー：見送り。");
                }

                if (Random.value < 0.5f)
                {
                    PerformMulligan(enemyCardGameRule, enemyHandCards, openingHandSize, PlayerType.Enemy);
                    Debug.Log("[マリガン] エネミー：実行（確率 1/2）。");
                }
                else
                {
                    Debug.Log("[マリガン] エネミー：見送り（確率 1/2）。");
                }

                int exBasePointsLocal = exBasePoints;
                cardGameRule.SetupShieldFromDeckAfterMulligan(CardImagePrefab, OnCardClicked, OpeningShieldCardCount, exBasePointsLocal);
                enemyCardGameRule.SetupShieldFromDeckAfterMulligan(CardImagePrefab, OnCardClicked, OpeningShieldCardCount, exBasePointsLocal);
            }
        }
        else
        {
            Debug.LogWarning("[マリガン] Canvas が見つからないため、マリガンをスキップしました。");
        }

        RefreshAllHandsConditionalOnHandAuto();

        gundamRule.SyncOpeningHandState(
            openingHandSize,
            cardGameRule.GetRemainingCount(),
            enemyHandCountForSync,
            enemyCardGameRule.GetRemainingCount());

        gundamRule.ApplyExBaseAndShieldAfterMulligan(
            Gundam2024RuleScript.PlayerSide.Player,
            exBasePoints,
            cardGameRule.GetShieldCardIds().Count,
            cardGameRule.GetRemainingCount());
        gundamRule.ApplyExBaseAndShieldAfterMulligan(
            Gundam2024RuleScript.PlayerSide.Enemy,
            exBasePoints,
            enemyCardGameRule.GetShieldCardIds().Count,
            enemyCardGameRule.GetRemainingCount());

        Gundam2024RuleScript.PlayerSide secondPlayerSide = firstPlayerThisGame == PlayerType.Player
            ? Gundam2024RuleScript.PlayerSide.Enemy
            : Gundam2024RuleScript.PlayerSide.Player;
        gundamRule.AddExResource(secondPlayerSide, 1);

        DeveloperModeAccess.ForceBothSidesStartingLevel(gundamRule);
        SyncAllResourceViewsFromRule();

        if (IsTestPlayBattle())
        {
            ConfigureTestPlaySandboxToolbar();
            ApplyTestPlayBoardPerspective(currentPlayerType);
        }

        if (DeveloperModeAccess.IsAuthorized)
        {
            ConfigureDeveloperUnlimitedDraw();
        }

        ChangePhase(BattlePhase.StartTurn);

        ConfigureEndTurnButtonInHandPanel();
        if (IsTestPlayBattle())
        {
            ConfigureEndTurnButtonForActiveSide(currentPlayerType);
        }

        ConfigureBattleMenuButtonInHandPanel();
        if (EndTurnButton != null)
        {
            EndTurnButton.onClick.RemoveAllListeners();
            EndTurnButton.onClick.AddListener(OnEndTurnButtonClicked);
        }
        UpdateEndTurnButtonVisibility();

        ShowTurnOrderAlert(firstPlayerThisGame);
    }

    /// <summary>
    /// 初期手札とオープニング・シールドは山札から引くため、総枚数が不足するとシールドが規定枚数に届かない。
    /// 最低必要枚数まで、既存デッキ内のカードIDを複製して埋める（相手デッキからIDを借りることもある）。
    /// </summary>
    private static Dictionary<int, int> EnsureDeckHasMinimumCardsForOpening(
        Dictionary<int, int> deck,
        Dictionary<int, int> fallbackForPadId,
        int minimumTotalCards,
        string deckLabelForLog)
    {
        var result = new Dictionary<int, int>();
        if (deck != null)
        {
            foreach (KeyValuePair<int, int> kv in deck)
            {
                if (kv.Value > 0)
                {
                    result[kv.Key] = kv.Value;
                }
            }
        }

        int total = 0;
        foreach (KeyValuePair<int, int> kv in result)
        {
            total += kv.Value;
        }

        int? padId = FirstPositiveCountCardId(result) ?? FirstPositiveCountCardId(fallbackForPadId);
        if (!padId.HasValue)
        {
            Debug.LogWarning($"[Deck:{deckLabelForLog}] パッド用のカードIDが取得できません（デッキが空の可能性）。");
            return result;
        }

        int id = padId.Value;
        int added = 0;
        while (total < minimumTotalCards)
        {
            if (!result.ContainsKey(id))
            {
                result[id] = 0;
            }

            result[id]++;
            total++;
            added++;
        }

        if (added > 0)
        {
            Debug.Log($"[Deck:{deckLabelForLog}] オープニング要件のため山札を {added} 枚パッドしました（合計 {total} 枚、最低 {minimumTotalCards} 枚）。");
        }

        return result;
    }

    private static int? FirstPositiveCountCardId(Dictionary<int, int> deck)
    {
        if (deck == null)
        {
            return null;
        }

        foreach (KeyValuePair<int, int> kv in deck)
        {
            if (kv.Value > 0)
            {
                return kv.Key;
            }
        }

        return null;
    }

    /// <summary>先攻アラート・マリガンで共通利用する Canvas を取得する。</summary>
    private Canvas ResolveBattleCanvas()
    {
        if (turnOrderAlertCanvas != null)
        {
            return turnOrderAlertCanvas;
        }
        Canvas canvas = GetComponentInParent<Canvas>()?.rootCanvas;
        if (canvas == null && Filtercanvas != null)
        {
            canvas = Filtercanvas;
        }
        if (canvas == null)
        {
            canvas = Object.FindObjectOfType<Canvas>();
        }
        return canvas;
    }

    /// <summary>BattleBoardCanvas / BattleBoardRoot を解決する（スクロール化後も可）。</summary>
    private RectTransform ResolveBattleBoardRoot()
    {
        Transform start = PlayerFieldPanel != null
            ? PlayerFieldPanel.transform
            : (EnemyPlayerFieldPanel != null ? EnemyPlayerFieldPanel.transform : null);
        if (start == null)
        {
            return null;
        }

        Transform p = start;
        while (p != null)
        {
            string n = p.name;
            if (n == "BattleBoardCanvas"
                || n == "BattleBoardRoot"
                || n == "BattleBiardCanvas")
            {
                return p as RectTransform;
            }

            p = p.parent;
        }

        return start.parent as RectTransform;
    }

    /// <summary>手札のカードを山札に戻しシャッフルして、指定枚数ドローし直す。</summary>
    private void PerformMulligan(CardGameRule rule, List<CardData> handList, int drawCount, PlayerType playerType)
    {
        List<int> ids = CollectHandCardIdsFromHandContent(rule);
        ClearHandVisuals(rule, handList);
        rule.ReturnCardIdsToDeckAndShuffle(ids);
        WithEffectDrawTurnFlagSuppressed(() =>
        {
        for (int i = 0; i < drawCount; i++)
        {
            CardAddtoHand(rule, playerType);
        }
        });

        RefreshAllHandsConditionalOnHandAuto();
        rule.RefreshHandCountDisplay();
        if (playerType == PlayerType.Player)
        {
            NotifyLocalPlayerHandDeckSnapshot();
        }
    }

    /// <summary>
    /// 通常は1回だけ、開発者の無制限設定中は Yes のたびに引き直して再表示し、No で終了する。
    /// </summary>
    private IEnumerator RunPlayerMulliganDecisionCoroutine(
        Canvas canvas,
        int openingHandSize,
        System.Action<bool> onComplete)
    {
        bool performedAny = false;
        bool keepPrompting;
        do
        {
            bool? choice = null;
            yield return MulliganPromptCoroutine(
                canvas,
                GameLocale.T(
                    "手札を山札に戻して5枚引き直しますか？（マリガン）",
                    "Do you want to shuffle your hand and draw 5 cards again? (Mulligan)"),
                value => choice = value);

            if (choice != true)
            {
                break;
            }

            PerformMulligan(cardGameRule, playerHandCards, openingHandSize, PlayerType.Player);
            performedAny = true;
            Debug.Log("[マリガン] プレイヤー：実行（手札を山札に戻しシャッフル後、5枚ドロー）。");
            keepPrompting = DeveloperModeAccess.ShouldAllowUnlimitedMulligan;
        }
        while (keepPrompting);

        onComplete?.Invoke(performedAny);
    }

    private static List<int> CollectHandCardIdsFromHandContent(CardGameRule rule)
    {
        var ids = new List<int>();
        RectTransform content = rule.HandScrollContent;
        if (content == null)
        {
            return ids;
        }
        for (int i = 0; i < content.childCount; i++)
        {
            CardController cc = content.GetChild(i).GetComponent<CardController>();
            if (cc != null && cc.Data != null)
            {
                ids.Add(cc.Data.id);
            }
        }
        return ids;
    }

    private void ClearHandVisuals(CardGameRule rule, List<CardData> handList)
    {
        RectTransform content = rule.HandScrollContent;
        if (content == null)
        {
            return;
        }
        for (int i = content.childCount - 1; i >= 0; i--)
        {
            Destroy(content.GetChild(i).gameObject);
        }
        handList.Clear();
    }

    /// <summary>マリガン Yes/No を表示し、選択が入るまで待つ。</summary>
    private IEnumerator MulliganPromptCoroutine(Canvas canvas, string message, System.Action<bool> onChosen)
    {
        GameObject root = new GameObject("MulliganPrompt", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        root.transform.SetParent(canvas.transform, false);
        root.transform.SetAsLastSibling();
        RectTransform rootRect = root.GetComponent<RectTransform>();
        rootRect.SetFullSize();
        Image dim = root.GetComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.55f);
        dim.raycastTarget = true;

        GameObject panel = new GameObject("MulliganPanel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(root.transform, false);
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(520f, 220f);
        panelRect.anchoredPosition = Vector2.zero;
        panel.GetComponent<Image>().color = new Color32(240, 240, 240, 255);

        GameObject titleObj = new GameObject("Title", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        titleObj.transform.SetParent(panel.transform, false);
        TextMeshProUGUI titleTmp = titleObj.GetComponent<TextMeshProUGUI>();
        titleTmp.SetLocalizedText(message);
        titleTmp.fontSize = 22;
        titleTmp.alignment = TextAlignmentOptions.Center;
        titleTmp.color = Color.black;
        titleTmp.enableWordWrapping = true;
        RectTransform titleRt = titleObj.GetComponent<RectTransform>();
        titleRt.anchorMin = new Vector2(0f, 0.55f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.offsetMin = new Vector2(16f, 0f);
        titleRt.offsetMax = new Vector2(-16f, -12f);

        Button yesButton = panel.CreateChildButton(GameLocale.T("はい", "Yes"));
        RectTransform yesRt = yesButton.GetComponent<RectTransform>();
        yesRt.anchorMin = new Vector2(0.15f, 0.12f);
        yesRt.anchorMax = new Vector2(0.45f, 0.42f);
        yesRt.offsetMin = Vector2.zero;
        yesRt.offsetMax = Vector2.zero;

        Button noButton = panel.CreateChildButton(GameLocale.T("いいえ", "No"));
        RectTransform noRt = noButton.GetComponent<RectTransform>();
        noRt.anchorMin = new Vector2(0.55f, 0.12f);
        noRt.anchorMax = new Vector2(0.85f, 0.42f);
        noRt.offsetMin = Vector2.zero;
        noRt.offsetMax = Vector2.zero;

        bool finished = false;
        yesButton.onClick.AddListener(() =>
        {
            finished = true;
            onChosen?.Invoke(true);
        });
        noButton.onClick.AddListener(() =>
        {
            finished = true;
            onChosen?.Invoke(false);
        });

        yield return new WaitUntil(() => finished);
        Destroy(root);
    }

    /// <summary>
    /// ゲーム開始時の先攻／後攻を画面中央に短時間表示する（TMPro使用）。
    /// </summary>
    private void ShowTurnOrderAlert(PlayerType firstPlayer)
    {
        Canvas canvas = ResolveBattleCanvas();
        if (canvas == null)
        {
            Debug.LogWarning("先攻アラート: Canvas が見つかりません。Inspector で Turn Order Alert Canvas を指定してください。");
            return;
        }

        string message = firstPlayer == PlayerType.Player
            ? "your turn first"
            : "opponent turn first";
        StartCoroutine(TurnOrderAlertCoroutine(canvas, message, turnOrderAlertDurationSeconds));
    }

    private IEnumerator TurnOrderAlertCoroutine(Canvas canvas, string message, float duration)
    {
        GameObject root = new GameObject("TurnOrderAlert", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        root.transform.SetParent(canvas.transform, false);
        root.transform.SetAsLastSibling();
        RectTransform rootRect = root.GetComponent<RectTransform>();
        rootRect.SetFullSize();
        Image dim = root.GetComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.5f);
        dim.raycastTarget = false;

        GameObject textObj = new GameObject("TurnOrderAlertText", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        textObj.transform.SetParent(root.transform, false);
        TextMeshProUGUI tmp = textObj.GetComponent<TextMeshProUGUI>();
        tmp.text = message;
        tmp.fontSize = 38;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;
        textObj.GetComponent<RectTransform>().SetFullSize();

        yield return new WaitForSeconds(duration);
        if (root != null)
        {
            Object.Destroy(root);
        }
    }

    private void OnCardClicked(CardController cardController)
    {
        if (isMatchFinished || isShieldBreakFlowOpen || shieldBreakQueueRunning)
        {
            return;
        }

        if (!IsLocalOnlineTurn())
        {
            Debug.Log("[OnlineBattle] Wait for your turn.");
            return;
        }

        if (cardController == null || cardController.Data == null)
        {
            return;
        }

        if (TryHandlePendingUnitAttackTarget(cardController))
        {
            return;
        }

        PlayerType ownerType = ResolveCardOwner(cardController.transform);
        CardGameRule ownerRule = ownerType == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        Gundam2024RuleScript.PlayerSide ownerSide = ToRuleSide(ownerType);
        bool isInHand = ownerRule.HandScrollContent != null
            && cardController.transform.IsChildOf(ownerRule.HandScrollContent);
        if (isInHand)
        {
            RefreshAllHandsConditionalOnHandAuto();
        }
        bool isInBaseSlot = IsCardInBaseSlot(cardController);
        bool isInShield = ownerRule.ShieldCardsContent != null
            && cardController.transform.IsChildOf(ownerRule.ShieldCardsContent);
        // 手札が PlayerDeployPanel 配下にある UI でも、手札カードを場扱いにしない。
        bool isOnField = !isInHand
            && !isInShield
            && (cardController.transform.IsChildOf(ownerRule.PlayerDeployPanel) || isInBaseSlot);

        bool isOnAnyDeployField = !isInHand
            && (cardController.transform.IsChildOf(cardGameRule.PlayerDeployPanel)
                || cardController.transform.IsChildOf(enemyCardGameRule.PlayerDeployPanel)
                || isInBaseSlot);

        if (isInShield && cardController.IsShieldFaceHidden)
        {
            if (!IsTestPlayBattle())
        {
            Debug.Log("シールドは裏向きです。破壊されると中身が表示されます。");
            return;
            }

            // TestPlay: 内容を見せて操作メニューへ
            cardController.RevealShieldFace();
        }

        // クリック時にフィルターパネルを表示する処理
        FilterSetParentanvas = GetComponentInParent<Canvas>().rootCanvas;
        RectTransform boardRoot = ResolveBattleBoardRoot();
        Transform filterParent = boardRoot != null
            ? boardRoot
            : FilterSetParentanvas.transform;

        GameObject FilterPanel = Instantiate(FilterPanelPrefab, filterParent);
        ApplyCardFilterPanelSize(
            FilterPanel,
            boardRoot != null ? boardRoot : FilterSetParentanvas.GetComponent<RectTransform>());
        GameObject filterContent = CreateCardFilterScrollContent(FilterPanel);

        // GameObject imageOnlyObj = new GameObject("CopyImage", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        // imageOnlyObj.transform.SetParent(FilterPanel.transform, false);

        // UnityEngine.UI.Image sourceImg = cardController.GetComponent<UnityEngine.UI.Image>();
        // UnityEngine.UI.Image targetImg = imageOnlyObj.GetComponent<UnityEngine.UI.Image>();
        
        
        // targetImg.sprite = sourceImg.sprite; 
        GameObject copy = filterContent.CreateChildImageFrom(cardController.gameObject);
        RectTransform copyRt = copy.GetComponent<RectTransform>();
        if (copyRt != null)
        {
            copyRt.sizeDelta = new Vector2(120f, 168f);
        }

        LayoutElement copyLayout = copy.GetComponent<LayoutElement>();
        if (copyLayout == null)
        {
            copyLayout = copy.AddComponent<LayoutElement>();
        }

        copyLayout.preferredWidth = 120f;
        copyLayout.preferredHeight = 168f;
        copyLayout.minHeight = 120f;
        FilterPanel.SetActive(true);

        if (isInHand && cardController.Data != null)
        {
            TextMeshProUGUI handStatText = filterContent.CreateChildTextCustom(
                "HandStatText",
                UIAnchor.TopCenter,
                320,
                44);
            handStatText.text =
                $"Lv:{cardController.CurrentLevel}  COST:{cardController.CurrentCost}";
            handStatText.fontSize = 28;
            handStatText.color = Color.black;
            RectTransform handStatRt = handStatText.GetComponent<RectTransform>();
            handStatRt.anchoredPosition = new Vector2(0f, -30f);
            handStatText.transform.SetAsLastSibling();
        }

        if (isOnAnyDeployField && cardController.Data != null)
        {
            TextMeshProUGUI battleStatText = filterContent.CreateChildTextCustom("BattleStatText", UIAnchor.TopCenter, 320, 44);
            battleStatText.text = $"AP:{cardController.CurrentPower}  HP:{cardController.CurrentHp}";
            battleStatText.fontSize = 28;
            battleStatText.color = Color.black;
            RectTransform statRt = battleStatText.GetComponent<RectTransform>();
            statRt.anchoredPosition = new Vector2(0f, -30f);
            battleStatText.transform.SetAsLastSibling();

            if (cardController.Data.IsUnitLike() && cardController.MountedPilot != null)
            {
                GameObject pilotCopy = filterContent.CreateChildImageFrom(cardController.MountedPilot.gameObject);
                RectTransform pilotCopyRt = pilotCopy.GetComponent<RectTransform>();
                if (pilotCopyRt != null)
                {
                    pilotCopyRt.anchoredPosition = new Vector2(0f, -120f);
                    pilotCopyRt.localScale = Vector3.one * 0.95f;
                }
                pilotCopy.transform.SetAsLastSibling();
            }
        }

        // close は 480×800 枠の下端に固定（スクロール外）
        var closeButton = FilterPanel.CreateChildButton("close");
        RectTransform closeBtnRect = closeButton.GetComponent<RectTransform>();
        PinFilterCloseButton(closeBtnRect);
        closeButton.onClick.AddListener(() => Destroy(FilterPanel));
    
        // 場のカードはトラッシュ送り操作を可能にする。
        if (isOnField)
        {
            bool canShowUnitAttackMenu = currentPhase == BattlePhase.MainPhase
                && IsActingSideForUi(ownerType)
                && cardController.Data.IsUnitLike()
                && cardController.Data.id != 1000703
                && CanUnitDeclareAttackNow(cardController);

            if (canShowUnitAttackMenu)
            {
                Gundam2024RuleScript.PlayerState opponentState = ownerType == PlayerType.Player
                    ? gundamRule.Enemy
                    : gundamRule.Player;
                bool showShieldAttack = gundamRule.CanShowUnitShieldAttackOption(
                    opponentState,
                    cardController.CurrentPower);
                bool showDirectAttack = !gundamRule.HasShieldZoneProtection(
                    ownerType == PlayerType.Player
                        ? Gundam2024RuleScript.PlayerSide.Enemy
                        : Gundam2024RuleScript.PlayerSide.Player);
                // GD04-107：相手がアタックするときはユニット攻撃だけ。シールド／直接攻撃は出さない。
                bool destinedLocksAttack = HasLivingDestinedBattleTargetAgainst(ownerType);
                bool forcedUnitAttack = destinedLocksAttack
                    || HasForcedEnemyAttackTarget(ownerType, cardController);
                bool allowShieldOrDirectAttack = !destinedLocksAttack
                    && !forcedUnitAttack
                    && !cardController.CannotDirectAttackPlayerOrShield()
                    && (showShieldAttack || showDirectAttack);

                if (allowShieldOrDirectAttack)
                {
                    string shieldLabel = showDirectAttack
                        ? "Direct Attack"
                        : opponentState.exBase > 0 || HasActiveDeployedBaseForRuleSide(
                            ownerType == PlayerType.Player
                                ? Gundam2024RuleScript.PlayerSide.Enemy
                                : Gundam2024RuleScript.PlayerSide.Player)
                            ? $"Attack Shield (deal {cardController.CurrentPower} to Base/EX)"
                            : "Attack Shield (break 1)";

                    var shieldAttackBtn = filterContent.CreateChildButton(shieldLabel);
                    RectTransform shieldRect = shieldAttackBtn.GetComponent<RectTransform>();
                    shieldRect.sizeDelta = new Vector2(320, 50);
                    shieldRect.anchoredPosition = new Vector2(0, -10);
                    shieldAttackBtn.onClick.AddListener(() =>
                    {
                        TryUnitShieldAttackFromUnit(cardController);
                        Destroy(FilterPanel);
                    });
                }

                var unitAttackBtn = filterContent.CreateChildButton(
                    destinedLocksAttack
                        ? "Attack Unit"
                        : HasForcedEnemyAttackTarget(ownerType, cardController)
                        ? "Attack Unit (forced target)"
                        : cardController.HasAttackActiveEnemyAbility()
                        ? "Attack Unit (tap enemy unit)"
                        : "Attack Unit (tap enemy REST unit)");
                RectTransform unitAtkRect = unitAttackBtn.GetComponent<RectTransform>();
                unitAtkRect.sizeDelta = new Vector2(320, 50);
                unitAtkRect.anchoredPosition = new Vector2(0, -70);
                unitAttackBtn.onClick.AddListener(() =>
                {
                    pendingUnitAttackAttacker = cardController;
                    pendingOnAttackEffectResolvedAttacker = null;
                    ClearOnAttackPreCombatCompletedForNewAttack();
                    OpenEnemyUnitAttackTargetSelectionUI(cardController, ownerType);
                    Destroy(FilterPanel);
                });

                PinFilterCloseButton(closeBtnRect);
            }

            float fieldActionY = canShowUnitAttackMenu ? -130f : -70f;
            if (TryAddOnRestSelfActivateButton(filterContent, cardController, ownerType, fieldActionY))
            {
                fieldActionY -= 60f;
            }

            if (TryAddOnMainEffectApplyButton(filterContent, cardController, ownerType, fieldActionY))
            {
                fieldActionY -= 60f;
            }

            // TestPlay: ユニットは AP永続 / HP / APターン、ベースは HP のみ
            if (IsTestPlayBattle())
            {
                fieldActionY = EmbedTestPlayFieldStatCounters(
                    filterContent,
                    cardController,
                    isInBaseSlot,
                    fieldActionY);
            }

            var trashButton = filterContent.CreateChildButton(
                cardController.Data != null && cardController.Data.IsUnitToken()
                    ? GameLocale.T("消滅させる", "Vanish")
                    : GameLocale.T("トラッシュへ送る", "Send to trash"));
            RectTransform trashBtnRect = trashButton.GetComponent<RectTransform>();
            trashBtnRect.sizeDelta = new Vector2(180, 50);
            trashBtnRect.anchoredPosition = new Vector2(0, fieldActionY);

            // 通常対戦では手動トラッシュ不可（TestPlay のみ操作可）
            bool allowManualTrash = IsTestPlayBattle();
            trashButton.interactable = allowManualTrash;
            if (!allowManualTrash)
            {
                ColorBlock colors = trashButton.colors;
                colors.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.7f);
                trashButton.colors = colors;
                Image trashImage = trashButton.GetComponent<Image>();
                if (trashImage != null)
                {
                    trashImage.color = new Color(0.45f, 0.45f, 0.45f, 0.85f);
                }

                TextMeshProUGUI trashLabel = trashButton.GetComponentInChildren<TextMeshProUGUI>();
                if (trashLabel != null)
                {
                    trashLabel.color = new Color(0.75f, 0.75f, 0.75f, 0.9f);
                }
            }
            else
            {
            trashButton.onClick.AddListener(() =>
            {
                SendCardToTrash(cardController, ownerType);
                Destroy(FilterPanel);
            });
            }

            fieldActionY -= 60f;
            if (IsTestPlayBattle())
            {
                var exileButton = filterContent.CreateChildButton(
                    GameLocale.T("除外する", "Exile"));
                RectTransform exileBtnRect = exileButton.GetComponent<RectTransform>();
                exileBtnRect.sizeDelta = new Vector2(180, 50);
                exileBtnRect.anchoredPosition = new Vector2(0, fieldActionY);
                exileButton.onClick.AddListener(() =>
                {
                    TestPlayExileCardInstance(cardController, ownerType);
                    Destroy(FilterPanel);
                });
                fieldActionY -= 60f;
            }

            if (IsTestPlayBattle())
            {
                fieldActionY = EmbedTestPlayFieldUnitExtraActions(
                    filterContent,
                    cardController,
                    ownerType,
                    fieldActionY);
            }
            else if (cardController.Data != null
                && cardController.Data.type == Type.Base
                && currentPhase == BattlePhase.MainPhase
                && IsActingSideForUi(ownerType))
            {
                float baseActionY = -10f;
                if (TryAddOnMainEffectApplyButton(filterContent, cardController, ownerType, baseActionY))
                {
                    baseActionY -= 60f;
                    PinFilterCloseButton(closeBtnRect);
            return;
                }
            }

            PinFilterCloseButton(closeBtnRect);
            return;
        }

        // シールドエリア：TestPlay は操作メニュー、通常は OnRest の能動起動を許可
        if (isInShield)
        {
            if (IsTestPlayBattle())
            {
                TryEmbedTestPlayShieldMenu(
                    filterContent,
                    cardController,
                    ownerType,
                    ownerRule,
                    closeBtnRect);
                return;
            }

            if (TryAddOnRestSelfActivateButton(filterContent, cardController, ownerType, -10f))
            {
                PinFilterCloseButton(closeBtnRect);
            }
            return;
        }

        // 手札以外(不明な位置)は処理しない。
        if (!isInHand)
        {
            Debug.Log("このカードは操作対象外のエリアにあります。");
            Destroy(FilterPanel);
            return;
        }

        // 相手ターン中に相手手札を操作させない（TestPlay は両サイド操作可）。
        if (!IsActingSideForUi(ownerType))
        {
            Debug.Log("現在のターンプレイヤーの手札ではありません。");
            Destroy(FilterPanel);
            return;
        }

        if (CanDeployShieldFromHand(cardController))
        {
            float shieldActionY = -10f;
            if (TryAddOnMainEffectApplyButton(filterContent, cardController, ownerType, shieldActionY))
            {
                shieldActionY -= 60f;
                PinFilterCloseButton(closeBtnRect);
            }

            var deployShieldBtn = filterContent.CreateChildButton("Deploy Shield");
            RectTransform shieldBtnRect = deployShieldBtn.GetComponent<RectTransform>();
            shieldBtnRect.sizeDelta = new Vector2(240, 50);
            shieldBtnRect.anchoredPosition = new Vector2(0, shieldActionY);
            deployShieldBtn.onClick.AddListener(() =>
            {
                DeployShieldCardFromHand(cardController, ownerType, ownerRule);
                Destroy(FilterPanel);
            });
            return;
        }

        int cost = cardController.CurrentCost;
        Gundam2024RuleScript.PlayerState ownerState = ownerSide == Gundam2024RuleScript.PlayerSide.Player
            ? gundamRule.Player
            : gundamRule.Enemy;
        int currentLevel = ownerState.TotalLevel;

        float handActionY = -10f;
        bool hasOnMainActivateButton = TryAddOnMainEffectApplyButton(
            filterContent,
            cardController,
            ownerType,
            handActionY);
        if (hasOnMainActivateButton)
        {
            handActionY -= 60f;
            PinFilterCloseButton(closeBtnRect);
        }

        if (DeveloperModeAccess.IsAuthorized
            && !IsTestPlayBattle()
            && isInHand
            && ownerType == PlayerType.Player)
        {
            Button developerDiscardButton = filterContent.CreateChildButton(
                GameLocale.T("手札から捨てる（開発者）", "Discard from hand (Developer)"));
            RectTransform discardRect = developerDiscardButton.GetComponent<RectTransform>();
            discardRect.sizeDelta = new Vector2(320f, 50f);
            discardRect.anchoredPosition = new Vector2(0f, handActionY);
            developerDiscardButton.onClick.AddListener(() =>
            {
                DiscardHandCardInstance(cardController, ownerType);
                Destroy(FilterPanel);
                SyncAllResourceViewsFromRule();
                Debug.Log("[DeveloperMode] Discarded 1 card from hand.");
            });
            handActionY -= 60f;
            PinFilterCloseButton(closeBtnRect);
        }

        if (IsTestPlayBattle())
        {
            if (TryOpenHandDeployAlternateCostFlow(
                    FilterPanel,
                    filterContent,
                    cardController,
                    ownerType,
                    ownerRule,
                    ownerSide,
                    closeBtnRect,
                    handActionY,
                    currentLevel,
                    allowNormalDeploy: false))
            {
                handActionY -= 56f * 6f;
            }

            TryEmbedTestPlayFreeHandDeployUi(
                filterContent,
                cardController,
                ownerType,
                ownerRule,
                ownerSide,
                closeBtnRect,
                handActionY);
            return;
        }

        // コマンド／コマンドパイロットはレベル不足でもユニット配備 UI へ落とさない
        if (cardController.Data.IsCommand() && !cardController.Data.IsPilot())
        {
            if (!hasOnMainActivateButton)
            {
                if (!HasEffectTiming(cardController.Data, EffectTiming.OnMain))
                {
                    Debug.Log("このコマンドはメインフェイズでは発動できません（アクション等で使用）。");
                }
                else
                {
                    Debug.Log("OnMain: 現在は発動できません（ターン/フェイズ/リソース/条件/使用回数）。");
                }
            }

            return;
        }

        if (cardController.Data.IsCommand()
            && cardController.Data.IsPilot()
            && !hasOnMainActivateButton
            && HasEffectTiming(cardController.Data, EffectTiming.OnMain))
        {
            Debug.Log("OnMain: 現在は発動できません（ターン/フェイズ/リソース/条件/使用回数）。");
        }

        if (currentLevel < cardController.CurrentLevel)
        {
            bool allowNormalDeploy = false;
            if (TryOpenHandDeployAlternateCostFlow(
                    FilterPanel,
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
                return;
            }

            Debug.Log("レベルが足りません。");
            Destroy(FilterPanel);
            return;
        }

        if (TryOpenHandDeployAlternateCostFlow(
                FilterPanel,
                filterContent,
                cardController,
                ownerType,
                ownerRule,
                ownerSide,
                closeBtnRect,
                handActionY,
                currentLevel,
                allowNormalDeploy: true))
        {
            return;
        }

        if (cardController.Data.IsPilot())
        {
            // CommandPilot: OnMain（コマンド）と搭乗（パイロット）を両立させる。
            // ShowPilotMountTargetButtons は他ボタンを無効化するため、兼用時は「搭乗する」経由で開く。
            bool isCommandPilot = cardController.Data.IsCommand();
            List<CardController> mountTargets = GetMountableUnits(ownerType);

            if (mountTargets.Count == 0)
            {
                if (!isCommandPilot)
            {
                Debug.Log("パイロットを乗せるユニットがバトルゾーンにいません。");
                }

                // 兼用カードは OnMain のみ残して終了（ユニット配備へ落とさない）
                return;
            }

            int mountCost = CardPairFromHandCost.GetPlayCost(cardController, mountTargets);
            if (!gundamRule.CanPlayCardWithAnyEx(ownerSide, cardController.CurrentLevel, mountCost))
            {
                if (!isCommandPilot)
                {
                    Debug.Log("リソース不足のためパイロットを配備できません。");
                }

                    return;
                }

            if (isCommandPilot)
            {
                Button mountBtn = filterContent.CreateChildButton(
                    GameLocale.T("搭乗する（パイロット）", "Mount (Pilot)"));
                RectTransform mountRt = mountBtn.GetComponent<RectTransform>();
                mountRt.sizeDelta = new Vector2(280f, 50f);
                mountRt.anchoredPosition = new Vector2(0f, handActionY);
                PinFilterCloseButton(closeBtnRect);

                mountBtn.onClick.AddListener(() =>
                {
                    BeginPilotMountPaymentOrTargets(
                        filterContent,
                        cardController,
                        ownerType,
                        ownerSide,
                        mountCost);
                });
                return;
            }

            BeginPilotMountPaymentOrTargets(
                filterContent,
                cardController,
                ownerType,
                ownerSide,
                mountCost);
            return;
        }

        if (!gundamRule.CanPlayCardWithAnyEx(ownerSide, cardController.CurrentLevel, cost))
            {
                Debug.Log("リソースポイントが足りません。EXリソースを含めても不足しています。");
            Destroy(FilterPanel);
                return;
            }

        // 配備前に通常／EXリソースを選択して支払う
        PinFilterCloseButton(closeBtnRect);
        EmbedResourcePaymentUI(
            filterContent,
            ownerType,
            cost,
            cardController.CurrentLevel,
            handActionY,
            exToUse =>
            {
                if (cardController.Data.type == Type.Base)
                {
                    if (!TryPayHandDeployCost(ownerSide, cardController, exToUse))
                {
                        Debug.Log("リソースポイントが足りません！");
                        return;
                }

                    BeginDeployBaseFromHand(cardController, ownerType, ownerRule);
                SyncResourceViewsFromRule(ownerSide);
                Destroy(FilterPanel);
                    return;
                }

                if (!cardController.Data.IsUnitLike())
                {
                    Debug.LogWarning(
                        $"[HandDeploy] フィールド配備対象外のカードです: "
                        + $"{cardController.Data.cardName} type:{cardController.Data.type}");
            return;
        }

                // 満杯時は支払前に置換／Cancel（Cancel ならコスト未消費）
                DeployToBattleZoneWithCapGate(
                    ownerType,
                    cardController,
                    () =>
                    {
                        if (!TryPayHandDeployCost(ownerSide, cardController, exToUse))
                {
                    Debug.Log("リソースポイントが足りません！");
                    return;
                }

                        SendCardToField(cardController, ownerType, ownerRule);
                SyncResourceViewsFromRule(ownerSide);
                Destroy(FilterPanel);
                    },
                    () => Destroy(FilterPanel));
            },
            () => Destroy(FilterPanel));
            return;
        }

    private const float CardFilterContentWidth = 480f;
    private const float CardFilterContentHeight = 800f;

    /// <summary>カード操作フィルターを 480×800 で盤面中央に置く。画面より大きい場合は収める。</summary>
    private static void ApplyCardFilterPanelSize(GameObject panel, RectTransform fitParent)
    {
        if (panel == null)
        {
                return;
            }

        RectTransform rt = panel.GetComponent<RectTransform>();
        if (rt == null)
        {
            return;
        }

        if (fitParent != null)
        {
            rt.SetParent(fitParent, false);
        }

        float parentW = fitParent != null && fitParent.rect.width > 1f
            ? fitParent.rect.width
            : CardFilterContentWidth;
        float parentH = fitParent != null && fitParent.rect.height > 1f
            ? fitParent.rect.height
            : CardFilterContentHeight;
        float w = Mathf.Min(CardFilterContentWidth, parentW);
        float h = Mathf.Min(CardFilterContentHeight, parentH);

        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = Vector2.zero;
        rt.localScale = Vector3.one;
        rt.SetAsLastSibling();
    }

    /// <summary>close 以外の操作 UI を 480×800 内で縦スクロールできるようにする。</summary>
    private static GameObject CreateCardFilterScrollContent(GameObject panel)
    {
        if (panel.GetComponent<RectMask2D>() == null)
        {
            panel.AddComponent<RectMask2D>();
        }

        GameObject scrollGo = new GameObject(
            "FilterScroll",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(ScrollRect),
            typeof(RectMask2D));
        scrollGo.transform.SetParent(panel.transform, false);
        Image scrollBg = scrollGo.GetComponent<Image>();
        scrollBg.color = new Color(0f, 0f, 0f, 0.01f);
        scrollBg.raycastTarget = true;

        RectTransform scrollRt = scrollGo.GetComponent<RectTransform>();
        scrollRt.anchorMin = Vector2.zero;
        scrollRt.anchorMax = Vector2.one;
        scrollRt.offsetMin = new Vector2(0f, 56f);
        scrollRt.offsetMax = Vector2.zero;

        GameObject viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
        viewport.transform.SetParent(scrollGo.transform, false);
        RectTransform viewRt = viewport.GetComponent<RectTransform>();
        viewRt.anchorMin = Vector2.zero;
        viewRt.anchorMax = Vector2.one;
        viewRt.offsetMin = Vector2.zero;
        viewRt.offsetMax = Vector2.zero;

        GameObject content = new GameObject(
            "Content",
            typeof(RectTransform),
            typeof(VerticalLayoutGroup),
            typeof(ContentSizeFitter));
        content.transform.SetParent(viewport.transform, false);
        RectTransform contentRt = content.GetComponent<RectTransform>();
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.anchoredPosition = Vector2.zero;
        contentRt.sizeDelta = Vector2.zero;

        VerticalLayoutGroup layout = content.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(12, 12, 12, 12);
        layout.spacing = 8f;
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = content.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        ScrollRect sr = scrollGo.GetComponent<ScrollRect>();
        sr.viewport = viewRt;
        sr.content = contentRt;
        sr.horizontal = false;
        sr.vertical = true;
        sr.movementType = ScrollRect.MovementType.Clamped;
        sr.scrollSensitivity = 24f;

        return content;
    }

    /// <summary>close をフィルター枠の下端中央に固定する。</summary>
    private static void PinFilterCloseButton(RectTransform closeRt)
    {
        if (closeRt == null)
        {
            return;
        }

        closeRt.anchorMin = new Vector2(0.5f, 0f);
        closeRt.anchorMax = new Vector2(0.5f, 0f);
        closeRt.pivot = new Vector2(0.5f, 0f);
        closeRt.sizeDelta = new Vector2(140f, 44f);
        closeRt.anchoredPosition = new Vector2(0f, 8f);
        closeRt.SetAsLastSibling();
    }

    /// <summary>カード操作フィルターを破棄する。</summary>
    private static void DestroyCardFilterOverlay(GameObject panel)
    {
        if (panel != null)
        {
            Destroy(panel);
        }
    }

    //! 以下の関数もCardGameRuleに移す予定。
    void CardAddtoHand(CardGameRule targetRule, PlayerType targetType)
    {
        CardAddtoHandAndReturn(targetRule, targetType);
    }

    private CardController CardAddtoHandAndReturn(CardGameRule targetRule, PlayerType targetType)
    {
        int cardId = targetRule.Draw();
        if (cardId < 0)
        {
            Debug.LogWarning("山札切れでドローできませんでした。");
            return null;
        }

        CardData drawCardData = DeckSettinObject.Instance.GetCardDataById(cardId);
        GameObject cardImage = Instantiate(CardImagePrefab, targetRule.HandScrollContent);
        CardController drawnCard = cardImage.GetComponent<CardController>();
        drawnCard.SetUp(drawCardData, OnCardClicked);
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

        // 効果ドロー（ターン開始・開始手札以外）をコウ・ウラキ条件へ記録する。
        NoteEffectDrawResolved(targetType, 1);

        // 手札枚数連動 AP（GGumega 等）をドロー直後に再計算する
        RefreshConditionalFieldSelfStatPassives();

        return drawnCard;
    }
    public bool DecideTurnOrder()
    {
        // 先攻後攻は1回の乱数で決定（isFirstPlayer / currentPlayerType / currentPlayer を矛盾なく同期）
        bool playerGoesFirst;
        if (IsTestPlayBattle())
        {
            playerGoesFirst = true;
        }
        else if (TryOverrideTurnOrderFromOnlineMatch(out bool onlinePlayerGoesFirst))
        {
            playerGoesFirst = onlinePlayerGoesFirst;
        }
        else
        {
            playerGoesFirst = Random.value < 0.5f;
        }

        isFirstPlayer = playerGoesFirst;
        currentPlayerType = playerGoesFirst ? PlayerType.Player : PlayerType.Enemy;
        currentPlayer = playerGoesFirst;

        if (playerGoesFirst)
        {
            Debug.Log("your turn first");
            return true;
        }

        Debug.Log("opponent turn first");
        return false;
    }

    public void ChangePhase(BattlePhase nextPhase)
    {
        if (isMatchFinished || isShieldBreakFlowOpen || shieldBreakQueueRunning)
        {
            return;
        }

        switch (nextPhase)
        {
            case BattlePhase.StartTurn:
                // 手札上限破棄中はドローフェイズ等を開始しない
                if (isEndPhaseHandLimitDiscardInProgress)
                {
                    Debug.LogWarning("[Battle] StartTurn deferred — end-phase hand limit discard still in progress.");
                    return;
                }

                if (!isTurnPhaseSequenceRunning && !isEnemyMainPhaseCoroutineRunning)
                {
                    StartCoroutine(ExecuteTurnPhaseSequenceCoroutine());
                }
                break;
            case BattlePhase.ActivePhase:
                currentPhase = BattlePhase.ActivePhase;
                UpdateEndTurnButtonVisibility();
                Debug.Log("アクティブフェイズに入りました。");
                // アクティブフェイズの処理をここに書く
                break;
            case BattlePhase.DrawPhase:
                currentPhase = BattlePhase.DrawPhase;
                UpdateEndTurnButtonVisibility();
                Debug.Log("ドローフェイズに入りました。");
                // ドローフェイズの処理をここに書く
                break;
            case BattlePhase.ResourcePhase:
                currentPhase = BattlePhase.ResourcePhase;
                UpdateEndTurnButtonVisibility();
                Debug.Log("リソースフェイズに入りました。");
                // リソースフェイズの処理をここに書く
                break;
            case BattlePhase.MainPhase:
                currentPhase = BattlePhase.MainPhase;
                UpdateEndTurnButtonVisibility();
                Debug.Log("メインフェイズに入りました。");
                // メインフェイズの処理をここに書く
                ExcuteMainPhase();
                break;
            case BattlePhase.EndTurn:
                StartCoroutine(ExecuteEndTurnWithPhasePauseCoroutine());
                break;
            case BattlePhase.OpponentTurn:
                Debug.Log("相手のターンに入りました。");
                break;
        }
        
    }

    private IEnumerator ExecuteTurnPhaseSequenceCoroutine()
    {
        if (isTurnPhaseSequenceRunning)
        {
            yield break;
        }

        int generation = ++_turnPhaseSequenceGeneration;
        isTurnPhaseSequenceRunning = true;
        if (currentPlayerType == PlayerType.Player)
        {
            _onlineLocalTurnSequenceStarted = true;
        }

        try
        {
            if (IsOnlineBattle())
            {
                CloseAllOnlineActionStepUi();
            }

            yield return WaitForShieldBreakFlowCompleteCoroutine(8f);
            if (generation != _turnPhaseSequenceGeneration)
            {
                yield break;
            }

            if (IsTestPlayBattle())
            {
                ApplyTestPlayBoardPerspective(currentPlayerType);
                ExecuteTurnStartCore();
                currentPhase = BattlePhase.MainPhase;
                UpdateEndTurnButtonVisibility();
                ExcuteMainPhase();
                yield break;
            }

        yield return ShowPhasePauseCoroutine(currentPlayerType == PlayerType.Player ? "Player Turn" : "Enemy Turn");
            if (generation != _turnPhaseSequenceGeneration)
            {
                yield break;
            }

        currentPhase = BattlePhase.DrawPhase;
        UpdateEndTurnButtonVisibility();
        yield return ShowPhasePauseCoroutine("Draw Phase");
            if (generation != _turnPhaseSequenceGeneration)
            {
                yield break;
            }

        currentPhase = BattlePhase.ResourcePhase;
        UpdateEndTurnButtonVisibility();
        yield return ShowPhasePauseCoroutine("Resource Phase");
            if (generation != _turnPhaseSequenceGeneration)
            {
                yield break;
            }

        currentPhase = BattlePhase.ActivePhase;
        UpdateEndTurnButtonVisibility();
        yield return ShowPhasePauseCoroutine("Card & Resource Active");
            if (generation != _turnPhaseSequenceGeneration)
            {
                yield break;
            }

        ExecuteTurnStartCore();

        currentPhase = BattlePhase.MainPhase;
        UpdateEndTurnButtonVisibility();
        yield return ShowPhasePauseCoroutine("Main Phase");
            if (generation != _turnPhaseSequenceGeneration)
            {
                yield break;
            }

        ExcuteMainPhase();
        }
        finally
        {
            if (generation == _turnPhaseSequenceGeneration)
            {
                isTurnPhaseSequenceRunning = false;
            }
        }
    }

    private void AbortTurnPhaseSequenceForRemoteTurnSwitch()
    {
        _turnPhaseSequenceGeneration++;
        isTurnPhaseSequenceRunning = false;
    }

    private IEnumerator ExecuteEndTurnWithPhasePauseCoroutine()
    {
        currentPhase = BattlePhase.EndTurn;
        UpdateEndTurnButtonVisibility();
        yield return WaitForBattleFlowIdleBeforeEndTurnCoroutine();

        if (IsLiveShieldBreakInProgress())
        {
            yield return WaitForShieldBreakFlowCompleteCoroutine(45f);
        }

        ClearStaleAttackAndShieldFlagsForEndTurn();
        if (ShouldBlockOnlineLocalPlayDueToOnAction())
        {
            CloseAllOnlineActionStepUi();
        }

        if (!IsTestPlayBattle())
        {
        yield return ShowPhasePauseCoroutine("End Phase");
        }

        // 手札上限破棄・ターン切替・次ターン開始まで完了してからこのコルーチンを終える
        if (isEndTurnFlowRunning || isEnemyMainPhaseCoroutineRunning || IsBattleFlowBlockingTurnProgress())
        {
            Debug.LogWarning(
                $"[OnlineBattle] EndTurn skipped after End Phase pause. endTurnRunning:{isEndTurnFlowRunning} "
                + $"blocking:{IsBattleFlowBlockingTurnProgress()}");
            yield break;
        }

        yield return ExecuteEndTurnCoroutine();
    }

    private IEnumerator ShowPhasePauseCoroutine(string phaseLabel)
    {
        Canvas canvas = ResolveBattleCanvas();
        if (canvas == null)
        {
            yield return new WaitForSeconds(0.2f);
            yield break;
        }

        GameObject root = new GameObject("PhasePauseOverlay", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        root.transform.SetParent(canvas.transform, false);
        root.transform.SetAsLastSibling();
        root.SetFullSize();

        Image bg = root.GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.55f);
        bg.raycastTarget = true;

        TextMeshProUGUI phaseText = root.CreateChildTextCustom("PhasePauseText", UIAnchor.TopCenter, 680, 120);
        phaseText.text = phaseLabel;
        phaseText.fontSize = 44;
        if (phaseLabel == "Enemy Turn")
        {
            phaseText.color = new Color32(255, 90, 90, 255);
        }
        else if (phaseLabel == "Player Turn")
        {
            phaseText.color = new Color32(40, 110, 255, 255);
        }
        else
        {
            phaseText.color = Color.white;
        }
        phaseText.alignment = TextAlignmentOptions.Center;
        phaseText.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -180f);

        float wait = Mathf.Max(0.1f, phasePauseDurationSeconds);
        yield return new WaitForSeconds(wait);
        if (root != null)
        {
            Destroy(root);
        }
    }
    void ExecuteTurnStartCore()
    {
        Debug.Log("ターン開始フェイズの処理を実行します。");
        ClearGd04100UsesThisTurn();
        ClearGd04129UsesThisTurn();
        ClearOpponentDamageReductionUsesThisTurn();
        // ターン開始フェイズの具体的な処理をここに書く
        ClearPilotSetBattleDamageKillThisTurn();
        // 前ターンの効果ドロー記録を切る（オンライン相手ターン終了スキップ時の残留防止）。
        ClearAllOwnerDrewWithEffectThisTurn();
        ClearAllUnitAttackDeclaredThisTurn();
        ClearAllQubeleyOncePerTurnBecauseTurnChanged();
        RefreshAllFieldOwnerTurnPassives();

        if(currentPlayerType == PlayerType.Player)
        {
            Debug.Log("プレイヤーのターン開始処理を実行します。");
            // 先攻・後攻に関わらずレベル+1・リソースをレベルに同期してから、ドロー1枚
            gundamRule.SetCurrentTurnPlayer(Gundam2024RuleScript.PlayerSide.Player);
            gundamRule.BeginTurn();
            WithEffectDrawTurnFlagSuppressed(() => CardAddtoHand(cardGameRule, PlayerType.Player));
            SyncResourceViewsFromRule(Gundam2024RuleScript.PlayerSide.Player);
            NotifyLocalPlayerResourceSnapshotAfterCost();
            Debug.Log($"[ドロー] プレイヤーのターン開始ドロー1枚。LV:{gundamRule.Player.level} Resource:{gundamRule.Player.resource}");
            Debug.Log($"プレイヤーの現在のリソースポイント: {gundamRule.Player.resource}");
            PlayerresourcePointText.text = gundamRule.Player.resource.ToString();
            ApplyTurnStartAttackFlgForCurrentPlayer();
            ClearPaidActivationUsesForSide(PlayerType.Player);
            ClearPaidUnitEffectCostThisTurn(PlayerType.Player);
            ClearOwnerEffectDestroyWatchUsesThisTurn();
            TriggerAllTimedEffectsForSide(PlayerType.Player, EffectTiming.OnTurnStart);
            // 相手ターン開始時効果（シャンブロ等）は非ターン側の場ユニットを評価する
            TriggerAllTimedEffectsForSide(PlayerType.Enemy, EffectTiming.OnOpponentTurnStart);
        }
        else
        {
            Debug.Log("エネミーのターン開始処理を実行します。");
            gundamRule.SetCurrentTurnPlayer(Gundam2024RuleScript.PlayerSide.Enemy);
            // オンラインは相手ドローの抽象手札更新もスキップし、HandDeckState を正とする
            gundamRule.BeginTurn(drawCards: !ShouldSkipEnemyDrawOnline());
            if (!ShouldSkipEnemyDrawOnline())
            {
                WithEffectDrawTurnFlagSuppressed(() => CardAddtoHand(enemyCardGameRule, PlayerType.Enemy));
            }
            else
            {
                Debug.Log("[OnlineBattle] Skipped local opponent draw. Opponent draws on their device.");
            }
            SyncResourceViewsFromRule(Gundam2024RuleScript.PlayerSide.Enemy);
            Debug.Log($"[ドロー] エネミーのターン開始ドロー1枚。LV:{gundamRule.Enemy.level} Resource:{gundamRule.Enemy.resource}");
            ApplyTurnStartAttackFlgForCurrentPlayer();
            ClearPaidActivationUsesForSide(PlayerType.Enemy);
            ClearPaidUnitEffectCostThisTurn(PlayerType.Enemy);
            ClearOwnerEffectDestroyWatchUsesThisTurn();
            TriggerAllTimedEffectsForSide(PlayerType.Enemy, EffectTiming.OnTurnStart);
            TriggerAllTimedEffectsForSide(PlayerType.Player, EffectTiming.OnOpponentTurnStart);
        }
    }

    void ExcuteMainPhase()
    {
        Debug.Log("メインフェイズの処理を実行します。");
        // メインフェイズの具体的な処理をここに書く
        // 例: プレイヤーがカードを出す、攻撃するなど

     
        if(currentPlayerType == PlayerType.Player)
        {
            Debug.Log("プレイヤーのメインフェイズの処理を実行します。");

            // エンドフェイズに移行する
            // ChangePhase(BattlePhase.EndTurn);


            // プレイヤーのメインフェイズの処理をここに書く
            // 例: プレイヤーがカードを出す、攻撃するなど
        }
        else
        {
            Debug.Log("エネミーのメインフェイズの処理を実行します。");
            // エネミーのメインフェイズの処理をここに書く
            // 例: エネミーがカードを出す、攻撃するなど
            battleOpponent?.OnEnterEnemyMainPhase(this);
        }


    }
    IEnumerator EnemyActionCoroutine()
    {
        if (isMatchFinished)
        {
            yield break;
        }

        isEnemyMainPhaseCoroutineRunning = true;
        try
        {
            Debug.Log("エネミーの行動を開始します。");
            yield return new WaitForSeconds(0.8f);

            yield return TryEnemyDeployAllAffordableUnitsFromHandCoroutine();
            yield return WaitForBattleFlowIdleCoroutine();

            yield return TryEnemyMountAllAffordablePilotsFromHandCoroutine();
                yield return WaitForBattleFlowIdleCoroutine();

            if (TryEnemyExecuteOnMainFromHand())
            {
                yield return WaitForBattleFlowIdleCoroutine();
                yield return new WaitForSeconds(0.15f);
            }

            if (TryEnemyExecuteScoredOnRestBeforeAttacks())
            {
                yield return new WaitForSeconds(0.4f);
            }

            int attacked = 0;
            while (true)
            {
                yield return WaitForBattleFlowIdleCoroutine();

                if (isAttackedSidePanelOpen)
                {
                    yield return new WaitUntil(() => !isAttackedSidePanelOpen);
                    yield return new WaitForSeconds(0.1f);
                    continue;
                }

                if (isOnActionPopupOpen)
                {
                    yield return new WaitUntil(() => !isOnActionPopupOpen);
                    yield return new WaitForSeconds(0.1f);
                    continue;
                }

                if (isActionThinkPauseOpen)
                {
                    yield return new WaitUntil(() => !isActionThinkPauseOpen);
                    yield return new WaitForSeconds(0.1f);
                    continue;
                }

                int attackedNow = TryEnemyShieldAttacks();
                if (attackedNow <= 0)
                {
                    if (IsBattleFlowBlockingTurnProgress())
                    {
                        yield return WaitForBattleFlowIdleCoroutine();
                        yield return new WaitForSeconds(0.15f);
                        continue;
                    }

                    break;
                }

                attacked += attackedNow;
                yield return WaitForBattleFlowIdleCoroutine();

                yield return new WaitForSeconds(0.6f);
            }

            if (TryEnemyDeployBaseWhenIdle())
            {
                yield return new WaitForSeconds(0.5f);
            }

            yield return WaitForBattleFlowIdleCoroutine();
            Debug.Log($"エネミーの行動が終了しました。shieldAttack:{attacked}");
            ChangePhase(BattlePhase.EndTurn);
        }
        finally
        {
            isEnemyMainPhaseCoroutineRunning = false;
        }
    }

    /// <summary>
    /// 攻撃可能なエネミーユニットで、シールド攻撃かRESTユニット攻撃かを簡易評価して1回攻撃する。
    /// </summary>
    private int TryEnemyShieldAttacks()
    {
        if (isAttackedSidePanelOpen)
        {
            return 0;
        }

        if (isActionThinkPauseOpen)
        {
            return 0;
        }

        if (isMatchFinished)
        {
            return 0;
        }

        // 1回の呼び出しで最大1回だけ攻撃する。
        List<CardController> snapshot = new List<CardController>(enemyBattleZoneCards);
        foreach (CardController unit in snapshot)
        {
            if (unit == null || unit.Data == null || !unit.Data.IsUnitLike())
            {
                continue;
            }

            if (unit.Data.id == 1000703)
            {
                continue;
            }

            if (!CanUnitDeclareAttackNow(unit))
            {
                continue;
            }

            bool canAttackShield = gundamRule.CanShowUnitShieldAttackOption(gundamRule.Player, unit.CurrentPower);
            bool canDirectAttack = !gundamRule.HasShieldZoneProtection(Gundam2024RuleScript.PlayerSide.Player);
            bool forcedUnitAttack = HasForcedEnemyAttackTarget(PlayerType.Enemy, unit);
            bool canShieldOrDirectAttack = !forcedUnitAttack
                && !unit.CannotDirectAttackPlayerOrShield()
                && (canAttackShield || canDirectAttack);
            List<CardController> restTargets = GetEnemyUnitAttackTargets(PlayerType.Enemy, unit);
            bool canAttackUnit = restTargets.Count > 0;
            if (!canShieldOrDirectAttack && !canAttackUnit)
            {
                continue;
            }

            List<CardController> eligibleEnemyHand = CollectEligibleEnemyHandCommandsForEnemyAiSim();
            if (canAttackUnit && restTargets.Count > 0)
            {
                LogEnemyAiPreAttackUnitAttackSimulation(unit, restTargets, eligibleEnemyHand);
            }

            if (canShieldOrDirectAttack)
            {
                Debug.Log($"[EnemyAI] canAttackShield:{canAttackShield} canDirectAttack:{canDirectAttack} isNotDirectAttack:{unit.CannotDirectAttackPlayerOrShield()}");
                LogEnemyAiPreShieldAttackSimulation(unit, eligibleEnemyHand);
                LogEnemyAiShieldAttackRedirectScenariosPick(unit, restTargets, eligibleEnemyHand);
            }

            CardController restBestTarget = null;
            int restBestScore = int.MinValue;
            if (canAttackUnit && restTargets.Count > 0)
            {
                restBestTarget = SelectEnemyAiUnitAttackTarget(
                    unit,
                    restTargets,
                    out restBestScore,
                    logResult: true,
                    verbosePerTargetLines: true,
                    eligibleCommandsCache: eligibleEnemyHand);
                if (!ShouldEnemyAiExecuteAttackByScore(restBestScore, hasRestTargetPickScore: true))
                {
                    Debug.Log(
                        $"[EnemyAI] skip all attacks (shield/unit) — {unit.Data.cardName} bestRestScore:{restBestScore} "
                        + $"(execute only when none / + / >= {EnemyAiAttackMinScoreToExecute})");
                    EnemyAiSkipEnemyUnitAttackWithoutBattle(
                        unit,
                        PlayerType.Enemy,
                        $"skipAllAttacks bestRestScore:{restBestScore} < {EnemyAiAttackMinScoreToExecute}");
                    continue;
                }
            }

            AttackFlg before = unit.AttackFlgState;
            bool attackShield = ShouldEnemyAiPreferShieldAttack(
                unit,
                canShieldOrDirectAttack,
                canAttackUnit,
                restTargets,
                eligibleEnemyHand);
            if (attackShield)
            {
                TryUnitShieldAttackFromUnit(unit);
                Debug.Log($"[EnemyAI] {unit.Data.cardName} chose shield attack.");
                ShowEnemyAttackDecisionNotice($"{unit.Data.cardName} attacks SHIELD");
            }
            else
            {
                if (restBestTarget == null)
                {
                    continue;
                }

                TryUnitVsUnitAttack(unit, restBestTarget, PlayerType.Enemy, PlayerType.Player);
                Debug.Log($"[EnemyAI] {unit.Data.cardName} chose unit attack target:{restBestTarget.Data.cardName} score:{restBestScore}");
                ShowEnemyAttackDecisionNotice($"{unit.Data.cardName} attacks UNIT: {restBestTarget.Data.cardName}");
            }

            // 攻撃が成立した時だけカウント（OnAction待機で未成立なら数えない）。
            if (before == AttackFlg.True && unit.AttackFlgState == AttackFlg.False)
            {
                return 1;
            }
            if (isMatchFinished)
            {
                return 0;
            }
            if (IsBattleFlowBlockingTurnProgress())
            {
                return 0;
            }
        }

        return 0;
    }

    private void ShowEnemyAttackDecisionNotice(string message)
    {
        Debug.Log($"[EnemyAttackDecisionNotice] message:{message}");
        if (string.IsNullOrEmpty(message))
        {
            return;
        }

        Canvas canvas = ResolveBattleCanvas();
        if (canvas == null)
        {
            return;
        }

        Transform existing = canvas.transform.Find("EnemyAttackNotice");
        if (existing != null)
        {
            Destroy(existing.gameObject);
        }

        GameObject root = new GameObject("EnemyAttackNotice", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        root.transform.SetParent(canvas.transform, false);
        root.transform.SetAsLastSibling();

        RectTransform rt = root.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(760f, 86f);
        rt.anchoredPosition = new Vector2(0f, 160f);

        Image bg = root.GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.72f);
        bg.raycastTarget = false;

        TextMeshProUGUI text = root.CreateChildTextCustom("EnemyAttackNoticeText", UIAnchor.FullSize, 740, 80);
        text.text = message;
        text.fontSize = 34;
        text.color = new Color32(255, 110, 110, 255);
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;

        float life = Mathf.Max(0.2f, enemyAttackNoticeSeconds);
        Destroy(root, life);
    }

    private List<CardController> GetAliveRestEnemyUnitsForOwner(PlayerType ownerType)
    {
        List<CardController> enemies = GetAliveEnemyUnits(ownerType);
        List<CardController> rest = new List<CardController>();
        for (int i = 0; i < enemies.Count; i++)
        {
            CardController c = enemies[i];
            if (c != null && c.IsRestState)
            {
                rest.Add(c);
            }
        }

        return rest;
    }

    /// <summary>攻撃者がユニット戦で選べる敵ユニット一覧（通常は REST のみ。アクティブ攻撃効果で ACTIVE も可）。強制攻撃対象がある場合はそのみ。</summary>
    private List<CardController> GetEnemyUnitAttackTargets(PlayerType attackerOwner, CardController attacker)
    {
        List<CardController> legal = CollectEnemyUnitAttackCombatCandidates(attackerOwner, attacker);
        RemoveCannotBeChosenAsAttackTargets(legal);
        return FilterEnemyUnitAttackTargetsByForce(attackerOwner, attacker, legal);
    }

    /// <summary>
    /// ユニット攻撃の戦闘条件を満たす敵（CannotBeChosenAsAttackTarget はまだ除外しない）。
    /// 攻撃対象 UI で保護ユニットをグレイ表示するために使う。
    /// </summary>
    private List<CardController> CollectEnemyUnitAttackCombatCandidates(
        PlayerType attackerOwner,
        CardController attacker)
    {
        List<CardController> enemies = GetAliveEnemyUnits(attackerOwner);
        List<CardController> legal = new List<CardController>(enemies.Count);
        if (attacker == null || !attacker.HasAttackActiveEnemyAbility())
        {
            for (int i = 0; i < enemies.Count; i++)
            {
                CardController enemy = enemies[i];
                if (enemy != null && enemy.IsRestState)
                {
                    legal.Add(enemy);
                }
            }
        }
        else
        {
        for (int i = 0; i < enemies.Count; i++)
        {
            CardController enemy = enemies[i];
            if (enemy == null)
            {
                continue;
            }

            if (enemy.IsRestState || attacker.CanAttackerTargetActiveEnemy(enemy))
            {
                    legal.Add(enemy);
                }
            }
        }

        return legal;
    }

    /// <summary>
    /// 攻撃者に対し、敵側の ForceEnemyAttackTarget が有効な強制攻撃対象一覧。
    /// 「可能なら」＝通常のユニット攻撃対象として合法な場合のみ。
    /// </summary>
    private List<CardController> CollectForcedEnemyAttackTargets(PlayerType attackerOwner, CardController attacker)
    {
        var forced = new List<CardController>(2);
        if (attacker == null)
        {
            return forced;
        }

        List<CardController> enemies = GetAliveEnemyUnits(attackerOwner);
        EffectActivationContext attackerCtx = BuildOnAttackActivationContext(attackerOwner, attacker);
        for (int i = 0; i < enemies.Count; i++)
        {
            CardController host = enemies[i];
            if (host == null)
            {
                continue;
            }

            AppendForcedEnemyAttackTargetsFromHost(forced, host, attacker, attackerOwner, attackerCtx);
            // GD04-107 は選択時だけレストを見る。残っているユニットはレストでなくてもアタック先に固定する。
            if (host.HasForcedAttackTargetUntilEndOfTurn
                && host.CurrentHp > 0
                && !forced.Contains(host))
            {
                forced.Add(host);
            }
        }

        // 選んだユニットが残っているあいだは、それ以外の強制先もシールドも選べない。
        var destinedOnly = new List<CardController>(2);
        AppendDestinedBattleForcedTargets(destinedOnly, attackerOwner);
        if (destinedOnly.Count > 0)
        {
            return destinedOnly;
        }

        return forced;
    }

    /// <summary>GD04-107 で選んだユニットを、このターンの強制アタック先として控える。</summary>
    private void RegisterDestinedBattleForcedTarget(CardController unit, PlayerType owner)
    {
        CardController live = ResolveLivingDeployedUnit(unit);
        if (live == null
            && unit != null
            && unit.Data != null
            && unit.Data.IsUnitLike()
            && unit.CurrentHp > 0)
        {
            live = unit;
        }

        if (live == null)
        {
            return;
        }

        live.SetForcedAttackTargetUntilEndOfTurn();
        PublishDestinedBattleForcedTarget(live);
        for (int i = 0; i < _destinedBattleForcedTargets.Count; i++)
        {
            if (IsSameBattleUnit(_destinedBattleForcedTargets[i].Unit, live))
            {
                _destinedBattleForcedTargets[i].Unit = live;
                _destinedBattleForcedTargets[i].Owner = owner;
                return;
            }
        }

        _destinedBattleForcedTargets.Add(new DestinedBattleAttackMark
        {
            Unit = live,
            Owner = owner
        });
    }

    /// <summary>選んだユニットを相手クライアントへ送り、相手のアタック一覧を同じ1体に絞る。</summary>
    private void PublishDestinedBattleForcedTarget(CardController unit)
    {
        if (unit == null || !IsOnlineBattle() || _applyingRemoteBattleAction)
        {
            return;
        }

        bool ownedBatch = !_onlineEffectSyncActive;
        QueueOnlineDestinedBattleForcedTarget(unit);
        if (ownedBatch)
        {
            FlushOnlineEffectSyncBatch();
        }
    }

    /// <summary>攻撃者から見て、宿命の戦いで選んだユニットがまだ場にいるか。</summary>
    private bool HasLivingDestinedBattleTargetAgainst(PlayerType attackerOwner)
    {
        PruneDestinedBattleForcedTargets();
        for (int i = 0; i < _destinedBattleForcedTargets.Count; i++)
        {
            DestinedBattleAttackMark mark = _destinedBattleForcedTargets[i];
            if (mark.Owner != attackerOwner && IsDestinedMarkStillInPlay(mark.Unit))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsDestinedMarkStillInPlay(CardController unit)
    {
        if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || unit.CurrentHp <= 0)
        {
            return false;
        }

        if (IsLivingDeployedFieldUnit(unit) && !IsNestedUnderAnotherFieldUnit(unit))
        {
            return true;
        }

        return playerBattleZoneCards.Contains(unit) || enemyBattleZoneCards.Contains(unit);
    }

    private CardController ResolveLivingDeployedUnit(CardController unit)
    {
        if (IsLivingDeployedFieldUnit(unit) && !IsNestedUnderAnotherFieldUnit(unit))
        {
            return unit;
        }

        int instanceId = unit != null ? unit.BattleInstanceId : 0;
        if (instanceId <= 0)
        {
            return null;
        }

        CardController onPlayer = FindLivingDeployedUnitByInstanceId(cardGameRule, instanceId);
        if (onPlayer != null)
        {
            return onPlayer;
        }

        return FindLivingDeployedUnitByInstanceId(enemyCardGameRule, instanceId);
    }

    private CardController FindLivingDeployedUnitByInstanceId(CardGameRule rule, int instanceId)
    {
        if (rule?.PlayerDeployPanel == null || instanceId <= 0)
        {
            return null;
        }

        CardController[] nested = rule.PlayerDeployPanel.GetComponentsInChildren<CardController>(true);
        for (int i = 0; i < nested.Length; i++)
        {
            CardController candidate = nested[i];
            if (candidate != null
                && candidate.BattleInstanceId == instanceId
                && IsLivingDeployedFieldUnit(candidate)
                && !IsNestedUnderAnotherFieldUnit(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private bool IsLivingDeployedFieldUnit(CardController unit)
    {
        if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || unit.CurrentHp <= 0)
        {
            return false;
        }

        bool onPlayer = cardGameRule?.PlayerDeployPanel != null
            && unit.transform.IsChildOf(cardGameRule.PlayerDeployPanel);
        bool onEnemy = enemyCardGameRule?.PlayerDeployPanel != null
            && unit.transform.IsChildOf(enemyCardGameRule.PlayerDeployPanel);
        return onPlayer || onEnemy;
    }

    private void PruneDestinedBattleForcedTargets()
    {
        for (int i = _destinedBattleForcedTargets.Count - 1; i >= 0; i--)
        {
            DestinedBattleAttackMark mark = _destinedBattleForcedTargets[i];
            CardController resolved = ResolveLivingDeployedUnit(mark.Unit);
            CardController unit = resolved != null ? resolved : mark.Unit;
            if (!IsDestinedMarkStillInPlay(unit))
            {
                _destinedBattleForcedTargets.RemoveAt(i);
                continue;
            }

            mark.Unit = unit;
            unit.SetForcedAttackTargetUntilEndOfTurn();
        }
    }

    /// <summary>
    /// 攻撃者から見て、残っている GD04-107 の対象だけを強制アタック先へ足す。
    /// バトルゾーン一覧から漏れていても配備枠を直接見る。
    /// </summary>
    private void AppendDestinedBattleForcedTargets(List<CardController> forced, PlayerType attackerOwner)
    {
        if (forced == null)
        {
            return;
        }

        AbsorbDeployedFieldUnitsIntoBattleZoneLists();
        PruneDestinedBattleForcedTargets();
        for (int i = 0; i < _destinedBattleForcedTargets.Count; i++)
        {
            DestinedBattleAttackMark mark = _destinedBattleForcedTargets[i];
            CardController unit = mark.Unit;
            if (mark.Owner == attackerOwner || !IsDestinedMarkStillInPlay(unit) || forced.Contains(unit))
            {
                continue;
            }

            forced.Add(unit);
        }

        CardGameRule defenderRule = attackerOwner == PlayerType.Player ? enemyCardGameRule : cardGameRule;
        AppendFlaggedForcedTargetsFromDeployPanel(forced, defenderRule, attackerOwner);
    }

    private void AppendFlaggedForcedTargetsFromDeployPanel(
        List<CardController> forced,
        CardGameRule rule,
        PlayerType attackerOwner)
    {
        if (forced == null || rule?.PlayerDeployPanel == null)
        {
            return;
        }

        CardController[] nested = rule.PlayerDeployPanel.GetComponentsInChildren<CardController>(true);
        for (int i = 0; i < nested.Length; i++)
        {
            CardController unit = nested[i];
            if (!IsLivingDeployedFieldUnit(unit)
                || !unit.HasForcedAttackTargetUntilEndOfTurn
                || IsNestedUnderAnotherFieldUnit(unit)
                || !IsDestinedBattleTargetForAttacker(attackerOwner, unit)
                || forced.Contains(unit))
            {
                continue;
            }

            forced.Add(unit);
            if (!DestinedBattleMarksContain(unit))
            {
                PlayerType defenderOwner = attackerOwner == PlayerType.Player
                    ? PlayerType.Enemy
                    : PlayerType.Player;
                _destinedBattleForcedTargets.Add(new DestinedBattleAttackMark
                {
                    Unit = unit,
                    Owner = defenderOwner
                });
            }
        }
    }

    private bool DestinedBattleMarksContain(CardController unit)
    {
        for (int i = 0; i < _destinedBattleForcedTargets.Count; i++)
        {
            if (IsSameBattleUnit(_destinedBattleForcedTargets[i].Unit, unit))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsDestinedBattleTargetForAttacker(PlayerType attackerOwner, CardController unit)
    {
        if (!IsDestinedMarkStillInPlay(unit))
        {
            return false;
        }

        for (int i = 0; i < _destinedBattleForcedTargets.Count; i++)
        {
            DestinedBattleAttackMark mark = _destinedBattleForcedTargets[i];
            if (mark.Owner != attackerOwner && IsSameBattleUnit(mark.Unit, unit))
            {
                return true;
            }
        }

        return unit.HasForcedAttackTargetUntilEndOfTurn
            && ResolveCardOwner(unit.transform) != attackerOwner;
    }

    /// <summary>
    /// ホストの ForceEnemyAttackTarget。TokenUnit 指定時は本体ではなく、
    /// 可能なら味方のレスト・ユニットトークンへ攻撃を強制する（GD06-019 ターンX）。
    /// </summary>
    private void AppendForcedEnemyAttackTargetsFromHost(
        List<CardController> forced,
        CardController host,
        CardController attacker,
        PlayerType attackerOwner,
        EffectActivationContext attackerCtx)
    {
        if (forced == null || host == null || attacker == null)
        {
            return;
        }

        var abilities = new List<CardForceEnemyAttackExtensions.ForceEnemyAttackAbility>(2);
        CardForceEnemyAttackExtensions.CollectForceEnemyAttackAbilities(host, abilities);
        if (abilities.Count == 0)
        {
            return;
        }

        PlayerType hostOwner = ResolveCardOwner(host.transform);
        EffectActivationContext hostCtx = BuildOnAttackActivationContext(hostOwner, host);

        for (int i = 0; i < abilities.Count; i++)
        {
            CardForceEnemyAttackExtensions.ForceEnemyAttackAbility ability = abilities[i];
            if (ability.Effect == null)
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreAllConditionsMet(ability.HostConditions, hostCtx))
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreAllConditionsMet(
                    ability.Effect.effectActivationConditions,
                    attackerCtx ?? BuildOnAttackActivationContext(attackerOwner, attacker)))
            {
                continue;
            }

            // TokenUnit: 味方レスト・トークン（ターンX）。
            // AllyAllUnits / AllyUnit: 味方ユニット全体を targetFeature / requireTargetIsRest で絞る（サンドロック改）。
            if (ability.Effect.target == TargetType.TokenUnit
                || ability.Effect.target == TargetType.AllyAllUnits
                || ability.Effect.target == TargetType.AllyUnit)
            {
                List<CardController> allies = hostOwner == PlayerType.Player
                    ? playerBattleZoneCards
                    : enemyBattleZoneCards;
                AddForcedAllyAttackTargets(forced, attacker, allies, ability.Effect);
                continue;
            }

            if (!ability.Effect.MatchesTargetUnitFilter(host))
            {
                continue;
            }

            if (!CanAttackerTargetEnemyUnitForCombat(attacker, host)
                || DoesUnitPreventBeingChosenAsAttackTarget(host))
            {
                continue;
            }

            if (!forced.Contains(host))
            {
                forced.Add(host);
            }
        }
    }

    /// <summary>
    /// 強制アタック先を味方ゾーンから集める。
    /// TokenUnit はユニットトークンのみ。AllyAllUnits / AllyUnit は通常ユニットも含む。
    /// Feature・レスト等は <see cref="EffectDataExtensions.MatchesTargetUnitFilter"/> で判定する。
    /// </summary>
    private void AddForcedAllyAttackTargets(
        List<CardController> forced,
        CardController attacker,
        List<CardController> allyZone,
        EffectData effect)
    {
        if (forced == null || allyZone == null)
        {
            return;
        }

        bool tokensOnly = effect != null && effect.target == TargetType.TokenUnit;

        for (int i = 0; i < allyZone.Count; i++)
        {
            CardController unit = allyZone[i];
            if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || unit.CurrentHp <= 0)
            {
                continue;
            }

            if (tokensOnly && !unit.Data.IsUnitToken())
            {
                continue;
            }

            if (effect != null && !effect.MatchesTargetUnitFilter(unit))
            {
                continue;
            }

            if (!CanAttackerTargetEnemyUnitForCombat(attacker, unit)
                || DoesUnitPreventBeingChosenAsAttackTarget(unit))
            {
                continue;
            }

            if (!forced.Contains(unit))
            {
                forced.Add(unit);
            }
        }
    }

    /// <summary>強制攻撃対象が1体以上あるか（シールド／直接攻撃を封じる判定用）。</summary>
    private bool HasForcedEnemyAttackTarget(PlayerType attackerOwner, CardController attacker)
    {
        if (HasLivingDestinedBattleTargetAgainst(attackerOwner))
        {
            return true;
        }

        return CollectForcedEnemyAttackTargets(attackerOwner, attacker).Count > 0;
    }

    /// <summary>合法候補を、有効な強制攻撃対象があるときそれのみに絞り込む。</summary>
    private List<CardController> FilterEnemyUnitAttackTargetsByForce(
        PlayerType attackerOwner,
        CardController attacker,
        List<CardController> legalTargets)
    {
        List<CardController> forced = CollectForcedEnemyAttackTargets(attackerOwner, attacker);
        if (forced.Count == 0)
        {
            return legalTargets;
        }

        return forced;
    }

    /// <summary>ホスト（本体＋搭乗パイロット）の ForceEnemyAttackTarget が、この攻撃者に対して有効か。</summary>
    private bool DoesUnitForceEnemyAttackTarget(
        CardController host,
        CardController attacker,
        PlayerType attackerOwner,
        EffectActivationContext attackerCtx)
    {
        if (host == null || attacker == null)
        {
            return false;
        }

        var abilities = new List<CardForceEnemyAttackExtensions.ForceEnemyAttackAbility>(2);
        CardForceEnemyAttackExtensions.CollectForceEnemyAttackAbilities(host, abilities);
        if (abilities.Count == 0)
        {
            return false;
        }

        PlayerType hostOwner = ResolveCardOwner(host.transform);
        EffectActivationContext hostCtx = BuildOnAttackActivationContext(hostOwner, host);

        for (int i = 0; i < abilities.Count; i++)
        {
            CardForceEnemyAttackExtensions.ForceEnemyAttackAbility ability = abilities[i];
            if (ability.Effect == null)
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreAllConditionsMet(ability.HostConditions, hostCtx))
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreAllConditionsMet(
                    ability.Effect.effectActivationConditions,
                    attackerCtx ?? BuildOnAttackActivationContext(attackerOwner, attacker)))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private static bool CanAttackerTargetEnemyUnitForCombat(CardController attacker, CardController target)
    {
        if (target == null || target.Data == null || !target.Data.IsUnitLike())
        {
            return false;
        }

        if (target.IsRestState)
        {
            return true;
        }

        return attacker != null && attacker.CanAttackerTargetActiveEnemy(target);
    }

    private List<CardController> GetEnemyAiRestTargets(PlayerType attackerOwner)
    {
        return GetAliveRestEnemyUnitsForOwner(attackerOwner);
    }

    private List<CardController> GetAliveEnemyUnitsForEffectTarget(PlayerType ownerType, TargetType targetType)
    {
        if (targetType == TargetType.RestEnemyUnit)
        {
            return GetAliveRestEnemyUnitsForOwner(ownerType);
        }

        return GetAliveEnemyUnits(ownerType);
    }

    private bool ShouldEnemyAiPreferShieldAttack(
        CardController attacker,
        bool canShieldAttack,
        bool canUnitAttack,
        List<CardController> restTargets,
        List<CardController> eligibleCommandsCache)
    {
        if (!canShieldAttack && canUnitAttack)
        {
            return false;
        }
        if (canShieldAttack && !canUnitAttack)
        {
            return true;
        }
        if (!canShieldAttack && !canUnitAttack)
        {
            return false;
        }

        int shieldScore = ComputeEnemyAiShieldAttackHeuristicScoreForCompare(attacker);

        CardController bestUnitTarget = SelectEnemyAiUnitAttackTarget(
            attacker,
            restTargets,
            out _,
            logResult: false,
            verbosePerTargetLines: false,
            eligibleCommandsCache: eligibleCommandsCache);
        int unitScore = 30;
        if (bestUnitTarget != null)
        {
            unitScore += Mathf.Clamp(bestUnitTarget.CurrentPower, 0, 20);
            if (attacker.CurrentPower >= bestUnitTarget.CurrentHp)
            {
                unitScore += 18;
            }
        }

        return shieldScore >= unitScore;
    }

    private const int EnemyAiAttackScoreBonusRawKillPlayer = 55;
    private const int EnemyAiAttackScorePenaltyOneSidedEnemyDeath = 95;
    private const int EnemyAiAttackScorePenaltyCannotKillAfterHandSim = 85;
    private const int EnemyAiAttackScorePenaltyCannotKillNoHandCommands = 50;
    /// <summary>REST ユニット攻撃: このスコア未満なら攻撃しない（-10・0・プラスは実行可）。</summary>
    private const int EnemyAiAttackMinScoreToExecute = -10;

    /// <summary>
    /// REST 評価スコアが無い(none)／<see cref="EnemyAiAttackMinScoreToExecute"/> 以上（-10・0・+）ならユニット攻撃を実行する。
    /// </summary>
    private static bool ShouldEnemyAiExecuteAttackByScore(int bestTargetScore, bool hasRestTargetPickScore)
    {
        if (!hasRestTargetPickScore)
        {
            return true;
        }

        return bestTargetScore >= EnemyAiAttackMinScoreToExecute;
    }

    /// <summary>敵 AI がプレイヤーユニットへ攻撃する直前のスコア判定。閾値未満なら true（中断）。</summary>
    private bool TryEnemyAiAbortUnitAttackIfScoreTooLow(
        CardController enemyAttacker,
        CardController playerDefender,
        string context)
    {
        if (enemyAttacker == null || playerDefender == null || playerDefender.Data == null)
        {
            return true;
        }

        List<CardController> eligible = CollectEligibleEnemyHandCommandsForEnemyAiSim();
        int score = ScoreEnemyAttackPlayerUnitTarget(enemyAttacker, playerDefender, eligible, out string line);
        if (ShouldEnemyAiExecuteAttackByScore(score, hasRestTargetPickScore: true))
        {
            return false;
        }

        Debug.Log($"[EnemyAI] abort {context} — score:{score} below min {EnemyAiAttackMinScoreToExecute} ({line})");
        return true;
    }

    /// <summary>
    /// 敵 AI がユニット戦を行わずにその攻撃だけ打ち切る（スコア中止）。<b>REST は付けない</b>。攻撃フラグのみ下ろし、再入防止のため pending を消す。
    /// </summary>
    private void EnemyAiSkipEnemyUnitAttackWithoutBattle(CardController attacker, PlayerType attackerOwner, string reason)
    {
        if (attacker == null || attackerOwner != PlayerType.Enemy)
        {
            return;
        }

        Debug.Log($"[EnemyAI] skipAttack(noBattle) reason:{reason} unit:{attacker.Data?.cardName}(id:{attacker.Data?.id})");
        attacker.SetAttackFlg(AttackFlg.False);
        pendingUnitAttackAttacker = null;
        pendingOnAttackEffectResolvedAttacker = null;
        attackFlowBlockRedirectUnit = null;
        ClearAttackFlowContext();
        SyncAllResourceViewsFromRule();
    }

    private List<CardController> CollectEligibleEnemyHandCommandsForEnemyAiSim()
    {
        // 手札コマンドに加え、場のユニット／搭乗パイロットの【起動・アクション】も含める
        return CollectOnActionSelectableSources(PlayerType.Enemy);
    }

    private void ApplyEnemyOnActionVirtualChainToBattleSnaps(
        List<VirtualBattleUnitSnap> working,
        CardController command,
        PlayerType commandOwnerSide)
    {
        if (working == null || command == null || command.Data == null)
        {
            return;
        }

        List<EffectData> onActionEffects = GetEffectsByTiming(command.Data, EffectTiming.OnAction);
        EnemyAiEffectPickContext ctx = BuildEnemyAiEffectPickContext(commandOwnerSide, command, null, null);
        ApplyEnemyHandCommandVirtualEffects(working, onActionEffects, command, commandOwnerSide, ctx);
    }

    private List<CardController> GetPlayerUnitsForShieldAttackReactionPanel()
    {
        List<CardController> defenderUnits = GetAliveEnemyUnits(PlayerType.Enemy);
        List<CardController> reactionCandidates = new List<CardController>();
        for (int i = 0; i < defenderUnits.Count; i++)
        {
            CardController unit = defenderUnits[i];
            if (unit == null || unit.Data == null)
            {
                continue;
            }

            if (!unit.HasBlockerAbility && !AllyRestedUnitGrantsBlockerTo(unit, PlayerType.Player))
            {
                continue;
            }

            if (!IsBlockRedirectReactionReady(unit, PlayerType.Player))
            {
                continue;
            }

            reactionCandidates.Add(unit);
        }

        return reactionCandidates;
    }

    private bool CouldPlayerUnitRedirectShieldAttackToUnitCombat(CardController playerUnit)
    {
        return IsBlockRedirectReactionReady(playerUnit, PlayerType.Player);
    }

    private int ComputeEnemyAiShieldAttackHeuristicScoreForCompare(CardController attacker)
    {
        Gundam2024RuleScript.PlayerState p = gundamRule.Player;
        int shieldScore = p.shield <= 1 ? 100 : 35;
        if (p.exBase > 0)
        {
            shieldScore += Mathf.Clamp(attacker.CurrentPower, 0, 20);
        }
        else
        {
            shieldScore += 12;
        }

        return shieldScore;
    }

    private void AppendEnemyAiVirtualHandCmdGlobalProbeLines(
        System.Text.StringBuilder sb,
        string indent,
        List<CardController> eligibleHandCommands)
    {
        List<CardController> eligible = eligibleHandCommands ?? new List<CardController>();
        if (eligible.Count == 0)
        {
            sb.Append(indent).AppendLine("(no eligible OnAction hand commands — skip global per-command virtual rows)");
            return;
        }

        for (int ci = 0; ci < eligible.Count; ci++)
        {
            CardController cmd = eligible[ci];
            if (cmd == null || cmd.Data == null)
            {
                continue;
            }

            List<VirtualBattleUnitSnap> work = CloneVirtualBattleSnaps(BuildFullBattleVirtualSnapshot());
            ApplyEnemyOnActionVirtualChainToBattleSnaps(work, cmd, PlayerType.Enemy);
            sb.Append(indent).Append("cmd[").Append(ci).Append("]:").Append(cmd.Data.cardName).Append("(id:").Append(cmd.Data.id)
                .Append(") afterVirtualField:").Append(FormatVirtualBattleFieldLine(work)).AppendLine();
        }
    }

    private void AppendEnemyAiVirtualExchangeProbeForAttackerVsPlayerUnit(
        System.Text.StringBuilder sb,
        string indent,
        CardController enemyAttacker,
        CardController playerUnit,
        List<CardController> eligibleHandCommands)
    {
        if (enemyAttacker == null || enemyAttacker.Data == null || playerUnit == null || playerUnit.Data == null)
        {
            return;
        }

        List<CardController> eligible = eligibleHandCommands ?? new List<CardController>();
        int rawPlayerHpAfter = Mathf.Max(0, playerUnit.CurrentHp - enemyAttacker.CurrentPower);
        int rawEnemyHpAfter = Mathf.Max(0, enemyAttacker.CurrentHp - playerUnit.CurrentPower);
        bool rawKillPlayer = rawPlayerHpAfter <= 0;
        bool oneSidedEnemyDie = rawEnemyHpAfter <= 0 && !rawKillPlayer;
        sb.Append(indent).Append("rawExchange(noHandCmd): playerHpAfter=").Append(rawPlayerHpAfter).Append(" enemyHpAfter=").Append(rawEnemyHpAfter)
            .Append(rawKillPlayer ? " PLAYER_UNIT_DEAD" : "").Append(oneSidedEnemyDie ? " ENEMY_ONLY_DEAD" : "").AppendLine();

        if (eligible.Count == 0)
        {
            sb.Append(indent).AppendLine("(no eligible OnAction hand commands — skip per-command virtual rows for this pair)");
            return;
        }

        for (int ci = 0; ci < eligible.Count; ci++)
        {
            CardController cmd = eligible[ci];
            if (cmd == null || cmd.Data == null)
            {
                continue;
            }

            List<VirtualBattleUnitSnap> work = CloneVirtualBattleSnaps(BuildFullBattleVirtualSnapshot());
            ApplyEnemyOnActionVirtualChainToBattleSnaps(work, cmd, PlayerType.Enemy);
            VirtualBattleUnitSnap ats = FindBattleVirtualSnap(work, enemyAttacker);
            VirtualBattleUnitSnap pts = FindBattleVirtualSnap(work, playerUnit);
            sb.Append(indent).Append("cmd[").Append(ci).Append("]:").Append(cmd.Data.cardName).Append("(id:").Append(cmd.Data.id).Append(") afterVirtualField:")
                .Append(FormatVirtualBattleFieldLine(work));
            if (ats == null || pts == null)
            {
                sb.AppendLine(" | postCmdExchange: (attacker or target missing from virtual snap)");
                continue;
            }

            int playerHpAfterEx = Mathf.Max(0, pts.Hp - ats.Ap);
            bool killPlayerAfter = playerHpAfterEx <= 0;
            sb.Append(" | virtualAttacker AP=").Append(ats.Ap).Append(" HP=").Append(ats.Hp).Append(" virtualTarget AP=").Append(pts.Ap).Append(" HP=")
                .Append(pts.Hp).Append(" => playerHpAfterExchange=").Append(playerHpAfterEx).Append(" killPlayer:").Append(killPlayerAfter).AppendLine();
        }
    }

    /// <summary>
    /// 敵ユニット攻撃の <see cref="TryUnitVsUnitAttack"/> より前に、候補ごとの素の交換と手札 OnAction 仮想適用後の盤面をログする（本番状態は変更しない）。
    /// </summary>
    private void LogEnemyAiPreAttackUnitAttackSimulation(
        CardController attacker,
        List<CardController> restTargets,
        List<CardController> eligibleHandCommands)
    {
        if (attacker == null || attacker.Data == null || restTargets == null)
        {
            return;
        }

        List<CardController> eligible = eligibleHandCommands ?? new List<CardController>();
        List<VirtualBattleUnitSnap> baselineSnaps = BuildFullBattleVirtualSnapshot();
        System.Text.StringBuilder sb = new System.Text.StringBuilder(2048);
        sb.AppendLine(
            "[EnemyAiPreAttackSim] phase:BeforeTryUnitVsUnitAttack note:仮想シミュのみ。直後の [EnemyAiUnitAttackPick] がスコア確定→実攻撃。");
        sb.Append("  attacker:").Append(attacker.Data.cardName).Append("(id:").Append(attacker.Data.id).Append(") AP=").Append(attacker.CurrentPower)
            .Append(" HP=").Append(attacker.CurrentHp).Append(" eligibleOnActionHandCmds:").Append(eligible.Count).AppendLine();
        sb.Append("  baselineVirtualField: ").Append(FormatVirtualBattleFieldLine(baselineSnaps)).AppendLine();

        for (int ti = 0; ti < restTargets.Count; ti++)
        {
            CardController target = restTargets[ti];
            if (target == null || target.Data == null)
            {
                continue;
            }

            sb.Append("  --- candidateTarget:").Append(target.Data.cardName).Append("(id:").Append(target.Data.id).Append(") AP=")
                .Append(target.CurrentPower).Append(" HP=").Append(target.CurrentHp).AppendLine();
            AppendEnemyAiVirtualExchangeProbeForAttackerVsPlayerUnit(sb, "    ", attacker, target, eligible);
        }

        Debug.Log(sb.ToString());
    }

    /// <summary>
    /// 敵シールド攻撃の <see cref="TryUnitShieldAttackFromUnit"/> より前に、手札 OnAction の仮想適用と
    /// プレイヤー側「シールドでブロック→ユニット戦」になり得る反応ユニットごとの仮想交換をログする。
    /// </summary>
    private void LogEnemyAiPreShieldAttackSimulation(CardController enemyAttacker, List<CardController> eligibleHandCommands)
    {
        if (enemyAttacker == null || enemyAttacker.Data == null)
        {
            return;
        }

        List<CardController> eligible = eligibleHandCommands ?? new List<CardController>();
        List<VirtualBattleUnitSnap> baselineSnaps = BuildFullBattleVirtualSnapshot();
        System.Text.StringBuilder sb = new System.Text.StringBuilder(2048);
        sb.AppendLine(
            "[EnemyAiPreShieldAttackSim] phase:BeforeTryUnitShieldAttack note:仮想シミュのみ。プレイヤーが BlockRedirect 可能ならユニット戦に移行し得る。直後に [EnemyAiShieldAttackPick]。");
        sb.Append("  attacker:").Append(enemyAttacker.Data.cardName).Append("(id:").Append(enemyAttacker.Data.id).Append(") AP=").Append(enemyAttacker.CurrentPower)
            .Append(" HP=").Append(enemyAttacker.CurrentHp).Append(" eligibleOnActionHandCmds:").Append(eligible.Count).AppendLine();
        sb.Append("  defenderPlayer shield:").Append(gundamRule.Player.shield).Append(" exBase:").Append(gundamRule.Player.exBase).AppendLine();
        sb.Append("  baselineVirtualField: ").Append(FormatVirtualBattleFieldLine(baselineSnaps)).AppendLine();
        sb.AppendLine("  --- globalHandCmdVirtual (盤面全体・対象ペアなし) ---");
        AppendEnemyAiVirtualHandCmdGlobalProbeLines(sb, "  ", eligible);

        List<CardController> reactionUnits = GetPlayerUnitsForShieldAttackReactionPanel();
        sb.AppendLine("  --- playerReactionUnits (シールド攻撃パネルと同型。BlockRedirect+REST だとユニット戦へ誘導不可) ---");
        if (reactionUnits.Count == 0)
        {
            sb.AppendLine("  (no player units with OnEnemyAttack timing)");
        }

        for (int ri = 0; ri < reactionUnits.Count; ri++)
        {
            CardController ru = reactionUnits[ri];
            if (ru == null || ru.Data == null)
            {
                continue;
            }

            bool canRedirectUnitCombat = CouldPlayerUnitRedirectShieldAttackToUnitCombat(ru);
            sb.Append("  --- reactionUnit:").Append(ru.Data.cardName).Append("(id:").Append(ru.Data.id).Append(") REST:").Append(ru.IsRestState)
                .Append(" isBlocker:").Append(ru.HasBlockerAbility)
                .Append(" couldRedirectToUnitCombat:").Append(canRedirectUnitCombat).AppendLine();
            if (!canRedirectUnitCombat)
            {
                sb.AppendLine("    (skip pair exchange probe — シールド継続 or 効果のみ想定)");
                continue;
            }

            AppendEnemyAiVirtualExchangeProbeForAttackerVsPlayerUnit(sb, "    ", enemyAttacker, ru, eligible);
        }

        Debug.Log(sb.ToString());
    }

    private void LogEnemyAiShieldAttackRedirectScenariosPick(
        CardController enemyAttacker,
        List<CardController> restTargets,
        List<CardController> eligibleHandCommands)
    {
        if (enemyAttacker == null || enemyAttacker.Data == null)
        {
            return;
        }

        List<CardController> eligible = eligibleHandCommands ?? new List<CardController>();
        const string tag = "[EnemyAiShieldAttackPick]";
        int shieldHeuristic = ComputeEnemyAiShieldAttackHeuristicScoreForCompare(enemyAttacker);
        System.Text.StringBuilder sb = new System.Text.StringBuilder(1200);
        sb.Append(tag).Append(" phase:BeforeTryUnitShieldAttack_DecisionAid shieldHeuristicScore:").Append(shieldHeuristic).AppendLine();

        CardController bestRestPick = null;
        int bestRestScore = int.MinValue;
        if (restTargets != null && restTargets.Count > 0)
        {
            bestRestPick = SelectEnemyAiUnitAttackTarget(
                enemyAttacker,
                restTargets,
                out _,
                logResult: false,
                verbosePerTargetLines: false,
                eligibleCommandsCache: eligible);
            if (bestRestPick != null)
            {
                bestRestScore = ScoreEnemyAttackPlayerUnitTarget(enemyAttacker, bestRestPick, eligible, out string brLine);
                sb.Append("  restUnitAttackBestIfChosenInstead: ").Append(brLine).AppendLine();
            }
            else
            {
                sb.AppendLine("  restUnitAttackBestIfChosenInstead: (no REST player target)");
            }
        }
        else
        {
            sb.AppendLine("  restUnitAttackBestIfChosenInstead: (no REST player targets)");
        }

        List<CardController> reactionUnits = GetPlayerUnitsForShieldAttackReactionPanel();
        CardController bestBlock = null;
        int bestBlockScore = int.MinValue;
        bool bestBlockRawKill = false;
        int bestBlockThreat = int.MinValue;
        int bestBlockIndex = int.MaxValue;
        CardController worstBlock = null;
        int worstBlockScore = int.MaxValue;
        bool worstBlockRawKill = false;
        int worstBlockThreat = int.MaxValue;
        int worstBlockIndex = int.MinValue;
        int redirectIndex = 0;
        sb.AppendLine("  --- scores if shield is BLOCKED→unit combat (player picks each redirect-capable unit) ---");

        for (int ri = 0; ri < reactionUnits.Count; ri++)
        {
            CardController ru = reactionUnits[ri];
            if (ru == null || ru.Data == null)
            {
                continue;
            }

            if (!CouldPlayerUnitRedirectShieldAttackToUnitCombat(ru))
            {
                sb.Append("  skipScore redirectNotAvailable:").Append(ru.Data.cardName).Append("(id:").Append(ru.Data.id).AppendLine(")");
                continue;
            }

            int sc = ScoreEnemyAttackPlayerUnitTarget(enemyAttacker, ru, eligible, out string line);
            sb.Append("  ").Append(line).AppendLine();
            int rawPlayerHpAfter = Mathf.Max(0, ru.CurrentHp - enemyAttacker.CurrentPower);
            bool rawKill = rawPlayerHpAfter <= 0;
            int threat = ru.CurrentPower * 2 - ru.CurrentHp;
            if (bestBlock == null
                || IsBetterEnemyAiAttackPick(sc, rawKill, threat, redirectIndex, bestBlockScore, bestBlockRawKill, bestBlockThreat, bestBlockIndex))
            {
                bestBlock = ru;
                bestBlockScore = sc;
                bestBlockRawKill = rawKill;
                bestBlockThreat = threat;
                bestBlockIndex = redirectIndex;
            }

            if (worstBlock == null
                || IsStrictlyWorseEnemyAiAttackPick(sc, rawKill, threat, redirectIndex, worstBlockScore, worstBlockRawKill, worstBlockThreat, worstBlockIndex))
            {
                worstBlock = ru;
                worstBlockScore = sc;
                worstBlockRawKill = rawKill;
                worstBlockThreat = threat;
                worstBlockIndex = redirectIndex;
            }

            redirectIndex++;
        }

        if (bestBlock != null)
        {
            sb.Append("  bestMoveIfBlockedToUnit:").Append(bestBlock.Data.cardName).Append("(id:").Append(bestBlock.Data.id).Append(") score:")
                .Append(bestBlockScore).AppendLine();
        }
        else
        {
            sb.AppendLine("  bestMoveIfBlockedToUnit:(none — no redirect-capable blocker)");
        }

        if (worstBlock != null)
        {
            sb.Append("  worstMoveIfBlockedToUnit:").Append(worstBlock.Data.cardName).Append("(id:").Append(worstBlock.Data.id).Append(") score:")
                .Append(worstBlockScore).AppendLine();
        }
        else
        {
            sb.AppendLine("  worstMoveIfBlockedToUnit:(none)");
        }

        if (bestBlock != null && worstBlock != null && ReferenceEquals(bestBlock, worstBlock))
        {
            sb.AppendLine(
                "  note:blockedBest==blockedWorst は正常。BlockRedirect かつパネルで選べる反応ユニットが 1 体しかいないため、ベストもワーストもそのユニット。");
        }
        else if (bestBlock != null && worstBlock != null && bestBlockScore == worstBlockScore)
        {
            sb.AppendLine(
                "  note:blocked スコア同値で別ユニット。ScoreEnemyAttackPlayerUnitTarget が同じになり得る（同型の AP/HP と手札シミュ結果）。");
        }

        if (bestBlock != null && worstBlock != null)
        {
            sb.Insert(
                tag.Length,
                " summaryLine: shieldHeuristic=" + shieldHeuristic + " | blockedBest:" + bestBlock.Data.cardName + "(id:" + bestBlock.Data.id + ") score:"
                + bestBlockScore + " | blockedWorst:" + worstBlock.Data.cardName + "(id:" + worstBlock.Data.id + ") score:" + worstBlockScore);
        }
        else if (bestBlock != null)
        {
            sb.Insert(
                tag.Length,
                " summaryLine: shieldHeuristic=" + shieldHeuristic + " | blockedBest:" + bestBlock.Data.cardName + "(id:" + bestBlock.Data.id + ") score:" + bestBlockScore
                + " | blockedWorst:(none)");
        }
        else
        {
            sb.Insert(tag.Length, " summaryLine: shieldHeuristic=" + shieldHeuristic + " | blockedBest:(none) | blockedWorst:(none)");
        }

        sb.Append("  note:shieldPath vs RESTユニット直攻は ShouldEnemyAiPreferShieldAttack で比較。ここはブロック時のユニット戦のみ worst/best。").AppendLine();
        Debug.Log(sb.ToString());
    }

    private bool EnemyAiAnyHandCommandSimAllowsKillPlayerUnit(
        CardController enemyAttacker,
        CardController playerTarget,
        List<CardController> eligibleCommands,
        out string simDetail)
    {
        simDetail = "";
        if (enemyAttacker == null || playerTarget == null || eligibleCommands == null || eligibleCommands.Count == 0)
        {
            return false;
        }

        for (int ci = 0; ci < eligibleCommands.Count; ci++)
        {
            CardController cmd = eligibleCommands[ci];
            if (cmd == null || cmd.Data == null)
            {
                continue;
            }

            List<VirtualBattleUnitSnap> work = CloneVirtualBattleSnaps(BuildFullBattleVirtualSnapshot());
            ApplyEnemyOnActionVirtualChainToBattleSnaps(work, cmd, PlayerType.Enemy);
            VirtualBattleUnitSnap ats = FindBattleVirtualSnap(work, enemyAttacker);
            VirtualBattleUnitSnap pts = FindBattleVirtualSnap(work, playerTarget);
            if (ats == null || pts == null)
            {
                continue;
            }

            int playerHpAfterExchange = Mathf.Max(0, pts.Hp - ats.Ap);
            if (playerHpAfterExchange <= 0)
            {
                simDetail = "cmd:" + cmd.Data.cardName + "(id:" + cmd.Data.id + ")";
                return true;
            }
        }

        return false;
    }

    private int ScoreEnemyAttackPlayerUnitTarget(
        CardController attacker,
        CardController playerTarget,
        List<CardController> eligibleHandCommands,
        out string scoreLine)
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder(256);
        if (playerTarget == null || playerTarget.Data == null || attacker == null || attacker.Data == null)
        {
            scoreLine = "(invalid target)";
            return int.MinValue;
        }

        int basePart = playerTarget.CurrentPower * 2 - playerTarget.CurrentHp;
        int score = basePart;
        int rawPlayerHpAfter = Mathf.Max(0, playerTarget.CurrentHp - attacker.CurrentPower);
        int rawEnemyHpAfter = Mathf.Max(0, attacker.CurrentHp - playerTarget.CurrentPower);
        bool rawKill = rawPlayerHpAfter <= 0;
        bool rawOneSidedEnemyDeath = rawEnemyHpAfter <= 0 && !rawKill;

        sb.Append("target:").Append(playerTarget.Data.cardName).Append("(id:").Append(playerTarget.Data.id).Append(") base:")
            .Append(basePart);

        if (rawKill)
        {
            score += EnemyAiAttackScoreBonusRawKillPlayer;
            sb.Append(" +rawKillPlayer:").Append(EnemyAiAttackScoreBonusRawKillPlayer);
        }

        if (rawOneSidedEnemyDeath)
        {
            score -= EnemyAiAttackScorePenaltyOneSidedEnemyDeath;
            sb.Append(" -oneSidedEnemyDie:").Append(EnemyAiAttackScorePenaltyOneSidedEnemyDeath);
        }

        if (!rawKill)
        {
            bool handKill = EnemyAiAnyHandCommandSimAllowsKillPlayerUnit(
                attacker,
                playerTarget,
                eligibleHandCommands,
                out string handDetail);
            if (!handKill)
            {
                int pen = eligibleHandCommands != null && eligibleHandCommands.Count > 0
                    ? EnemyAiAttackScorePenaltyCannotKillAfterHandSim
                    : EnemyAiAttackScorePenaltyCannotKillNoHandCommands;
                score -= pen;
                sb.Append(" -cannotKillPlayer:").Append(pen).Append(eligibleHandCommands != null && eligibleHandCommands.Count > 0
                    ? "(afterHandSim)"
                    : "(noOnActionHand)");
            }
            else
            {
                sb.Append(" +handSimKill(").Append(handDetail).Append(')');
            }
        }

        sb.Append(" total:").Append(score);
        scoreLine = sb.ToString();
        return score;
    }

    private static bool IsBetterEnemyAiAttackPick(
        int newScore,
        bool newRawKill,
        int newThreat,
        int newIndex,
        int bestScore,
        bool bestRawKill,
        int bestThreat,
        int bestIndex)
    {
        if (newScore != bestScore)
        {
            return newScore > bestScore;
        }

        if (newRawKill != bestRawKill)
        {
            return newRawKill;
        }

        if (newThreat != bestThreat)
        {
            return newThreat > bestThreat;
        }

        return newIndex < bestIndex;
    }

    private static bool IsStrictlyWorseEnemyAiAttackPick(
        int newScore,
        bool newRawKill,
        int newThreat,
        int newIndex,
        int worstScore,
        bool worstRawKill,
        int worstThreat,
        int worstIndex)
    {
        if (newScore != worstScore)
        {
            return newScore < worstScore;
        }

        if (newRawKill != worstRawKill)
        {
            return !newRawKill && worstRawKill;
        }

        if (newThreat != worstThreat)
        {
            return newThreat < worstThreat;
        }

        return newIndex > worstIndex;
    }

    private CardController SelectEnemyAiUnitAttackTarget(
        CardController attacker,
        List<CardController> restTargets,
        out int bestPickScore,
        bool logResult = true,
        bool verbosePerTargetLines = true,
        List<CardController> eligibleCommandsCache = null)
    {
        bestPickScore = int.MinValue;
        if (attacker == null || restTargets == null || restTargets.Count == 0)
        {
            return null;
        }

        List<CardController> eligibleCommands = eligibleCommandsCache ?? CollectEligibleEnemyHandCommandsForEnemyAiSim();
        CardController best = null;
        int bestScore = int.MinValue;
        bool bestRawKill = false;
        int bestThreat = int.MinValue;
        int bestIndex = int.MaxValue;
        CardController worst = null;
        int worstScore = int.MaxValue;
        bool worstRawKill = false;
        int worstThreat = int.MaxValue;
        int worstIndex = int.MinValue;
        const string enemyAiUnitAttackPickLogTag = "[EnemyAiUnitAttackPick]";
        System.Text.StringBuilder pickLog = new System.Text.StringBuilder(restTargets.Count * 200);
        pickLog.Append(enemyAiUnitAttackPickLogTag).Append(" phase:AfterPreAttackSim_DecisionLog");
        if (!verbosePerTargetLines)
        {
            pickLog.Append(" mode:summaryForShieldCompare");
        }

        pickLog.Append(" attacker:").Append(attacker.Data.cardName).Append("(id:").Append(attacker.Data.id).Append(") eligibleOnActionHandCmds:")
            .Append(eligibleCommands.Count).AppendLine();

        for (int i = 0; i < restTargets.Count; i++)
        {
            CardController t = restTargets[i];
            if (t == null || t.Data == null)
            {
                continue;
            }

            int sc = ScoreEnemyAttackPlayerUnitTarget(attacker, t, eligibleCommands, out string line);
            if (verbosePerTargetLines)
            {
                pickLog.Append("  ").Append(line).AppendLine();
            }

            int rawPlayerHpAfter = Mathf.Max(0, t.CurrentHp - attacker.CurrentPower);
            bool rawKill = rawPlayerHpAfter <= 0;
            int threat = t.CurrentPower * 2 - t.CurrentHp;
            if (best == null
                || IsBetterEnemyAiAttackPick(sc, rawKill, threat, i, bestScore, bestRawKill, bestThreat, bestIndex))
            {
                best = t;
                bestScore = sc;
                bestRawKill = rawKill;
                bestThreat = threat;
                bestIndex = i;
            }

            if (worst == null
                || IsStrictlyWorseEnemyAiAttackPick(sc, rawKill, threat, i, worstScore, worstRawKill, worstThreat, worstIndex))
            {
                worst = t;
                worstScore = sc;
                worstRawKill = rawKill;
                worstThreat = threat;
                worstIndex = i;
            }
        }

        if (best != null)
        {
            pickLog.Append("  bestMove:").Append(best.Data.cardName).Append("(id:").Append(best.Data.id).Append(") score:")
                .Append(bestScore).AppendLine();
        }
        else
        {
            pickLog.AppendLine("  bestMove:(none)");
        }

        if (worst != null)
        {
            pickLog.Append("  worstMove:").Append(worst.Data.cardName).Append("(id:").Append(worst.Data.id).Append(") score:")
                .Append(worstScore).AppendLine();
        }
        else
        {
            pickLog.AppendLine("  worstMove:(none)");
        }

        if (best != null && worst != null && ReferenceEquals(best, worst))
        {
            pickLog.AppendLine(
                "  note:bestMove と worstMove が同一スコア・同一カードなのは、REST 攻撃候補が 1 体しかないため（ベストもワーストもその 1 体）。");
        }
        else if (best != null && worst != null && bestScore == worstScore)
        {
            pickLog.AppendLine(
                "  note:スコア同値で別カード。タイブレーク: best=有利側ルール→同点なら若いスロット index、worst=不利側→同点なら遅い index。");
        }

        if (best != null)
        {
            pickLog.Append("  => chosen(sameAsBestMove):").Append(best.Data.cardName).Append("(id:").Append(best.Data.id).Append(") bestScore:")
                .Append(bestScore).AppendLine();
        }
        else
        {
            pickLog.AppendLine("  => chosen:(none)");
        }

        if (best != null && worst != null)
        {
            pickLog.Insert(
                enemyAiUnitAttackPickLogTag.Length,
                " summaryLine: bestMove:" + best.Data.cardName + "(id:" + best.Data.id + ") score:" + bestScore + " | worstMove:"
                + worst.Data.cardName + "(id:" + worst.Data.id + ") score:" + worstScore);
        }
        else if (best != null)
        {
            pickLog.Insert(
                enemyAiUnitAttackPickLogTag.Length,
                " summaryLine: bestMove:" + best.Data.cardName + "(id:" + best.Data.id + ") score:" + bestScore + " | worstMove:(none)");
        }

        if (best != null)
        {
            bestPickScore = bestScore;
        }

        if (logResult)
        {
            Debug.Log(pickLog.ToString());
        }

        return best;
    }

    void ExcueteEndTurn()
    {
        ClearStaleAttackAndShieldFlagsForEndTurn();
        if (ShouldBlockOnlineLocalPlayDueToOnAction())
        {
            Debug.LogWarning("[OnlineBattle] Stale OnAction wait blocked EndTurn — clearing and retrying.");
            CloseAllOnlineActionStepUi();
        }

        if (isEndTurnFlowRunning || isEnemyMainPhaseCoroutineRunning || IsBattleFlowBlockingTurnProgress())
        {
            Debug.LogWarning(
                $"[OnlineBattle] EndTurn skipped. endTurnRunning:{isEndTurnFlowRunning} "
                + $"liveShield:{IsLiveShieldBreakInProgress()} blocking:{IsBattleFlowBlockingTurnProgress()}");
            return;
        }

        StartCoroutine(ExecuteEndTurnCoroutine());
    }

    private void OnEndTurnButtonClicked()
    {
        if (!IsLocalOnlineTurn())
        {
            Debug.Log("[OnlineBattle] Wait for your turn.");
            return;
        }

        if (IsLiveShieldBreakInProgress())
        {
            Debug.Log("[OnlineBattle] End Turn ignored — shield break / attack handshake still running.");
            return;
        }

        ClearStaleAttackAndShieldFlagsForEndTurn();
        if (ShouldBlockOnlineLocalPlayDueToOnAction())
        {
            Debug.LogWarning("[OnlineBattle] Clearing stale OnAction wait so EndTurn can proceed.");
            CloseAllOnlineActionStepUi();
        }

        ChangePhase(BattlePhase.EndTurn);
    }

    /// <summary>OnAction / 攻撃フロー / シールド処理など、ターン進行を止める UI・処理が走っているか。</summary>
    private bool IsBattleFlowBlockingTurnProgress()
    {
        if (isMatchFinished)
        {
            return false;
        }

        return isOnActionPopupOpen
            || isEndPhaseHandLimitDiscardInProgress
            || IsOnPlayedEffectResolving
            || _isActionStepCommandResolving
            || _activeResourcePaymentOverlay != null
            || _activeOnActionCommandRevealRoot != null
            || _activeHandDiscardRevealRoot != null
            || isAttackedSidePanelOpen
            || isActionThinkPauseOpen
            || isMulliganPromptOpen
            || isMulliganThinkPauseOpen
            || isOnlineEffectThinkPauseOpen
            || isOnlineDiscardThinkPauseOpen
            || isOnlineOpponentCardConfirmWaitOpen
            || ShouldBlockOnlineLocalPlayDueToOnAction()
            || isOnlineShieldBreakThinkPauseOpen
            || isShieldBreakFlowOpen
            || shieldBreakQueueRunning
            || isShieldAttackResolving
            || attackFlowStrikeKind != AttackFlowStrikeKind.None
            || pendingUnitAttackAttacker != null
            || pendingOnAttackEffectResolvedAttacker != null;
    }

    /// <summary>シールド破壊の握手・バースト解決が実処理中か。残留フラグとは区別する。</summary>
    private bool IsLiveShieldBreakInProgress()
    {
        return isShieldAttackResolving
            || _pendingOnlineShieldBreakRequestId > 0
            || isOnlineShieldBreakThinkPauseOpen
            || shieldBreakQueueRunning
            || pendingShieldBreakBatches.Count > 0;
    }

    /// <summary>
    /// 攻撃／シールド破壊が終わったあとに残ったフラグだけ消す。
    /// 進行中の握手は絶対に切らない（切ると End 不能とフリーズになる）。
    /// </summary>
    private void ClearStaleAttackAndShieldFlagsForEndTurn()
    {
        if (IsLiveShieldBreakInProgress())
        {
            return;
        }

        if (attackFlowStrikeKind != AttackFlowStrikeKind.None
            || pendingUnitAttackAttacker != null
            || pendingOnAttackEffectResolvedAttacker != null
            || attackFlowAttackerUnit != null
            || attackFlowDeclaredDefenderUnit != null)
        {
            Debug.LogWarning("[Battle] Clearing leftover attack-flow flags before End Turn.");
        }

        pendingUnitAttackAttacker = null;
        pendingOnAttackEffectResolvedAttacker = null;
        // ターン終了 OnAction に前回攻撃の攻防ペアが残ると GD06-001 被攻撃ドローが誤発火する。
        ClearAttackFlowContext();

        if (isShieldBreakFlowOpen)
        {
            ForceClearStaleShieldBreakStateForTurnProgress();
        }
    }

    private IEnumerator WaitForBattleFlowIdleCoroutine()
    {
        while (IsBattleFlowBlockingTurnProgress())
        {
            yield return null;
        }
    }

    /// <summary>
    /// ターン終了直前の Idle 待ち。OnAction 相手待ちの残留などで永久停止しないよう上限を設ける。
    /// </summary>
    private IEnumerator WaitForBattleFlowIdleBeforeEndTurnCoroutine()
    {
        const float idleTimeoutSeconds = 8f;
        float deadline = Time.realtimeSinceStartup + idleTimeoutSeconds;
        while (IsBattleFlowBlockingTurnProgress() && Time.realtimeSinceStartup < deadline)
        {
            yield return null;
        }

        if (!IsBattleFlowBlockingTurnProgress())
        {
            yield break;
        }

        Debug.LogWarning(
            $"[OnlineBattle] Battle flow still blocking before end turn after {idleTimeoutSeconds}s — clear stale waits.");
        if (ShouldBlockOnlineLocalPlayDueToOnAction())
        {
            CloseAllOnlineActionStepUi();
        }

        // それでも攻撃フロー等で残る場合はこれ以上待たずターン終了へ進む。
        float softDeadline = Time.realtimeSinceStartup + 2f;
        while (IsBattleFlowBlockingTurnProgress() && Time.realtimeSinceStartup < softDeadline)
        {
            yield return null;
        }
    }

    private void ReleaseOnActionPopupState(GameObject root)
    {
        if (activeOnActionPopupRoot == root)
        {
            activeOnActionPopupRoot = null;
        }

        isOnActionPopupOpen = false;
    }

    private IEnumerator ExecuteEndTurnCoroutine()
    {
        isEndTurnFlowRunning = true;
        try
        {
            yield return WaitForShieldBreakFlowCompleteCoroutine(8f);
            if (IsLiveShieldBreakInProgress())
            {
                Debug.LogWarning("[OnlineBattle] End turn aborted — shield break handshake still running.");
                yield break;
            }

            ClearStaleAttackAndShieldFlagsForEndTurn();
            // 前回の OnAction 待ちフラグ残留で Idle 待ちが永久化しないよう、タイムアウト付きで待つ。
            yield return WaitForBattleFlowIdleBeforeEndTurnCoroutine();
        pendingUnitAttackAttacker = null;
        pendingOnAttackEffectResolvedAttacker = null;
        PlayerType endingTurnSide = currentPlayerType;
        bool waitingForClose = false;
            bool startedOnActionStep = TryRunTurnEndOnActionPhases(endingTurnSide, () => waitingForClose = false);
        if (startedOnActionStep)
        {
            waitingForClose = true;
                const float turnEndActionStepTimeoutSeconds = 45f;
                float actionStepDeadline = Time.realtimeSinceStartup + turnEndActionStepTimeoutSeconds;
                yield return new WaitUntil(() =>
                    !waitingForClose || Time.realtimeSinceStartup >= actionStepDeadline);
                if (waitingForClose)
                {
                    ForceCompleteActionStepSessionForTimeout(
                        $"turn end action step exceeded {turnEndActionStepTimeoutSeconds}s");
                    waitingForClose = false;
                }
        }

        ApplyTurnEndRepairForAllInPlayUnits();
            ApplyTurnEndActivateResourceBonusesForSide(endingTurnSide);
            ClearTemporaryTurnEndRepairBonusesForAllInPlay();
            // アクション → リペアのあと、手札上限（10枚）まで捨てる（捨て札は相手に公開）
            yield return CoEnforceEndPhaseHandSizeLimit(endingTurnSide);
            // オンラインは手番側だけここで解決し、相手側は相手クライアントが選ぶ。
            yield return CoResolveGd04069EndPhaseActivates(endingTurnSide, includeOtherSide: !IsOnlineBattle());
        TriggerAllTimedEffectsForSide(endingTurnSide, EffectTiming.OnTurnEnd);
        yield return new WaitUntil(() => _unitActivatedByEffectWatchRunning <= 0);
        ClearPilotMountedThisTurnForSide(endingTurnSide);
        // ターン終了時は盤面全体の「ターン終了で切れる補正」を解除する。
        ClearTimedStatModifiersForAllInPlayCards(EffectDuration.UntilEndOfTurn);
        ClearAttackActiveEnemyGrants(EffectDuration.UntilEndOfTurn);
        ClearNotDirectAttackGrants(EffectDuration.UntilEndOfTurn);
            ClearCannotBeChosenAsAttackGrants(EffectDuration.UntilEndOfTurn);
        ClearForcedAttackTargetUntilEndOfTurnGrants();
            ClearFirstStrikeGrants(EffectDuration.UntilEndOfTurn);
            ClearHighMobilityUntilEndOfTurnGrantsForAllInPlayUnits();
            ClearBattleDamageImmunityUntilEndOfTurnGrantsForAllInPlayUnits();
            ClearIgnoreEnemyUnitEffectDamageUntilEndOfTurnForAllInPlayUnits();
            ClearBreachUntilEndOfTurnGrantsForAllInPlayUnits();
            ClearSuppressUntilEndOfTurnGrantsForAllInPlayUnits();
            ClearCopiedKeywordsUntilEndOfTurnForAllInPlayUnits();
            ClearGd07TurnGrantsForAllInPlayUnits();
            ClearTurnBattleDamageRedirects();
            ClearPreventAllyDestroyByEnemyEffectUntilEot();
            ClearShieldAreaEnemyEffectDamageReduction(OpponentSide(endingTurnSide));
            ClearOwnerSpecialMoveCommandActivatedThisTurn(endingTurnSide);
            ClearOwnerAllyBattleDamageKillFeaturesThisTurn(endingTurnSide);
            ClearOwnerActivatedResourceByEffectThisTurn(endingTurnSide);
            ClearAllOwnerDrewWithEffectThisTurn();
            ClearGd04069UnitEffectPayments();
            ClearGd04100UsesThisTurn();
            ClearGd04129UsesThisTurn();
            ClearObservedUnitWatches();
            ForceClearEffectChainObservationScope();
        DumpTurnResourceUsageLogs(endingTurnSide, "end turn");
        NotifyLocalPlayerEndedTurn();

        // プレイヤーとエネミーのターンを切り替える
        currentPlayerType = (currentPlayerType == PlayerType.Player) ? PlayerType.Enemy : PlayerType.Player;
            if (currentPlayerType != PlayerType.Player)
            {
                _onlineLocalTurnSequenceStarted = false;
            }
            if (IsTestPlayBattle())
            {
                ApplyTestPlayBoardPerspective(currentPlayerType);
            }

            ExpireUntilEndOfBattleModifiersAtTurnStart();
        RefreshAllFieldOwnerTurnPassives();
        AdvanceRuleToNextTurnStart();
        UpdateEndTurnButtonVisibility();

        Debug.Log("エンドフェイズの処理を実行します。");
        ChangePhase(BattlePhase.StartTurn);
        }
        finally
        {
        isEndTurnFlowRunning = false;
        }
    }

    // Update is called once per frame
    void Update()
    {
        SyncLiveHandCountDisplays();
    }

    private Gundam2024RuleScript.PlayerSide ToRuleSide(PlayerType type)
    {
        return type == PlayerType.Player
            ? Gundam2024RuleScript.PlayerSide.Player
            : Gundam2024RuleScript.PlayerSide.Enemy;
    }

    private void ReconcileShieldStateWithZone(Gundam2024RuleScript.PlayerSide side, bool force = false)
    {
        if (gundamRule == null || (!force && (shieldBreakQueueRunning || isShieldBreakFlowOpen)))
        {
            return;
        }

        CardGameRule rule = side == Gundam2024RuleScript.PlayerSide.Player ? cardGameRule : enemyCardGameRule;
        if (rule == null)
        {
            return;
        }

        // 未登録 UI の破棄はシールド破壊コミット後専用。通常 Sync では枚数合わせのみ行う
        // （破壊処理中のカードやバースト配備元を誤って消さない）。
        gundamRule.SyncShieldCountFromZone(side, rule.GetShieldZoneCardCount());
    }

    private void SyncResourceViewsFromRule(Gundam2024RuleScript.PlayerSide side)
    {
        CardGameRule targetRule = side == Gundam2024RuleScript.PlayerSide.Player ? cardGameRule : enemyCardGameRule;
        Gundam2024RuleScript.PlayerState state = side == Gundam2024RuleScript.PlayerSide.Player ? gundamRule.Player : gundamRule.Enemy;
        if (targetRule == null || state == null)
        {
            return;
        }

        // 相手盤 180° 時もレスト向きがずれないよう、毎回フリップ状態を取り直してから描画する
        targetRule.RefreshResourceBoardFlipState();
        targetRule.ApplyExternalResourceState(
            state.TotalLevel,
            state.resource,
            state.exResource,
            state.restedExResource);
        ReconcileShieldStateWithZone(side);
        int shieldDisplayCount = targetRule.GetShieldZoneCardCount();
        targetRule.SetShieldCountDisplay(shieldDisplayCount);
        SyncBaseZoneHeaderDisplay(side);
        targetRule.RefreshHandCountDisplay();

        if (side == Gundam2024RuleScript.PlayerSide.Player)
        {
            if (PlayerlevelText != null)
        {
            PlayerlevelText.text = $"LV:{state.TotalLevel}";
            }

            if (PlayerresourcePointText != null)
            {
            PlayerresourcePointText.text = state.resource.ToString();
            }

            if (ExresourcePointText != null)
            {
                ExresourcePointText.text = state.restedExResource > 0
                    ? $"{state.exResource}（レスト{state.restedExResource}）"
                    : state.exResource.ToString();
            }
        }
    }

    /// <summary>
    /// リソース支払い・戻し・配置など state 変更後の共通処理。
    /// ローカルUIを即更新し、自分側ならオンライン相手へ残リソースを送る（トークンレスト表示）。
    /// </summary>
    private void AfterLocalResourceChanged(Gundam2024RuleScript.PlayerSide side)
    {
        SyncResourceViewsFromRule(side);
        if (side == Gundam2024RuleScript.PlayerSide.Player)
        {
            NotifyLocalPlayerResourceSnapshotAfterCost();
        }
    }

    private void AdvanceRuleToNextTurnStart()
    {
        // どのフェイズ状態からでも安全に次ターン開始へ進める。
        for (int i = 0; i < 6; i++)
        {
            gundamRule.AdvancePhase();
            if (gundamRule.CurrentPhase == Gundam2024RuleScript.TurnPhase.Start)
            {
                break;
            }
        }
    }

    private void SyncAllResourceViewsFromRule()
    {
        SyncResourceViewsFromRule(Gundam2024RuleScript.PlayerSide.Player);
        SyncResourceViewsFromRule(Gundam2024RuleScript.PlayerSide.Enemy);
    }

    /// <summary>
    /// カード効果の共通入口: EXリソース増減を適用してUIを同期する。
    /// amount が正なら増加、負なら減少。どのカード効果からも呼べる。
    /// </summary>
    public void ApplyCardEffectExResourceDelta(PlayerType target, int amount)
    {
        if (amount == 0 || gundamRule == null)
        {
            return;
        }

        Gundam2024RuleScript.PlayerSide side = ToRuleSide(target);
            gundamRule.AddExResource(side, amount);
        SyncResourceViewsFromRule(side);
        NotifyLocalExResourceDeltaIfNeeded(target, amount);
        Debug.Log($"[Effect] AddExResource delta:{amount} target:{target} side:{side}");

        // 効果で EX を減らす場合は「除外」として監視を保留（呼び出し側または遅延 Flush で解決）
        if (amount < 0)
        {
            EnqueueExResourceRemoved(target, -amount);
            StartCoroutine(FlushPendingExResourceRemovedAndApReducedWatchesCoroutine());
        }
    }

    /// <summary>
    /// <see cref="EffectType.AddExResource"/> を解決する。
    /// value が 0 以下なら 1 枚追加。target で付与先プレイヤーを決める。
    /// </summary>
    private void ApplyAddExResourceEffect(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect)
    {
        if (effect == null)
        {
            return;
        }

        int amount = ResolveEffectMagnitude(effect, ownerType, sourceCard);
        if (amount <= 0)
        {
            amount = 1;
        }

        PlayerType targetPlayer = ResolveAddExResourceTargetPlayer(ownerType, effect.target);
        Gundam2024RuleScript.PlayerState beforeState = targetPlayer == PlayerType.Player
            ? gundamRule.Player
            : gundamRule.Enemy;
        int beforeEx = beforeState != null ? beforeState.exResource : 0;
        ApplyCardEffectExResourceDelta(targetPlayer, amount);
        Gundam2024RuleScript.PlayerState afterState = targetPlayer == PlayerType.Player
            ? gundamRule.Player
            : gundamRule.Enemy;
        int afterEx = afterState != null ? afterState.exResource : 0;
        int placed = afterEx - beforeEx;
        if (placed > 0)
        {
            EnqueueExResourcePlaced(targetPlayer, placed);
            StartCoroutine(FlushPendingExResourcePlacedWatchesCoroutine());
        }

        Debug.Log(
            $"[Effect] AddExResource requested:{amount} actual:+{afterEx - beforeEx} "
            + $"(before:{beforeEx} after:{afterEx} max:{gundamRule.MaxExResource}) "
            + $"to:{targetPlayer} by cardId:{sourceCard?.Data?.id} owner:{ownerType}");
    }

    private static PlayerType ResolveAddExResourceTargetPlayer(PlayerType ownerType, TargetType target)
    {
        if (target == TargetType.EnemyPlayer)
        {
            return ownerType == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
        }

        // SelfPlayer / Self / 未指定などは効果オーナー側
        return ownerType;
    }

    /// <summary>Draw の対象。EnemyPlayer だけ相手側、それ以外は効果オーナー側。</summary>
    private static PlayerType ResolveDrawRecipient(PlayerType ownerType, EffectData effect)
    {
        if (effect != null && effect.target == TargetType.EnemyPlayer)
        {
            return OpponentSide(ownerType);
        }

        return ownerType;
    }

    /// <summary>
    /// <see cref="EffectType.DeployExBase"/>：自分のシールドエリアに EXベースを1つ配備する。
    /// ベース枠に既存のベース（カード／EX）がある場合はルール上1枚制限のため先に破壊／除去し、
    /// その後ポイントを上限（既定3）まで満たす。
    /// </summary>
    private void ApplyDeployExBaseEffect(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect)
    {
        if (effect == null || gundamRule == null)
        {
            return;
        }

        PlayerType targetPlayer = ResolveAddExResourceTargetPlayer(ownerType, effect.target);
        Gundam2024RuleScript.PlayerSide side = ToRuleSide(targetPlayer);
        Gundam2024RuleScript.PlayerState state = GetRuleState(side);
        if (state == null)
        {
            return;
        }

        CardGameRule ownerRule = GetCardRuleForRuleSide(side);
        bool replacedBaseLayer = HadActiveBaseLayerBeforeDeploy(targetPlayer, ownerRule);
        // 出資者等：既存ベースカードがあればトラッシュし、EX 数値もいったんクリアしてから配備する
        DestroyExistingBaseLayerBeforeDeploy(targetPlayer, ownerRule, incomingCard: null);

        int cap = ResolveEffectMagnitude(effect, ownerType, sourceCard);
        if (cap <= 0)
        {
            cap = exBaseData != null && exBaseData.startingPoints > 0
                ? exBaseData.startingPoints
                : 3;
        }

        int before = state.exBase;
        // 既存ベース除去後は新規 EX ベースとして上限まで満たす（加算ではない）
        int after = Mathf.Clamp(cap, 0, cap);
        gundamRule.SetExBasePoints(side, after);
        SyncBaseZoneHeaderDisplay(side);
        NotifyLocalDeployExBaseSynced(targetPlayer);

        Debug.Log(
            $"[Effect] DeployExBase fill-to-cap:{cap} exBase:{before}->{after} to:{targetPlayer} "
            + $"replacedBase:{replacedBaseLayer} by cardId:{sourceCard?.Data?.id} owner:{ownerType}");
        RefreshAllFieldOwnerTurnPassives();
    }

    /// <summary>SendCardToTrash の非同期パイプライン（OnDestroyed / Look UI 等）が未完了の件数。</summary>
    private int _pendingSendToTrashPipelines;

    /// <summary>
    /// アクションタイミングのコマンド了承 UI 表示中は破壊時効果（Look／手札回収等）を保留する。
    /// OK 押下でホールド解除 → 保留分をフラッシュする（レイテンシー）。
    /// </summary>
    private int _onDestroyedLatencyHoldCount;

    private readonly List<System.Action> _deferredOnDestroyedResolutions = new List<System.Action>();

    /// <summary>
    /// 破壊を宣言した瞬間が所有者のターンだったか。
    /// 了承待ちで破壊時効果が後から解決されても、印刷の「自分のターン中」は破壊時点で見る。
    /// </summary>
    private readonly Dictionary<EntityId, bool> _destroyDeclaredDuringOwnerTurn = new Dictionary<EntityId, bool>();

    /// <summary>
    /// 【破壊時】パイロット効果の「このユニットの Lv 以下」比較用。
    /// 搭乗切り離し後も破壊されたホストの実効値を参照する（GD03-099 エマ・シーン等）。
    /// </summary>
    private CardController _onDestroyedStatCompareHost;

    /// <summary>
    /// 破壊時 Look・コマンド確認など、プレイヤー選択 UI が開いている／トラッシュ解決中か。
    /// この間は非選択側の進行を止める。
    /// </summary>
    private bool HasBlockingChoiceOrTrashUi()
    {
        // isOnActionPopupOpen はコマンド確認中も true になるため、Wait ではトラッシュ／Look／公開 UI だけ見る
        // ただしシールド破壊公開・バースト Yes/No は攻撃再開より必ず先に完了させる
        return _pendingSendToTrashPipelines > 0
            || _deferredOnDestroyedResolutions.Count > 0
            || HasPendingRemoteOnDestroyedResolution
            || _pendingOnlineOpponentUnitPickRequestId > 0
            || _unitPilotEffectOrderUiOpen
            || _effectChoiceUiOpen
            || _battleZoneCapUiOpen
            || isOnlineDiscardThinkPauseOpen
            || _activeLookDeckPopupRoot != null
            || _activeHandDiscardRevealRoot != null
            || _activeOnActionCommandRevealRoot != null
            || IsShieldBreakBurstUiPending()
            || _apReducedWatchResolving
            || _effectDamageTakenWatchResolving
            || _allyUnitEffectDamageWatchResolving
            || _argamaAfterDamageStepResolving;
    }

    private IEnumerator WaitUntilBlockingChoiceOrTrashUiCleared(float timeoutSeconds = -1f)
    {
        // SendCardToTrash が同フレームで同期完了する場合も、Look 開始を1フレ待つ
        yield return null;
        if (timeoutSeconds <= 0f)
        {
            yield return new WaitUntil(() => !HasBlockingChoiceOrTrashUi());
            yield break;
        }

        float deadline = Time.realtimeSinceStartup + timeoutSeconds;
        while (HasBlockingChoiceOrTrashUi() && Time.realtimeSinceStartup < deadline)
        {
            yield return null;
        }

        if (HasBlockingChoiceOrTrashUi())
        {
            Debug.LogWarning(
                $"[Battle] Blocking choice/trash UI still open after {timeoutSeconds}s — continuing attack flow.");
        }
    }

    private void NoteDestroyDeclaredDuringOwnerTurn(CardController card, PlayerType ownerType)
    {
        if (card == null)
        {
            return;
        }

        _destroyDeclaredDuringOwnerTurn[card.GetEntityId()] = IsOwnerTurnForEffectActivation(ownerType);
    }

    private bool ResolveDestroyDeclaredDuringOwnerTurn(CardController card, PlayerType ownerType)
    {
        if (card != null
            && _destroyDeclaredDuringOwnerTurn.TryGetValue(card.GetEntityId(), out bool declaredDuringOwnerTurn))
        {
            return declaredDuringOwnerTurn;
        }

        return IsOwnerTurnForEffectActivation(ownerType);
    }

    private void ClearDestroyDeclaredDuringOwnerTurn(CardController card)
    {
        if (card == null)
        {
            return;
        }

        _destroyDeclaredDuringOwnerTurn.Remove(card.GetEntityId());
    }

    private void BeginOnDestroyedLatencyHold()
    {
        _onDestroyedLatencyHoldCount++;
    }

    private void EndOnDestroyedLatencyHold()
    {
        if (_onDestroyedLatencyHoldCount <= 0)
        {
            return;
        }

        _onDestroyedLatencyHoldCount--;
        if (_onDestroyedLatencyHoldCount == 0)
        {
            FlushDeferredOnDestroyedResolutions();
        }
    }

    private void FlushDeferredOnDestroyedResolutions()
    {
        if (_deferredOnDestroyedResolutions.Count == 0)
        {
            return;
        }

        List<System.Action> pending = new List<System.Action>(_deferredOnDestroyedResolutions);
        _deferredOnDestroyedResolutions.Clear();
        Debug.Log($"[OnDestroyed][Latency] flush deferred resolutions count:{pending.Count}");
        for (int i = 0; i < pending.Count; i++)
        {
            pending[i]?.Invoke();
        }
    }

    /// <summary>
    /// コマンド了承 OK 待ち中は破壊時効果を保留し、OK 後に Look／回収を実行する。
    /// </summary>
    private void RunOrDeferOnDestroyedEffects(
        CardController cardController,
        PlayerType ownerType,
        System.Action onComplete)
    {
        if (ShouldSkipAutomaticEffectsInTestPlay())
        {
            onComplete?.Invoke();
            return;
        }

        if (_onDestroyedLatencyHoldCount > 0)
        {
            string cardName = cardController != null && cardController.Data != null
                ? cardController.Data.cardName
                : "(null)";
            Debug.Log(
                $"[OnDestroyed][Latency] defer until command ack OK: {cardName} hold:{_onDestroyedLatencyHoldCount}");
            _deferredOnDestroyedResolutions.Add(
                () => TriggerOnDestroyedEffects(cardController, ownerType, onComplete, destroyedBy: null));
            return;
        }

        TriggerOnDestroyedEffects(cardController, ownerType, onComplete);
    }

    /// <summary>ユニット破壊時、搭乗パイロットと双方に効果があれば順番選択してから解決する。</summary>
    private void RunOrDeferUnitAndPilotOnDestroyedEffects(
        CardController unit,
        CardController detachedPilot,
        PlayerType ownerType,
        System.Action onComplete,
        CardController destroyedBy = null,
        bool destroyedUnitWasLinked = false)
    {
        if (_onDestroyedLatencyHoldCount > 0)
        {
            string cardName = unit != null && unit.Data != null ? unit.Data.cardName : "(null)";
            Debug.Log(
                $"[OnDestroyed][Latency] defer unit+pilot until command ack OK: {cardName} "
                + $"hold:{_onDestroyedLatencyHoldCount}");
            _deferredOnDestroyedResolutions.Add(
                () => TriggerUnitAndPilotOnDestroyedEffects(
                    unit,
                    detachedPilot,
                    ownerType,
                    onComplete,
                    destroyedBy,
                    destroyedUnitWasLinked));
            return;
        }

        TriggerUnitAndPilotOnDestroyedEffects(
            unit,
            detachedPilot,
            ownerType,
            onComplete,
            destroyedBy,
            destroyedUnitWasLinked);
    }

    private void TriggerUnitAndPilotOnDestroyedEffects(
        CardController unit,
        CardController detachedPilot,
        PlayerType ownerType,
        System.Action onComplete,
        CardController destroyedBy = null,
        bool destroyedUnitWasLinked = false)
    {
        List<TimedEffectData> unitBlocks = CollectOnDestroyedTimedBlocks(
            unit,
            ownerType,
            destroyedBy,
            detachedPilot,
            destroyedHostUnit: null,
            destroyedUnitWasLinkedHint: destroyedUnitWasLinked);
        List<TimedEffectData> pilotBlocks = CollectOnDestroyedTimedBlocks(
            detachedPilot,
            ownerType,
            destroyedBy,
            detachedMountedPilot: null,
            destroyedHostUnit: unit,
            destroyedUnitWasLinkedHint: destroyedUnitWasLinked);

        if (unitBlocks.Count == 0 && pilotBlocks.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        CardController previousStatHost = _onDestroyedStatCompareHost;
        _onDestroyedStatCompareHost = unit;
        System.Action finish = () =>
        {
            _onDestroyedStatCompareHost = previousStatHost;
            onComplete?.Invoke();
        };

        ResolveUnitPilotEffectOrder(
            ownerType,
            unit,
            detachedPilot,
            unitBlocks,
            pilotBlocks,
            unit != null ? unit.Data : null,
            ordered =>
            {
                if (ordered == null || ordered.Count == 0)
                {
                    finish();
                    return;
                }

                RunOrderedOnDestroyedEntries(ownerType, ordered, 0, finish);
            });
    }

    private void RunOrderedOnDestroyedEntries(
        PlayerType ownerType,
        List<UnitPilotEffectOrderEntry> ordered,
        int index,
        System.Action onComplete)
    {
        if (ordered == null || index >= ordered.Count)
        {
            onComplete?.Invoke();
            return;
        }

        UnitPilotEffectOrderEntry entry = ordered[index];
        if (entry == null || entry.Source == null || entry.Blocks == null || entry.Blocks.Count == 0)
        {
            RunOrderedOnDestroyedEntries(ownerType, ordered, index + 1, onComplete);
            return;
        }

        Debug.Log(
            $"[OnDestroyed] 順番解決 #{index + 1}: "
            + $"{(entry.Source.Data != null ? entry.Source.Data.cardName : "?")} "
            + $"blocks:{entry.Blocks.Count}");
        RunOnDestroyedTimedBlocks(
            entry.Source,
            ownerType,
            entry.Blocks,
            0,
            () => RunOrderedOnDestroyedEntries(ownerType, ordered, index + 1, onComplete));
    }

    private void SendCardToTrash(
        CardController cardController,
        PlayerType ownerType,
        CardController destroyedBy = null,
        bool destroyedByBattleDamage = false,
        bool destroyedByEffectDamage = false)
    {
        if (cardController == null || cardController.Data == null)
        {
            return;
        }

        if (unitsPendingSendToTrash.Contains(cardController))
        {
            return;
        }

        unitsPendingSendToTrash.Add(cardController);
        _pendingSendToTrashPipelines++;
        NoteDestroyDeclaredDuringOwnerTurn(cardController, ownerType);

        PruneObservedUnitWatchesOnCardRemoved(cardController);

        if (attackFlowBlockRedirectUnit != null
            && cardController == attackFlowBlockRedirectUnit
            && cardController.Data != null
            && cardController.Data.IsUnitLike())
        {
            LogArgamaShieldBlockCloseCombatDebug(
                "SendCardToTrash_Blocker",
                "blocker entering trash pipeline",
                attackFlowAttackerUnit,
                cardController);
            MarkBlockExchangeCancelled("Blocker entered trash during block flow.");
        }

        CardController detachedPilot = null;
        bool destroyedUnitWasLinked = false;
        CardData destroyedUnitMountedPilotData = null;
        if (cardController.Data.IsUnitLike() && cardController.MountedPilot != null)
        {
            // パイロット切り離し前にリンク状態と搭乗パイロットを確定（OnEnemyUnitDestroyed 条件用）
            destroyedUnitWasLinked = UnitLinkExtensions.HasValidLinkPilot(
                cardController.Data,
                cardController.MountedPilot);
            destroyedUnitMountedPilotData = cardController.MountedPilot.Data;
            if (destroyedUnitMountedPilotData != null)
            {
                destroyedUnitMountedPilotData.EnsureFeaturesResolved();
            }

            detachedPilot = cardController.DetachMountedPilotWithoutDestroy();
            _onDestroyedPendingDetachedPilot = detachedPilot;
        }

        // 突破は戦闘ダメージ破壊時のみ（公式 Breach）。配備時効果破壊などでは発動しない。
        if (destroyedByBattleDamage
            && TryResolveEnemyUnitKillContext(
                cardController,
                ownerType,
                destroyedBy,
                out CardController breachKiller,
                out PlayerType breachKillerOwner))
        {
            RecordOwnerAllyBattleDamageKillFeaturesThisTurn(breachKiller, breachKillerOwner);
            TryTriggerBreachOnEnemyUnitDestroyed(
                breachKiller,
                breachKillerOwner,
                ownerType,
                destroyedByBattleDamage: true);
        }

        void ContinueAfterOwnerOnDestroyed()
        {
            if (destroyedUnitMountedPilotData == null && detachedPilot != null && detachedPilot.Data != null)
            {
                destroyedUnitMountedPilotData = detachedPilot.Data;
                destroyedUnitMountedPilotData.EnsureFeaturesResolved();
            }

            TriggerOnEnemyUnitDestroyedEffects(
                cardController,
                ownerType,
                destroyedBy,
                destroyedByBattleDamage,
                destroyedByEffectDamage,
                destroyedUnitWasLinked,
                destroyedUnitMountedPilotData,
                () =>
            {
                // 撃破時ドロー判定のあとで搭乗パイロットを墓地へ（OnDestroyed は再実行しない）
                if (detachedPilot != null)
                {
                    if (IsCardInOwnerHand(detachedPilot, ownerType))
                    {
                        _onDestroyedPendingDetachedPilot = null;
                    }
                    else
                    {
                        FinishSendCardToTrash(detachedPilot, ownerType);
                        _onDestroyedPendingDetachedPilot = null;
                    }

                    detachedPilot = null;
                }

                TriggerWhileAttackingEffectDamageDestroyWatch(
                    cardController,
                    ownerType,
                    destroyedByEffectDamage,
                    destroyedBy,
                    () =>
                {
                NotifyDeployedBaseOnAllyEnemyUnitDestroyed(
                    cardController,
                    ownerType,
                    destroyedBy,
                    destroyedByBattleDamage,
                    () =>
                {
                NotifyAllyEnemyUnitDestroyedWatch(
                    cardController,
                    ownerType,
                    destroyedBy,
                    destroyedByBattleDamage,
                    destroyedByEffectDamage,
                    () =>
            {
                if (TryResolveEnemyUnitKillContext(
                        cardController,
                        ownerType,
                        destroyedBy,
                        out CardController killer,
                        out PlayerType killerOwner))
                {
                    TriggerObservedUnitWatchEffects(
                        cardController,
                        ownerType,
                        killer,
                        killerOwner,
                        ObservedUnitTriggerKind.EnemyUnitDestroyed,
                        () => CompleteSendCardToTrashPipeline(cardController, ownerType),
                        destroyedByBattleDamage);
                }
                else
                {
                    CompleteSendCardToTrashPipeline(cardController, ownerType);
                }
                });
                });
                });
            });
        }

        if (ShouldDelegateOnDestroyedToRemoteOwner(ownerType))
        {
            // オンラインの相手所有カードは、選択権を持つ相手クライアントで破壊時効果を解決する。
            ContinueAfterOwnerOnDestroyed();
            return;
        }

        // 自分が破壊時効果を解決するあいだ、相手に effectthink を出して待たせる
        int remoteThinkRequestId = BeginOnlineRemoteEffectThinkForLocalOnDestroyed(
            cardController,
            detachedPilot,
            ownerType);
        RunOrDeferUnitAndPilotOnDestroyedEffects(
            cardController,
            detachedPilot,
            ownerType,
            () =>
            {
                EndOnlineRemoteEffectThinkForLocalOnDestroyed(remoteThinkRequestId);
                ContinueAfterOwnerOnDestroyed();
            },
            destroyedBy,
            destroyedUnitWasLinked);
    }

    private void CompleteSendCardToTrashPipeline(CardController cardController, PlayerType ownerType)
    {
        // OnDestroyed 中に AddSelfToHand 等で既に場から外れている場合は再トラッシュしない
        if (cardController != null && unitsPendingSendToTrash.Contains(cardController))
        {
            FinishSendCardToTrash(cardController, ownerType);
        }

        _pendingSendToTrashPipelines = Mathf.Max(0, _pendingSendToTrashPipelines - 1);
    }

    private bool TryResolveEnemyUnitKillContext(
        CardController destroyedUnit,
        PlayerType destroyedOwner,
        CardController destroyedBy,
        out CardController killer,
        out PlayerType killerOwner)
    {
        killer = null;
        killerOwner = default;
        if (destroyedUnit == null
            || destroyedUnit.Data == null
            || !destroyedUnit.Data.IsUnitLike()
            || destroyedBy == null
            || destroyedBy.Data == null
            || !destroyedBy.Data.IsUnitLike())
        {
            return false;
        }

        killerOwner = ResolveCardOwner(destroyedBy.transform);
        if (killerOwner == destroyedOwner)
        {
            return false;
        }

        killer = destroyedBy;
        return true;
    }

    /// <summary>効果・戦闘でユニットを破壊したとき、キル元として記録するカード（敵ユニット撃破時のみ）。</summary>
    private CardController ResolveUnitKillSourceForTrash(CardController effectSource, CardController destroyedUnit)
    {
        if (effectSource == null
            || destroyedUnit == null
            || effectSource.Data == null
            || destroyedUnit.Data == null
            || !effectSource.Data.IsUnitLike())
        {
            return null;
        }

        PlayerType sourceOwner = ResolveCardOwner(effectSource.transform);
        PlayerType destroyedOwner = ResolveCardOwner(destroyedUnit.transform);
        return sourceOwner != destroyedOwner ? effectSource : null;
    }

    private void FinishSendCardToTrash(CardController cardController, PlayerType ownerType)
    {
        FinalizeRemoveCardFromPlay(
            cardController,
            ownerType,
            sendToTrashZone: cardController != null
                && cardController.Data != null
                && !cardController.Data.LeavesPlayWithoutZone());
    }

    private void RegisterCardInHandLists(CardController card, PlayerType ownerType)
    {
        if (card == null || card.Data == null)
        {
            return;
        }

        if (ownerType == PlayerType.Player)
            {
                playerHandCards.Add(card.Data);
            NotifyLocalPlayerHandDeckSnapshotAfterHandListChange();
            }
        else
        {
            enemyHandCards.Add(card.Data);
        }
    }

    /// <summary>バトルゾーンのユニット（搭乗パイロット含む）をオーナーの手札へ戻す。</summary>
    private bool TryReturnBattleUnitToHand(CardController unit)
    {
        if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || !IsCardOnBattleZone(unit))
        {
            return false;
        }

        if (unit.Data.IsUnitToken())
        {
            return TryVanishBattleUnitTokenFromZone(unit);
        }

        PlayerType ownerType = ResolveCardOwner(unit.transform);
        CardGameRule rule = ownerType == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        if (rule?.HandScrollContent == null)
        {
            return false;
        }

        CardController pilot = unit.DetachMountedPilotWithoutDestroy();
        if (pilot != null)
        {
            TryReturnCardInstanceToHand(pilot, ownerType, rule);
        }

        playerBattleZoneCards.Remove(unit);
        enemyBattleZoneCards.Remove(unit);
        // バースト一時ユニットは手札へ戻す前に印刷タイプ（パイロット等）へ復帰
        unit.TryRestoreFromTemporaryBurstBattleUnit();
        unit.ResetRuntimeStatsFromData();
        unit.CleanupUnitBattleMountVisuals();
        unit.SetAttackFlg(AttackFlg.False);
        unit.SetUnitRestVisual(false);
        unit.RevealShieldFace();

        unit.transform.SetParent(rule.HandScrollContent, false);
        rule.ApplyHandZoneLayoutToCard(unit);

        RegisterCardInHandLists(unit, ownerType);
        TriggerOnHandAutoEffects(unit, ownerType, skipHandZoneCheck: true);
        RefreshAllHandsConditionalOnHandAuto();
        RefreshAllFieldOwnerTurnPassives();
        rule.RefreshHandCountDisplay();
        Debug.Log($"[Bounce] {unit.Data.cardName}(id:{unit.Data.id}) → {ownerType} hand");
        return true;
    }

    private bool TryReturnCardInstanceToHand(CardController card, PlayerType ownerType, CardGameRule rule)
    {
        if (card == null || card.Data == null || rule?.HandScrollContent == null)
        {
            return false;
        }

        playerBattleZoneCards.Remove(card);
        enemyBattleZoneCards.Remove(card);
        card.ResetRuntimeStatsFromData();
        card.CleanupUnitBattleMountVisuals();
        card.SetAttackFlg(AttackFlg.False);
        card.SetUnitRestVisual(false);
        card.RevealShieldFace();
        card.transform.SetParent(rule.HandScrollContent, false);
        rule.ApplyHandZoneLayoutToCard(card);

        RegisterCardInHandLists(card, ownerType);
        TriggerOnHandAutoEffects(card, ownerType, skipHandZoneCheck: true);
        rule.RefreshHandCountDisplay();
        return true;
    }

    /// <summary>直近の Bounce 適用体数（「そうしたなら」後続判定用）。</summary>
    private int _lastBounceAppliedCount;

    /// <summary>直近の Rest 適用体数（「そうしたなら」後続判定用。Gディフェンサー置換も含む）。</summary>
    private int _lastRestAppliedCount;

    /// <summary>直近の Activate 適用数（「そうしたなら」後続判定用。GD03-119 等）。</summary>
    private int _lastActivateAppliedCount;

    private void ApplyBounceEffect(EffectData effect, List<CardController> targets)
    {
        _lastBounceAppliedCount = 0;
        Debug.Log($"[Effect] Bounce applied:{effect.value} target:{effect.target}");
        if (effect == null || targets == null || targets.Count == 0)
        {
            return;
        }

        int limit = effect.value > 0 ? effect.value : targets.Count;
        int applied = 0;
        for (int i = 0; i < targets.Count && applied < limit; i++)
        {
            CardController target = targets[i];
            if (target == null || target.Data == null || !target.Data.IsUnitLike() || !IsCardOnBattleZone(target))
            {
                continue;
            }

            // 攻撃フロー参加者の除去は場から外す前に通知する
            NotifyAttackFlowParticipantRemovedDuringOnAction(target);
            // オンライン同期は場から外す前にキュー（zoneIndex / instanceId を保持するため）。
            QueueOnlineUnitBounce(target);
            // バトルゾーンから手札へ戻すおそらく、発動側の処理。
            if (TryReturnBattleUnitToHand(target))
            {
                applied++;
            }
        }

        _lastBounceAppliedCount = applied;
        if (applied > 0)
        {
            Debug.Log($"[Effect] Bounce applied:{applied} target:{effect.target}");
        }
    }

    private void ApplyRestEffect(
        EffectData effect,
        List<CardController> targets,
        CardController sourceCard = null,
        PlayerType sourceOwner = PlayerType.Player)
    {
        if (effect == null || targets == null || targets.Count == 0)
        {
            return;
        }

        if (!_gDefenserRestReplaceApplying
            && TryBeginGDefenserFriendlyBaseRestReplace(effect, targets, sourceCard, sourceOwner))
        {
            return;
        }

        _lastRestAppliedCount = 0;
        int limit = ResolveRestEffectApplyLimit(effect, targets.Count);
        int applied = 0;
        bool notifyPlayerAllyRestedByOpponent = false;
        bool notifyEnemyAllyRestedByOpponent = false;
        for (int i = 0; i < targets.Count && applied < limit; i++)
        {
            CardController liveTarget = ResolveLiveBattleZoneUnit(targets[i]);
            if (liveTarget == null
                || liveTarget.Data == null
                || liveTarget.CurrentHp <= 0)
            {
                continue;
            }

            bool isBattleUnit = liveTarget.Data.IsUnitLike() && IsCardOnBattleZone(liveTarget);
            bool isDeployedBase = liveTarget.Data.type == Type.Base
                && (IsCardInBaseSlot(liveTarget) || ReferenceEquals(liveTarget, sourceCard));
            if (!isBattleUnit && !isDeployedBase)
            {
                continue;
            }

            if (TryApplyRestToUnit(liveTarget))
            {
                QueueOnlineUnitRest(liveTarget);
                applied++;
                PlayerType restOwner = ResolveCardOwner(liveTarget.transform);
                StartCoroutine(CoNotifyUnitRestedByEffect(liveTarget, restOwner));
                if (ShouldNotifyAllyUnitRestedByOpponentEffect(sourceOwner, restOwner))
                {
                    if (restOwner == PlayerType.Player)
                    {
                        notifyPlayerAllyRestedByOpponent = true;
                    }
                    else
                    {
                        notifyEnemyAllyRestedByOpponent = true;
                    }
                }
            }
        }

        _lastRestAppliedCount = applied;
        if (applied > 0)
        {
            Debug.Log($"[Effect] Rest applied:{applied} target:{effect.target} by cardId:{sourceCard?.Data?.id} owner:{sourceOwner}");
        }

        if (notifyPlayerAllyRestedByOpponent)
        {
            NotifyAllyUnitRestedByOpponentEffect(PlayerType.Player);
        }

        if (notifyEnemyAllyRestedByOpponent)
        {
            NotifyAllyUnitRestedByOpponentEffect(PlayerType.Enemy);
        }
    }

    /// <summary>
    /// Rest の適用体数上限。複数手動選択時は選んだ体数すべて REST（value は単体選択時の上限）。
    /// </summary>
    private static int ResolveRestEffectApplyLimit(EffectData effect, int selectedCount)
    {
        if (effect == null || selectedCount <= 0)
        {
            return 0;
        }

        if (effect.selectionMode.IsMultipleUnitPickMode())
        {
            return selectedCount;
        }

        return effect.value > 0 ? Mathf.Min(effect.value, selectedCount) : selectedCount;
    }

    /// <summary>手動選択 UI 後もバトルゾーン上の現行インスタンスへ解決する。</summary>
    private CardController ResolveLiveBattleZoneUnit(CardController unit)
    {
        if (unit == null)
        {
            return null;
        }

        if (IsCardOnBattleZone(unit))
        {
            return unit;
        }

        int instanceId = unit.BattleInstanceId;
        if (instanceId <= 0)
        {
            return unit;
        }

        if (playerBattleZoneCards != null)
        {
            for (int i = 0; i < playerBattleZoneCards.Count; i++)
            {
                CardController candidate = playerBattleZoneCards[i];
                if (candidate != null && candidate.BattleInstanceId == instanceId)
                {
                    return candidate;
                }
            }
        }

        if (enemyBattleZoneCards != null)
        {
            for (int i = 0; i < enemyBattleZoneCards.Count; i++)
            {
                CardController candidate = enemyBattleZoneCards[i];
                if (candidate != null && candidate.BattleInstanceId == instanceId)
                {
                    return candidate;
                }
            }
        }

        return unit;
    }

    private void ApplyGrantAttackFlagEffect(EffectData effect, PlayerType ownerType, List<CardController> targets)
    {
        if (effect == null || effect.type != EffectType.GrantAttackFlag || targets == null || targets.Count == 0)
        {
            return;
        }

        int magnitude = effect.value;
        int limit = effect.GetGrantAttackFlagCount(magnitude > 0 ? magnitude : 1);
        int applied = 0;
        for (int i = 0; i < targets.Count && applied < limit; i++)
        {
            CardController target = targets[i];
            if (target == null || target.Data == null || !target.Data.IsUnitLike() || target.CurrentHp <= 0)
            {
                continue;
            }

            if (!effect.MatchesSelectableBattleZoneTarget(target))
            {
                continue;
            }

            if (target.AttackFlgState == AttackFlg.True)
            {
                continue;
            }

            target.SetAttackFlg(AttackFlg.True);
            applied++;
            Debug.Log(
                $"[Effect] GrantAttackFlag → {target.Data.cardName}(id:{target.Data.id}) owner:{ownerType}");
        }

        if (applied > 0)
        {
            Debug.Log($"[Effect] GrantAttackFlag applied:{applied} target:{effect.target}");
        }
    }

    private void ApplyDestroyEffect(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect,
        List<CardController> targets)
    {
        if (effect == null || targets == null || targets.Count == 0)
        {
            return;
        }

        int limit = effect.value > 0 ? effect.value : targets.Count;
        int applied = 0;
        for (int i = 0; i < targets.Count && applied < limit; i++)
        {
            CardController target = targets[i];
            if (target == null || target.Data == null || target.CurrentHp <= 0)
            {
                continue;
            }

            if (effect.AllowsEnemyUnitOrBaseAsBattleTarget()
                && target.Data.type == Type.Base)
            {
                if (!IsCardControllerInstanceValid(target))
                {
                    continue;
                }

                PlayerType baseOwner = ResolveDeployedBaseOwner(target);
                CardGameRule baseOwnerRule = GetCardRuleForRuleSide(ToRuleSide(baseOwner));
                WithZoneSyncSuppressed(() => SendDeployedBaseToTrash(target, baseOwner, baseOwnerRule));
                QueueOnlineDestroyDeployedBase(baseOwner);
                if (baseOwner == PlayerType.Enemy)
                {
                    NotifyLocalDestroyEnemyDeployedBaseSynced();
                }

                applied++;
                Debug.Log(
                    $"[Effect] Destroy deployed base {target.Data.cardName} owner:{baseOwner} "
                    + $"by cardId:{sourceCard?.Data?.id}");
                continue;
            }

            if (!target.Data.IsUnitLike())
            {
                continue;
            }

            if (!IsCardControllerInstanceValid(target))
            {
                continue;
            }

            PlayerType targetOwner = ResolveCardOwner(target.transform);
            if (effect.requireTargetHasPilot)
            {
                if (TryDestroyPairedPilotOnUnit(target, sourceCard, ownerType, effect))
                {
                    applied++;
                }

                continue;
            }

            if (TryPreventEnemyEffectDestroy(target, ownerType))
            {
                continue;
            }

            TryLogAttackBlockCloseCombatTrioDestroy("ApplyDestroyEffect", target, sourceCard);
            NotifyBlockRedirectUnitRemovedDuringAttackFlow(target);
            // OnDestroyed 条件用: 敵キルでなくても破壊効果の発動元ユニットを破壊者として渡す
            CardController destroyedBy = ResolveUnitKillSourceForTrash(sourceCard, target);
            if (destroyedBy == null
                && sourceCard != null
                && sourceCard.Data != null
                && sourceCard.Data.IsUnitLike())
            {
                destroyedBy = sourceCard;
            }

            QueueOnlineUnitDestroy(target, destroyedBy, byCardEffect: true);
            // 場から外れる前に通知する。破壊される監視カード自身（Alpha Azieru 等）を
            // 生存中の効果源として解決できるようにするため、SendCardToTrash より先に呼ぶ。
            // 戦闘ダメージ破壊は通らない。効果ダメージ破壊はダメージ処理側で通知する。
            NotifyOwnerEffectUnitDestroyed(
                ownerType,
                sourceCard,
                CollectEffectDestroyWatchers(),
                targetOwner);
            SendCardToTrash(target, targetOwner, destroyedBy);
            applied++;
        }

        if (applied > 0)
        {
            Debug.Log(
                $"[Effect] Destroy applied:{applied} target:{effect.target} by cardId:{sourceCard?.Data?.id} owner:{ownerType}");
        }
    }

    /// <summary>
    /// 対象ユニットにセットされたパイロットだけを破壊する（ユニット本体は残す）。
    /// </summary>
    private bool TryDestroyPairedPilotOnUnit(
        CardController hostUnit,
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect)
    {
        if (hostUnit == null || hostUnit.Data == null || !hostUnit.Data.IsUnitLike())
        {
            return false;
        }

        CardController pilot = hostUnit.MountedPilot;
        if (pilot == null || pilot.Data == null || !pilot.Data.IsPilot())
        {
            return false;
        }

        PlayerType targetOwner = ResolveCardOwner(hostUnit.transform);
        CardController destroyedBy = ResolveUnitKillSourceForTrash(sourceCard, hostUnit);
        if (destroyedBy == null
            && sourceCard != null
            && sourceCard.Data != null
            && sourceCard.Data.IsUnitLike())
        {
            destroyedBy = sourceCard;
        }

        CardController detached = hostUnit.DetachMountedPilotWithoutDestroy();
        if (detached == null)
        {
            return false;
        }

        hostUnit.SetBattleStatOverlayVisible(true);
        QueueOnlineDestroyPairedPilot(hostUnit, destroyedBy);
        SendCardToTrash(detached, targetOwner, destroyedBy);
        RefreshAllFieldOwnerTurnPassives();
        Debug.Log(
            $"[Effect] Destroy paired pilot:{detached.Data.cardName}(id:{detached.Data.id}) "
            + $"host:{hostUnit.Data.cardName}(id:{hostUnit.Data.id}) by cardId:{sourceCard?.Data?.id} owner:{ownerType} "
            + $"target:{effect?.target}");
        return true;
    }

    private bool TryApplyRestToUnit(CardController unit)
    {
        if (unit == null || unit.Data == null || unit.CurrentHp <= 0)
        {
            return false;
        }

        // ユニットに加え、ベース（Axis 等の OnMain コスト）も REST 可。
        if (!unit.Data.IsUnitLike() && unit.Data.type != Type.Base)
        {
            return false;
        }

        if (unit.IsRestState)
        {
            return false;
        }

        unit.SetAttackFlg(AttackFlg.False);
        unit.SetUnitRestVisual(true);
        RefreshRestDependentFieldSelfStatPassives();
        return true;
    }

    private static void FilterOutAlreadyRestedUnits(List<CardController> targets)
    {
        if (targets == null)
        {
            return;
        }

        for (int i = targets.Count - 1; i >= 0; i--)
        {
            CardController c = targets[i];
            if (c != null && c.IsRestState)
            {
                targets.RemoveAt(i);
            }
        }
    }

    /// <summary>ユニットをバトルゾーンへ配備した直後の AttackFlg / 見た目を設定する。</summary>
    private static void ApplyUnitDeployFieldAttackState(CardController cardController)
    {
        if (cardController == null || cardController.Data == null || !cardController.Data.IsUnitLike())
        {
            return;
        }

        bool canAttackOnDeployTurn = cardController.Data.CanAttackOnDeployTurn();
        cardController.SetBattleStatOverlayVisible(true);
        cardController.SetAttackFlg(canAttackOnDeployTurn ? AttackFlg.True : AttackFlg.False);
        cardController.SetUnitRestVisual(false);
    }

    private void SendCardToField(CardController cardController, PlayerType ownerType, CardGameRule ownerRule)
    {
        if (cardController == null || ownerRule == null)
        {
            return;
        }

        // コマンドは場に出さず、効果発動後にトラッシュへ送る（誤配備防止）
        if (cardController.Data != null
            && cardController.Data.IsCommand()
            && !cardController.Data.IsUnitLike())
        {
            Debug.LogWarning(
                $"[SendCardToField] コマンドはフィールド配備しません: "
                + $"{cardController.Data.cardName}(id:{cardController.Data.id})");
            return;
        }

        if (cardController.Data != null
            && cardController.Data.IsUnitLike()
            && !_applyingRemoteBattleAction
            && IsBattleZoneAtCapacity(ownerType))
        {
            Debug.LogWarning(
                $"[SendCardToField] バトルゾーン満杯のため配備拒否: "
                + $"{cardController.Data.cardName} → {ownerType}");
            return;
        }

        if (ownerType == PlayerType.Player)
        {
            RecordEnemyAiObservedPlayerCardPlay(cardController, "DeployUnit");
        }

        cardController.transform.SetParent(ownerRule.PlayerDeployPanel, false);
        if (!ownerRule.TryPlaceUnitInBattleZone(cardController))
        {
            Debug.LogWarning(
                $"[SendCardToField] バトル枠への配置に失敗: "
                + $"{cardController.Data?.cardName} → {ownerType}");
            return;
        }

        if (ownerType == PlayerType.Player)
        {
            playerHandCards.Remove(cardController.Data);
            if (!playerBattleZoneCards.Contains(cardController))
            {
                playerBattleZoneCards.Add(cardController);
            }
        }
        else
        {
            enemyHandCards.Remove(cardController.Data);
            if (!enemyBattleZoneCards.Contains(cardController))
            {
                enemyBattleZoneCards.Add(cardController);
            }
        }

        if (cardController.Data != null && cardController.Data.IsUnitLike())
        {
            RecordOwnerUnitDeployedThisTurn(ownerType, cardController);
        }

        cardController.SetEligibleForShieldZoneDeploy(false);

        // ユニット配備直後はアクティブ（起き状態）で配置する。
        bool restSelfOnPlayed = false;
        if (cardController.Data.IsUnitLike())
        {
            cardController.ResetRuntimeStatsFromData();
            AssignBattleInstanceIdIfNeeded(cardController);
            ApplyUnitDeployFieldAttackState(cardController);
            ApplyPilotMountFieldAurasToDeployedUnit(cardController, ownerType);
            cardController.SetDeployedFromTrash(false);
            restSelfOnPlayed = ShouldApplyOnPlayedRestSelfAtDeploy(cardController, ownerType)
                || ShouldForceNonTokenLowLevelUnitDeployRested(cardController);
            if (restSelfOnPlayed)
            {
                // 【配備時】自身 REST は PlayCard.deployAsRested で相手盤面へ載せる。
                // EffectSync Rest が配備パケットより先に着くと相手側で見つからず ACTIVE のまま残る。
                ApplyDeployedUnitRestedState(cardController);
            }
        }

        StartCoroutine(TriggerOnPlayedEffectsAfterDeployCoroutine(cardController, ownerType));

        ownerRule.RefreshHandCountDisplay();
        if (ownerType == PlayerType.Player)
        {
            NotifyLocalPlayCardDeployed(cardController, deployAsRested: restSelfOnPlayed);
            NotifyLocalPlayerHandDeckSnapshot();
        }
    }

    /// <summary>手札 UI 閉鎖後に OnPlayed を解決（選択 UI が確実に表示されるよう1フレーム遅延）。</summary>
    private IEnumerator TriggerOnPlayedEffectsAfterDeployCoroutine(CardController sourceCard, PlayerType ownerType)
    {
        yield return null;
        // オンラインは相手が配備を盤面に載せたあとで【配備時】を解決し、バフ／アクティブ同期の対象欠けを防ぐ。
        yield return CoWaitPendingOnlineOpponentCardConfirmIfNeeded();
        bool finished = false;
        TriggerOnPlayedEffects(sourceCard, ownerType, () => finished = true);
        yield return new WaitUntil(() => finished);

        bool watchFinished = false;
        NotifyAllyUnitDeployed(ownerType, sourceCard, () => watchFinished = true);
        yield return new WaitUntil(() => watchFinished);

        // 配備コストで EX を使っていた場合、カード解決後にキャリバーン等の監視を解決
        yield return FlushPendingExResourceRemovedAndApReducedWatchesCoroutine();

        RefreshAllFieldOwnerTurnPassives();
        RefreshAllHandsConditionalOnHandAuto();
    }

    private List<CardController> GetMountableUnits(PlayerType ownerType)
    {
        List<CardController> source = ownerType == PlayerType.Player ? playerBattleZoneCards : enemyBattleZoneCards;
        List<CardController> result = new List<CardController>();
        foreach (CardController c in source)
        {
            if (c == null || c.Data == null || !c.Data.IsUnitLike())
            {
                continue;
            }

            if (c.CanMountPilot())
            {
                result.Add(c);
            }
        }
        return result;
    }

    /// <summary>コスト0（Corin Nander の Lv5〔ディアナ・カウンター〕減免等）は支払い UI を出さず搭乗先選択へ進む。</summary>
    private void BeginPilotMountPaymentOrTargets(
        GameObject filterPanel,
        CardController pilotCard,
        PlayerType ownerType,
        Gundam2024RuleScript.PlayerSide ownerSide,
        int cost)
    {
        if (cost <= 0)
        {
            ShowPilotMountTargetButtons(filterPanel, pilotCard, ownerType, ownerSide, 0, exToUse: 0);
            return;
        }

        ShowPilotMountResourcePaymentThenTargets(filterPanel, pilotCard, ownerType, ownerSide, cost);
    }

    private void ShowPilotMountResourcePaymentThenTargets(
        GameObject filterPanel,
        CardController pilotCard,
        PlayerType ownerType,
        Gundam2024RuleScript.PlayerSide ownerSide,
        int cost)
    {
        if (filterPanel == null || pilotCard == null)
        {
            return;
        }

        foreach (Transform child in filterPanel.transform)
        {
            Button btn = child.GetComponent<Button>();
            if (btn != null)
            {
                TextMeshProUGUI label = btn.GetComponentInChildren<TextMeshProUGUI>();
                bool isClose = label != null && string.Equals(label.text, "close", System.StringComparison.OrdinalIgnoreCase);
                if (!isClose)
                {
                    btn.interactable = false;
                }
            }
        }

        EmbedResourcePaymentUI(
            filterPanel,
            ownerType,
            cost,
            pilotCard.CurrentLevel,
            anchorY: -10f,
            exToUse =>
            {
                ClearEmbeddedResourcePaymentUi(filterPanel);
                ShowPilotMountTargetButtons(filterPanel, pilotCard, ownerType, ownerSide, cost, exToUse);
            },
            () => DestroyCardFilterOverlay(filterPanel));
    }

    private void ShowPilotMountExConfirmThenTargets(
        GameObject filterPanel,
        CardController pilotCard,
        PlayerType ownerType,
        Gundam2024RuleScript.PlayerSide ownerSide,
        int cost,
        int requiredEx)
    {
        // 互換: 旧 Yes/No EX 確認は支払い UI に統合
        _ = requiredEx;
        ShowPilotMountResourcePaymentThenTargets(filterPanel, pilotCard, ownerType, ownerSide, cost);
    }

    private void ShowPilotMountTargetButtons(
        GameObject filterPanel,
        CardController pilotCard,
        PlayerType ownerType,
        Gundam2024RuleScript.PlayerSide ownerSide,
        int cost,
        int exToUse)
    {
        if (filterPanel == null || pilotCard == null || pilotCard.Data == null)
        {
            return;
        }

        foreach (Transform child in filterPanel.transform)
        {
            Button btn = child.GetComponent<Button>();
            if (btn != null)
            {
                TextMeshProUGUI label = btn.GetComponentInChildren<TextMeshProUGUI>();
                bool isClose = label != null && string.Equals(label.text, "close", System.StringComparison.OrdinalIgnoreCase);
                if (!isClose)
                {
                    btn.interactable = false;
                }
            }
        }

        List<CardController> targets = CardPairFromHandCost.FilterMountTargets(
            pilotCard,
            GetMountableUnits(ownerType),
            cost);
        if (targets.Count == 0)
        {
            Debug.Log("搭乗可能なユニットがありません。");
            return;
        }

        TextMeshProUGUI title = filterPanel.CreateChildTextCustom("PilotTargetTitle", UIAnchor.TopCenter, 460, 40);
        title.SetLocalizedText("搭乗先ユニットを選択", "Select Unit to mount");
        title.fontSize = 22;
        title.alignment = TextAlignmentOptions.Center;
        title.color = Color.black;
        title.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -160f);

        for (int i = 0; i < targets.Count; i++)
        {
            CardController target = targets[i];
            string label = $"{target.Data.cardName} (AP:{target.CurrentPower} HP:{target.CurrentHp})";
            Button targetBtn = filterPanel.CreateChildButton(label);
            RectTransform tr = targetBtn.GetComponent<RectTransform>();
            tr.sizeDelta = new Vector2(380f, 44f);
            tr.anchoredPosition = new Vector2(0f, -210f - (i * 52f));
            targetBtn.onClick.AddListener(() =>
            {
                if (!TryPayHandDeployCost(ownerSide, pilotCard, exToUse, costOverride: cost))
                {
                    Debug.Log("リソース不足でパイロットを搭乗できません。");
                    return;
                }

                if (ownerType == PlayerType.Player)
                {
                    playerHandCards.Remove(pilotCard.Data);
                    NotifyLocalPlayerHandDeckSnapshotAfterHandListChange();
                }
                else
                {
                    enemyHandCards.Remove(pilotCard.Data);
                }

                if (!target.TryAttachPilot(pilotCard))
                {
                    Debug.Log("パイロット搭乗に失敗しました。");
                    return;
                }

                ApplyOnPilotMountedAllyBuffsDirect(target, pilotCard, ownerType);

                if (ownerType == PlayerType.Player)
                {
                    NotifyLocalPilotMounted(target, pilotCard);
                }

                if (ownerType == PlayerType.Player)
                {
                    RecordEnemyAiObservedPlayerCardPlay(pilotCard, "MountPilot");
                }

                Debug.Log($"[Pilot] {pilotCard.Data.cardName} を {target.Data.cardName} に搭乗。AP:{target.CurrentPower} HP:{target.CurrentHp}");
                ApplyUnitAttackFlgFromLink(target, ownerType);
                TryGrantOperationMeteorFirstStrikeOnPilotMount(target, pilotCard, ownerType);
                SyncResourceViewsFromRule(ownerSide);
                // 搭乗先決定 UI を即閉じ、クリックが敵選択 UI に漏れないようにする
                DestroyCardFilterOverlay(filterPanel);
                StartCoroutine(CoResolvePilotMountChainAfterAttachCoroutine(
                    target,
                    pilotCard,
                    ownerType,
                    ownerSide));
            });
        }
    }

    /// <summary>
    /// 搭乗直後の効果チェーン（OnPilotMounted → AllyPilotMount 監視 → OnLink → OnPlayed）を
    /// 手動選択 UI 完了まで待ってからフィルターを閉じる。
    /// </summary>
    private IEnumerator CoResolvePilotMountChainAfterAttachCoroutine(
        CardController hostUnit,
        CardController pilotCard,
        PlayerType ownerType,
        Gundam2024RuleScript.PlayerSide ownerSide)
    {
        yield return null;

        // オンライン：搭乗確認待ちオーバーレイの裏で【セット時】選択 UI が押せないのを防ぐ
        if (IsOnlineBattle() && ownerType == PlayerType.Player && !_applyingRemoteBattleAction)
        {
            yield return CoWaitPendingOnlineOpponentCardConfirmIfNeeded();
        }

        bool pilotMountEffectsDone = false;
        TriggerOnPilotMountedEffects(hostUnit, pilotCard, ownerType, () => pilotMountEffectsDone = true);
        yield return new WaitUntil(() => pilotMountEffectsDone);

        bool postMountChainDone = false;
        TriggerOnLinkEffects(hostUnit, pilotCard, ownerType, () =>
        {
            TriggerOnPlayedEffects(pilotCard, ownerType, () =>
            {
                RefreshAllHandsConditionalOnHandAuto();
                StartCoroutine(FlushPendingExResourceRemovedAndApReducedWatchesCoroutine());
                RefreshAllFieldOwnerTurnPassives();
                postMountChainDone = true;
                    });
                });
        yield return new WaitUntil(() => postMountChainDone);
                SyncResourceViewsFromRule(ownerSide);
    }

    /// <summary>
    /// 自分ターン開始時：場の自軍ユニットをアクティブ(True)へ更新。
    /// 表示は起き状態になり、この状態で攻撃可能。
    /// OnRest でレストしたベース・シールド上のカードも ACTIVE に戻す。
    /// </summary>
    /// <summary>搭乗直後：Link ユニットに条件パイロットが載ったときだけ、出したターンでも AttackFlg を True にする。</summary>
    private void ApplyUnitAttackFlgFromLink(CardController unit, PlayerType ownerType)
    {
        if (unit == null || unit.Data == null || !unit.Data.IsUnitLike())
        {
            return;
        }

        if (ownerType != currentPlayerType)
        {
            return;
        }

        if (UnitLinkExtensions.GrantsSameTurnAttackOnLink(unit.Data, unit.MountedPilot))
        {
            unit.SetAttackFlg(AttackFlg.True);
        }
    }

    private void ApplyTurnStartAttackFlgForCurrentPlayer()
    {
        PlayerType side = currentPlayerType;
        ClearOwnerDeployedUnitFeaturesThisTurn(side);
        CardGameRule rule = side == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        List<CardController> battleZone = side == PlayerType.Player ? playerBattleZoneCards : enemyBattleZoneCards;
        List<CardController> opponentBattleZone = side == PlayerType.Player
            ? enemyBattleZoneCards
            : playerBattleZoneCards;

        // 相手場のジ・O 等：レスト中の最低 Lv ユニット（同値すべて・UnitToken 含む）はスタートで起こさない
        bool preventLowestRest = CardPreventStartPhaseActiveExtensions
            .HasPreventOpponentStartPhaseActiveLowestRestAbility(opponentBattleZone);
        int lowestRestedLevel = preventLowestRest
            ? CardPreventStartPhaseActiveExtensions.FindLowestRestedUnitLevel(battleZone)
            : -1;

        Debug.Log(
            side == PlayerType.Player
                ? "[TurnStart] プレイヤー：ユニットをアクティブ化、レスト中のベース/シールドを起こす"
                : "[TurnStart] エネミー：ユニットをアクティブ化、レスト中のベース/シールドを起こす");
        if (preventLowestRest && lowestRestedLevel >= 0)
        {
            Debug.Log(
                $"[TurnStart] PreventOpponentStartPhaseActiveLowestRest — skip rested Lv.{lowestRestedLevel}");
        }

        for (int i = 0; i < battleZone.Count; i++)
        {
            CardController c = battleZone[i];
            if (c == null || c.Data == null || !c.Data.IsUnitLike())
            {
                continue;
            }

            if (c.Data.cannotBecomeActive && c.IsRestState)
            {
                Debug.Log(
                    $"[TurnStart] Skip cannotBecomeActive: {c.Data.cardName}(id:{c.Data.id})");
                continue;
            }

            if (c.TryConsumeSkipNextStartPhaseActiveGrant() && c.IsRestState)
            {
                Debug.Log(
                    $"[TurnStart] Skip next-start active: {c.Data.cardName}(id:{c.Data.id}) Lv:{c.CurrentLevel}");
                continue;
            }

            if (CardPreventStartPhaseActiveExtensions.ShouldSkipStartPhaseActive(
                    c, lowestRestedLevel, preventLowestRest && lowestRestedLevel >= 0))
            {
                Debug.Log(
                    $"[TurnStart] Skip active: {c.Data.cardName}(id:{c.Data.id}) Lv:{c.CurrentLevel}");
                continue;
            }

            c.SetAttackFlg(AttackFlg.True);
            if (c.IsRestState)
            {
                c.SetUnitRestVisual(false);
            }
        }

        StandRestingCardsInZone(rule?.DeployedBase);
        if (rule?.BaseSlotContent != null)
        {
            for (int i = 0; i < rule.BaseSlotContent.childCount; i++)
            {
                StandRestingCardsInZone(rule.BaseSlotContent.GetChild(i).GetComponent<CardController>());
            }
        }

        if (rule?.ShieldCardsContent != null)
        {
            for (int i = 0; i < rule.ShieldCardsContent.childCount; i++)
            {
                StandRestingCardsInZone(rule.ShieldCardsContent.GetChild(i).GetComponent<CardController>());
            }
        }

        RefreshConditionalBlockerAbilities();
    }

    private static void StandRestingCardsInZone(CardController card)
    {
        if (card == null || !card.IsRestState)
        {
            return;
        }

        card.SetUnitRestVisual(false);
    }

    private PlayerType ResolveCardOwner(Transform cardTransform)
    {
        if (cardTransform == null)
        {
            return currentPlayerType;
        }

        if (cardGameRule != null
            && ((cardGameRule.PlayerDeployPanel != null && cardTransform.IsChildOf(cardGameRule.PlayerDeployPanel))
                || (cardGameRule.HandScrollContent != null && cardTransform.IsChildOf(cardGameRule.HandScrollContent))
                || (cardGameRule.ShieldCardsContent != null && cardTransform.IsChildOf(cardGameRule.ShieldCardsContent))
                || (cardGameRule.BaseSlotContent != null && cardTransform.IsChildOf(cardGameRule.BaseSlotContent))))
        {
            return PlayerType.Player;
        }

        if (enemyCardGameRule != null
            && ((enemyCardGameRule.PlayerDeployPanel != null && cardTransform.IsChildOf(enemyCardGameRule.PlayerDeployPanel))
                || (enemyCardGameRule.HandScrollContent != null && cardTransform.IsChildOf(enemyCardGameRule.HandScrollContent))
                || (enemyCardGameRule.ShieldCardsContent != null && cardTransform.IsChildOf(enemyCardGameRule.ShieldCardsContent))
                || (enemyCardGameRule.BaseSlotContent != null && cardTransform.IsChildOf(enemyCardGameRule.BaseSlotContent))))
        {
            return PlayerType.Enemy;
        }

        return currentPlayerType;
    }

    /// <summary>トラッシュ／除外ゾーンの一覧（後方互換）。<see cref="OpenDiscardZoneInspectionPanel"/> を使用してください。</summary>
    private void OpenTrashInspectionPanel(CardGameRule rule)
    {
        OpenDiscardZoneInspectionPanel(rule);
    }

    private bool IsOnDeployPanel(CardController c, PlayerType owner)
    {
        if (c == null)
        {
            return false;
        }

        CardGameRule rule = owner == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        return c.transform.IsChildOf(rule.PlayerDeployPanel);
    }

    private static bool IsCardControllerInstanceValid(CardController c)
    {
        return c != null && c.gameObject != null;
    }

    private void CancelPendingUnitAttackFlow()
    {
        FlushPendingPostCombatRecovers();
        CommitBlockerRestIfBlockWasCommitted();
        CommitAttackerRestIfAttackWasDeclared();
        FinishDeferredShieldAttackBlockFlow();
        pendingUnitAttackAttacker = null;
        pendingOnAttackEffectResolvedAttacker = null;
        ApplyDeferredOnAttackTrashReturnActivate();
        ResetOnAttackTrashReturnSession();
        blockExchangeCancelledForCurrentAttack = false;
        shieldStrikeAbortedAfterBlockInterrupt = false;
        attackFlowBlockRedirectCombatVoided = false;
        ClearAttackFlowContext();
    }

    private static bool IsForcedAttackTarget(List<CardController> forced, CardController target)
    {
        if (forced == null || target == null)
        {
            return false;
        }

        for (int i = 0; i < forced.Count; i++)
        {
            if (IsSameBattleUnit(forced[i], target))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsSameBattleUnit(CardController a, CardController b)
    {
        if (a == null || b == null)
        {
            return false;
        }

        if (ReferenceEquals(a, b))
        {
            return true;
        }

        return a.BattleInstanceId > 0 && a.BattleInstanceId == b.BattleInstanceId;
    }

    /// <summary>OnAction 中の効果で攻撃フロー参加者が除去されたとき、再開前に中断フラグを立てる。</summary>
    private void NotifyAttackFlowParticipantRemovedDuringOnAction(CardController unit)
    {
        if (unit == null || attackFlowStrikeKind == AttackFlowStrikeKind.None)
        {
            return;
        }

        if (attackFlowBlockRedirectUnit != null && IsSameBattleUnit(unit, attackFlowBlockRedirectUnit))
        {
            NotifyBlockRedirectUnitRemovedDuringAttackFlow(attackFlowBlockRedirectUnit);
            return;
        }

        if (attackFlowAttackerUnit != null && IsSameBattleUnit(unit, attackFlowAttackerUnit))
        {
            MarkBlockExchangeCancelled("Attacker removed by effect during attack OnAction.", finalizeFlowNow: false);
            return;
        }

        if (!attackFlowBlockRedirectEngaged
            && attackFlowDeclaredDefenderUnit != null
            && IsSameBattleUnit(unit, attackFlowDeclaredDefenderUnit))
        {
            MarkBlockExchangeCancelled("Defender removed by effect during attack OnAction.", finalizeFlowNow: false);
        }
    }

    private void NotifyAttackFlowParticipantRemovedByInstanceId(int instanceId)
    {
        if (instanceId <= 0 || attackFlowStrikeKind == AttackFlowStrikeKind.None)
        {
            return;
        }

        CardController unit = FindUnitByInstanceIdEitherZone(instanceId);
        if (unit != null)
        {
            NotifyAttackFlowParticipantRemovedDuringOnAction(unit);
            return;
        }

        if (attackFlowBlockRedirectUnit != null && attackFlowBlockRedirectUnit.BattleInstanceId == instanceId)
        {
            NotifyBlockRedirectUnitRemovedDuringAttackFlow(attackFlowBlockRedirectUnit);
            return;
        }

        if (attackFlowAttackerUnit != null && attackFlowAttackerUnit.BattleInstanceId == instanceId)
        {
            MarkBlockExchangeCancelled("Attacker removed during attack flow (sync).", finalizeFlowNow: false);
            return;
        }

        if (!attackFlowBlockRedirectEngaged
            && attackFlowDeclaredDefenderUnit != null
            && attackFlowDeclaredDefenderUnit.BattleInstanceId == instanceId)
        {
            MarkBlockExchangeCancelled("Defender removed during attack flow (sync).", finalizeFlowNow: false);
        }
    }

    /// <summary>OnAction 全段完了後、攻撃フローが続行不能なら片付ける。true = 中断して終了済み。</summary>
    private bool TrySettleAttackFlowAfterOnActionPhases()
    {
        if (TryAbortRemainingAttackAfterArmedIntervention())
        {
            return true;
        }

        if (attackFlowStrikeKind == AttackFlowStrikeKind.None)
        {
            return false;
        }

        if (blockExchangeCancelledForCurrentAttack)
        {
            LogDestroyedBlockerInterruptDetail(
                "TrySettleAttackFlowAfterOnActionPhases",
                "blockExchangeCancelledForCurrentAttack — finalize without exchange");
            FinalizeBlockInterruptWithoutExchange();
            return true;
        }

        CardController attacker = attackFlowAttackerUnit != null ? attackFlowAttackerUnit : pendingUnitAttackAttacker;
        if (!IsUnitAliveOnAnyDeployField(attacker))
        {
            
            CancelPendingUnitAttackFlow();
            return true;
        }

        if (attackFlowBlockRedirectEngaged)
        {
            if (!IsUnitAvailableForAttackExchange(attackFlowBlockRedirectUnit))
            {
                LogDestroyedBlockerInterruptDetail(
                    "TrySettleAttackFlowAfterOnActionPhases",
                    "blocker unavailable for exchange after OnAction",
                    attackFlowBlockRedirectUnit);
                FinalizeBlockInterruptWithoutExchange();
                return true;
            }
        }
        else if (attackFlowDeclaredDefenderUnit != null && !IsUnitAliveOnAnyDeployField(attackFlowDeclaredDefenderUnit))
        {
            CancelPendingUnitAttackFlow();
            return true;
        }

        return false;
    }

    /// <summary>シールド攻撃→ブロック OnAction 解決後にシールド攻撃フラグを片付ける（シールドダメージは再開しない）。</summary>
    private void FinishDeferredShieldAttackBlockFlow()
    {
        if (!deferredShieldBlockRedirectWait)
        {
            return;
        }

        deferredShieldBlockRedirectWait = false;
        isShieldAttackResolving = false;
        blockShieldFlowDuringShieldAttack = false;
        ClearShieldAttackDeclarationLayerCache();
        Debug.Log("[ShieldAttack] Block redirect flow settled — shield strike will not resume.");
    }

    /// <summary>ブロック戦前にブロッカーが消えた等で交換ダメージなしに攻撃フローを終了する（攻撃者は宣言時 REST のまま）。</summary>
    private void CancelInterruptedBlockRedirectAttackFlow(string reason)
    {
        MarkBlockExchangeCancelled(reason, finalizeFlowNow: true);
    }

    private void BeginShieldAttackBlockRedirectFlow(CardController blocker)
    {
        deferredShieldBlockRedirectWait = true;
        attackFlowBlockRedirectEngaged = true;
        attackFlowBlockRedirectFromShieldStrike = true;
        attackFlowBlockRedirectUnit = blocker;
        LogArgamaShieldBlockCloseCombatDebug(
            "BeginShieldBlockRedirect",
            "shield attack redirected to block combat",
            blocker: blocker);
    }

    private void NotifyBlockRedirectUnitRemovedDuringAttackFlow(CardController unit)
    {
        if (unit == null || attackFlowBlockRedirectUnit == null || unit != attackFlowBlockRedirectUnit)
        {
            LogArgamaShieldBlockCloseCombatDebug(
                "NotifyBlockerRemovedSkipped",
                unit == null
                    ? "unit is null"
                    : attackFlowBlockRedirectUnit == null
                        ? "attackFlowBlockRedirectUnit is null"
                        : $"picked:{FormatUnitDebugSnap(unit)} != redirect:{FormatUnitDebugSnap(attackFlowBlockRedirectUnit)}",
                blocker: unit);
            return;
        }

        LogArgamaShieldBlockCloseCombatDebug(
            "NotifyBlockerRemoved",
            $"blocker HP:{unit.CurrentHp} before MarkBlockExchangeCancelled",
            blocker: unit);
        LogDestroyedBlockerInterruptDetail(
            "NotifyBlockRedirectUnitRemovedDuringAttackFlow",
            "blocker removed by effect during block OnAction",
            unit);
        MarkBlockExchangeCancelled("Blocker removed by effect during block OnAction.");
    }

    private bool ShouldAbortBlockRedirectCombatBeforeExchange(CardController blocker, string logContext)
    {
        if (blockExchangeCancelledForCurrentAttack)
        {
            FinalizeBlockInterruptWithoutExchange();
            return true;
        }

        if (attackFlowBlockRedirectCombatVoided)
        {
            MarkBlockExchangeCancelled($"{logContext}: combat voided.", finalizeFlowNow: true);
            return true;
        }

        if (!IsUnitAvailableForAttackExchange(blocker))
        {
            if (blocker != null)
            {
                TrashUnitIfDeadOnField(blocker, ResolveCardOwner(blocker.transform));
            }

            MarkBlockExchangeCancelled($"{logContext}: blocker unavailable.", finalizeFlowNow: true);
            return true;
        }

        return false;
    }

    private void TrashUnitIfDeadOnField(CardController unit, PlayerType owner, CardController destroyedBy = null)
    {
        if (unit == null || unit.Data == null || unit.CurrentHp > 0)
        {
            return;
        }

        if (unitsPendingSendToTrash.Contains(unit))
        {
            return;
        }

        SendCardToTrash(unit, owner, destroyedBy);
    }

    private bool IsUnitAvailableForAttackExchange(CardController c)
    {
        if (attackFlowBlockRedirectCombatVoided && c == attackFlowBlockRedirectUnit)
        {
            return false;
        }

        if (unitsPendingSendToTrash.Contains(c))
        {
            return false;
        }

        if (c == null || c.Data == null || !c.Data.IsUnitLike())
        {
            return false;
        }

        if (!playerBattleZoneCards.Contains(c) && !enemyBattleZoneCards.Contains(c))
        {
            return false;
        }

        return c.gameObject != null
            && c.CurrentHp > 0
            && (c.transform.IsChildOf(cardGameRule.PlayerDeployPanel)
                || c.transform.IsChildOf(enemyCardGameRule.PlayerDeployPanel));
    }

    /// <summary>OnAction 等の UI 後に、攻撃フロー文脈からユニット戦を再開する（破壊済み参照を避ける）。</summary>
    private void TryResumeUnitVsUnitAttackAfterOnAction(bool skipOnActionPause, bool skipAttackedSidePanelPause)
    {
        if (attackFlowPipelinePhase == AttackFlowPipelinePhase.PostBlockOnAction)
        {
            return;
        }

        if (TrySettleAttackFlowAfterOnActionPhases())
        {
            return;
        }

        CardController attacker = attackFlowAttackerUnit != null
            ? attackFlowAttackerUnit
            : pendingUnitAttackAttacker;

        if (!IsUnitAliveOnAnyDeployField(attacker))
        {
            Debug.Log("[UnitAttack] Attacker was destroyed — cancel attack continuation.");
            CancelPendingUnitAttackFlow();
            return;
        }

        if (attackFlowPostBlockPassOnActionDone)
        {
            CardController postBlockDefender = attackFlowDeclaredDefenderUnit;
            if (!IsUnitAliveOnAnyDeployField(postBlockDefender))
            {
                CancelPendingUnitAttackFlow();
                return;
            }

            ExecuteUnitVsUnitDeclaredCombat(
                attacker,
                postBlockDefender,
                attackFlowAttackerOwner,
                ResolveCardOwner(postBlockDefender.transform));
            return;
        }

        if (attackFlowBlockSelectionResolved)
        {
            CardController declaredDefender = attackFlowDeclaredDefenderUnit;
            if (!IsUnitAliveOnAnyDeployField(declaredDefender))
            {
                CancelPendingUnitAttackFlow();
                return;
            }

            if (isOnActionPopupOpen && attackFlowStrikeKind != AttackFlowStrikeKind.None)
            {
                Debug.Log("[AttackFlow] Post-block OnAction already in progress — skip duplicate resume.");
                return;
            }

            RunOnActionStepsImmediatelyAfterBlockPass(
                attacker,
                declaredDefender,
                attackFlowAttackerOwner,
                ResolveCardOwner(declaredDefender.transform),
                AttackFlowStrikeKind.UnitVsUnit);
            return;
        }

        if (attackFlowBlockRedirectEngaged)
        {
            if (blockExchangeCancelledForCurrentAttack
                || attackFlowBlockRedirectCombatVoided
                || !IsUnitAvailableForAttackExchange(attackFlowBlockRedirectUnit))
            {
                FinalizeBlockInterruptWithoutExchange();
                return;
            }

            PlayerType blockOwner = ResolveCardOwner(attackFlowBlockRedirectUnit.transform);
            TryResolveBlockRedirectUnitCombatWithOnActionSteps(
                attacker,
                attackFlowBlockRedirectUnit,
                attackFlowAttackerOwner,
                blockOwner,
                skipOnActionPause: attackFlowBlockOnActionCompleted || skipOnActionPause);
            return;
        }

        CardController defender = attackFlowDeclaredDefenderUnit;

        if (!IsUnitAliveOnAnyDeployField(defender))
        {
            Debug.Log("[UnitAttack] Defender was destroyed — cancel attack continuation.");
            CancelPendingUnitAttackFlow();
            return;
        }

        PlayerType attackerOwner = attackFlowAttackerOwner;
        PlayerType defenderOwner = ResolveCardOwner(defender.transform);

        if (!AttackerIgnoresBlockRedirect(attacker)
            && attackFlowBlockRedirectUnit != null
            && defender == attackFlowBlockRedirectUnit)
        {
            TryResolveBlockRedirectUnitCombatWithOnActionSteps(
                attacker,
                defender,
                attackerOwner,
                defenderOwner,
                skipOnActionPause: attackFlowBlockOnActionCompleted || skipOnActionPause);
            return;
        }

        if (AttackerIgnoresBlockRedirect(attacker))
        {
            defender = attackFlowDeclaredDefenderUnit != null
                ? attackFlowDeclaredDefenderUnit
                : defender;
            if (IsCardControllerInstanceValid(defender))
            {
                defenderOwner = ResolveCardOwner(defender.transform);
            }
        }

        // ブロック未解決のまま OnAttack 再開から来た場合はブロック UI をスキップしない。
        // （skip=true だとアクションが先に走り、Sazabi 等の効果がブロックを飛ばす）
        if (attackFlowStrikeKind != AttackFlowStrikeKind.None
            && (attackFlowBlockSelectionResolved || attackFlowPostBlockPassOnActionDone))
        {
            Debug.Log("[AttackFlow] Resume after block resolved — skip re-showing block UI.");
            skipAttackedSidePanelPause = true;
        }

        if (attackFlowPipelinePhase == AttackFlowPipelinePhase.PostBlockOnAction
            || attackFlowBlockSelectionResolved)
        {
            Debug.Log("[AttackFlow] Skip TryUnitVsUnitAttack re-entry — post-block pipeline active.");
            return;
        }

        TryUnitVsUnitAttack(attacker, defender, attackerOwner, defenderOwner, skipOnActionPause, skipAttackedSidePanelPause);
    }

    /// <summary>ブロックを行わなかった／キャンセル後：OnAction 1 回 → 宣言対象への通常戦闘。</summary>
    private void BeginPostBlockPassUnitAttackSequence(
        CardController attacker,
        CardController defender,
        PlayerType attackerOwner,
        PlayerType defenderOwner)
    {
        RunOnActionStepsImmediatelyAfterBlockPass(
            attacker,
            defender,
            attackerOwner,
            defenderOwner,
            AttackFlowStrikeKind.UnitVsUnit);
    }

    /// <summary>ブロックを行わなかった／キャンセル後：OnAction 1 回 → 宣言対象への通常戦闘（TryUnitVsUnitAttack 先頭から再入しない）。</summary>
    private void ContinueUnitAttackAfterBlockPassWithoutBlocking(
        CardController attacker,
        CardController defender,
        PlayerType attackerOwner,
        PlayerType defenderOwner)
    {
        BeginPostBlockPassUnitAttackSequence(attacker, defender, attackerOwner, defenderOwner);
    }

    /// <summary>シールド攻撃でブロックをキャンセルした後：OnAction → シールドダメージ解決。</summary>
    private void ContinueShieldAttackAfterBlockPassWithoutBlocking(
        CardController attacker,
        PlayerType attackerOwner)
    {
        PlayerType defenderSide = attackerOwner == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
        RunOnActionStepsImmediatelyAfterBlockPass(
            attacker,
            null,
            attackerOwner,
            defenderSide,
            AttackFlowStrikeKind.Shield);
    }

    /// <summary>OnAction 後の通常ユニット戦闘（宣言済み防御対象へ）。</summary>
    private void ExecuteUnitVsUnitDeclaredCombat(
        CardController attacker,
        CardController defender,
        PlayerType attackerOwner,
        PlayerType defenderOwner)
    {
        if (TryAbortRemainingAttackAfterArmedIntervention())
        {
            return;
        }

        if (!IsCardControllerInstanceValid(attacker) || !IsCardControllerInstanceValid(defender))
        {
            CancelPendingUnitAttackFlow();
            return;
        }

        if (defender != null && defender.Data != null)
        {
            Debug.Log(
                $"[DefenderInfo] {defender.Data.cardName} AP:{defender.CurrentPower} HP:{defender.CurrentHp} {(defender.IsRestState ? "REST" : "ACTIVE")} owner:{defenderOwner}");
        }

        if (attackFlowBlockRedirectEngaged && attackFlowBlockRedirectUnit != null)
        {
            CancelInterruptedBlockRedirectAttackFlow("Block redirect active — refusing undeclared unit exchange.");
            return;
        }

        if (attackFlowBlockRedirectEngaged)
        {
            attackFlowBlockRedirectEngaged = false;
            attackFlowBlockRedirectFromShieldStrike = false;
        }

        if (!CanAttackerTargetEnemyUnitForCombat(attacker, defender)
            && !IsDestinedBattleTargetForAttacker(attackerOwner, defender))
        {
            Debug.Log("Only REST units can be attacked (unless attacker has AttackActiveEnemyUnit).");
            CancelPendingUnitAttackFlow();
            return;
        }

        var destinedAttackTargets = new List<CardController>(2);
        AppendDestinedBattleForcedTargets(destinedAttackTargets, attackerOwner);
        if (destinedAttackTargets.Count > 0 && !IsForcedAttackTarget(destinedAttackTargets, defender))
        {
            Debug.Log("This attack must target the unit chosen by Destined Battle.");
            CancelPendingUnitAttackFlow();
            return;
        }

        // 宣言済み攻撃の解決では CannotBeChosenAsAttackTarget を見ない。
        // （Action で防御側を保護しても、そのバトルは中断せず処理する）

        ResolveUnitVsUnitCombatStrikePowers(
            attacker,
            attackerOwner,
            defender,
            out int attackerPowerForCombat,
            out int defenderPowerForCombat);

        // ストライク値は上で確定済み。「このバトル中」修飾は交換後（attack finish）まで残し、
        // OnAction の AP+1 等が盤面表示・与ダメージ確認に反映されるようにする。

        int defenderHpBeforeExchange = defender.CurrentHp;
        int attackerHpBeforeExchange = attacker.CurrentHp;

        ApplyUnitVsUnitCombatDamageExchange(
            attacker,
            defender,
            attackerOwner,
            defenderOwner,
            attackerPowerForCombat,
            defenderPowerForCombat);

        FlushPendingPostCombatRecovers();

        int defenderHpAfterExchange = defender.CurrentHp;
        int attackerHpAfterExchange = attacker.CurrentHp;

        TryResolveOnDealtBattleDamageEffects(
            attacker,
            attackerOwner,
            defender,
            attackerPowerForCombat,
            defenderHpBeforeExchange,
            defenderHpAfterExchange,
            defenderPowerForCombat,
            attackerHpBeforeExchange,
            attackerHpAfterExchange);

        NotifyAllyDealtBattleDamageToEnemyUnitWatchThen(
            attacker,
            attackerOwner,
            defender,
            defenderOwner,
            attackerHpBeforeExchange,
            defenderHpBeforeExchange,
            () =>
            {
                int defenderHpAfterBounce = defender != null ? defender.CurrentHp : 0;
                int attackerHpAfterBounce = attacker != null ? attacker.CurrentHp : 0;

                NotifyLocalUnitAttackResolved(
                    attacker,
                    defender,
                    attackerHpAfterBounce,
                    defenderHpAfterBounce);

                if (defender != null
                    && defender.CurrentHp <= 0
                    && IsCardOnBattleZone(defender)
                    && !ShouldSuppressBattleTrashDueToIncomingRedirect(defender))
                {
                    SendCardToTrash(defender, defenderOwner, attacker, destroyedByBattleDamage: true);
                }

                if (attacker != null
                    && attacker.CurrentHp <= 0
                    && IsCardOnBattleZone(attacker)
                    && !ShouldSuppressBattleTrashDueToIncomingRedirect(attacker))
                {
                    SendCardToTrash(attacker, attackerOwner);
                }

                StartCoroutine(CoFinishUnitVsUnitCombatAfterTrashUi(attacker, attackerOwner));
            });
    }

    private IEnumerator CoFinishUnitVsUnitCombatAfterTrashUi(
        CardController attacker,
        PlayerType attackerOwner)
    {
        yield return WaitUntilBlockingChoiceOrTrashUiCleared();

        pendingUnitAttackAttacker = null;
        pendingOnAttackEffectResolvedAttacker = null;
        ClearEndOfBattleCombatModifiers("unit vs unit attack finish");
        DumpTurnResourceUsageLogs(attackerOwner, "unit vs unit attack");
        SyncAllResourceViewsFromRule();
        LogAttackPostBattleFieldCompact(attacker, attackerOwner);
        FinishUnitAttackSessionAndClearFlowContext();
    }

    private bool IsUnitAliveOnAnyDeployField(CardController c)
    {
        if (!IsCardControllerInstanceValid(c) || c.Data == null || !c.Data.IsUnitLike())
        {
            return false;
        }

        bool onField = c.transform.IsChildOf(cardGameRule.PlayerDeployPanel)
            || c.transform.IsChildOf(enemyCardGameRule.PlayerDeployPanel);
        return onField && c.CurrentHp > 0;
    }

    private bool IsValidEnemyUnitAttackTarget(
        CardController attacker,
        CardController target,
        PlayerType attackerOwner,
        bool enforceCannotBeChosenAsAttackTarget = true)
    {
        if (target == null || target.Data == null || !target.Data.IsUnitLike())
        {
            return false;
        }

        bool inPlayerField = target.transform.IsChildOf(cardGameRule.PlayerDeployPanel);
        bool inEnemyField = target.transform.IsChildOf(enemyCardGameRule.PlayerDeployPanel);
        if (!inPlayerField && !inEnemyField)
        {
            return false;
        }

        PlayerType targetOwner = inPlayerField ? PlayerType.Player : PlayerType.Enemy;
        if (targetOwner == attackerOwner)
        {
            return false;
        }

        bool destinedTarget = IsDestinedBattleTargetForAttacker(attackerOwner, target);
        if (!destinedTarget && !CanAttackerTargetEnemyUnitForCombat(attacker, target))
        {
            return false;
        }

        if (!IsUnitAliveOnAnyDeployField(target))
        {
            return false;
        }

        // 新規のアタック先選択時のみ。宣言済みバトルの続行では見ない。
        // GD04-107 の対象は、残っているあいだ他の保護より優先してアタック先にする。
        if (enforceCannotBeChosenAsAttackTarget
            && !destinedTarget
            && DoesUnitPreventBeingChosenAsAttackTarget(target))
        {
            return false;
        }

        List<CardController> forced = CollectForcedEnemyAttackTargets(attackerOwner, attacker);
        if (forced.Count > 0)
        {
            return IsForcedAttackTarget(forced, target);
        }

        return true;
    }

    /// <summary>アタック先に選べないユニットを候補から除外する。</summary>
    private void RemoveCannotBeChosenAsAttackTargets(List<CardController> targets)
    {
        if (targets == null || targets.Count == 0)
        {
            return;
        }

        for (int i = targets.Count - 1; i >= 0; i--)
        {
            if (DoesUnitPreventBeingChosenAsAttackTarget(targets[i]))
            {
                targets.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// ホスト（本体＋搭乗パイロット）の CannotBeChosenAsAttackTarget が有効か。
    /// 【セット中】・味方〔特徴〕体数などは timed.activationConditions で評価する。
    /// UntilEndOfTurn 付与（ST11-014 等）も対象。
    /// </summary>
    private bool DoesUnitPreventBeingChosenAsAttackTarget(CardController host)
    {
        if (host == null)
        {
            return false;
        }

        if (host.HasCannotBeChosenAsAttackUntilEndOfTurnGrant)
        {
            return true;
        }

        if (host.BattleInstanceId > 0
            && _cannotBeChosenAsAttackUntilEotInstanceIds.Contains(host.BattleInstanceId))
        {
            return true;
        }

        var abilities = new List<CardCannotBeChosenAsAttackExtensions.CannotBeChosenAsAttackAbility>(2);
        CardCannotBeChosenAsAttackExtensions.CollectCannotBeChosenAsAttackAbilities(host, abilities);
        if (abilities.Count == 0)
        {
            return false;
        }

        PlayerType hostOwner = ResolveCardOwner(host.transform);
        EffectActivationContext hostCtx = BuildOnAttackActivationContext(hostOwner, host);

        for (int i = 0; i < abilities.Count; i++)
        {
            CardCannotBeChosenAsAttackExtensions.CannotBeChosenAsAttackAbility ability = abilities[i];
            if (ability.Effect == null)
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreAllConditionsMet(ability.HostConditions, hostCtx))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    /// <summary>「相手ユニットを攻撃」後のターゲット解決。true のときは以降のフィルター処理を行わない。</summary>
    private bool TryHandlePendingUnitAttackTarget(CardController clicked)
    {
        if (pendingUnitAttackAttacker == null)
        {
            return false;
        }

        if (currentPhase != BattlePhase.MainPhase)
        {
            pendingUnitAttackAttacker = null;
            return false;
        }

        PlayerType attackerOwner = ResolveCardOwner(pendingUnitAttackAttacker.transform);
        if (!IsActingSideForUi(attackerOwner))
        {
            pendingUnitAttackAttacker = null;
            return false;
        }

        if (!IsUnitAliveOnAnyDeployField(pendingUnitAttackAttacker))
        {
            pendingUnitAttackAttacker = null;
            return false;
        }

        bool clickedOnAnyField = clicked != null
            && (clicked.transform.IsChildOf(cardGameRule.PlayerDeployPanel)
                || clicked.transform.IsChildOf(enemyCardGameRule.PlayerDeployPanel));

        if (clicked == pendingUnitAttackAttacker && clickedOnAnyField)
        {
            pendingUnitAttackAttacker = null;
            pendingOnAttackEffectResolvedAttacker = null;
            Debug.Log("Unit attack canceled.");
            return true;
        }

        if (IsValidEnemyUnitAttackTarget(pendingUnitAttackAttacker, clicked, attackerOwner))
        {
            PlayerType defenderOwner = ResolveCardOwner(clicked.transform);
            CardController attacker = pendingUnitAttackAttacker;
            pendingUnitAttackAttacker = null;
            BeginUnitAttackAfterTargetDeclared(
                attacker,
                clicked,
                attackerOwner,
                defenderOwner);
            return true;
        }

        if (clickedOnAnyField)
        {
            if (clicked != null && DoesUnitPreventBeingChosenAsAttackTarget(clicked))
            {
                Debug.Log("That unit cannot be chosen as an attack target this turn.");
            }
            else
        {
            Debug.Log("Only REST enemy units can be selected as attack targets (unless attacker has AttackActiveEnemyUnit).");
            }

            return true;
        }

        pendingUnitAttackAttacker = null;
        pendingOnAttackEffectResolvedAttacker = null;
        Debug.Log("Attack target selection canceled.");
        return false;
    }

    private void OpenEnemyUnitAttackTargetSelectionUI(CardController attacker, PlayerType attackerOwner)
    {
        Canvas canvas = ResolveBattleCanvas();
        if (canvas == null)
        {
            Debug.Log("Battle canvas is not available.");
            return;
        }

        // GD04-107：指定ユニットが残っているあいだ、一覧はそれだけ。他のレストユニットは載せない。
        List<CardController> destinedOnly = new List<CardController>(2);
        AppendDestinedBattleForcedTargets(destinedOnly, attackerOwner);
        List<CardController> combatCandidates;
        if (destinedOnly.Count > 0)
        {
            combatCandidates = destinedOnly;
        }
        else
        {
            combatCandidates = CollectEnemyUnitAttackCombatCandidates(attackerOwner, attacker);
            combatCandidates = FilterEnemyUnitAttackTargetsByForce(attackerOwner, attacker, combatCandidates);
        }

        List<CardController> selectable = new List<CardController>(combatCandidates.Count);
        List<CardController> blocked = new List<CardController>(2);
        for (int i = 0; i < combatCandidates.Count; i++)
        {
            CardController unit = combatCandidates[i];
            if (unit == null)
            {
                continue;
            }

            if (DoesUnitPreventBeingChosenAsAttackTarget(unit)
                && !IsDestinedBattleTargetForAttacker(attackerOwner, unit))
            {
                blocked.Add(unit);
            }
            else
            {
                selectable.Add(unit);
            }
        }

        if (selectable.Count == 0 && blocked.Count == 0)
        {
            Debug.Log(HasForcedEnemyAttackTarget(attackerOwner, attacker)
                ? "Forced attack target is not attackable."
                : attacker.HasAttackActiveEnemyAbility()
                ? "No enemy units to attack."
                : "No REST enemy units to attack.");
            return;
        }

        List<CardController> displayUnits = BuildUnitPickDisplayList(selectable, blocked);
        ApplyAttackTargetFieldGrayOut(combatCandidates, blocked);

        GameObject root = new GameObject("AttackEnemySelect", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        root.transform.SetParent(canvas.transform, false);
        root.transform.SetAsLastSibling();
        root.SetFullSize();
        Image bg = root.GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.5f);
        bg.raycastTarget = true;

        TextMeshProUGUI title = root.CreateChildTextCustom("AttackEnemyTitle", UIAnchor.TopCenter, 620, 48);
        if (selectable.Count == 0)
        {
            title.SetLocalizedText(
                "アタック先に選べるユニットがありません",
                "No unit can be chosen as attack target");
        }
        else if (blocked.Count > 0)
        {
            title.SetLocalizedText(
                "アタック先の敵ユニットを選択（グレーは選択不可）",
                "Select enemy unit to attack (grayed = locked)");
        }
        else if (destinedOnly.Count > 0)
        {
            title.SetLocalizedText(
                "アタック先（指定されたユニットのみ）",
                "Attack target (the chosen Unit only)");
        }
        else if (HasForcedEnemyAttackTarget(attackerOwner, attacker))
        {
            title.text = "Select forced attack target";
        }
        else if (attacker.HasAttackActiveEnemyAbility())
        {
            title.text = "Select enemy unit to attack (REST or ACTIVE)";
        }
        else
        {
            title.text = "Select REST enemy unit to attack";
        }

        title.color = Color.white;
        title.fontSize = 24;
        title.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -24f);

        GameObject scrollGo = root.CreateGridScrollView(620, 420, UIAnchor.TopCenter);
        RectTransform scrollRt = scrollGo.GetComponent<RectTransform>();
        scrollRt.anchoredPosition = new Vector2(0f, -80f);
        scrollGo.ConfigureGridCellFromViewportHeight(0.78f, 56f);
        ScrollRect sr = scrollGo.GetComponent<ScrollRect>();
        RectTransform content = sr != null ? sr.content : null;
        if (content == null)
        {
            ClearAttackTargetFieldGrayOut(combatCandidates);
            Destroy(root);
            return;
        }

        for (int i = 0; i < displayUnits.Count; i++)
        {
            CardController unit = displayUnits[i];
            if (unit == null || unit.Data == null)
            {
                continue;
            }

            bool isBlocked = IsUnitInList(blocked, unit);
            GameObject cardItem = Instantiate(CardImagePrefab, content);
            CardController itemCc = cardItem.GetComponent<CardController>();
            if (itemCc != null)
            {
                itemCc.SetUp(unit.Data, _ => { });
                itemCc.ApplyFieldUnitPickPreview(unit);
            }

            GameObject statBg = new GameObject("StatBg", typeof(RectTransform), typeof(Image));
            statBg.transform.SetParent(cardItem.transform, false);
            RectTransform statBgRt = statBg.GetComponent<RectTransform>();
            statBgRt.anchorMin = new Vector2(0f, 0f);
            statBgRt.anchorMax = new Vector2(1f, 0f);
            statBgRt.pivot = new Vector2(0.5f, 0f);
            statBgRt.sizeDelta = new Vector2(0f, 28f);
            statBgRt.anchoredPosition = new Vector2(0f, 0f);
            Image statBgImg = statBg.GetComponent<Image>();
            statBgImg.color = new Color(0f, 0f, 0f, 0.55f);
            statBgImg.raycastTarget = false;

            TextMeshProUGUI statText = statBg.CreateChildTextCustom("StatText", UIAnchor.FullSize, 120, 24);
            string protectLabel = isBlocked
                ? GameLocale.T(" 選択不可", " Locked")
                : string.Empty;
            statText.text =
                $"AP:{unit.CurrentPower} HP:{unit.CurrentHp} {(unit.IsRestState ? "REST" : "ACTIVE")}{protectLabel}";
            statText.fontSize = 14;
            statText.color = Color.white;
            statText.alignment = TextAlignmentOptions.Center;

            Button btn = cardItem.GetComponent<Button>();
            if (btn == null)
            {
                btn = cardItem.AddComponent<Button>();
            }

            ApplyUnitPickCardGrayedOut(cardItem, isBlocked);
            btn.interactable = !isBlocked;
            if (isBlocked)
            {
                continue;
            }

            CardController selectedUnit = unit;
            btn.onClick.AddListener(() =>
            {
                ClearAttackTargetFieldGrayOut(combatCandidates);
                Destroy(root);

                PlayerType defenderOwner = ResolveCardOwner(selectedUnit.transform);
                pendingUnitAttackAttacker = null;
                BeginUnitAttackAfterTargetDeclared(
                    attacker,
                    selectedUnit,
                    attackerOwner,
                    defenderOwner);
            });
        }

        Button cancel = root.CreateChildButton("Cancel");
        RectTransform cancelRt = cancel.GetComponent<RectTransform>();
        cancelRt.sizeDelta = new Vector2(180f, 46f);
        cancelRt.anchoredPosition = new Vector2(0f, 48f);
        cancel.onClick.AddListener(() =>
        {
            ClearAttackTargetFieldGrayOut(combatCandidates);
            pendingUnitAttackAttacker = null;
            pendingOnAttackEffectResolvedAttacker = null;
            Destroy(root);
        });
    }

    /// <summary>アタック先選択中、場の保護ユニットを半透明にする。</summary>
    private static void ApplyAttackTargetFieldGrayOut(
        List<CardController> combatCandidates,
        List<CardController> blocked)
    {
        if (combatCandidates == null)
        {
            return;
        }

        for (int i = 0; i < combatCandidates.Count; i++)
        {
            CardController unit = combatCandidates[i];
            if (unit == null)
            {
                continue;
            }

            bool isBlocked = IsUnitInList(blocked, unit);
            ApplyUnitPickCardGrayedOut(unit.gameObject, isBlocked);
        }
    }

    private static void ClearAttackTargetFieldGrayOut(List<CardController> combatCandidates)
    {
        if (combatCandidates == null)
        {
            return;
        }

        for (int i = 0; i < combatCandidates.Count; i++)
        {
            CardController unit = combatCandidates[i];
            if (unit == null)
            {
                continue;
            }

            ApplyUnitPickCardGrayedOut(unit.gameObject, false);
        }
    }

    // カードの攻撃対象を選択するUIを表示するメソッド
    /// <summary>
    /// OnAttack の味方ユニット向け GrantAttackFlag（例: ジャスティス＋パイロット攻撃時の三隻同盟トークン）。
    /// キラのデバフと同じ「攻撃宣言後・戦闘前」タイミングで UI を出す。
    /// </summary>
    private bool TryOpenOnAttackAllyGrantAttackFlagSelection(
        CardController attacker,
        PlayerType attackerOwner,
        System.Action onResolved)
    {
        if (attacker == null || attacker.Data == null)
        {
            return false;
        }

        if (attacker.MountedPilot == null || attacker.MountedPilot.Data == null)
        {
            return false;
        }

        EffectActivationContext ctx = BuildOnAttackActivationContext(attackerOwner, attacker);
        List<CardController> effectSources = new List<CardController> { attacker };
        if (attacker.MountedPilot.Data != null)
        {
            effectSources.Add(attacker.MountedPilot);
        }

        for (int sourceIndex = 0; sourceIndex < effectSources.Count; sourceIndex++)
        {
            CardController sourceCard = effectSources[sourceIndex];
            if (sourceCard?.Data?.timedEffects == null)
            {
                continue;
            }

            for (int i = 0; i < sourceCard.Data.timedEffects.Count; i++)
            {
                TimedEffectData timed = sourceCard.Data.timedEffects[i];
                if (timed == null || timed.timing != EffectTiming.OnAttack || !timed.HasResolvedEffects())
                {
                    continue;
                }

                if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, ctx))
                {
                    continue;
                }

                IReadOnlyList<EffectData> resolvedOnAttack = timed.GetResolvedEffects();
                for (int j = 0; j < resolvedOnAttack.Count; j++)
                {
                    EffectData effect = resolvedOnAttack[j];
                    if (effect == null || effect.type != EffectType.GrantAttackFlag)
                    {
                        continue;
                    }

                    if (!effect.target.IsAllyUnitPickTarget())
                    {
                        Debug.LogWarning(
                            $"[OnAttack] GrantAttackFlag skipped: target must be AllyUnit/AllyOtherUnit "
                            + $"(got {effect.target}) card:{sourceCard.Data?.cardName}");
                        continue;
                    }

                    if (!ShouldApplyChainedEffect(effect, ctx, "OnAttackAllyGrant"))
                    {
                        continue;
                    }

                    List<CardController> candidates = ResolveSelectableEffectTargets(
                        sourceCard,
                        attackerOwner,
                        effect);
                    if (candidates.Count == 0)
                    {
                        Debug.Log(
                            $"[OnAttack] GrantAttackFlag: 候補なし ({effect.FormatEffectSelectionSummary()}) "
                            + $"attacker:{attacker.Data.cardName}");
                        continue;
                    }

                    Debug.Log(
                        $"[OnAttack] GrantAttackFlag UI: 候補{candidates.Count}体 "
                        + $"attacker:{attacker.Data.cardName} pilot:{attacker.MountedPilot.Data.cardName}");

                    if (attackerOwner == PlayerType.Enemy)
                    {
                        EnemyAiEffectPickContext pickCtx = BuildEnemyAiEffectPickContext(
                            attackerOwner,
                            sourceCard,
                            attacker,
                            null);
                        CardController picked = PickEnemyAiEffectTarget(effect, pickCtx, candidates);
                        if (picked != null)
                        {
                            ApplyEffectToSpecificTargets(
                                sourceCard,
                                attackerOwner,
                                effect,
                                new List<CardController> { picked });
                        }

                        return false;
                    }

                    OpenManualUnitTargetSelectionUI(
                        sourceCard,
                        attackerOwner,
                        effect,
                        candidates,
                        attacker,
                        picked =>
                        {
                            if (picked != null)
                            {
                                ApplyEffectToSpecificTargets(
                                    sourceCard,
                                    attackerOwner,
                                    effect,
                                    new List<CardController> { picked });
                            }

                            _onAttackPreCombatCompletedAttacker = attacker;
                            onResolved?.Invoke();
                        });
                    return true;
                }
            }
        }

        return false;
    }

    private readonly struct OnAttackEnemyEffectCursor
    {
        public OnAttackEnemyEffectCursor(int sourceIndex, int timedIndex, int effectIndex)
        {
            SourceIndex = sourceIndex;
            TimedIndex = timedIndex;
            EffectIndex = effectIndex;
        }

        public int SourceIndex { get; }
        public int TimedIndex { get; }
        public int EffectIndex { get; }

        public OnAttackEnemyEffectCursor AfterCurrentEffect()
        {
            return new OnAttackEnemyEffectCursor(SourceIndex, TimedIndex, EffectIndex + 1);
        }

        public OnAttackEnemyEffectCursor AfterCurrentTimed()
        {
            return new OnAttackEnemyEffectCursor(SourceIndex, TimedIndex + 1, 0);
        }
    }

    /// <summary>搭乗パイロットとユニット双方に敵対象 OnAttack がある場合の解決順（選択結果）。</summary>
    private List<CardController> _pendingOnAttackEnemyEffectSourceOrder;

    /// <summary>OnAttack 敵対象効果のソース順。プレイヤー選択があればそれを優先。</summary>
    private List<CardController> BuildOnAttackEnemyEffectSources(CardController attacker)
    {
        if (_pendingOnAttackEnemyEffectSourceOrder != null)
        {
            return new List<CardController>(_pendingOnAttackEnemyEffectSourceOrder);
        }

        // フォールバック（AI／片方のみ）: 従来どおりパイロット優先
        List<CardController> effectSources = new List<CardController>();
        if (attacker?.MountedPilot != null && attacker.MountedPilot.Data != null)
        {
            effectSources.Add(attacker.MountedPilot);
        }

        if (attacker != null)
        {
            effectSources.Add(attacker);
        }

        return effectSources;
    }

    /// <summary>【アタック時】任意コスト付きブロックに、支払後に選べる相手ユニットがいるか。</summary>
    private bool TimedOnAttackEnemyBlockHasSelectableTarget(
        CardController sourceCard,
        PlayerType ownerType,
        TimedEffectData timed)
    {
        if (timed == null)
        {
            return false;
        }

        IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
        for (int i = 0; i < resolved.Count; i++)
        {
            EffectData effect = resolved[i];
            if (effect == null || effect.resolveAfterDealtBattleDamage)
            {
                continue;
            }

            if (!effect.target.IsOpponentUnitTarget() && !effect.type.UsesTargetCountValue())
            {
                continue;
            }

            List<CardController> candidates = ResolveSelectableEffectTargets(sourceCard, ownerType, effect);
            if (candidates != null && candidates.Count > 0)
            {
                return true;
            }
        }

        return false;
    }

    private List<TimedEffectData> CollectOnAttackEnemyTargetBlocksForSource(
        CardController sourceCard,
        CardController attacker,
        PlayerType attackerOwner)
    {
        List<TimedEffectData> blocks = new List<TimedEffectData>();
        if (sourceCard?.Data == null || attacker == null)
        {
            return blocks;
        }

        if (sourceCard.Data.timedEffects == null)
        {
            AppendGrantedAttackDeal1BlockIfNeeded(sourceCard, attacker, blocks);
            return blocks;
        }

        EffectActivationContext activationContext = BuildOnAttackActivationContext(attackerOwner, attacker);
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

            IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
            bool relevant = false;
            for (int j = 0; j < resolved.Count; j++)
            {
                EffectData effect = resolved[j];
                if (effect == null)
                {
                    continue;
                }

                if (effect.target.IsOpponentUnitTarget() || effect.type.UsesTargetCountValue())
                {
                    // バトルダメージ付与後解決（Exia Repair 等）は戦闘前チェーンに載せない
                    if (effect.resolveAfterDealtBattleDamage)
                    {
                        continue;
                    }

                    // GD04-049 等: 除外後のユニット／ベース破壊はプレコンバットチェーンで解決済み。
                    if (effect.AllowsEnemyUnitOrBaseAsBattleTarget() && effect.type == EffectType.Destroy)
                    {
                        continue;
                    }

                    relevant = true;
                    break;
                }
            }

            if (relevant)
            {
                blocks.Add(timed);
            }
        }

        AppendGrantedAttackDeal1BlockIfNeeded(sourceCard, attacker, blocks);
        return blocks;
    }

    private void ContinueOnAttackEnemyEffectResolution(
        CardController attacker,
        PlayerType attackerOwner,
        CardController attackedTarget,
        System.Action onAllComplete,
        OnAttackEnemyEffectCursor cursor)
    {
        if (TryOpenOnAttackEnemySelectionPanel(attacker, attackerOwner, attackedTarget, onAllComplete, cursor))
        {
            return;
        }

        _pendingOnAttackEnemyEffectSourceOrder = null;
        onAllComplete?.Invoke();
    }

    private bool TryOpenOnAttackEnemySelectionPanel(
        CardController attacker,
        PlayerType attackerOwner,
        CardController attackedTarget,
        System.Action onResolved = null,
        OnAttackEnemyEffectCursor cursor = default)
    {
        if (attacker == null || attacker.Data == null)
        {
            return false;
        }

        bool isStartCursor = cursor.SourceIndex == 0 && cursor.TimedIndex == 0 && cursor.EffectIndex == 0;
        if (isStartCursor && _pendingOnAttackEnemyEffectSourceOrder == null)
        {
            ResetGrantedAttackDeal1ResolvedThisAttack();
            List<TimedEffectData> unitBlocks = CollectOnAttackEnemyTargetBlocksForSource(
                attacker,
                attacker,
                attackerOwner);
            CardController pilot = attacker.MountedPilot;
            List<TimedEffectData> pilotBlocks = CollectOnAttackEnemyTargetBlocksForSource(
                pilot,
                attacker,
                attackerOwner);
            if (unitBlocks.Count > 0 && pilotBlocks.Count > 0)
            {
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
                            _pendingOnAttackEnemyEffectSourceOrder = null;
                            onResolved?.Invoke();
                            return;
                        }

                        _pendingOnAttackEnemyEffectSourceOrder = new List<CardController>(ordered.Count);
                        for (int i = 0; i < ordered.Count; i++)
                        {
                            if (ordered[i]?.Source != null)
                            {
                                _pendingOnAttackEnemyEffectSourceOrder.Add(ordered[i].Source);
                            }
                        }

                        if (!TryOpenOnAttackEnemySelectionPanelCore(
                            attacker,
                            attackerOwner,
                            attackedTarget,
                            () =>
                            {
                                _pendingOnAttackEnemyEffectSourceOrder = null;
                                onResolved?.Invoke();
                            },
                            default))
                        {
                            _pendingOnAttackEnemyEffectSourceOrder = null;
                            onResolved?.Invoke();
                        }
                    },
                    autoPilotFirst: true);
                return true;
            }
        }

        return TryOpenOnAttackEnemySelectionPanelCore(
            attacker,
            attackerOwner,
            attackedTarget,
            () =>
            {
                if (isStartCursor)
                {
                    _pendingOnAttackEnemyEffectSourceOrder = null;
                }

                onResolved?.Invoke();
            },
            cursor);
    }

    private bool TryOpenOnAttackEnemySelectionPanelCore(
        CardController attacker,
        PlayerType attackerOwner,
        CardController attackedTarget,
        System.Action onResolved,
        OnAttackEnemyEffectCursor cursor)
    {
        if (attacker == null || attacker.Data == null)
        {
            return false;
        }

        EffectActivationContext activationContext = BuildOnAttackActivationContext(attackerOwner, attacker);
        List<CardController> effectSources = BuildOnAttackEnemyEffectSources(attacker);

        for (int sourceIndex = cursor.SourceIndex; sourceIndex < effectSources.Count; sourceIndex++)
        {
            CardController sourceCard = effectSources[sourceIndex];
            if (sourceCard == null || sourceCard.Data == null)
            {
                continue;
            }

            int timedStart = sourceIndex == cursor.SourceIndex ? cursor.TimedIndex : 0;
            int timedCount = sourceCard.Data.timedEffects != null ? sourceCard.Data.timedEffects.Count : 0;
            for (int i = timedStart; i < timedCount; i++)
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

                if (timed.activationCost > 0)
                {
                    string payKey = MakeOnAttackOptionalActivationCostKey(sourceCard, i);
                    if (_onAttackOptionalActivationCostDeclined.Contains(payKey))
                    {
                        continue;
                    }

                    if (!_onAttackOptionalActivationCostPaid.Contains(payKey))
                    {
                        if (!CanAffordOnAttackOptionalActivationCost(attackerOwner, timed.activationCost)
                            || !TimedOnAttackEnemyBlockHasSelectableTarget(
                                sourceCard, attackerOwner, timed))
                        {
                            continue;
                        }

                        int resumeEffectIndex =
                            sourceIndex == cursor.SourceIndex && i == timedStart
                                ? cursor.EffectIndex
                                : 0;
                        OnAttackEnemyEffectCursor resumeCursor =
                            new OnAttackEnemyEffectCursor(sourceIndex, i, resumeEffectIndex);
                        OnAttackEnemyEffectCursor skipCursor = resumeCursor.AfterCurrentTimed();
                        TryPayOptionalOnAttackActivationCost(
                            sourceCard,
                            attackerOwner,
                            timed.activationCost,
                            () =>
                            {
                                _onAttackOptionalActivationCostPaid.Add(payKey);
                                ContinueOnAttackEnemyEffectResolution(
                                    attacker,
                                    attackerOwner,
                                    attackedTarget,
                                    onResolved,
                                    resumeCursor);
                            },
                            () =>
                            {
                                _onAttackOptionalActivationCostDeclined.Add(payKey);
                                ContinueOnAttackEnemyEffectResolution(
                                    attacker,
                                    attackerOwner,
                                    attackedTarget,
                                    onResolved,
                                    skipCursor);
                            });
                        return true;
                    }
                }

                IReadOnlyList<EffectData> resolvedOnAttack = timed.GetResolvedEffects();
                int effectStart = sourceIndex == cursor.SourceIndex && i == timedStart ? cursor.EffectIndex : 0;
                for (int j = effectStart; j < resolvedOnAttack.Count; j++)
                {
                    EffectData effect = resolvedOnAttack[j];
                    if (effect == null)
                    {
                        continue;
                    }

                    if (!effect.target.IsOpponentUnitTarget()
                        && !effect.type.UsesTargetCountValue())
                    {
                        // GD04-052 等: 相手ユニットを選んだあと、自身へのダメージを解決する。
                        if (IsOnAttackFollowUpAfterOpponentUnitEffect(resolvedOnAttack, j)
                            && ShouldApplyChainedEffect(effect, activationContext, "OnAttackEnemyFollowUp"))
                        {
                            bool alreadyAppliedSelfDamage = effect.type == EffectType.Damage
                                && effect.target == TargetType.Self
                                && _onAttackSelfDamageFollowUpAppliedAttacker == attacker;
                            if (!alreadyAppliedSelfDamage)
                            {
                                ApplyEffect(sourceCard, attackerOwner, effect);
                            }
                            Debug.Log(
                                $"[OnAttack] 相手ユニット選択後の後続効果を解決 "
                                + $"({sourceCard?.Data?.cardName} effect:{effect.type} target:{effect.target})");
                            OnAttackEnemyEffectCursor followUpNext =
                                new OnAttackEnemyEffectCursor(sourceIndex, i, j).AfterCurrentEffect();
                            ContinueOnAttackAfterAppliedEffect(
                                attacker,
                                effect,
                                () => ContinueOnAttackEnemyEffectResolution(
                                    attacker,
                                    attackerOwner,
                                    attackedTarget,
                                    onResolved,
                                    followUpNext));
                            return true;
                        }

                        continue;
                    }

                    // GD04-049 等: 除外後のユニット／ベース破壊はプレコンバットチェーン専任。
                    if (effect.AllowsEnemyUnitOrBaseAsBattleTarget() && effect.type == EffectType.Destroy)
                    {
                        continue;
                    }

                    OnAttackEnemyEffectCursor nextCursor = new OnAttackEnemyEffectCursor(sourceIndex, i, j).AfterCurrentEffect();
                    System.Action stepResolved = () => ContinueOnAttackEnemyEffectResolution(
                        attacker,
                        attackerOwner,
                        attackedTarget,
                        onResolved,
                        nextCursor);

                    if (TryResolveOnAttackLowestEnemyReturn(
                        sourceCard,
                        attacker,
                        attackerOwner,
                        effect,
                        stepResolved))
                    {
                        return true;
                    }

                    if (effect.type == EffectType.ReturnUnitToDeckBottom)
                    {
                        continue;
                    }

                    // Destroy 等は RequiresManualUnitSelection が true のため、
                    // 攻撃対象限定（Exia Repair 含む）を手動選択より先に処理する。
                    if (effect.selectionMode.IsAttackedTargetOnlyMode())
                    {
                        // バトルダメージ付与後に解決する効果は戦闘前ではスキップする。
                        if (effect.resolveAfterDealtBattleDamage)
                        {
                            continue;
                        }

                        if (attackedTarget == null
                            || attackedTarget.Data == null
                            || !attackedTarget.Data.IsUnitLike())
                        {
                            continue;
                        }

                        if (effect.target == TargetType.RestEnemyUnit && !attackedTarget.IsRestState)
                        {
                            continue;
                        }

                        List<CardController> singleTarget = new List<CardController> { attackedTarget };
                        FilterTargetsByUnitCondition(singleTarget, effect, sourceCard, attackerOwner);
                        if (singleTarget.Count == 0)
                        {
                            continue;
                        }

                        System.Action applyAttackedTarget = () =>
                        ApplyEffectToSpecificTargets(sourceCard, attackerOwner, effect, singleTarget);
                        if (attackerOwner == PlayerType.Player)
                        {
                            InvokePlayerManualUnitSelectionCallback(applyAttackedTarget);
                        }
                        else
                        {
                            applyAttackedTarget();
                        }
                        continue;
                    }

                    if (EffectRequiresManualUnitSelection(effect))
                    {
                        List<CardController> bounceCandidates = ResolveSelectableEffectTargets(
                            sourceCard,
                            attackerOwner,
                            effect);
                        OnAttackEnemyEffectCursor skipRestOfTimed =
                            new OnAttackEnemyEffectCursor(sourceIndex, i, j).AfterCurrentTimed();
                        System.Action skipRemainingIfAbort = effect.abortRemainingChainOnSkip
                            ? () => ContinueOnAttackEnemyEffectResolution(
                                attacker,
                                attackerOwner,
                                attackedTarget,
                                onResolved,
                                skipRestOfTimed)
                            : null;
                        if (bounceCandidates.Count == 0)
                        {
                            // 「そうしたなら」：破壊対象が無ければ後続ダメージ等は解決しない
                            if (effect.abortRemainingChainOnSkip)
                            {
                                skipRemainingIfAbort();
                                return true;
                            }

                            continue;
                        }

                        if (TryResolveOnAttackManualUnitPick(
                            sourceCard,
                            attacker,
                            attackerOwner,
                            effect,
                            bounceCandidates,
                            stepResolved,
                            onResolved,
                            attackedTarget,
                            skipRemainingIfAbort))
                        {
                        return true;
                    }

                        if (effect.abortRemainingChainOnSkip)
                        {
                            skipRemainingIfAbort();
                            return true;
                        }

                        continue;
                    }

                    if (effect.target == TargetType.EnemyAllUnits)
                    {
                        ApplyEffectToSpecificTargets(
                            sourceCard,
                            attackerOwner,
                            effect,
                            GetAliveEnemyUnits(attackerOwner));
                        continue;
                    }

                    if (effect.selectionMode == EffectSelectionMode.Unset)
                    {
                        List<CardController> autoTargets = ResolveEffectTargets(sourceCard, attackerOwner, effect);
                        if (autoTargets.Count == 0)
                        {
                            continue;
                        }

                        if (NeedsLowestStatUnitManualPick(effect, autoTargets))
                        {
                            OpenEnemyUnitEffectSelectionUI(
                                sourceCard,
                                attacker,
                                attackerOwner,
                                effect,
                                autoTargets,
                                stepResolved);
                            return true;
                        }

                        ApplyEffectToSpecificTargets(sourceCard, attackerOwner, effect, autoTargets);
                        continue;
                    }

                    List<CardController> enemyUnits = ResolveSelectableEffectTargets(sourceCard, attackerOwner, effect);
                    if (enemyUnits.Count == 0)
                    {
                        continue;
                    }

                    var enemyBlocked = new List<CardController>();
                    CollectOnAttackDestroyBlockedUnits(effect, attacker, attackedTarget, enemyBlocked);
                    RemoveUnitsFromList(enemyUnits, enemyBlocked);
                    if (enemyUnits.Count == 0)
                    {
                        continue;
                    }

                    OpenEnemyUnitEffectSelectionUI(
                        sourceCard,
                        attacker,
                        attackerOwner,
                        effect,
                        enemyUnits,
                        stepResolved,
                        onSkipRemainingEffects: null,
                        chooserSide: PlayerType.Player,
                        blockedUnits: enemyBlocked);
                    return true;
                }
            }

            if (TryBeginGrantedAttackDeal1OnAttack(
                sourceCard,
                attacker,
                attackerOwner,
                attackedTarget,
                onResolved,
                sourceIndex))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>OnAttack 手動ユニット選択。相手選択は UI（オンラインは相手クライアント）で行い、Destroy 後は OnDestroyed 完了まで待つ。</summary>
    private bool TryResolveOnAttackManualUnitPick(
        CardController sourceCard,
        CardController attacker,
        PlayerType attackerOwner,
        EffectData effect,
        List<CardController> candidates,
        System.Action stepResolved,
        System.Action onAllComplete = null,
        CardController attackedTarget = null,
        System.Action onSkipRemainingEffects = null)
    {
        if (sourceCard == null || effect == null || candidates == null)
        {
            return false;
        }

        var blocked = new List<CardController>();
        CollectOnAttackDestroyBlockedUnits(effect, attacker, attackedTarget, blocked);
        List<CardController> selectable = new List<CardController>(candidates);
        RemoveUnitsFromList(selectable, blocked);
        if (selectable.Count == 0)
        {
            return false;
        }

        PlayerType chooser = ResolveOnAttackEffectChooser(attackerOwner, effect);

        // オンライン：相手が選ぶ場合は相手クライアントの UI へ委譲し、自分は effectthink で待つ
        if (chooser == PlayerType.Enemy
            && IsOnlineBattle()
            && !_applyingRemoteBattleAction
            && TryBeginOnlineOpponentUnitPick(
                sourceCard,
                attacker,
                attackerOwner,
                effect,
                selectable,
                stepResolved,
                onAllComplete,
                blocked))
        {
            return true;
        }

        // ローカル UI（プレイヤー選択、またはオフライン時の相手選択）
        OpenEnemyUnitEffectSelectionUI(
            sourceCard,
            attacker,
            attackerOwner,
            effect,
            selectable,
            stepResolved,
            onSkipRemainingEffects,
            chooser,
            blocked);
        return true;
    }

    private static PlayerType ResolveOnAttackEffectChooser(PlayerType effectOwner, EffectData effect)
    {
        if (effect != null && effect.opponentChoosesTarget)
        {
            return effectOwner == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
        }

        return effectOwner;
    }

    /// <summary>Destroy は OnDestroyed（Look 等）完了まで待ってから次へ。解決側には effectthink を出さない。</summary>
    private void ContinueOnAttackAfterAppliedEffect(
        CardController attackUnit,
        EffectData effect,
        System.Action onResolved,
        System.Action onSkipRemainingEffects = null)
    {
        if (effect != null && effect.type == EffectType.Rest)
        {
            StartCoroutine(CoContinueOnAttackAfterRestEffect(
                attackUnit,
                effect,
                onResolved,
                onSkipRemainingEffects));
            return;
        }

        bool waitTriggeredWatch = HasPendingLocalApReducedWatch
            || HasPendingLocalEffectDamageTakenWatch
            || _apReducedWatchFlushRunning
            || _effectDamageTakenWatchFlushRunning
            || HasPendingRemoteOnDestroyedResolution;
        if ((effect != null && effect.type == EffectType.Destroy) || waitTriggeredWatch)
        {
            StartCoroutine(CoContinueOnAttackAfterDestroyPipeline(attackUnit, onResolved, waitTriggeredWatch));
            return;
        }

        pendingOnAttackEffectResolvedAttacker = attackUnit;
        onResolved?.Invoke();
    }

    /// <summary>
    /// Gディフェンサー置換確認のあと、「そうしたなら」後続へ進む。
    /// レスト未成立なら後続（AP-2 等）を打ち切る。
    /// </summary>
    private IEnumerator CoContinueOnAttackAfterRestEffect(
        CardController attackUnit,
        EffectData effect,
        System.Action onResolved,
        System.Action onSkipRemainingEffects)
    {
        yield return new WaitUntil(() => !_gDefenserRestReplaceApplying);

        if (ShouldAbortRemainingChainAfterManualUnitEffect(effect))
        {
            Debug.Log("[OnAttack] Rest 未成立のため後続効果を打ち切ります。");
            pendingOnAttackEffectResolvedAttacker = attackUnit;
            if (onSkipRemainingEffects != null)
            {
                onSkipRemainingEffects.Invoke();
            }
            else
            {
                onResolved?.Invoke();
            }

            yield break;
        }

        bool waitTriggeredWatch = HasPendingLocalApReducedWatch
            || HasPendingLocalEffectDamageTakenWatch
            || _apReducedWatchFlushRunning
            || _effectDamageTakenWatchFlushRunning
            || HasPendingRemoteOnDestroyedResolution;
        if (waitTriggeredWatch)
        {
            yield return CoContinueOnAttackAfterDestroyPipeline(attackUnit, onResolved, waitTriggeredWatch);
            yield break;
        }

        pendingOnAttackEffectResolvedAttacker = attackUnit;
        onResolved?.Invoke();
    }

    private IEnumerator CoContinueOnAttackAfterDestroyPipeline(
        CardController attackUnit,
        System.Action onResolved,
        bool waitApReduced = false)
    {
        // 破壊時 Look／回収、および相手効果による AP 減少割り込みが終わるまで待つ。
        // effectthink は「待たされている側」だけに出す（PrepareOnlineOnDestroyedWait / OpponentUnitPick / EffectThinkWait）。
        if (waitApReduced)
        {
            yield return FlushPendingApReducedByOpponentWatchCoroutine();
            yield return FlushPendingEffectDamageTakenFromOpponentWatchCoroutine();
        }

        yield return WaitUntilBlockingChoiceOrTrashUiCleared();

        if (attackUnit == null
            || !IsCardControllerInstanceValid(attackUnit)
            || attackUnit.Data == null
            || !attackUnit.Data.IsUnitLike()
            || attackUnit.CurrentHp <= 0
            || !IsCardOnBattleZone(attackUnit))
        {
            Debug.Log("[OnAttack] 攻撃ユニットが破壊されたため攻撃を中断します。");
            pendingUnitAttackAttacker = null;
            pendingOnAttackEffectResolvedAttacker = null;
            CancelPendingUnitAttackFlow();
            yield break;
        }

        pendingOnAttackEffectResolvedAttacker = attackUnit;
        onResolved?.Invoke();
    }

    private void OpenEnemyUnitEffectSelectionUI(
        CardController effectSourceCard,
        CardController attackingUnit,
        PlayerType attackerOwner,
        EffectData effect,
        List<CardController> enemyUnits,
        System.Action onResolved = null,
        System.Action onSkipRemainingEffects = null,
        PlayerType chooserSide = PlayerType.Player,
        List<CardController> blockedUnits = null)
    {
        CardController attackUnit = attackingUnit ?? pendingUnitAttackAttacker ?? effectSourceCard;

        Canvas canvas = ResolveBattleCanvas();
        if (canvas == null)
        {
            pendingOnAttackEffectResolvedAttacker = attackUnit;
            onResolved?.Invoke();
            return;
        }

        List<CardController> selectable = enemyUnits != null
            ? new List<CardController>(enemyUnits)
            : new List<CardController>();
        List<CardController> blocked = blockedUnits != null
            ? new List<CardController>(blockedUnits)
            : new List<CardController>();
        RemoveUnitsFromList(selectable, blocked);
        List<CardController> displayUnits = BuildUnitPickDisplayList(selectable, blocked);

        GameObject root = new GameObject("OnAttackEffectSelect", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        activeOnActionPopupRoot = root;
        isOnActionPopupOpen = true;
        root.transform.SetParent(canvas.transform, false);
        root.transform.SetAsLastSibling();
        root.SetFullSize();
        Image bg = root.GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.5f);
        bg.raycastTarget = true;

        TextMeshProUGUI title = root.CreateChildTextCustom("EffectSelectTitle", UIAnchor.TopCenter, 720, 48);
        title.text = FormatOnAttackUnitSelectionTitle(effect, chooserSide);
        title.color = Color.white;
        title.fontSize = 22;
        title.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -24f);

        GameObject scrollGo = root.CreateGridScrollView(620, 420, UIAnchor.TopCenter);
        RectTransform scrollRt = scrollGo.GetComponent<RectTransform>();
        scrollRt.anchoredPosition = new Vector2(0f, -80f);
        scrollGo.ConfigureGridCellFromViewportHeight(0.78f, 56f);
        ScrollRect sr = scrollGo.GetComponent<ScrollRect>();
        RectTransform content = sr != null ? sr.content : null;

        List<CardController> selected = new List<CardController>();
        for (int i = 0; i < displayUnits.Count; i++)
        {
            CardController unit = displayUnits[i];
            if (content == null || unit == null)
            {
                continue;
            }

            bool isBlocked = IsUnitInList(blocked, unit);
            GameObject cardItem = Instantiate(CardImagePrefab, content);
            CardController itemCc = cardItem.GetComponent<CardController>();

            GameObject statBg = new GameObject("StatBg", typeof(RectTransform), typeof(Image));
            statBg.transform.SetParent(cardItem.transform, false);
            RectTransform statBgRt = statBg.GetComponent<RectTransform>();
            statBgRt.anchorMin = new Vector2(0f, 0f);
            statBgRt.anchorMax = new Vector2(1f, 0f);
            statBgRt.pivot = new Vector2(0.5f, 0f);
            statBgRt.sizeDelta = new Vector2(0f, 28f);
            statBgRt.anchoredPosition = new Vector2(0f, 0f);
            Image statBgImg = statBg.GetComponent<Image>();
            statBgImg.color = new Color(0f, 0f, 0f, 0.55f);
            statBgImg.raycastTarget = false;

            TextMeshProUGUI statText = statBg.CreateChildTextCustom("StatText", UIAnchor.FullSize, 120, 24);
            if (isBlocked)
            {
                statText.text =
                    $"AP:{unit.CurrentPower} HP:{unit.CurrentHp} {(unit.IsRestState ? "REST" : "ACTIVE")} | Unavailable";
            }
            else
            {
                string scoreLabel = FormatOnAttackEnemyTargetScoreLabelEnglish(
                    attackingUnit,
                    unit,
                    attackerOwner,
                    effectSourceCard,
                    effect);
                statText.text = string.IsNullOrEmpty(scoreLabel)
                    ? $"AP:{unit.CurrentPower} HP:{unit.CurrentHp} {(unit.IsRestState ? "REST" : "ACTIVE")}"
                    : $"AP:{unit.CurrentPower} HP:{unit.CurrentHp} {(unit.IsRestState ? "REST" : "ACTIVE")} | {scoreLabel}";
            }

            statText.fontSize = 14;
            statText.color = Color.white;
            statText.alignment = TextAlignmentOptions.Center;

            Button btn = cardItem.GetComponent<Button>();
            if (btn == null)
            {
                btn = cardItem.AddComponent<Button>();
            }

            ApplyUnitPickCardGrayedOut(cardItem, isBlocked);
            if (isBlocked)
            {
                if (itemCc != null && unit.Data != null)
                {
                    itemCc.SetUp(unit.Data, _ => { });
                    itemCc.ApplyFieldUnitPickPreview(unit);
                }

                continue;
            }

            Image baseImage = cardItem.GetComponent<Image>();
            Color original = baseImage != null ? baseImage.color : Color.white;
            bool consumed = false;
            UnityEngine.Events.UnityAction handleSelect = () =>
            {
                if (consumed)
                {
                    return;
                }

                bool immediateSinglePick = effect.type.RequiresManualUnitSelection()
                    || effect.selectionMode.IsImmediateSinglePick()
                    || effect.type == EffectType.ReturnUnitToDeckBottom;
                if (immediateSinglePick)
                {
                    consumed = true;
                    System.Action applyPick = () => ApplyEffectToSpecificTargets(
                        effectSourceCard,
                        attackerOwner,
                        effect,
                        new List<CardController> { unit });
                    // 相手選択（chooser=Enemy）でもローカル UI で選んだ結果なので、
                    // Player 効果の手動適用ガードを通すため必ずコールバック経由にする。
                    InvokePlayerManualUnitSelectionCallback(applyPick);
                    // 相手へダメージした直後に、同じ選択で自身ダメージ後続も解決する。
                    ApplyOnAttackSelfDamageFollowUpsAfterEnemyPick(
                        effectSourceCard,
                        attackUnit,
                        attackerOwner,
                        effect);
                    Debug.Log(
                        $"[OnAttack] 効果対象を選択 ({effectSourceCard?.Data?.cardName} → {unit.Data?.cardName}) "
                        + $"chooser:{chooserSide}");
                    ReleaseOnActionPopupState(root);
                    Destroy(root);
                    ContinueOnAttackAfterAppliedEffect(
                        attackUnit,
                        effect,
                        onResolved,
                        onSkipRemainingEffects);
                    return;
                }

                if (selected.Contains(unit))
                {
                    selected.Remove(unit);
                    if (baseImage != null)
                    {
                        baseImage.color = original;
                    }
                }
                else
                {
                    selected.Add(unit);
                    if (baseImage != null)
                    {
                        baseImage.color = new Color(0.7f, 1f, 0.7f, 1f);
                    }
                }
            };

            if (itemCc != null && unit.Data != null)
            {
                itemCc.SetUp(unit.Data, _ => handleSelect());
                itemCc.ApplyFieldUnitPickPreview(unit);
            }

            btn.targetGraphic = baseImage;
            btn.onClick.AddListener(handleSelect);
        }

        if (effect.selectionMode == EffectSelectionMode.SelectMultipleEnemyUnits)
        {
            Button confirm = root.CreateChildButton("Confirm");
            RectTransform confirmRt = confirm.GetComponent<RectTransform>();
            confirmRt.sizeDelta = new Vector2(180f, 46f);
            confirmRt.anchoredPosition = new Vector2(-100f, 48f);
            confirm.onClick.AddListener(() =>
            {
                if (selected.Count == 0)
                {
                    Debug.Log("効果対象を1体以上選択してください。");
                    return;
                }

                System.Action applyPicks = () =>
                {
                ApplyEffectToSpecificTargets(effectSourceCard, attackerOwner, effect, selected);
                Debug.Log(
                        $"[OnAttack] 効果対象を複数選択 ({effectSourceCard?.Data?.cardName})。");
                ReleaseOnActionPopupState(root);
                Destroy(root);
                    ContinueOnAttackAfterAppliedEffect(
                        attackUnit,
                        effect,
                        onResolved,
                        onSkipRemainingEffects);
                };
                InvokePlayerManualUnitSelectionCallback(applyPicks);
            });
        }

        // 任意効果の Cancel＝効果スキップして攻撃続行。必須の Damage / Destroy は Cancel で攻撃中断しない。
        bool optionalSkip = effect != null
            && effect.optionalPlayerConfirm
            && !effect.opponentChoosesTarget
            && chooserSide == attackerOwner;
        bool showCancel = optionalSkip;

        if (showCancel)
        {
        Button cancel = root.CreateChildButton("Cancel");
        RectTransform cancelRt = cancel.GetComponent<RectTransform>();
        cancelRt.sizeDelta = new Vector2(180f, 46f);
        cancelRt.anchoredPosition = new Vector2(100f, 48f);
        cancel.onClick.AddListener(() =>
        {
            ReleaseOnActionPopupState(root);
            Destroy(root);

                if (optionalSkip)
                {
                    Debug.Log(
                        $"[OnAttack] 任意効果を Cancel（スキップ）: {effectSourceCard?.Data?.cardName} "
                        + $"effect:{effect?.type}");
                    pendingOnAttackEffectResolvedAttacker = attackUnit;
                    if (onSkipRemainingEffects != null)
                    {
                        onSkipRemainingEffects.Invoke();
                    }
                    else
                    {
                        onResolved?.Invoke();
                    }

                    return;
                }

                pendingUnitAttackAttacker = null;
                pendingOnAttackEffectResolvedAttacker = null;
            CancelPendingUnitAttackFlow();
        });
        }
    }

    private static string FormatOnAttackUnitSelectionTitle(EffectData effect, PlayerType chooserSide)
    {
        if (effect == null)
        {
            return "Select effect target unit";
        }

        if (effect.type == EffectType.Damage)
        {
            return "Damage — Choose an enemy Unit";
        }

        if (effect.type == EffectType.Bounce)
        {
            return "Bounce — Choose a Unit to return to hand";
        }

        if (effect.type == EffectType.Rest)
        {
            return "REST — Choose a Unit";
        }

        if (effect.type == EffectType.Activate)
        {
            return effect.filterTargetIsBlocker
                ? "Activate — Choose a Blocker (REST only)"
                : "Activate — Choose a Unit (REST only)";
        }

        if (effect.type == EffectType.Destroy)
        {
            string optionalSuffix = effect.optionalPlayerConfirm && !effect.opponentChoosesTarget
                ? " (Cancel to skip)"
                : string.Empty;

            if (effect.opponentChoosesTarget)
            {
                return chooserSide == PlayerType.Player
                    ? "Destroy — Choose one of your Units (attacked Unit unavailable)"
                    : "Destroy — Opponent chooses a Unit (attacked Unit unavailable)";
            }

            if (effect.target.IsAllyUnitPickTarget())
            {
                return chooserSide == PlayerType.Player
                    ? "Destroy — Choose one of your Units (attacker unavailable)" + optionalSuffix
                    : "Destroy — Choose an opponent Unit" + optionalSuffix;
            }

            return "Destroy — Choose an enemy Unit" + optionalSuffix;
        }

        if (effect.type == EffectType.EffectBattle)
        {
            return effect.opponentChoosesTarget
                ? GameLocale.T(
                    "最後の勝利者 — バトルを行う自分のユニットを選択",
                    "The Final Victor — Choose your Unit for battle")
                : GameLocale.T(
                    "エフェクトバトル — 相手ユニットを選択",
                    "Effect Battle — Choose an enemy Unit");
        }

        if (effect.type == EffectType.ReturnUnitToDeckBottom)
        {
            return "Return to bottom of deck (tokens are destroyed · Lv0)";
        }

        if (effect.type == EffectType.GrantBlockerUntilEndOfTurn)
        {
            if (effect.target.IsOpponentUnitTarget())
            {
                return effect.requireTargetIsNotRest
                    ? GameLocale.T(
                        "《ブロッカー》 — アクティブな相手ユニットを選択",
                        "Grant <Blocker> — Choose an ACTIVE enemy Unit")
                    : GameLocale.T(
                        "《ブロッカー》 — 相手ユニットを選択",
                        "Grant <Blocker> — Choose an enemy Unit");
            }

            return GameLocale.T(
                "《ブロッカー》 — 味方ユニットを選択",
                "Grant <Blocker> — Choose an ally Unit");
        }

        return effect.target == TargetType.RestEnemyUnit
            ? "Select REST enemy unit"
            : "Select effect target unit";
    }

    /// <summary>OnAttack 敵選択 UI：効果ダメージ量などを英語ラベルで返す（Providence 等）。</summary>
    private string FormatOnAttackEnemyTargetScoreLabelEnglish(
        CardController attacker,
        CardController target,
        PlayerType attackerOwner,
        CardController effectSource,
        EffectData effect)
    {
        if (effect == null || effect.type != EffectType.Damage || target == null)
        {
            return string.Empty;
        }

        CardController magnitudeSource = effectSource ?? attacker;
        if (magnitudeSource == null)
        {
            return string.Empty;
        }

        int magnitude = ResolveEffectMagnitude(effect, attackerOwner, magnitudeSource);
        int damage = ResolveEffectDamageAmount(magnitude, target, attackerOwner, magnitudeSource, effect);

        if (damage <= 0)
        {
            return "Pts:0";
        }

        bool kill = damage >= target.CurrentHp;
        return kill ? $"Pts:{damage} (Kill)" : $"Pts:{damage}";
    }

    private List<CardController> GetAliveEnemyUnits(PlayerType attackerOwner)
    {
        List<CardController> source = attackerOwner == PlayerType.Player ? enemyBattleZoneCards : playerBattleZoneCards;
        List<CardController> result = new List<CardController>();
        for (int i = 0; i < source.Count; i++)
        {
            CardController c = source[i];
            if (c != null && c.Data != null && c.Data.IsUnitLike() && c.CurrentHp > 0)
            {
                result.Add(c);
            }
        }
        return result;
    }

    private int ResolveEffectMagnitude(EffectData effect, PlayerType ownerType, CardController sourceCard)
    {
        int resolved;
        if (effect != null
            && effect.valueMode == EffectValueMode.MultiplyByBoardCount
            && effect.valueCountKind == EffectValueCountKind.LastRestAppliedCount)
        {
            int per = Mathf.Max(0, Mathf.Abs(effect.value));
            int total = per * Mathf.Max(0, _lastRestAppliedCount);
            if (effect.valueScaleMaximum > 0)
            {
                total = Mathf.Min(total, effect.valueScaleMaximum);
            }

            resolved = total;
        }
        else
        {
            resolved = EffectMagnitudeResolver.Resolve(effect, BuildActivationContext(ownerType, sourceCard), sourceCard);
        }

        if (effect != null
            && effect.alternateValueIfPlayedWithEx > 0
            && sourceCard != null
            && sourceCard.WasPlayedWithExResource)
        {
            Debug.Log(
                $"[Effect] EX支払いで代替値 {resolved} → {effect.alternateValueIfPlayedWithEx} "
                + $"card:{sourceCard.Data?.cardName}");
            return effect.alternateValueIfPlayedWithEx;
        }

        return resolved;
    }

    /// <summary>手動選択の上限。scaleSelectMaxByBoardCount 時は白ブロッカー数など盤面カウント。</summary>
    private int ResolveManualSelectMaxCount(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect,
        int candidateCount)
    {
        int max = effect.GetSelectMaxCount(candidateCount);
        if (effect == null)
        {
            return max;
        }

        if (effect.selectMaxCountIfPlayedWithEx > 0
            && sourceCard != null
            && sourceCard.WasPlayedWithExResource)
        {
            max = effect.selectMaxCountIfPlayedWithEx;
            if (candidateCount > 0 && candidateCount != int.MaxValue)
            {
                max = Mathf.Min(max, candidateCount);
            }

            return max;
        }

        if (effect.selectMaxCountIfOwnerHasLinkedFeature > 0)
        {
            EffectActivationContext linkedCtx = BuildActivationContext(ownerType, sourceCard);
            if (EffectMagnitudeResolver.OwnerHasLinkedUnitWithValueCountFeature(effect, linkedCtx))
            {
                max = effect.selectMaxCountIfOwnerHasLinkedFeature;
                if (candidateCount > 0 && candidateCount != int.MaxValue)
                {
                    max = Mathf.Min(max, candidateCount);
                }
            }

            return max;
        }

        if (!effect.scaleSelectMaxByBoardCount)
        {
            return max;
        }

        int board = EffectMagnitudeResolver.CountForValueScale(
            effect,
            BuildActivationContext(ownerType, sourceCard),
            sourceCard);
        int scaled = Mathf.Max(0, board);
        if (candidateCount <= 0 || candidateCount == int.MaxValue)
        {
            return scaled;
        }

        return Mathf.Min(scaled, candidateCount);
    }

    private void InvokePlayerManualUnitSelectionCallback(System.Action callback)
    {
        _playerManualUnitSelectionApplyDepth++;
        try
        {
            callback?.Invoke();
        }
        finally
        {
            _playerManualUnitSelectionApplyDepth--;
        }
    }

    /// <summary>
    /// オンライン相手搭乗ミラー等、リモート適用中は AllyPilotMount をローカル解決しない。
    /// （ミラー側 AI 自動選択 → EffectSync で相手盤面へ誤デバフ、を防ぐ）
    /// </summary>
    private bool ShouldRunAllyPilotMountWatchEffects(PlayerType ownerType)
    {
        if (_applyingRemoteBattleAction)
        {
            Debug.Log(
                $"[AllyPilotMountWatch] skip remote mirror (owner:{ownerType})");
            return false;
        }

        return true;
    }

    /// <summary>
    /// 手動ユニット選択 UI を出すべき操作側か（TestPlay 両サイド／ローカル Player）。
    /// ownerType=Enemy のオンライン受信ミラーは false（AI 自動選択禁止）。
    /// </summary>
    private bool RequiresInteractiveManualUnitSelectionUi(PlayerType effectOwnerType)
    {
        if (_applyingRemoteBattleAction)
        {
            return false;
        }

        if (IsTestPlayBattle())
        {
            return IsActingSideForUi(effectOwnerType);
        }

        if (IsOnlineBattle())
        {
            // 相手ターンの防御側誘発（Argama 等）もローカル Player が選ぶ。
            return effectOwnerType == PlayerType.Player;
        }

        return effectOwnerType == PlayerType.Player;
    }

    /// <summary>
    /// プレイヤー操作時に UI なしで ApplyEffectToSpecificTargets してはいけない効果か。
    /// UsePriorChainPickedTarget / 攻撃対象限定の非手動選択タイプのみ自動適用を許可する。
    /// </summary>
    private static bool ShouldBlockPlayerManualEffectWithoutSelectionUi(EffectData effect)
    {
        if (effect == null)
        {
            return false;
        }

        if (effect.selectionMode == EffectSelectionMode.UsePriorChainPickedTarget)
        {
            return false;
        }

        // 攻撃対象限定は戦闘中の相手が自動確定するため選択 UI 不要
        // （selectionMode が明示的に AttackedTargetOnly のカードのみ。ST12-011 は専用経路）
        if (effect.selectionMode.IsAttackedTargetOnlyMode())
        {
            return false;
        }

        return EffectRequiresManualUnitSelection(effect);
    }

    private void ApplyEffectToSpecificTargets(CardController sourceCard, PlayerType ownerType, EffectData effect, List<CardController> targets)
    {
        if (sourceCard?.Data?.id == PoorlyPlannedOffensiveCardId
            && effect != null
            && effect.type == EffectType.Bounce)
        {
            List<CardController> validTargets = new List<CardController>();
            if (targets != null)
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    CardController target = targets[i];
                    if (IsPoorlyPlannedOffensiveTarget(target, ownerType))
                    {
                        validTargets.Add(target);
                    }
                }
            }

            targets = validTargets;
            if (targets.Count == 0)
            {
                _lastBounceAppliedCount = 0;
                Debug.Log("[ST11-013] REST・現在HP3以下の相手ユニットがないため、バウンス不成立。");
                return;
            }
        }

        if (ownerType == PlayerType.Player
            && ShouldBlockPlayerManualEffectWithoutSelectionUi(effect)
            && _playerManualUnitSelectionApplyDepth <= 0)
        {
            Debug.LogWarning(
                $"[Effect] Blocked player manual unit effect without selection UI "
                + $"(type:{effect.type} target:{effect.target} cardId:{sourceCard?.Data?.id} "
                + $"targets:{targets?.Count ?? 0}).");
            return;
        }

        if (IsMagicBulletOfDuskCard(sourceCard?.Data))
        {
            GrantMagicBulletOfDuskFirstStrikeToTargets(targets);
            if (targets != null && targets.Count > 0)
            {
                SetEffectChainLastPickedTargets(targets);
            }

            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (IsTheBlueGiantCard(sourceCard?.Data))
        {
            GrantTheBlueGiantImmunityToTargets(targets);
            if (targets != null && targets.Count > 0)
            {
                SetEffectChainLastPickedTargets(targets);
            }

            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect != null && effect.type == EffectType.AttackActiveEnemyUnit)
        {
            if (effect.IsAttackActiveEnemyAllyGrant())
            {
                ApplyAttackActiveEnemyGrantsToTargets(effect, ownerType, targets);
            }
            else
            {
                TryApplyAttackActiveEnemyUnitMarker(sourceCard, ownerType, effect);
            }

            if (targets != null && targets.Count > 0)
            {
                SetEffectChainLastPickedTargets(targets);
            }

            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (TryApplyNotDirectAttackMarker(effect, targets))
        {
            SetEffectChainLastPickedTargets(targets);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect != null && effect.type == EffectType.CannotBeChosenAsAttackTarget)
        {
            BeginOnlineEffectSyncBatch(ownerType);
            if (TryApplyCannotBeChosenAsAttackTargetMarker(effect, targets))
            {
                SetEffectChainLastPickedTargets(targets);
            }

            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        // GD04-119：value 0 のため、後段の magnitude==0 打ち切りより前に付与する。
        if (TryGrantChosenAllyIgnoreEnemyUnitEffectDamageUntilEndOfTurn(ownerType, effect, targets))
        {
            SetEffectChainLastPickedTargets(targets);
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect != null && effect.type == EffectType.PreventNextStartPhaseActive)
        {
            BeginOnlineEffectSyncBatch(ownerType);
            if (TryApplyPreventNextStartPhaseActiveMarker(effect, targets))
            {
                SetEffectChainLastPickedTargets(targets);
            }

            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (TryApplyFirstStrikeMarker(effect, targets))
        {
            SetEffectChainLastPickedTargets(targets);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (TryApplyHighMobilityMarker(effect, targets))
        {
            SetEffectChainLastPickedTargets(targets);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (TryApplyGrantBlockerUntilEndOfTurn(effect, targets))
        {
            SetEffectChainLastPickedTargets(targets);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (TryApplyGrantAttackDeal1UntilEndOfTurn(effect, targets)
            || TryApplyGrantDamagedEnemyBlockerLockUntilEndOfTurn(effect, targets))
        {
            SetEffectChainLastPickedTargets(targets);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (TryApplyBattleDamageImmunityFromLowApEnemyMarker(effect, targets, ownerType))
        {
            SetEffectChainLastPickedTargets(targets);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (TryApplyGrantBreachMarker(effect, targets, sourceCard))
        {
            SetEffectChainLastPickedTargets(targets);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (TryApplyIncomingBattleDamageRedirectMarker(effect, sourceCard, targets, ownerType))
        {
            SetEffectChainLastPickedTargets(targets);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (TryApplyGrantTurnEndRepair(effect, targets))
        {
            SetEffectChainLastPickedTargets(targets);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (TryApplyGrantTurnEndActivateResource(effect, sourceCard))
        {
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (TryApplyDestroyEnemyDeployedBase(effect, ownerType))
        {
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect != null && effect.damageAllDeployedBases)
        {
            BeginOnlineEffectSyncBatch(ownerType);
            TryApplyDamageAllDeployedBases(effect, sourceCard, ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.MarkObservedUnit)
        {
            RegisterObservedUnitWatch(sourceCard, ownerType, effect, targets);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.PreventAllyDestroyByEnemyEffect)
        {
            BeginOnlineEffectSyncBatch(ownerType);
            GrantPreventAllyDestroyByEnemyEffect(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            Debug.Log(
                $"[Effect] PreventAllyDestroyByEnemyEffect until EOT by cardId:{sourceCard?.Data?.id} owner:{ownerType}");
            return;
        }

        if (effect.type == EffectType.GrantShieldAreaImmunityFromEnemyUnitLevelOrLess)
        {
            int maxLevel = ResolveEffectMagnitude(effect, ownerType, sourceCard);
            if (maxLevel <= 0)
            {
                maxLevel = effect.value > 0 ? effect.value : 4;
            }

            BeginOnlineEffectSyncBatch(ownerType);
            GrantShieldAreaImmunityFromEnemyUnitLevelOrLess(ownerType, maxLevel);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.GrantShieldAreaImmunityFromEnemyUnitApOrLess)
        {
            int maxAp = ResolveEffectMagnitude(effect, ownerType, sourceCard);
            if (maxAp <= 0)
            {
                maxAp = effect.value > 0 ? effect.value : 6;
            }

            BeginOnlineEffectSyncBatch(ownerType);
            GrantShieldAreaImmunityFromEnemyUnitApOrLess(ownerType, maxAp);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.GrantShieldAreaEnemyEffectDamageReduction)
        {
            int reduction = ResolveEffectMagnitude(effect, ownerType, sourceCard);
            if (reduction <= 0)
            {
                reduction = effect.value > 0 ? effect.value : 5;
            }

            BeginOnlineEffectSyncBatch(ownerType);
            GrantShieldAreaEnemyEffectDamageReduction(ownerType, reduction);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.CopyKeywordsFromTrashUnit)
        {
            Debug.LogWarning(
                $"[Effect] CopyKeywordsFromTrashUnit は非同期チェーン経由で解決してください (cardId:{sourceCard?.Data?.id})。");
            return;
        }

        if (effect != null
            && effect.type == EffectType.ForceEnemyAttackTarget
            && effect.duration == EffectDuration.UntilEndOfTurn
            && (effect.chosenUnitBecomesForcedAttackTarget || sourceCard?.Data?.id == 1000489))
        {
            if (targets != null)
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    RegisterDestinedBattleForcedTarget(targets[i], ownerType);
                }
            }

            Debug.Log(
                $"[ForceAttack] GD04-107 強制アタック先を登録 owner:{ownerType} "
                + $"count:{targets?.Count ?? 0} card:{sourceCard?.Data?.id}");
            return;
        }

        int magnitude = ResolveEffectMagnitude(effect, ownerType, sourceCard);
        if (magnitude == 0
            && !effect.type.UsesTargetCountValue()
            && effect.type != EffectType.GrantAttackFlag
            && effect.type != EffectType.MarkObservedUnit
            && effect.type != EffectType.EffectBattle
            && effect.type != EffectType.PreventAllyDestroyByEnemyEffect
            && effect.type != EffectType.CopyKeywordsFromTrashUnit
            && effect.type != EffectType.DeployExBase)
        {
            return;
        }

        bool nestedBatch = _onlineEffectSyncActive;
        if (!nestedBatch)
        {
        BeginOnlineEffectSyncBatch(ownerType);
        }

        if (effect.type == EffectType.Draw)
        {
            PlayerType drawOwner = ResolveDrawRecipient(ownerType, effect);
            CardGameRule rule = drawOwner == PlayerType.Player ? cardGameRule : enemyCardGameRule;
            int drawn = 0;
            for (int i = 0; i < magnitude; i++)
            {
                CardAddtoHand(rule, drawOwner);
                drawn++;
            }

            NoteEffectDrawResolved(drawOwner, drawn);
            NoteOnDestroyedWaiterDrawIfNeeded(drawOwner, drawn);

            if (!nestedBatch)
            {
            FlushOnlineEffectSyncBatch();
            }

            return;
        }

        if (effect.type == EffectType.AddExResource)
        {
            ApplyAddExResourceEffect(sourceCard, ownerType, effect);
            if (!nestedBatch)
            {
                FlushOnlineEffectSyncBatch();
            }

            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.DeployExBase)
        {
            ApplyDeployExBaseEffect(sourceCard, ownerType, effect);
            if (!nestedBatch)
            {
                FlushOnlineEffectSyncBatch();
            }

            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.RestResource)
        {
            ApplyRestResourceEffect(sourceCard, ownerType, effect);
            if (!nestedBatch)
            {
                FlushOnlineEffectSyncBatch();
            }

            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.ActivateResource)
        {
            ApplyActivateResourceEffect(sourceCard, ownerType, effect);
            if (!nestedBatch)
            {
                FlushOnlineEffectSyncBatch();
            }

            SyncAllResourceViewsFromRule();
            return;
        }

        List<CardController> pendingEffectDamageTrash = effect.type == EffectType.Damage
            ? new List<CardController>()
            : null;
        // 効果ダメージ（G-fred の全体ダメージや近接戦闘など）で HP が 0 になった破壊も
        // 「カード効果による破壊」として扱うため、ダメージ適用前に監視カードを確保する。
        List<EffectDestroyWatcher> effectDamageDestroyWatchers = effect.type == EffectType.Damage
            ? CollectEffectDestroyWatchers()
            : null;

        for (int i = 0; i < targets.Count; i++)
        {
            CardController t = targets[i];
            if (t == null || t.Data == null)
            {
                continue;
            }

            switch (effect.type)
            {
                case EffectType.Damage:
                {
                    int damageAmount = ResolveEffectDamageAmount(magnitude, t, ownerType, sourceCard, effect);

                    int hpBefore = t.CurrentHp;
                    bool isCloseCombat = IsCloseCombatCard(sourceCard);
                    Debug.Log(
                        $"[EffectDamage][LocalBefore] closeCombat:{isCloseCombat} owner:{ownerType} "
                        + $"source:{FormatEffectDamageSourceDebugSnap(sourceCard)} "
                        + $"target:{FormatEffectDamageUnitDebugSnap(t)} "
                        + $"rawMagnitude:{magnitude} resolvedDamage:{damageAmount}");
                    bool logCloseCombat = attackFlowBlockRedirectFromShieldStrike
                        && IsCloseCombatCard(sourceCard);
                    if (logCloseCombat)
                    {
                        LogArgamaShieldBlockCloseCombatDebug(
                            "CloseCombatBeforeDamage",
                            $"rawMagnitude:{magnitude} resolvedDamage:{damageAmount} target:{FormatUnitDebugSnap(t)}",
                            blocker: t,
                            effectSource: sourceCard);
                    }

                    ApplyUnitDamageAndTrackChain(t, damageAmount, ownerType);
                    Debug.Log(
                        $"[EffectDamage][LocalAfter] closeCombat:{isCloseCombat} owner:{ownerType} "
                        + $"source:{FormatEffectDamageSourceDebugSnap(sourceCard)} "
                        + $"target:{FormatEffectDamageUnitDebugSnap(t)} "
                        + $"HP:{hpBefore}->{t.CurrentHp} willTrash:{t.CurrentHp <= 0}");
                    int effectDmgTakenRequestId = NotifyOpponentEffectDamageTakenIfNeeded(
                        sourceCard,
                        ownerType,
                        t,
                        hpBefore);
                    NotifyAllyUnitTookEffectDamageIfNeeded(t, hpBefore);
                    NotifyAllyDamagedByOpponentIfNeeded(t, ownerType, hpBefore);
                    QueueOnlineUnitDamage(
                        t,
                        ResolveUnitKillSourceForTrash(sourceCard, t),
                        effectDmgTakenRequestId > 0 ? 1 : 0,
                        effectDmgTakenRequestId);
                    bool destroyedBase = FinishEffectDamageOnDeployedBaseIfNeeded(t);
                    if (!destroyedBase && t.CurrentHp <= 0)
                    {
                        Debug.Log(
                            $"[EffectDamage][LocalDestroyQueue] closeCombat:{isCloseCombat} "
                            + $"target:{FormatEffectDamageUnitDebugSnap(t)}");
                        pendingEffectDamageTrash?.Add(t);
                    }

                    if (logCloseCombat)
                    {
                        LogArgamaShieldBlockCloseCombatDebug(
                            "CloseCombatAfterDamage",
                            $"targetAfter:{FormatUnitDebugSnap(t)} willNotifyAndTrash:{t.CurrentHp <= 0}",
                            blocker: t,
                            effectSource: sourceCard);
                    }

                    break;
                }
                case EffectType.Buff:
                {
                    string modifierSourceKey = ResolveStatModifierSourceKeyForEffect(sourceCard, effect);
                    ApplyStatEffect(t, magnitude, effect.statTarget, effect.duration, modifierSourceKey, effect);
                    QueueOnlineUnitStat(t, magnitude, effect.statTarget, effect.duration, modifierSourceKey);
                    break;
                }
                case EffectType.Debuff:
                {
                    string modifierSourceKey = ResolveStatModifierSourceKeyForEffect(sourceCard, effect);
                    int signedValue = -magnitude;
                    ApplyStatEffect(t, signedValue, effect.statTarget, effect.duration, modifierSourceKey, effect);
                    int apReducedRequestId = NotifyApReducedByOpponentIfNeeded(
                        sourceCard,
                        ownerType,
                        t,
                        effect,
                        signedValue);
                    QueueOnlineUnitStat(
                        t,
                        signedValue,
                        effect.statTarget,
                        effect.duration,
                        modifierSourceKey,
                        apReducedRequestId > 0 ? 1 : 0,
                        apReducedRequestId);
                    break;
                }
                case EffectType.GrantNextBattleDamageReduction:
                {
                    int reduction = magnitude > 0 ? magnitude : (effect.value > 0 ? effect.value : 2);
                    if (t.CurrentHp > 0)
                    {
                        t.AddNextBattleDamageReduction(reduction);
                        Debug.Log(
                            $"[NextBattleDmg] 選択 {t.Data.cardName}(id:{t.Data.id}) 次のバトルダメージ-{reduction}");
                    }

                    break;
                }
                case EffectType.GrantNextIncomingDamageReduction:
                {
                    int reduction = magnitude > 0 ? magnitude : (effect.value > 0 ? effect.value : 2);
                    if (t.CurrentHp > 0)
                    {
                        t.AddNextIncomingDamageReduction(reduction);
                        QueueOnlineUnitStat(
                            t,
                            reduction,
                            EffectStatTarget.NextIncomingDamageReduction,
                            EffectDuration.UntilEndOfTurn);
                        Debug.Log(
                            $"[NextIncomingDmg] 選択 {t.Data.cardName}(id:{t.Data.id}) 次のダメージ-{reduction}");
                    }

                    break;
                }
                case EffectType.BlockRedirect:
                    // BlockRedirect は戦闘フロー分岐で解釈するため、ここでは何もしない。
                    break;
                case EffectType.IncreaseAllyFeatureDamageToEnemyUnits:
                    // 常在オーラ。与ダメージ加算は ResolveAllyFeatureOutgoingDamageBonus で解釈する。
                    break;
                case EffectType.HighMobility:
                    // HighMobility は攻撃フロー分岐で解釈するため、ここでは何もしない。
                    break;
                case EffectType.BattleDamageImmunityFromLowApEnemy:
                    TryApplyBattleDamageImmunityFromLowApEnemyMarker(effect, targets, ownerType);
                    break;
                case EffectType.AttackActiveEnemyUnit:
                    // AttackActiveEnemyUnit は攻撃対象判定で解釈するため、ここでは何もしない。
                    break;
                case EffectType.ForceEnemyAttackTarget:
                    if (effect.duration == EffectDuration.UntilEndOfTurn
                        && effect.chosenUnitBecomesForcedAttackTarget
                        && t.Data.IsUnitLike()
                        && t.CurrentHp > 0)
                    {
                        RegisterDestinedBattleForcedTarget(t, ownerType);
                        Debug.Log(
                            $"[ForceAttack] このターンの強制アタック先: {t.Data.cardName}(id:{t.Data.id})");
                    }

                    break;
                case EffectType.CannotBeChosenAsAttackTarget:
                    TryApplyCannotBeChosenAsAttackTargetMarker(effect, targets);
                    break;
                case EffectType.PreventNextStartPhaseActive:
                    TryApplyPreventNextStartPhaseActiveMarker(effect, targets);
                    break;
                case EffectType.GrantShieldAreaEnemyEffectDamageReduction:
                    GrantShieldAreaEnemyEffectDamageReduction(
                        ownerType,
                        magnitude > 0 ? magnitude : 5);
                    break;
                case EffectType.GrantShieldAreaImmunityFromEnemyUnitLevelOrLess:
                    GrantShieldAreaImmunityFromEnemyUnitLevelOrLess(
                        ownerType,
                        magnitude > 0 ? magnitude : 4);
                    break;
                case EffectType.GrantShieldAreaImmunityFromEnemyUnitApOrLess:
                    GrantShieldAreaImmunityFromEnemyUnitApOrLess(
                        ownerType,
                        magnitude > 0 ? magnitude : 6);
                    break;
                case EffectType.PreventEnemyActivateByEnemyEffectsDuringPair:
                case EffectType.ModifyTrashPrintedCostAndLevel:
                    break;
                case EffectType.AllyEnemyEffectDamageImmunity:
                    break;
                case EffectType.ForceNonTokenLowLevelUnitsDeployRested:
                    break;
                case EffectType.ThisDeployedBaseImmunityFromEnemyNonTokenUnitLevelOrLess:
                    break;
                case EffectType.FriendlyBasesImmunityFromEnemyUnitsLevelOrLessThanThisUnit:
                    break;
                case EffectType.AllyShieldsImmunityFromEnemyUnitBattleDamageWhileRested:
                    break;
                case EffectType.ReplaceFriendlyBaseRestWithSelf:
                    break;
                case EffectType.CanOnlyAttackIfOwnerDeployedTargetFeatureUnitThisTurn:
                    break;
                case EffectType.GrantBlockerUntilEndOfTurn:
                    break;
                case EffectType.ReturnFromHandToDeckBottom:
                    break;
                case EffectType.PreventOpponentStartPhaseActiveLowestRestUnits:
                    break;
                case EffectType.Bounce:
                    break;
                case EffectType.Rest:
                    break;
                case EffectType.Destroy:
                    break;
            }
        }

        // ダメージ専用の早期 Flush。Bounce/Rest 等より先に呼ぶとバッチが閉じ、同期キューが捨てられる。
        if (effect.type == EffectType.Damage)
        {
            FlushOnlineEffectSyncBatchAfterDamageQueue(nestedBatch);

            if (pendingEffectDamageTrash != null && pendingEffectDamageTrash.Count > 0)
            {
                // 破壊されたユニットが場から外れる前に通知する（監視カード自身の破壊も対象にするため）
                NotifyOwnerEffectUnitsDestroyed(
                    ownerType,
                    sourceCard,
                    effectDamageDestroyWatchers,
                    pendingEffectDamageTrash);
                for (int i = 0; i < pendingEffectDamageTrash.Count; i++)
                {
                    CardController t = pendingEffectDamageTrash[i];
                    if (t == null)
                    {
                        continue;
                    }

                    TryLogAttackBlockCloseCombatTrioDestroy("ApplyEffect_Damage", t, sourceCard);
                    NotifyAttackFlowParticipantRemovedDuringOnAction(t);
                    SendCardToTrash(
                        t,
                        ResolveCardOwner(t.transform),
                        ResolveUnitKillSourceForTrash(sourceCard, t),
                        destroyedByEffectDamage: true);
                }
            }
        }

        if (effect.type == EffectType.Bounce)
        {
            ApplyBounceEffect(effect, targets);
        }
        else if (effect.type == EffectType.Rest)
        {
            ApplyRestEffect(effect, targets, sourceCard, ownerType);
        }
        else if (effect.type == EffectType.Destroy)
        {
            ApplyDestroyEffect(sourceCard, ownerType, effect, targets);
        }
        else if (effect.type == EffectType.ReturnUnitToDeckBottom)
        {
            ApplyReturnUnitToDeckBottomEffect(effect, targets);
        }
        else if (effect.type == EffectType.EffectBattle)
        {
            ApplyEffectBattleToTargets(sourceCard, ownerType, targets);
        }
        else if (effect.type == EffectType.GrantAttackFlag)
        {
            ApplyGrantAttackFlagEffect(effect, ownerType, targets);
        }
        else if (effect.type == EffectType.Activate)
        {
            ApplyActivateEffect(effect, ownerType, targets);
        }
        else if (effect.type == EffectType.RecoverHp)
        {
            ApplyRecoverHpEffect(targets, magnitude, sourceCard);
        }
        else if (effect.type == EffectType.AddExResource)
        {
            ApplyAddExResourceEffect(sourceCard, ownerType, effect);
        }
        else if (effect.type == EffectType.DeployExBase)
        {
            ApplyDeployExBaseEffect(sourceCard, ownerType, effect);
        }
        else if (effect.type == EffectType.RestResource)
        {
            ApplyRestResourceEffect(sourceCard, ownerType, effect);
        }
        else if (effect.type == EffectType.ActivateResource)
        {
            ApplyActivateResourceEffect(sourceCard, ownerType, effect);
        }
        else if (effect.type == EffectType.ReturnMountedPilotToHand && effect.target.IsOpponentUnitTarget())
        {
            ApplyReturnSelectedEnemyPilotsToHand(targets);
        }

        // Activate は ApplyActivateEffect 内で、実際に REST→ACTIVE になった対象だけを保存する。
        if (effect.type != EffectType.Activate && targets != null && targets.Count > 0)
        {
            SetEffectChainLastPickedTargets(targets);
            // 《援護》等: Buff/Debuff 対象をチェーン観測へ載せ、後続の ObservedCardHasFeature 判定に使う
            if (effect.type == EffectType.Buff || effect.type == EffectType.Debuff)
            {
                for (int oi = 0; oi < targets.Count; oi++)
                {
                    CardController observedUnit = targets[oi];
                    if (observedUnit?.Data != null)
                    {
                        ObserveCardInEffectChain(observedUnit.Data);
                    }
                }
            }
        }

        if (!nestedBatch)
        {
        FlushOnlineEffectSyncBatch();
    }

        SyncAllResourceViewsFromRule();
    }
    // ブロックリダイレクトを無視するかどうかを判定する
    private static bool AttackerIgnoresBlockRedirect(CardController attacker)
    {
        return attacker != null && attacker.HasHighMobilityAbility();
    }

    /// <summary>
    /// シールド攻撃。AP0 でも宣言できる（与ダメージ 0。シールド／EX／ベースは割らない）。
    /// EXベースありなら power を EX ベースに与え、無いならシールド 1 枚のみ破壊（<see cref="Gundam2024RuleScript.TryApplyUnitShieldAttack"/>）。
    /// </summary>
    private void TryUnitShieldAttackFromUnit(
        CardController attacker,
        bool skipOnActionPause = false,
        bool skipOnAttackSelection = false,
        bool skipAttackedSidePanelPause = false,
        bool skipOnlineBlockPhase = false,
        int onlineChosenBlockerInstanceId = 0)
    {
        if (attacker?.Data?.id == 1000703)
        {
            Debug.Log("[T-029] ビット/ファンネルトークンは通常アタックできません。");
            return;
        }

        if (attacker != null
            && attacker.AttackFlgState == AttackFlg.True
            && !skipOnAttackSelection)
        {
            if (!UnitMeetsAttackFeatureDeployRestriction(attacker))
            {
                Debug.Log(
                    $"[GD03-081] シールドアタック不可（〔超大国群〕／〔国連〕未配備） "
                    + $"{attacker.Data?.cardName}");
                return;
            }

            ResetAttackFlowBlockPassFlagsForNewDeclaration();
        }

        if (enableShieldAttackFlowDebugLog)
        {
            string attackerName = attacker != null && attacker.Data != null ? attacker.Data.cardName : "null";
            Debug.Log(
                $"[TryUnitShieldAttackFromUnit] called attacker:{attackerName} skipOnActionPause:{skipOnActionPause} skipOnAttackSelection:{skipOnAttackSelection} skipAttackedSidePanelPause:{skipAttackedSidePanelPause}");
        }

        if (skipOnAttackSelection || skipOnActionPause)
        {
            if (TryAbortRemainingAttackAfterArmedIntervention())
            {
                Debug.Log("[ArmedIntervention] Shield strike aborted — original attack already replaced by unit battle.");
                return;
            }
        }

        // OnAttack 再開時はパネル残留フラグで黙って return しない（Master Gundam 等が止まる原因）
        if (!skipOnAttackSelection)
        {
        if (isAttackedSidePanelOpen && !skipAttackedSidePanelPause)
        {
                if (enableShieldAttackFlowDebugLog)
                {
                    Debug.Log("[TryUnitShieldAttackFromUnit] skipped — attacked-side panel open.");
                }

            return;
        }

        if (isActionThinkPauseOpen && !skipAttackedSidePanelPause)
        {
                if (enableShieldAttackFlowDebugLog)
                {
                    Debug.Log("[TryUnitShieldAttackFromUnit] skipped — action-think pause open.");
                }

            return;
            }
        }

        if (attacker == null || attacker.Data == null || !attacker.Data.IsUnitLike())
        {
            return;
        }

        // シールド攻撃は攻撃可能フラグ(True)のみで判定する（宣言済みの OnAttack/OnAction 再開時は除く）。
        if (!skipOnAttackSelection && attacker.AttackFlgState != AttackFlg.True)
        {
            Debug.Log("This unit cannot attack.");
            return;
        }

        if (attacker.CannotDirectAttackPlayerOrShield())
        {
            Debug.Log("This unit cannot attack shield or the player directly (isNotDirectAttack).");
            return;
        }

        PlayerType shieldAttackOwnerEarly = ResolveCardOwner(attacker.transform);
        if (HasForcedEnemyAttackTarget(shieldAttackOwnerEarly, attacker))
        {
            Debug.Log("This unit must attack a forced enemy unit target (cannot attack shield/player).");
            if (skipOnAttackSelection || attackFlowStrikeKind == AttackFlowStrikeKind.Shield)
            {
                ClearEndOfBattleCombatModifiers("forced target blocks shield");
                ClearAttackFlowContext();
                pendingUnitAttackAttacker = null;
                pendingOnAttackEffectResolvedAttacker = null;
                isShieldAttackResolving = false;
                isAttackedSidePanelOpen = false;
            }

            return;
        }

        if (currentPhase != BattlePhase.MainPhase)
        {
            return;
        }

        PlayerType attackerOwner = shieldAttackOwnerEarly;
        if (!IsActingSideForUi(attackerOwner))
        {
            return;
        }

        if (attacker.CurrentHp <= 0)
        {
            Debug.Log("[ShieldAttack] HP is 0 — consume attack and set REST.");
            CommitUnitAttackDeclaration(attacker, attackerOwner);
            pendingUnitAttackAttacker = null;
            pendingOnAttackEffectResolvedAttacker = null;
            return;
        }

        Gundam2024RuleScript.PlayerSide targetSide = attackerOwner == PlayerType.Player
            ? Gundam2024RuleScript.PlayerSide.Enemy
            : Gundam2024RuleScript.PlayerSide.Player;
        Gundam2024RuleScript.PlayerState defender = targetSide == Gundam2024RuleScript.PlayerSide.Player
            ? gundamRule.Player
            : gundamRule.Enemy;

        // 宣言時点のベース層を記録。溢れ防止フラグは OnAttack 解決後（打撃フェーズ）で立てる。
        // （先に立てると Master Gundam の【アタック時】シールドエリアダメージが実シールドまで届かない）
        bool hadExBaseLayerAtShieldAttackStart;
        if (!skipOnAttackSelection)
        {
            // 新規シールド攻撃宣言: 前回攻撃の残留フラグを掃除
            isShieldAttackResolving = false;
            blockShieldFlowDuringShieldAttack = false;
            deferredShieldBlockRedirectWait = false;
            blockExchangeCancelledForCurrentAttack = false;
            shieldStrikeAbortedAfterBlockInterrupt = false;
            _armedInterventionCancelOriginalStrike = false;
            _armedInterventionCombatResolvedThisAttack = false;
            _armedInterventionIgnoreRemoteShieldAttack = false;

            hadExBaseLayerAtShieldAttackStart = defender.exBase > 0
            || HasActiveDeployedBaseForRuleSide(targetSide);
            _shieldAttackHadExOrBaseAtDeclaration = hadExBaseLayerAtShieldAttackStart;
            _shieldAttackHadExOrBaseAtDeclarationValid = true;
        }
        else if (_shieldAttackHadExOrBaseAtDeclarationValid)
        {
            hadExBaseLayerAtShieldAttackStart = _shieldAttackHadExOrBaseAtDeclaration;
        }
        else
        {
            hadExBaseLayerAtShieldAttackStart = defender.exBase > 0
                || HasActiveDeployedBaseForRuleSide(targetSide);
        }

        CommitUnitAttackDeclaration(attacker, attackerOwner);

        // OnAttack 条件（SourceAttackingEnemyPlayer 等）評価のため、シールド攻撃コンテキストを先に登録する。
        // （ユニット攻撃と同様。登録が遅いと Zee Zulu 等の「相手プレイヤーにアタックしているなら」が偽になる）
        RegisterAttackFlowContextForOnAction(
            attacker,
            attackerOwner,
            AttackFlowStrikeKind.Shield,
            null,
            null);

        if (!skipOnAttackSelection)
        {
            if (!HasOnAttackPreCombatEffectsBeenApplied(attacker))
            {
                if (IsOnAttackPreCombatChainInProgress(attacker))
                {
                    Debug.Log(
                        "[ShieldAttack] OnAttack chain already running — ignore re-entry "
                        + $"(cardId:{attacker.Data?.id})");
                    return;
                }

                ResetOnAttackTrashReturnSession();
            }

            void ProceedShieldAttack()
            {
                pendingOnAttackEffectResolvedAttacker = attacker;
                _onAttackPreCombatCompletedAttacker = attacker;
                // OnAttack 効果のシールド破壊 UI がブロックパネル等を Destroy して攻撃が止まるのを防ぐ。
                // シールド破壊（バースト含む）完了後にブロック→アクション→本体打撃へ進む。
                StartCoroutine(ContinueShieldAttackAfterOnAttackPreCombatSettledCoroutine(
                    attacker,
                    skipOnActionPause,
                    skipAttackedSidePanelPause: true));
            }

            // Master Gundam: 効果選択→シールド効果ダメのみ専用。ブロック／アクション／打撃は通常どおり。
            // ※他カードの ContinueShieldAttackAfterOnAttackPreCombatSettledCoroutine は変更しない。
            if (TryBeginMasterGundamOnAttackEffect(
                attacker,
                attackerOwner,
                () =>
                {
                    pendingOnAttackEffectResolvedAttacker = attacker;
                    _onAttackPreCombatCompletedAttacker = attacker;
                    StartCoroutine(CoResumeShieldAttackAfterMasterGundamOnAttack(
                        attacker,
                        skipOnActionPause));
                }))
            {
                return;
            }

            if (TryOpenOnAttackEffectSelectionBeforeCombat(attacker, attackerOwner, null, ProceedShieldAttack))
            {
                return;
            }

            ProceedShieldAttack();
            return;
        }

        // 打撃／OnAction フェーズ: 宣言時からあるベース層への溢れ防止のみ有効化
        // （効果バーストで後から出たベースは打撃対象にはなるが、溢れ防止フラグの根拠にはしない）
        bool layerRemainsForOverflowGuard = hadExBaseLayerAtShieldAttackStart
            && (defender.exBase > 0 || HasActiveDeployedBaseForRuleSide(targetSide));
        if (layerRemainsForOverflowGuard)
        {
            blockShieldFlowDuringShieldAttack = true;
            blockedShieldFlowSide = targetSide;
        }
        else if (!hadExBaseLayerAtShieldAttackStart)
        {
            blockShieldFlowDuringShieldAttack = false;
        }

        if (ShouldUseOnlineBlockPhase(attackerOwner) && !skipOnlineBlockPhase && !AttackerIgnoresBlockRedirect(attacker))
        {
            if (CollectSelectableBlockRedirectUnits(attackerOwner).Count > 0)
            {
                if (TryBeginOnlineBlockWait(
                    attacker,
                    isShieldAttack: true,
                    originalDefender: null,
                    blockerId => ResumeOnlineShieldAttackAfterBlockResponse(attacker, attackerOwner, blockerId)))
                {
                    return;
                }
            }
        }

        if (isShieldAttackResolving)
        {
            if (enableShieldAttackFlowDebugLog)
            {
                Debug.Log("[TryUnitShieldAttackFromUnit] skipped by isShieldAttackResolving guard.");
            }
            return;
        }
        isShieldAttackResolving = true;
        bool deferredShieldBreakWait = false;
        bool deferredBaseBattleDamageWait = false;

        try
        {
            CommitUnitAttackDeclaration(attacker, attackerOwner);

            // シールド攻撃時も OnAttack の対象選択効果を先に解決する。
            if (!skipOnAttackSelection && pendingOnAttackEffectResolvedAttacker != attacker)
            {
                // 効果適用するためのカードを選択するUI生成
                if (TryOpenOnAttackEnemySelectionPanel(
                    attacker,
                    attackerOwner,
                    null,
                    () => TryUnitShieldAttackFromUnit(attacker, skipOnActionPause, true, skipAttackedSidePanelPause)))
                {
                    return;
                }

                pendingOnAttackEffectResolvedAttacker = attacker;
            }

            bool attackerIgnoresBlock = AttackerIgnoresBlockRedirect(attacker);
            if (attackerIgnoresBlock && enableShieldAttackFlowDebugLog)
            {
                Debug.Log($"[HighMobility] {attacker.Data.cardName} — skip block phase (shield attack)");
            }

            if (attackFlowBlockSelectionResolved)
            {
                skipAttackedSidePanelPause = true;
                skipOnlineBlockPhase = true;
                if (!attackFlowPostBlockPassOnActionDone)
                {
                    ContinueShieldAttackAfterBlockPassWithoutBlocking(attacker, attackerOwner);
                    return;
                }

                skipOnActionPause = true;
            }

            if (skipOnlineBlockPhase && onlineChosenBlockerInstanceId > 0)
            {
                CardController onlineBlocker = FindBlockerUnitFromRemoteResponse(onlineChosenBlockerInstanceId);
                PlayerType onlineBlockerOwner = onlineBlocker != null
                    ? ResolveCardOwner(onlineBlocker.transform)
                    : PlayerType.Enemy;
                if (onlineBlocker != null && IsBlockRedirectReactionReady(onlineBlocker, onlineBlockerOwner))
                {
                    ApplyDefenderOnAttackReactionEffects(onlineBlocker, attacker, onlineBlockerOwner);
                    BeginShieldAttackBlockRedirectFlow(onlineBlocker);
                    TryResolveBlockRedirectUnitCombatWithOnActionSteps(
                        attacker,
                        onlineBlocker,
                        attackerOwner,
                        onlineBlockerOwner);
                    return;
                }
            }

            if (!skipOnlineBlockPhase
                && !attackerIgnoresBlock
                && !skipAttackedSidePanelPause
                && attackerOwner == PlayerType.Player
                && !IsOnlineBattle()
                && !IsTestPlayBattle()
                && TryAutoApplyBlockRedirectFromAttack(
                    attackerOwner,
                    attacker,
                    out CardController autoBlockFromShield,
                    out PlayerType autoBlockOwnerFromShield)
                && autoBlockFromShield != null)
            {
                Debug.Log($"[ShieldToUnit] AI auto redirect to {autoBlockFromShield.Data.cardName}");
                BeginShieldAttackBlockRedirectFlow(autoBlockFromShield);
                TryResolveBlockRedirectUnitCombatWithOnActionSteps(
                    attacker,
                    autoBlockFromShield,
                    attackerOwner,
                    autoBlockOwnerFromShield);
                return;
            }

            RegisterAttackFlowContextForOnAction(
                attacker,
                attackerOwner,
                AttackFlowStrikeKind.Shield,
                null,
                null);

            CardController selectedDefenderFromShieldPanel = null;
            PlayerType shieldBlockDefenderSide = attackerOwner == PlayerType.Player
                ? PlayerType.Enemy
                : PlayerType.Player;
            System.Action passShieldBlockAndStartOnAction = () => RunOnActionStepsImmediatelyAfterBlockPass(
                attacker,
                null,
                attackerOwner,
                shieldBlockDefenderSide,
                AttackFlowStrikeKind.Shield);

            if (!skipOnlineBlockPhase
                && !attackerIgnoresBlock
                && !skipAttackedSidePanelPause
                && !attackFlowBlockSelectionResolved
                && attackFlowPipelinePhase != AttackFlowPipelinePhase.PostBlockOnAction
                && (attackerOwner == PlayerType.Enemy || IsTestPlayBattle())
                && !IsOnlineBattle())
            {
                attackFlowPipelinePhase = AttackFlowPipelinePhase.AwaitingBlockUi;
                if (TryOpenAttackedSideUnitsPanel(
                    attackerOwner,
                    attacker,
                    selected =>
                    {
                        selectedDefenderFromShieldPanel = selected;
                    },
                    () =>
                    {
                        if (selectedDefenderFromShieldPanel != null)
                        {
                            PlayerType selectedDefenderOwner = ResolveCardOwner(selectedDefenderFromShieldPanel.transform);
                            if (IsBlockRedirectReactionReady(selectedDefenderFromShieldPanel, selectedDefenderOwner))
                            {
                                ApplyDefenderOnAttackReactionEffects(
                                    selectedDefenderFromShieldPanel,
                                    attacker,
                                    selectedDefenderOwner);
                                BeginShieldAttackBlockRedirectFlow(selectedDefenderFromShieldPanel);
                                Debug.Log(
                                    $"[ShieldToUnit] redirect to unit battle defender:{selectedDefenderFromShieldPanel.Data.cardName}");
                                TryResolveBlockRedirectUnitCombatWithOnActionSteps(
                                    attacker,
                                    selectedDefenderFromShieldPanel,
                                    attackerOwner,
                                    selectedDefenderOwner);
                                return;
                            }

                            Debug.LogWarning(
                                $"[ShieldToUnit] 選択ユニットはブロック不可のためシールド攻撃へ継続: "
                                + $"{selectedDefenderFromShieldPanel.Data.cardName}");
                        }

                        passShieldBlockAndStartOnAction.Invoke();
                    },
                    passShieldBlockAndStartOnAction,
                    declaredAttackTargetForDisplay: null))
                {
                    return;
                }

                attackFlowPipelinePhase = AttackFlowPipelinePhase.None;
            }

            if (shieldStrikeAbortedAfterBlockInterrupt || deferredShieldBlockRedirectWait || blockExchangeCancelledForCurrentAttack
                || _armedInterventionCancelOriginalStrike)
            {
                Debug.Log("[ShieldAttack] Shield strike skipped — block redirect flow interrupted or pending.");
                TryAbortRemainingAttackAfterArmedIntervention();
                if (attackFlowStrikeKind != AttackFlowStrikeKind.None)
                {
                FinalizeBlockInterruptWithoutExchange();
                }

                return;
            }

            RegisterAttackFlowContextForOnAction(
                attacker,
                attackerOwner,
                AttackFlowStrikeKind.Shield,
                null,
                null);

            if (!skipOnActionPause
                && TryRunAttackActionSteps(
                    attackerOwner == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player,
                    attackerOwner,
                    () =>
                    {
                        if (TrySettleAttackFlowAfterOnActionPhases())
                        {
                            return;
                        }

                        if (TryFinishArmedInterventionAlreadyResolvedCombat())
            {
                return;
            }

                        if (TryResumeArmedInterventionUnitCombatAfterOnAction(attacker))
            {
                return;
            }

                        TryUnitShieldAttackFromUnit(attacker, true, true, true);
                    },
                    attacker))
            {
                return;
            }

            // ユニット戦と同様、Self AP バフは盤面に残さず打撃時のみ加算。
            // 攻撃レスト後の REST 連動 AP（キュリオス等）も打撃に載せる。
            RefreshRestDependentFieldSelfStatPassives();
            int shieldStrikeAp = Mathf.Max(
                0,
                GetUnitStrikeDamagePower(attacker) + ComputeOnAttackSelfApBonus(attacker, attackerOwner));

            if (!gundamRule.HasShieldZoneProtection(targetSide))
            {
                Debug.Log($"[DirectAttack] No shield zone protection. Resolving direct attack. attackPower:{shieldStrikeAp}");
                pendingUnitAttackAttacker = null;
                pendingOnAttackEffectResolvedAttacker = null;
                NotifyLocalShieldAttackResolved(attacker, 0, 0, directAttackWin: true);
                HandleDirectAttackWinLose(attackerOwner);
                ClearEndOfBattleCombatModifiers("shield direct attack");
                ClearAttackFlowContext();
                return;
            }

            int shieldBeforeStrike = defender.shield;
            int exBaseBeforeStrike = defender.exBase;
            if (!TryResolveShieldAttackStrikeDamage(
                    attacker,
                    targetSide,
                    defender,
                    hadExBaseLayerAtShieldAttackStart,
                    shieldStrikeAp,
                    out string shieldStrikeLog,
                    out bool destroyedDeployedBase))
            {
                Debug.Log("Cannot attack shield (no shields or invalid power for EX Base).");
                ClearEndOfBattleCombatModifiers("shield strike failed");
                ClearAttackFlowContext();
                return;
            }

            ClearEndOfBattleCombatModifiers("shield attack after strike");

            Gundam2024RuleScript.PlayerState defenderAfter = targetSide == Gundam2024RuleScript.PlayerSide.Player
                ? gundamRule.Player
                : gundamRule.Enemy;
            int shieldsBroken = shieldBeforeStrike - defenderAfter.shield;
            bool destroyedExBase = exBaseBeforeStrike > 0 && defenderAfter.exBase <= 0;
            if (shieldsBroken > 0 || destroyedDeployedBase || destroyedExBase)
            {
                deferredShieldBreakWait = true;
                StartCoroutine(FinishUnitShieldAttackAfterBreakCoroutine(
                    attacker,
                    attackerOwner,
                    shieldStrikeLog,
                    hadExBaseLayerAtShieldAttackStart,
                    triggerShieldDestroyedWatch: shieldsBroken > 0,
                    triggerBaseDestroyedWatch: destroyedDeployedBase,
                    triggerExBaseDestroyedWatch: destroyedExBase));
                return;
            }

            if (HasPendingOrRunningBaseBattleDamageWatch)
            {
                deferredBaseBattleDamageWait = true;
                StartCoroutine(CoFinishShieldAttackAfterBaseBattleDamageWatch(
                    attacker,
                    attackerOwner,
                    shieldStrikeLog,
                    hadExBaseLayerAtShieldAttackStart));
                return;
            }

            CompleteUnitShieldAttackPostStrikeFollowUp(attacker, attackerOwner, shieldStrikeLog);
        }
        finally
        {
            if (!deferredShieldBreakWait && !deferredShieldBlockRedirectWait && !deferredBaseBattleDamageWait)
            {
                isShieldAttackResolving = false;
                if (hadExBaseLayerAtShieldAttackStart)
                {
                    blockShieldFlowDuringShieldAttack = false;
                }
            }
        }
    }

    private void CompleteUnitShieldAttackPostStrikeFollowUp(
        CardController attacker,
        PlayerType attackerOwner,
        string shieldStrikeLog)
    {
        if (!string.IsNullOrEmpty(shieldStrikeLog))
        {
            Debug.Log(shieldStrikeLog);
        }

        TriggerCardEffects(attacker, attackerOwner, EffectTiming.OnShieldAttack);
        TriggerMountedPilotOnShieldAttackEffects(attacker, attackerOwner);
        TriggerCardEffects(attacker, attackerOwner, EffectTiming.OnAttack);
        TriggerMountedPilotOnAttackEffects(attacker, attackerOwner);
        pendingUnitAttackAttacker = null;
        pendingOnAttackEffectResolvedAttacker = null;
        ClearShieldAttackDeclarationLayerCache();
        ClearEndOfBattleCombatModifiers("unit shield attack");
        DumpTurnResourceUsageLogs(attackerOwner, "unit shield attack");

        Gundam2024RuleScript.PlayerSide targetSide = attackerOwner == PlayerType.Player
            ? Gundam2024RuleScript.PlayerSide.Enemy
            : Gundam2024RuleScript.PlayerSide.Player;
        Gundam2024RuleScript.PlayerState defenderAfter = targetSide == Gundam2024RuleScript.PlayerSide.Player
            ? gundamRule.Player
            : gundamRule.Enemy;
        if (!_onlineShieldAttackNotifySent)
        {
            NotifyLocalShieldAttackResolved(
                attacker,
                defenderAfter.shield,
                defenderAfter.exBase,
                directAttackWin: false);
        }
        else
        {
            _onlineShieldAttackNotifySent = false;
        }

        SyncAllResourceViewsFromRule();
        FinishUnitAttackSessionAndClearFlowContext();
    }

    private IEnumerator CoFinishShieldAttackAfterBaseBattleDamageWatch(
        CardController attacker,
        PlayerType attackerOwner,
        string shieldStrikeLog,
        bool hadExBaseLayerAtShieldAttackStart)
    {
        // ダメージ→判定のあと（シールド破壊なし）にアーガマの相手ユニット選択。
        yield return WaitUntilBlockingChoiceOrTrashUiCleared(8f);
        yield return CoResolveArgamaAfterBaseDamageStep();
        try
        {
            CompleteUnitShieldAttackPostStrikeFollowUp(attacker, attackerOwner, shieldStrikeLog);
        }
        finally
        {
            isShieldAttackResolving = false;
            if (hadExBaseLayerAtShieldAttackStart)
            {
                blockShieldFlowDuringShieldAttack = false;
            }
        }
    }

    private IEnumerator FinishUnitShieldAttackAfterBreakCoroutine(
        CardController attacker,
        PlayerType attackerOwner,
        string shieldStrikeLog,
        bool hadExBaseLayerAtShieldAttackStart,
        bool triggerShieldDestroyedWatch,
        bool triggerBaseDestroyedWatch,
        bool triggerExBaseDestroyedWatch)
    {
        if (triggerShieldDestroyedWatch && _onlineDeferredEnemyShieldBreak.HasValue)
        {
            OnlineDeferredEnemyShieldBreak deferred = _onlineDeferredEnemyShieldBreak.Value;
            _onlineDeferredEnemyShieldBreak = null;
            yield return RunOnlineAttackerEnemyShieldBreakHandshakeCoroutine(attacker, deferred);
        }
        else if (triggerShieldDestroyedWatch)
        {
            yield return WaitForShieldBreakFlowCompleteCoroutine();
        }

        // シールド破壊握手がない（ベースだけ破壊等）と、打撃同期が effectthink 待ちの後になり双方が止まる。
        // 破壊時効果の完了待ちより先に ShieldAttack を送る。
        if (HasPendingRemoteOnDestroyedResolution && !_onlineShieldAttackNotifySent)
        {
            Gundam2024RuleScript.PlayerState defenderAfterNotify = attackerOwner == PlayerType.Player
                ? gundamRule.Enemy
                : gundamRule.Player;
            NotifyLocalShieldAttackResolved(
                attacker,
                defenderAfterNotify != null ? defenderAfterNotify.shield : 0,
                defenderAfterNotify != null ? defenderAfterNotify.exBase : 0,
                directAttackWin: false);
            _onlineShieldAttackNotifySent = true;
        }

        if (triggerShieldDestroyedWatch)
        {
            yield return WaitObservedUnitWatchEffectsCoroutine(
                attacker,
                attackerOwner,
                ObservedUnitTriggerKind.ShieldDestroyed);
        }

        if (triggerBaseDestroyedWatch)
        {
            yield return WaitObservedUnitWatchEffectsCoroutine(
                attacker,
                attackerOwner,
                ObservedUnitTriggerKind.BaseDestroyed);
        }

        if (triggerExBaseDestroyedWatch)
        {
            yield return WaitObservedUnitWatchEffectsCoroutine(
                attacker,
                attackerOwner,
                ObservedUnitTriggerKind.ExBaseDestroyed);
        }

        if (triggerShieldDestroyedWatch || triggerBaseDestroyedWatch || triggerExBaseDestroyedWatch)
        {
            yield return WaitOnOpponentShieldAreaCardDestroyedCoroutine(
                attacker,
                attackerOwner,
                destroyedByBattleDamage: true);
        }

        // アタック→アクション→ダメージ→判定のあとでアーガマの相手ユニット選択 UI。
        yield return WaitUntilBlockingChoiceOrTrashUiCleared(8f);
        if (HasPendingRemoteOnDestroyedResolution)
        {
            yield return WaitUntilBlockingChoiceOrTrashUiCleared();
        }

        yield return CoResolveArgamaAfterBaseDamageStep();

        try
        {
            CompleteUnitShieldAttackPostStrikeFollowUp(attacker, attackerOwner, shieldStrikeLog);
        }
        finally
        {
            isShieldAttackResolving = false;
            if (hadExBaseLayerAtShieldAttackStart)
            {
                blockShieldFlowDuringShieldAttack = false;
            }
        }
    }

    private const int DefaultSuppressShieldBreakCount = 2;

    /// <summary>
    /// 攻撃者（＋搭乗パイロット）の OnShieldAttack にある制圧の最大破壊枚数。無ければ 0。
    /// 発動条件（味方ベースがある間など）を満たすブロックのみ数える。
    /// </summary>
    private int GetMaxSuppressBreakCountFromCardData(CardData data, PlayerType ownerType, CardController sourceCard)
    {
        if (data == null || data.timedEffects == null)
        {
            return 0;
        }

        EffectActivationContext activationContext = BuildActivationContext(ownerType, sourceCard);
        int maxBreaks = 0;
        for (int i = 0; i < data.timedEffects.Count; i++)
        {
            TimedEffectData timed = data.timedEffects[i];
            if (timed == null
                || timed.timing != EffectTiming.OnShieldAttack
                || !timed.HasResolvedEffects())
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, activationContext))
            {
                continue;
            }

            IReadOnlyList<EffectData> effects = timed.GetResolvedEffects();
            for (int j = 0; j < effects.Count; j++)
            {
                EffectData effect = effects[j];
            if (effect == null || effect.type != EffectType.Suppress)
            {
                continue;
            }

            int breaks = effect.value > 0 ? effect.value : DefaultSuppressShieldBreakCount;
            if (breaks > maxBreaks)
            {
                maxBreaks = breaks;
                }
            }
        }

        return maxBreaks;
    }

    private int GetMaxSuppressBreakCountFromUnit(CardController unit)
    {
        if (unit == null || unit.Data == null)
        {
            return 0;
        }

        PlayerType ownerType = ResolveCardOwner(unit.transform);
        int maxBreaks = GetMaxSuppressBreakCountFromCardData(unit.Data, ownerType, unit);
        CardController pilot = unit.MountedPilot;
        if (pilot != null && pilot.Data != null)
        {
            maxBreaks = Mathf.Max(
                maxBreaks,
                GetMaxSuppressBreakCountFromCardData(pilot.Data, ownerType, unit));
        }

        if (unit.HasSuppressUntilEndOfTurnGrant)
        {
            maxBreaks = Mathf.Max(maxBreaks, unit.SuppressUntilEndOfTurnBreakCount);
        }

        return maxBreaks;
    }

    /// <summary>
    /// OnAttack プレコンバット（除外→効果ダメージ等）完了後、シールド破壊フローが済んでから本体攻撃へ。
    /// </summary>
    /// <summary>
    /// Master Gundam 専用: OnAttack 効果ダメ完了後、ブロック→アクション→本体打撃へ戻す。
    /// 他カード用 ContinueShieldAttackAfterOnAttackPreCombatSettledCoroutine とは分離する。
    /// </summary>
    private IEnumerator CoResumeShieldAttackAfterMasterGundamOnAttack(
        CardController attacker,
        bool skipOnActionPause)
    {
        Debug.Log("[MasterGundam] Resume shield attack → block → action → strike");

        // バースト Yes/No・ベース配備が終わるまで本体攻撃（ブロック／アクション／打撃）に入らない
        yield return WaitForShieldBreakFlowCompleteCoroutine(-1f);
        yield return WaitUntilBlockingChoiceOrTrashUiCleared(-1f);

        if (!IsCardControllerInstanceValid(attacker) || attacker.Data == null || !attacker.Data.IsUnitLike())
        {
            ClearShieldAttackDeclarationLayerCache();
            Debug.LogWarning("[MasterGundam] Resume aborted — attacker invalid.");
            yield break;
        }

        Gundam2024RuleScript.PlayerSide targetSide = ResolveCardOwner(attacker.transform) == PlayerType.Player
            ? Gundam2024RuleScript.PlayerSide.Enemy
            : Gundam2024RuleScript.PlayerSide.Player;
        Gundam2024RuleScript.PlayerState defender = targetSide == Gundam2024RuleScript.PlayerSide.Player
            ? gundamRule.Player
            : gundamRule.Enemy;
        // 溢れ防止は「宣言時からベース/EX があった」ときだけ。
        // バーストで後から出たベースは打撃時に TryApplyShieldAttackDamageToDeployedBase で受ける。
        bool declaredLayerStillUp = _shieldAttackHadExOrBaseAtDeclarationValid
            && _shieldAttackHadExOrBaseAtDeclaration
            && defender != null
            && (defender.exBase > 0 || HasActiveDeployedBaseForRuleSide(targetSide));
        blockShieldFlowDuringShieldAttack = declaredLayerStillUp;
        if (declaredLayerStillUp)
        {
            blockedShieldFlowSide = targetSide;
        }
        else
        {
            blockShieldFlowDuringShieldAttack = false;
        }

        isShieldAttackResolving = false;
        isAttackedSidePanelOpen = false;
        isActionThinkPauseOpen = false;

        // ブロック／アクションをスキップしない（他カード用 resume とはフラグが異なる）
        TryUnitShieldAttackFromUnit(
            attacker,
            skipOnActionPause: false,
            skipOnAttackSelection: true,
            skipAttackedSidePanelPause: false,
            skipOnlineBlockPhase: false);
    }

    private IEnumerator ContinueShieldAttackAfterOnAttackPreCombatSettledCoroutine(
        CardController attacker,
        bool skipOnActionPause,
        bool skipAttackedSidePanelPause)
    {
        Debug.Log(
            "[ShieldAttack] Resume after OnAttack pre-combat "
            + $"attacker:{(attacker != null && attacker.Data != null ? attacker.Data.cardName : "null")}");

        // OnAttack でシールド破壊が走った場合は完了を待つ。滞留時はタイムアウトで攻撃を続行する。
        yield return WaitForShieldBreakFlowCompleteCoroutine(45f);
        yield return WaitUntilBlockingChoiceOrTrashUiCleared(8f);

        if (!IsCardControllerInstanceValid(attacker) || attacker.Data == null || !attacker.Data.IsUnitLike())
        {
            ClearShieldAttackDeclarationLayerCache();
            Debug.LogWarning("[ShieldAttack] Resume aborted — attacker invalid after OnAttack.");
            yield break;
        }

        // OnAttack 効果でベース/EX が消えた場合、溢れ防止フラグを落とす（残りシールド／ダイレクトへ通す）。
        Gundam2024RuleScript.PlayerSide targetSide = ResolveCardOwner(attacker.transform) == PlayerType.Player
            ? Gundam2024RuleScript.PlayerSide.Enemy
            : Gundam2024RuleScript.PlayerSide.Player;
        Gundam2024RuleScript.PlayerState defender = targetSide == Gundam2024RuleScript.PlayerSide.Player
            ? gundamRule.Player
            : gundamRule.Enemy;
        bool layerRemains = defender != null
            && (defender.exBase > 0 || HasActiveDeployedBaseForRuleSide(targetSide));
        if (!layerRemains)
        {
            blockShieldFlowDuringShieldAttack = false;
            // 【アタック時】効果でベース／EX が先に壊れた場合、続く打撃はシールド（制圧含む）へ通す。
            // 宣言時フラグを残すと溢れ防止が働き、シールドが割れない。
            if (_shieldAttackHadExOrBaseAtDeclaration)
            {
                _shieldAttackHadExOrBaseAtDeclaration = false;
                Debug.Log(
                    "[ShieldAttack] OnAttack removed base/EX — subsequent strike goes to shields.");
            }
        }

        // 再開時はパネル／resolving 残留で止めない。本体攻撃（ブロック→アクション→打撃）へ進める。
        isShieldAttackResolving = false;
        isAttackedSidePanelOpen = false;
        TryUnitShieldAttackFromUnit(
            attacker,
            skipOnActionPause,
            skipOnAttackSelection: true,
            skipAttackedSidePanelPause: true);
    }

    private void ClearShieldAttackDeclarationLayerCache()
    {
        _shieldAttackHadExOrBaseAtDeclaration = false;
        _shieldAttackHadExOrBaseAtDeclarationValid = false;
    }

    /// <summary>
    /// シールド攻撃のダメージ本体。EX あり→通常シールド攻撃。シールドのみ＋制圧→実シールドを複数枚。
    /// </summary>
    private bool TryResolveShieldAttackStrikeDamage(
        CardController attacker,
        Gundam2024RuleScript.PlayerSide targetSide,
        Gundam2024RuleScript.PlayerState defender,
        bool hadExBaseLayerAtShieldAttackStart,
        int strikeAp,
        out string logMessage,
        out bool destroyedDeployedBase)
    {
        logMessage = null;
        destroyedDeployedBase = false;
        if (blockExchangeCancelledForCurrentAttack || shieldStrikeAbortedAfterBlockInterrupt)
        {
            Debug.Log("[ShieldAttack] Shield strike skipped — block exchange was cancelled for this attack.");
            return false;
        }

        if (attacker == null || defender == null || gundamRule == null)
        {
            return false;
        }

        if (HasForcedEnemyAttackTarget(ResolveCardOwner(attacker.transform), attacker))
        {
            logMessage = "[Attack] Forced attack target remains — shield strike cancelled.";
            Debug.Log(logMessage);
            return false;
        }

        // 攻撃フロー所有者を優先（階層 ResolveCardOwner の誤判定で無効化が外れるのを防ぐ）
        PlayerType? attackerOwnerHint = attackFlowStrikeKind != AttackFlowStrikeKind.None
            ? attackFlowAttackerOwner
            : (PlayerType?)null;

        if (ShouldIgnoreShieldAreaDamageFromEnemyUnit(targetSide, attacker, attackerOwnerHint))
        {
            logMessage =
                $"[Attack] Shield-area (Base/EX/Shield) immune to unit damage "
                + $"({attacker.Data?.cardName} Lv:{attacker.CurrentLevel}).";
            return true;
        }

        int suppressBreaks = GetMaxSuppressBreakCountFromUnit(attacker);
        bool shieldOnly = defender.exBase <= 0
            && !HasActiveDeployedBaseForRuleSide(targetSide)
            && !hadExBaseLayerAtShieldAttackStart;

        if (TryApplyShieldAttackDamageToDeployedBase(
                attacker,
                targetSide,
                strikeAp,
                out logMessage,
                out destroyedDeployedBase,
                attackerOwnerHint))
        {
            return true;
        }

        // 配備ベースがいるのにダメージ未適用 → EX層空振り扱いにせずシールド破壊へ（Master Gundam バースト後など）
        bool overflowGuardAsExLayer = hadExBaseLayerAtShieldAttackStart
            && !HasActiveDeployedBaseForRuleSide(targetSide);
        bool hittingExBase = defender.exBase > 0 || overflowGuardAsExLayer;

        // フリーダム等：実シールドだけ無効。ベース／EXは先に解決済み／この後も通す。
        bool ignoreAllyShieldCards = ShouldIgnoreAllyShieldCardsBattleDamageFromEnemyUnit(
            targetSide,
            attacker,
            attackerOwnerHint);
        if (hittingExBase
            && ShouldIgnoreFriendlyBaseDamageFromLinkedRestedUnitLevelOrLess(
                null,
                attacker,
                targetSide,
                attackerOwnerHint))
        {
            logMessage =
                $"[Attack] EX Base ignores Lv-or-less unit damage "
                + $"(linked rested Duo vs {attacker.Data?.cardName}).";
            return true;
        }

        // 無効化は EX／制圧／実シールドすべてに再確認（配備ベース無し経路の取りこぼし防止）
        if (ShouldIgnoreShieldAreaDamageFromEnemyUnit(targetSide, attacker, attackerOwnerHint))
        {
            logMessage =
                $"[Attack] EX/Shield immune to unit damage "
                + $"({attacker.Data?.cardName} Lv:{attacker.CurrentLevel}).";
            return true;
        }

        if (ignoreAllyShieldCards && !hittingExBase)
        {
            logMessage =
                $"[Attack] Ally shields immune to unit battle damage "
                + $"({attacker.Data?.cardName}). Base/EX unaffected.";
            return true;
        }

        if (suppressBreaks > 0 && shieldOnly)
        {
            if (ignoreAllyShieldCards)
            {
                logMessage =
                    $"[Attack] Suppress skipped — ally shields immune "
                    + $"({attacker.Data?.cardName}).";
                return true;
            }

            int applied = gundamRule.ApplySuppressShieldBreaks(targetSide, suppressBreaks);
            if (applied <= 0)
            {
                return false;
            }

            logMessage = $"[Attack] Suppress broke {applied} shield(s) (shield-only).";
            return true;
        }

        if (strikeAp <= 0)
        {
            logMessage = "[Attack] AP 0 — attack declared, no shield-area damage.";
            return true;
        }

        if (ignoreAllyShieldCards && hittingExBase)
        {
            if (!gundamRule.TryApplyUnitShieldAttack(targetSide, strikeAp, overflowGuardAsExLayer))
            {
                return false;
            }

            logMessage =
                $"[Attack] EX layer took damage; ally shields immune "
                + $"({attacker.Data?.cardName}). EX Base is now {defender.exBase}.";
            RefreshConditionalBlockerAbilities();
            return true;
        }

        if (!gundamRule.TryApplyUnitShieldAttack(targetSide, strikeAp, overflowGuardAsExLayer))
        {
            return false;
        }

        if (overflowGuardAsExLayer)
        {
            logMessage = $"[Attack] Shield attack vs EX layer. EX Base is now {defender.exBase}.";
        }
        else
        {
            logMessage = "[Attack] Broke 1 shield (no EX Base).";
        }

        RefreshConditionalBlockerAbilities();
        return true;
    }

    private void TriggerMountedPilotOnShieldAttackEffects(CardController attacker, PlayerType attackerOwner)
    {
        if (attacker == null || attacker.Data == null || !attacker.Data.IsUnitLike())
        {
            return;
        }

        CardController pilot = attacker.MountedPilot;
        if (pilot == null || pilot.Data == null)
        {
            return;
        }

        TriggerCardEffects(pilot, attackerOwner, EffectTiming.OnShieldAttack);
    }

    private void SetUnitRestAndTriggerEffects(CardController unit, PlayerType ownerType)
    {
        if (unit == null || unit.Data == null)
        {
            return;
        }

        unit.SetUnitRestVisual(true);
        RefreshRestDependentFieldSelfStatPassives();
    }

    /// <summary>攻撃対象確定（宣言）時に攻撃権を消費してレストする。中断・不成立時も ACTIVE に戻さない。</summary>
    private void CommitUnitAttackDeclaration(CardController attacker, PlayerType attackerOwner)
    {
        if (!IsCardControllerInstanceValid(attacker) || attacker.Data == null)
        {
            return;
        }

        if (attacker.AttackFlgState == AttackFlg.False && attacker.IsRestState)
        {
            // 攻撃権消費済みでも、このターンにアタックした事実は残す（GD06-102 等）
            MarkUnitAttackDeclaredThisTurn(attackerOwner);
            return;
        }

        if (attacker.AttackFlgState == AttackFlg.True)
        {
            blockExchangeCancelledForCurrentAttack = false;
            shieldStrikeAbortedAfterBlockInterrupt = false;
            ResetAttackFlowBlockPassFlagsForNewDeclaration();
            _allyUnitAttackWatchResolvedAttacker = null;
        }

        attacker.SetAttackFlg(AttackFlg.False);
        _onAttackSelfDamageFollowUpAppliedAttacker = null;
        MarkUnitAttackDeclaredThisTurn(attackerOwner);
        SetUnitRestAndTriggerEffects(attacker, attackerOwner);
        SyncOnlineRestFromAttackAuthority(attacker);
        // OnAttack プレコンバット中は pending を残す（効果ダメージのシールド破壊許可に使う）
        if (_pendingOnAttackPreCombatResolvedAttacker == null
            || !IsSameBattleUnit(_pendingOnAttackPreCombatResolvedAttacker, attacker))
        {
        ClearOnAttackPreCombatResolvedState();
        }

        Debug.Log($"[AttackDeclare] {attacker.Data.cardName} attack declared — REST + attack right consumed.");
    }

    /// <summary>シールドゾーンから OnRest できるのは、表向き（裏面カバーなし）のベースのみ。</summary>
    private static bool IsVisibleBaseInShieldZone(CardController card)
    {
        return card != null
            && card.Data != null
            && card.Data.type == Type.Base
            && !card.IsShieldFaceHidden;
    }

    private bool IsCardInOwnerShieldZone(CardController card, PlayerType ownerType)
    {
        CardGameRule rule = ownerType == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        return card != null
            && rule != null
            && rule.ShieldCardsContent != null
            && card.transform.IsChildOf(rule.ShieldCardsContent);
    }

    /// <summary>OnRest の起動元として有効な場所か（シールド上は表ベースのみ）。</summary>
    private bool CanUseOnRestAtCardLocation(CardController card, PlayerType ownerType)
    {
        if (card == null || card.Data == null)
        {
            return false;
        }

        if (IsCardInBaseSlot(card) || IsCardOnBattleZone(card))
        {
            return true;
        }

        if (IsCardInOwnerShieldZone(card, ownerType))
        {
            return IsVisibleBaseInShieldZone(card);
        }

        return false;
    }

    private bool CanActivateOnRestBySelf(PlayerType ownerType, CardController source)
    {
        if (source == null || source.Data == null)
        {
            return false;
        }

        if (!IsActingSideForUi(ownerType) || currentPhase != BattlePhase.MainPhase)
        {
            return false;
        }

        if (!CanUseOnRestAtCardLocation(source, ownerType))
        {
            return false;
        }

        if (source.IsRestState)
        {
            return false;
        }

        int turnIndex = gundamRule != null ? gundamRule.TurnIndex : -1;
        if (onRestActivatedTurnByCard.TryGetValue(source, out int activatedTurn) && activatedTurn == turnIndex)
        {
            return false;
        }

        return HasVoluntaryOnRestAbility(source.Data);
    }

    /// <summary>条件なしの OnRest は能動レスト起動。条件付き（自分ターン中・効果レスト時）は誘発専用。</summary>
    private static bool HasVoluntaryOnRestAbility(CardData data)
    {
        if (data?.timedEffects == null)
        {
            return false;
        }

        for (int i = 0; i < data.timedEffects.Count; i++)
        {
            TimedEffectData timed = data.timedEffects[i];
            if (timed == null || timed.timing != EffectTiming.OnRest || !timed.HasResolvedEffects())
            {
                continue;
            }

            if (timed.IsOnRestByEffectForcedActivateBlock())
            {
                continue;
            }

            if (!timed.HasActivationConditions())
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasTriggeredOnRestAbility(CardData data)
    {
        if (data?.timedEffects == null)
        {
            return false;
        }

        for (int i = 0; i < data.timedEffects.Count; i++)
        {
            TimedEffectData timed = data.timedEffects[i];
            if (timed == null || timed.timing != EffectTiming.OnRest || !timed.HasResolvedEffects())
            {
                continue;
            }

            if (timed.HasActivationConditions() || timed.IsOnRestByEffectForcedActivateBlock())
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>効果で REST したとき、OnRest 誘発（スローネドライの強制アクティブ等）を解決して完了まで待つ。</summary>
    private IEnumerator CoNotifyUnitRestedByEffect(CardController unit, PlayerType ownerType)
    {
        if (unit == null || unit.Data == null || !HasTriggeredOnRestAbility(unit.Data))
        {
            yield break;
        }

        bool done = false;
        TriggerTimedEffectsForCard(
            unit,
            ownerType,
            EffectTiming.OnRest,
            onComplete: () => done = true);
        yield return new WaitUntil(() => done);
    }

    private bool TryActivateOnRestBySelf(PlayerType ownerType, CardController source)
    {
        if (!CanActivateOnRestBySelf(ownerType, source))
        {
            Debug.Log("OnRest: 現在は発動できません（ターン/フェイズ/REST状態）。");
            return false;
        }

        source.SetAttackFlg(AttackFlg.False);
        source.SetUnitRestVisual(true);
        RefreshRestDependentFieldSelfStatPassives();
        int turnIndex = gundamRule != null ? gundamRule.TurnIndex : -1;
        onRestActivatedTurnByCard[source] = turnIndex;
        // TriggerCardEffects は手動選択効果を continue で捨てるため、コルーチン解決を使う。
        TriggerTimedEffectsForCard(source, ownerType, EffectTiming.OnRest);
        SyncAllResourceViewsFromRule();
        return true;
    }

    private void TryUnitVsUnitAttack(
        CardController attacker,
        CardController defender,
        PlayerType attackerOwner,
        PlayerType defenderOwner,
        bool skipOnActionPause = false,
        bool skipAttackedSidePanelPause = false,
        bool skipOnlineBlockPhase = false,
        int onlineChosenBlockerInstanceId = 0,
        bool resumeAfterPreCombatOnAttack = false)
    {
        if (attacker?.Data?.id == 1000703)
        {
            Debug.Log("[T-029] ビット/ファンネルトークンは通常アタックできません。");
            return;
        }

        // 新規攻撃宣言。前回攻撃の BlockResolved / OnActionDone が残るとアクションが飛ばされる
        if (attacker != null
            && attacker.AttackFlgState == AttackFlg.True
            && !resumeAfterPreCombatOnAttack)
        {
            if (!UnitMeetsAttackFeatureDeployRestriction(attacker))
            {
                Debug.Log(
                    $"[GD03-081] アタック不可（〔超大国群〕／〔国連〕未配備） "
                    + $"{attacker.Data?.cardName}");
                return;
            }

            ResetAttackFlowBlockPassFlagsForNewDeclaration();
        }

        if (isAttackedSidePanelOpen && !skipAttackedSidePanelPause)
        {
            Debug.Log("[UnitAttack] Paused — attacked-side block panel is still open.");
            return;
        }

        if (isActionThinkPauseOpen && !skipOnActionPause)
        {
            Debug.Log("[UnitAttack] Paused — action think panel is still open.");
            return;
        }

        if (currentPhase != BattlePhase.MainPhase || !IsActingSideForUi(attackerOwner))
        {
            Debug.Log("[UnitAttack] Cancel — not main phase or not acting side.");
            return;
        }

        if (!IsCardControllerInstanceValid(attacker) || !IsCardControllerInstanceValid(defender))
        {
            Debug.Log("[UnitAttack] Attacker or defender no longer exists — cancel.");
            CancelPendingUnitAttackFlow();
            return;
        }

        if (!attacker.Data.IsUnitLike() || !defender.Data.IsUnitLike())
        {
            Debug.Log("Only units can attack each other.");
            return;
        }

        // 既に宣言済みの防御対象への再開では、Action 後の CannotBeChosen 付与でバトルを中断しない。
        bool resumeDeclaredTarget = IsCardControllerInstanceValid(attackFlowDeclaredDefenderUnit)
            && ReferenceEquals(attackFlowDeclaredDefenderUnit, defender);

        if (!IsValidEnemyUnitAttackTarget(
                attacker,
                defender,
                attackerOwner,
                enforceCannotBeChosenAsAttackTarget: !resumeDeclaredTarget))
        {
            // アタック時効果で攻撃先を破壊しても、宣言した攻撃者はレストする。
            bool attackAlreadyStarted = resumeAfterPreCombatOnAttack
                || (attackFlowStrikeKind == AttackFlowStrikeKind.UnitVsUnit
                    && IsSameBattleUnit(attackFlowAttackerUnit, attacker));
            if (attackAlreadyStarted)
            {
                Debug.Log(
                    "[UnitAttack] Target destroyed by effect after attack start — rest attacker and end.");
                CommitUnitAttackDeclaration(attacker, attackerOwner);
                CancelPendingUnitAttackFlow();
            }
            else
            {
                Debug.Log("Invalid unit attack target (forced attack or illegal combat target).");
            }

            return;
        }

        if (attackFlowBlockSelectionResolved
            || attackFlowPipelinePhase == AttackFlowPipelinePhase.PostBlockOnAction)
        {
            skipAttackedSidePanelPause = true;
            CardController resolvedAttacker = attackFlowAttackerUnit != null ? attackFlowAttackerUnit : attacker;
            CardController resolvedDefender = attackFlowDeclaredDefenderUnit != null
                ? attackFlowDeclaredDefenderUnit
                : defender;
            PlayerType resolvedDefenderOwner = ResolveCardOwner(resolvedDefender.transform);

            if (!attackFlowPostBlockPassOnActionDone)
            {
                RunOnActionStepsImmediatelyAfterBlockPass(
                    resolvedAttacker,
                    resolvedDefender,
                    attackFlowAttackerOwner,
                    resolvedDefenderOwner,
                    AttackFlowStrikeKind.UnitVsUnit);
                return;
            }

            ExecuteUnitVsUnitDeclaredCombat(
                resolvedAttacker,
                resolvedDefender,
                attackFlowAttackerOwner,
                resolvedDefenderOwner);
            return;
        }

        // 攻撃前 OnAttack（Draw / トラッシュ返却等）を1回だけ解決してから宣言する
        if (!resumeAfterPreCombatOnAttack && !HasOnAttackPreCombatEffectsBeenApplied(attacker))
        {
            if (IsOnAttackPreCombatChainInProgress(attacker))
            {
                Debug.Log(
                    "[UnitAttack] OnAttack chain already running — ignore re-entry "
                    + $"(cardId:{attacker.Data?.id})");
                return;
            }

            ResetOnAttackTrashReturnSession();

            // SourceAttackingEnemyUnit 等は攻撃コンテキスト必須（AI 直呼びでも登録する）
            RegisterAttackFlowContextForOnAction(
                attacker,
                attackerOwner,
                AttackFlowStrikeKind.UnitVsUnit,
                defender,
                AttackerIgnoresBlockRedirect(attacker) ? null : attackFlowBlockRedirectUnit);

            void ContinueAfterOnAttack()
            {
                ContinueUnitAttackAfterOnAttackEffects(
                    attacker,
                    attackerOwner,
                    defender,
                    skipOnActionPause);
            }

            // Master Gundam: 専用パス後にユニット戦へ
            if (TryBeginMasterGundamOnAttackEffect(attacker, attackerOwner, ContinueAfterOnAttack))
            {
                return;
            }

            if (TryOpenOnAttackEffectSelectionBeforeCombat(
                attacker,
                attackerOwner,
                defender,
                ContinueAfterOnAttack))
            {
                return;
            }
        }

        bool attackerIgnoresBlock = AttackerIgnoresBlockRedirect(attacker);
        if (attackerIgnoresBlock)
        {
            attackFlowBlockRedirectUnit = null;
        }

        CommitUnitAttackDeclaration(attacker, attackerOwner);

        RegisterAttackFlowContextForOnAction(
            attacker,
            attackerOwner,
            AttackFlowStrikeKind.UnitVsUnit,
            defender,
            attackerIgnoresBlock ? null : attackFlowBlockRedirectUnit);

        if (!IsUnitAliveOnAnyDeployField(attacker))
        {
            Debug.Log("[UnitAttack] Attacker not on field or HP is 0 — cancel attack.");
            CancelPendingUnitAttackFlow();
            return;
        }

        // 敵 AI のスコア中止は TryEnemyShieldAttacks およびシールド→ブロック直前のみ（バトル開始後は判定しない。宣言前のみ有効）。

        // 攻撃宣言後に、OnAttackの非戦闘効果（GrantAttackFlag 等）→対象選択(デバフ等)を行う。
        if (!resumeAfterPreCombatOnAttack)
        {
        if (_onAttackPreCombatCompletedAttacker != attacker)
        {
            TryOpenOnAttackAllyGrantAttackFlagSelection(attacker, attackerOwner, null);
            _onAttackPreCombatCompletedAttacker = attacker;
        }

            if (!IsPendingOnAttackEffectResolvedForAttacker(attacker))
        {
                if (TryOpenOnAttackEnemySelectionPanel(
                attacker,
                attackerOwner,
                defender,
                        () => ContinueUnitAttackAfterOnAttackEffects(
                            attacker,
                            attackerOwner,
                            defender,
                            skipOnActionPause)))
                {
            return;
                }

                pendingOnAttackEffectResolvedAttacker = attacker;
            }
        }
        else if (!IsPendingOnAttackEffectResolvedForAttacker(attacker))
        {
            pendingOnAttackEffectResolvedAttacker = attacker;
        }

        if (ShouldUseOnlineBlockPhase(attackerOwner) && !skipOnlineBlockPhase && !attackerIgnoresBlock)
        {
            if (CollectSelectableBlockRedirectUnits(attackerOwner).Count > 0)
            {
                if (TryBeginOnlineBlockWait(
                    attacker,
                    isShieldAttack: false,
                    originalDefender: defender,
                    blockerId => ResumeOnlineUnitAttackAfterBlockResponse(
                        attacker,
                        defender,
                        attackerOwner,
                        defenderOwner,
                        blockerId)))
                {
                    return;
                }
            }
        }

        if (skipOnlineBlockPhase && onlineChosenBlockerInstanceId > 0)
        {
            CardController onlineBlocker = FindBlockerUnitFromRemoteResponse(onlineChosenBlockerInstanceId);
            if (onlineBlocker != null)
            {
                CommitBlockRedirectSelection(attacker, onlineBlocker, ref defender, ref defenderOwner);
                TryResolveBlockRedirectUnitCombatWithOnActionSteps(
                    attacker,
                    onlineBlocker,
                    attackerOwner,
                    defenderOwner);
                return;
            }
        }

        if (!skipOnlineBlockPhase
            && !attackerIgnoresBlock
            && !skipAttackedSidePanelPause
            && attackerOwner == PlayerType.Player
            && !IsOnlineBattle()
            && !IsTestPlayBattle()
            && TryAutoApplyBlockRedirectFromAttack(
                attackerOwner,
                attacker,
                out CardController autoBlockUnit,
                out PlayerType autoBlockOwner)
            && autoBlockUnit != null)
        {
            attackFlowBlockRedirectUnit = autoBlockUnit;
            attackFlowBlockRedirectEngaged = true;
            defender = autoBlockUnit;
            defenderOwner = autoBlockOwner;
        }
        else if (!skipOnlineBlockPhase
            && !attackerIgnoresBlock
            && !skipAttackedSidePanelPause
            && !attackFlowBlockSelectionResolved
            && attackFlowPipelinePhase != AttackFlowPipelinePhase.PostBlockOnAction
            && (attackerOwner == PlayerType.Enemy || IsTestPlayBattle())
            && !IsOnlineBattle())
        {
            CardController blockFlowAttacker = attacker;
            CardController blockFlowDefender = defender;
            PlayerType blockFlowAttackerOwner = attackerOwner;
            PlayerType blockFlowDefenderOwner = defenderOwner;
            System.Action passBlockAndStartOnAction = () => RunOnActionStepsImmediatelyAfterBlockPass(
                blockFlowAttacker,
                blockFlowDefender,
                blockFlowAttackerOwner,
                blockFlowDefenderOwner,
                AttackFlowStrikeKind.UnitVsUnit);

            attackFlowPipelinePhase = AttackFlowPipelinePhase.AwaitingBlockUi;
            if (TryOpenAttackedSideUnitsPanel(
                attackerOwner,
                attacker,
                selected =>
                {
                    if (selected == null)
                    {
                        ClearPendingBlockRedirectSelection();
                        return;
                    }

                    CommitBlockRedirectSelection(attacker, selected, ref defender, ref defenderOwner);
                },
                () =>
                {
                    if (attackFlowBlockRedirectUnit != null)
                    {
                        PlayerType blockOwner = ResolveCardOwner(attackFlowBlockRedirectUnit.transform);
                        TryResolveBlockRedirectUnitCombatWithOnActionSteps(
                            attacker,
                            attackFlowBlockRedirectUnit,
                            attackerOwner,
                            blockOwner);
                        return;
                    }

                    passBlockAndStartOnAction.Invoke();
                },
                passBlockAndStartOnAction,
                declaredAttackTargetForDisplay: defender))
            {
                return;
            }

            attackFlowPipelinePhase = AttackFlowPipelinePhase.None;
        }

        if (attackFlowPipelinePhase == AttackFlowPipelinePhase.AwaitingBlockUi)
        {
            attackFlowPipelinePhase = AttackFlowPipelinePhase.None;
        }

        if (attackFlowBlockRedirectEngaged && attackFlowBlockRedirectUnit != null)
        {
            PlayerType blockOwner = ResolveCardOwner(attackFlowBlockRedirectUnit.transform);
            TryResolveBlockRedirectUnitCombatWithOnActionSteps(
                attacker,
                attackFlowBlockRedirectUnit,
                attackerOwner,
                blockOwner,
                skipOnActionPause: attackFlowBlockOnActionCompleted || skipOnActionPause);
            return;
        }

        if (attackFlowBlockRedirectUnit != null && defender != null && defender == attackFlowBlockRedirectUnit)
        {
            TryResolveBlockRedirectUnitCombatWithOnActionSteps(
                attacker,
                defender,
                attackerOwner,
                defenderOwner,
                skipOnActionPause: attackFlowBlockOnActionCompleted || skipOnActionPause);
            return;
        }

        if (!skipOnActionPause
            && !attackFlowPostBlockPassOnActionDone
            && !attackFlowBlockSelectionResolved
            && attackFlowPipelinePhase != AttackFlowPipelinePhase.PostBlockOnAction
            && TryRunAttackActionSteps(
                defenderOwner,
                attackerOwner,
                () =>
                {
                    if (attackFlowBlockSelectionResolved)
                    {
                        if (attackFlowPostBlockPassOnActionDone)
                        {
                            ExecuteUnitVsUnitDeclaredCombat(
                                attackFlowAttackerUnit != null ? attackFlowAttackerUnit : attacker,
                                attackFlowDeclaredDefenderUnit != null ? attackFlowDeclaredDefenderUnit : defender,
                                attackFlowAttackerOwner,
                                ResolveCardOwner((attackFlowDeclaredDefenderUnit != null ? attackFlowDeclaredDefenderUnit : defender).transform));
                        }
                        else
                        {
                            RunOnActionStepsImmediatelyAfterBlockPass(
                                attackFlowAttackerUnit != null ? attackFlowAttackerUnit : attacker,
                                attackFlowDeclaredDefenderUnit != null ? attackFlowDeclaredDefenderUnit : defender,
                                attackFlowAttackerOwner,
                                ResolveCardOwner((attackFlowDeclaredDefenderUnit != null ? attackFlowDeclaredDefenderUnit : defender).transform),
                                AttackFlowStrikeKind.UnitVsUnit);
                        }

                        return;
                    }

                    CardController combatAttacker = attackFlowAttackerUnit != null
                        ? attackFlowAttackerUnit
                        : attacker;
                    CardController combatDefender = attackFlowDeclaredDefenderUnit != null
                        ? attackFlowDeclaredDefenderUnit
                        : defender;
                    if (!IsUnitAliveOnAnyDeployField(combatAttacker)
                        || !IsUnitAliveOnAnyDeployField(combatDefender))
                    {
                        Debug.Log("[UnitAttack] Attacker or defender gone after OnAction — cancel.");
                        CancelPendingUnitAttackFlow();
                        return;
                    }

                    ExecuteUnitVsUnitDeclaredCombat(
                        combatAttacker,
                        combatDefender,
                        attackFlowAttackerOwner,
                        ResolveCardOwner(combatDefender.transform));
                },
                attacker,
                attackFlowDeclaredDefenderUnit != null ? attackFlowDeclaredDefenderUnit : defender))
        {
            return;
        }

        ExecuteUnitVsUnitDeclaredCombat(attacker, defender, attackerOwner, defenderOwner);
    }

    /// <summary>
    /// ブロック確定後：通常攻撃と同順で OnAction（敵→プレイヤー）を挟んでからブロック戦を解決する。
    /// </summary>
    private void TryResolveBlockRedirectUnitCombatWithOnActionSteps(
        CardController attacker,
        CardController blocker,
        PlayerType attackerOwner,
        PlayerType blockerOwner,
        bool skipOnActionPause = false)
    {
        if (!IsCardControllerInstanceValid(attacker) || attacker.Data == null)
        {
            CancelPendingUnitAttackFlow();
            return;
        }

        if (blockExchangeCancelledForCurrentAttack || attackFlowBlockRedirectCombatVoided)
        {
            FinalizeBlockInterruptWithoutExchange();
            return;
        }

        if (attackFlowBlockOnActionCompleted)
        {
            skipOnActionPause = true;
        }

        if (ShouldAbortBlockRedirectCombatBeforeExchange(blocker, "Before block OnAction"))
        {
            LogArgamaShieldBlockCloseCombatDebug("TryResolveBlock_AbortBeforeOnAction", "ShouldAbort before OnAction", attacker, blocker);
            return;
        }

        attackFlowBlockRedirectEngaged = true;
        attackFlowBlockRedirectUnit = blocker;
        CardController declaredDefenderForContext = attackFlowDeclaredDefenderUnit != null
            && attackFlowDeclaredDefenderUnit != blocker
            ? attackFlowDeclaredDefenderUnit
            : attackFlowBlockRedirectFromShieldStrike ? null : blocker;
        RegisterAttackFlowContextForOnAction(
            attacker,
            attackerOwner,
            attackFlowBlockRedirectFromShieldStrike ? AttackFlowStrikeKind.Shield : AttackFlowStrikeKind.UnitVsUnit,
            declaredDefenderForContext,
            blocker);

        if (!skipOnActionPause)
        {
            LogArgamaShieldBlockCloseCombatDebug(
                "TryResolveBlock_StartOnAction",
                $"skipOnActionPause:false blockerOwner:{blockerOwner} attackerOwner:{attackerOwner}",
                attacker,
                blocker);

            System.Action resumeCombatAfterOnAction = () =>
            {
                if (TrySettleAttackFlowAfterOnActionPhases())
                {
                    return;
                }

                attackFlowBlockOnActionCompleted = true;

                CardController resumeAttacker = attackFlowAttackerUnit;
                CardController resumeBlocker = attackFlowBlockRedirectUnit;
                if (!IsUnitAliveOnAnyDeployField(resumeAttacker))
                {
                    LogArgamaShieldBlockCloseCombatDebug(
                        "TryResolveBlock_OnActionComplete",
                        "resumeAttacker invalid — rest blocker and finalize",
                        resumeAttacker,
                        resumeBlocker);
                    TrashUnitIfDeadOnField(resumeAttacker, attackFlowAttackerOwner);
                    FinalizeBlockInterruptWithoutExchange();
                    return;
                }

                LogArgamaShieldBlockCloseCombatDebug(
                    "TryResolveBlock_ResumeAfterOnAction",
                    $"resume exchange blockerAlive:{IsUnitAvailableForAttackExchange(resumeBlocker)}",
                    resumeAttacker,
                    resumeBlocker);

                TryResolveBlockRedirectUnitCombatWithOnActionSteps(
                    resumeAttacker,
                    resumeBlocker,
                    attackFlowAttackerOwner,
                    ResolveCardOwner(resumeBlocker != null ? resumeBlocker.transform : null),
                    skipOnActionPause: true);
            };

            if (TryRunAttackActionSteps(
                blockerOwner,
                attackerOwner,
                resumeCombatAfterOnAction,
                attacker,
                blocker))
            {
                return;
            }

            Debug.LogWarning(
                "[AttackFlow] Block OnAction could not start — proceeding to combat without action pause.");
            resumeCombatAfterOnAction.Invoke();
            return;
        }

        LogArgamaShieldBlockCloseCombatDebug(
            "TryResolveBlock_BeforeExchange",
            $"skipOnActionPause:true blockerAlive:{IsUnitAvailableForAttackExchange(blocker)}",
            attacker,
            blocker);

        if (ShouldAbortBlockRedirectCombatBeforeExchange(blocker, "Before block exchange"))
        {
            return;
        }

        ExecuteBlockRedirectUnitCombat(attacker, blocker, attackerOwner, blockerOwner);
    }

    /// <summary>
    /// ブロック確定後、交換ダメージの前に攻撃側ユニットと搭乗パイロットの
    /// 【ブロックされたとき】を解決する。
    /// </summary>
    private void TryResolveOnBlockedByEnemyUnitEffects(
        CardController attacker,
        CardController blocker,
        PlayerType attackerOwner)
    {
        if (attacker == null || blocker == null || attacker.Data == null || blocker.Data == null)
        {
            return;
        }

        EffectActivationContext ctx = new EffectActivationContext(
            attackerOwner,
            attacker,
            playerBattleZoneCards,
            enemyBattleZoneCards,
            CollectHandControllers(cardGameRule),
            CollectHandControllers(enemyCardGameRule),
            isOwnerTurn: attackerOwner == currentPlayerType,
            mountHostUnit: attacker,
            mountedPilot: attacker.MountedPilot,
            battlingEnemyUnit: blocker);

        ResolveOnBlockedByEnemyUnitFromCard(attacker, attackerOwner, ctx);
        CardController pilot = attacker.MountedPilot;
        if (pilot != null && pilot.Data != null)
        {
            ResolveOnBlockedByEnemyUnitFromCard(pilot, attackerOwner, ctx);
        }
    }

    private void ResolveOnBlockedByEnemyUnitFromCard(
        CardController source,
        PlayerType ownerType,
        EffectActivationContext ctx)
    {
        if (source == null || source.Data == null || source.Data.timedEffects == null)
        {
            return;
        }

        for (int i = 0; i < source.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = source.Data.timedEffects[i];
            if (timed == null || !timed.IsOnBlockedByEnemyUnitResolutionBlock())
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, ctx))
            {
                Debug.Log(
                    $"[OnBlocked] 条件未達: {source.Data.cardName}(id:{source.Data.id}) "
                    + $"blocker:{ctx?.BattlingEnemyUnit?.Data?.cardName}");
                continue;
            }

            IReadOnlyList<EffectData> effects = timed.GetResolvedEffects();
            for (int e = 0; e < effects.Count; e++)
            {
                if (effects[e] == null)
                {
                    continue;
                }

                ApplyEffect(source, ownerType, effects[e]);
            }
        }
    }

    /// <summary>
    /// ブロックリダイレクト後のユニット戦。通常攻撃ルール（REST 対象のみ等）を迂回し、
    /// 攻撃者とブロッカーの双方が必ずレスト＋相互ダメージ（最低 1）になる。
    /// OnAction は <see cref="TryResolveBlockRedirectUnitCombatWithOnActionSteps"/> で先に処理する。
    /// </summary>
    private void ExecuteBlockRedirectUnitCombat(
        CardController attacker,
        CardController blocker,
        PlayerType attackerOwner,
        PlayerType blockerOwner)
    {
        if (blockExchangeCancelledForCurrentAttack)
        {
            Debug.Log("[BlockCombat] Exchange skipped — blockExchangeCancelledForCurrentAttack.");
            LogArgamaShieldBlockCloseCombatDebug(
                "ExecuteBlockRedirect_EntrySkip",
                "exchange skipped at entry (cancel flag set)",
                attacker,
                blocker);
            TrashUnitIfDeadOnField(blocker, blockerOwner, attacker);
            TrashUnitIfDeadOnField(attacker, attackerOwner);
            FinalizeBlockInterruptWithoutExchange();
            return;
        }

        LogArgamaShieldBlockCloseCombatDebug(
            "ExecuteBlockRedirect_Entry",
            "exchange resolution starting",
            attacker,
            blocker);

        if (!IsCardControllerInstanceValid(attacker) || attacker.Data == null)
        {
            CancelPendingUnitAttackFlow();
            return;
        }

        if (ShouldAbortBlockRedirectCombatBeforeExchange(blocker, "At block combat resolution"))
        {
            return;
        }

        if (!IsUnitAvailableForAttackExchange(blocker))
        {
            TrashUnitIfDeadOnField(blocker, blockerOwner, attacker);
            MarkBlockExchangeCancelled("Blocker not alive at exchange resolution.", finalizeFlowNow: true);
            return;
        }

        if (!attacker.Data.IsUnitLike() || !blocker.Data.IsUnitLike())
        {
            CancelInterruptedBlockRedirectAttackFlow("Invalid unit type for block combat.");
            return;
        }

        if (currentPhase != BattlePhase.MainPhase)
        {
            Debug.LogWarning("[BlockCombat] skipped: not MainPhase.");
            CancelInterruptedBlockRedirectAttackFlow("Not MainPhase.");
            return;
        }

        if (!IsUnitAvailableForAttackExchange(attacker))
        {
            TrashUnitIfDeadOnField(attacker, attackerOwner);
            CancelPendingUnitAttackFlow();
            return;
        }

        attackFlowBlockRedirectEngaged = true;
        attackFlowBlockRedirectUnit = blocker;
        CardController declaredDefenderForContext = attackFlowDeclaredDefenderUnit != null
            && attackFlowDeclaredDefenderUnit != blocker
            ? attackFlowDeclaredDefenderUnit
            : blocker;
        RegisterAttackFlowContextForOnAction(
            attacker,
            attackerOwner,
            AttackFlowStrikeKind.UnitVsUnit,
            declaredDefenderForContext,
            attackFlowBlockRedirectUnit);

        // 交換前に「ブロックされたとき」を解決する（GD04-088 トクワン）。
        TryResolveOnBlockedByEnemyUnitEffects(attacker, blocker, attackerOwner);

        ResolveUnitVsUnitCombatStrikePowers(
            attacker,
            attackerOwner,
            blocker,
            out int attackerPowerForCombat,
            out int blockerPowerForCombat,
            applyOnAttackPairEffects: !attackFlowBlockRedirectFromShieldStrike);

        // ストライク確定後も UntilEndOfBattle 修飾は交換完了まで残す（Galluss-K 等の OnAction AP バフ表示用）。
        // 解除は CoFinishBlockRedirectCombatAfterTrashUi / 中断系 Clear で行う。

        int blockerHpBeforeExchange = blocker.CurrentHp;
        int attackerHpBeforeExchange = attacker.CurrentHp;

        Debug.Log(
            $"[BlockCombat] {attacker.Data.cardName}(strikeAP:{attackerPowerForCombat}) vs {blocker.Data.cardName}(strikeAP:{blockerPowerForCombat}) "
            + $"owners attacker:{attackerOwner} blocker:{blockerOwner} note:OnActionデバフ後のCurrentPowerを使用(最低1強制なし)"
            + (attackFlowBlockRedirectFromShieldStrike ? " shieldOriginBlock:true" : string.Empty));

        if (ShouldAbortBlockRedirectCombatBeforeExchange(blocker, "Immediately before block exchange"))
        {
            ClearEndOfBattleCombatModifiers("block redirect aborted before exchange");
            return;
        }

        if (blockExchangeCancelledForCurrentAttack)
        {
            TrashUnitIfDeadOnField(blocker, blockerOwner, attacker);
            TrashUnitIfDeadOnField(attacker, attackerOwner);
            ClearEndOfBattleCombatModifiers("block redirect cancelled before exchange");
            FinalizeBlockInterruptWithoutExchange();
            return;
        }

        // 交換開始時点でブロッカーが生存している場合は相互ダメージ（同時解決）。
        LogArgamaShieldBlockCloseCombatDebug(
            "ExecuteBlockRedirect_ApplyExchangeDamage",
            $"BEFORE exchange attackerHP:{attackerHpBeforeExchange} blockerHP:{blockerHpBeforeExchange} "
            + $"attackerAP:{attackerPowerForCombat} blockerAP:{blockerPowerForCombat}",
            attacker,
            blocker);

        ApplyUnitVsUnitCombatDamageExchange(
            attacker,
            blocker,
            attackerOwner,
            blockerOwner,
            attackerPowerForCombat,
            blockerPowerForCombat);

        LogArgamaShieldBlockCloseCombatDebug(
            "ExecuteBlockRedirect_AfterExchangeDamage",
            $"AFTER exchange attackerHP:{attacker.CurrentHp} blockerHP:{blocker.CurrentHp}",
            attacker,
            blocker);

        int blockerHpAfterExchange = blocker.CurrentHp;
        int attackerHpAfterExchange = attacker.CurrentHp;

        TryResolveOnDealtBattleDamageEffects(
            attacker,
            attackerOwner,
            blocker,
            attackerPowerForCombat,
            blockerHpBeforeExchange,
            blockerHpAfterExchange,
            blockerPowerForCombat,
            attackerHpBeforeExchange,
            attackerHpAfterExchange);

        NotifyAllyDealtBattleDamageToEnemyUnitWatchThen(
            attacker,
            attackerOwner,
            blocker,
            blockerOwner,
            attackerHpBeforeExchange,
            blockerHpBeforeExchange,
            () =>
            {
                int blockerHpAfterBounce = blocker != null ? blocker.CurrentHp : 0;
                int attackerHpAfterBounce = attacker != null ? attacker.CurrentHp : 0;

                NotifyLocalUnitAttackResolved(
                    attacker,
                    blocker,
                    attackerHpAfterBounce,
                    blockerHpAfterBounce,
                    blockCombat: true);

                if (blocker != null && IsCardOnBattleZone(blocker))
                {
                    RestBlockerThenNotifyActivated(blocker, syncOnlineRest: true);
                }

                if (blocker != null
                    && blocker.CurrentHp <= 0
                    && IsCardOnBattleZone(blocker)
                    && !ShouldSuppressBattleTrashDueToIncomingRedirect(blocker))
                {
                    SendCardToTrash(blocker, blockerOwner, attacker, destroyedByBattleDamage: true);
                }

                if (attacker != null
                    && attacker.CurrentHp <= 0
                    && IsCardOnBattleZone(attacker)
                    && !ShouldSuppressBattleTrashDueToIncomingRedirect(attacker))
                {
                    SendCardToTrash(attacker, attackerOwner);
                }

                StartCoroutine(CoFinishBlockRedirectCombatAfterTrashUi(
                    attacker,
                    blocker,
                    attackerOwner,
                    attackerPowerForCombat,
                    blockerPowerForCombat,
                    attackerHpBeforeExchange,
                    blockerHpBeforeExchange,
                    attackerHpAfterBounce,
                    blockerHpAfterBounce));
            });
    }

    private IEnumerator CoFinishBlockRedirectCombatAfterTrashUi(
        CardController attacker,
        CardController blocker,
        PlayerType attackerOwner,
        int attackerPowerForCombat,
        int blockerPowerForCombat,
        int attackerHpBeforeExchange,
        int blockerHpBeforeExchange,
        int attackerHpAfterExchange,
        int blockerHpAfterExchange)
    {
        yield return WaitUntilBlockingChoiceOrTrashUiCleared();

        pendingUnitAttackAttacker = null;
        pendingOnAttackEffectResolvedAttacker = null;
        ClearEndOfBattleCombatModifiers("block redirect unit combat finish");
        DumpTurnResourceUsageLogs(attackerOwner, "block redirect unit combat");
        SyncAllResourceViewsFromRule();

        LogUnitAttackBlockedExchangeCalc(
            attacker,
            blocker,
            attackerOwner,
            attackerPowerForCombat,
            blockerPowerForCombat,
            attackerHpBeforeExchange,
            blockerHpBeforeExchange,
            attackerHpAfterExchange,
            blockerHpAfterExchange);
        LogAttackPostBattleFieldCompact(attacker, attackerOwner);
        FinishDeferredShieldAttackBlockFlow();
        FinishUnitAttackSessionAndClearFlowContext();
    }

    /// <summary>ユニット対ユニット攻防の処理が終わった直後の味方・敵フィールド 1 行ずつ（<c>[AttackPostBattle]</c>）。</summary>
    private void LogAttackPostBattleFieldCompact(CardController attacker, PlayerType attackerOwner)
    {
        CardController highlight = attacker != null && attacker.gameObject != null ? attacker : null;
        System.Text.StringBuilder sb = new System.Text.StringBuilder(640);
        sb.Append("[AttackPostBattle] phase:AfterUnitVsUnitExchange attackerOwner:").Append(attackerOwner).AppendLine();
        sb.AppendLine("  === Field_AP_HP_afterUnitVsUnitBattle (攻撃中=[ユニットナウ] / ブロック中=[ブロックナウ] は場に残っている場合のみ付与) ===");
        CardController blockHighlight = attackFlowBlockRedirectUnit != null && attackFlowBlockRedirectUnit.gameObject != null
            ? attackFlowBlockRedirectUnit
            : null;
        AppendCompactSideUnitsApHpLine(sb, "味方", playerBattleZoneCards, highlight, blockHighlight);
        AppendCompactSideUnitsApHpLine(sb, "敵", enemyBattleZoneCards, highlight, blockHighlight);

        Debug.Log(sb.ToString());
    }

    /// <summary>
    /// ブロック（防御側ユニットへのリダイレクト）でユニット同士の交換が行われたとき、OnAction とは別に交換計算式を 1 本ログする。
    /// </summary>
    private void LogUnitAttackBlockedExchangeCalc(
        CardController attacker,
        CardController blockUnit,
        PlayerType attackerOwner,
        int attackerApCombat,
        int blockApCombat,
        int attackerHpBeforeExchange,
        int blockHpBeforeExchange,
        int attackerHpAfterExchange,
        int blockHpAfterExchange)
    {
        if (attacker == null || attacker.Data == null || blockUnit == null || blockUnit.Data == null)
        {
            return;
        }

        int rawBlockHpMinusAttackAp = blockHpBeforeExchange - attackerApCombat;
        int rawAttackHpMinusBlockAp = attackerHpBeforeExchange - blockApCombat;
        System.Text.StringBuilder sb = new System.Text.StringBuilder(768);
        sb.AppendLine(
            "[UnitAttackBlockedExchangeCalc] note:ブロック(リダイレクト)時のユニット同士交換。AP は OnAttack 効果適用後の戦闘値。HP は ApplyDamage 直前/直後（トラッシュ前）。OnAction コマンドログとは別。");
        sb.Append("  attackerOwner:").Append(attackerOwner).Append(" attackNow:").Append(attacker.Data.cardName).Append("(id:").Append(attacker.Data.id)
            .Append(") blockNow:").Append(blockUnit.Data.cardName).Append("(id:").Append(blockUnit.Data.id).AppendLine(")");
        sb.Append("  戦闘確定AP  attackNow:").Append(attackerApCombat).Append("  blockNow:").Append(blockApCombat).AppendLine();
        sb.Append("  交換前HP  attackNow:").Append(attackerHpBeforeExchange).Append("  blockNow:").Append(blockHpBeforeExchange).AppendLine();
        sb.Append("  ブロックナウHP-アタックナウAP: ").Append(blockHpBeforeExchange).Append('-').Append(attackerApCombat).Append('=').Append(rawBlockHpMinusAttackAp)
            .Append(" -> 交換後HP:").Append(blockHpAfterExchange).AppendLine();
        sb.Append("  アタックナウHP-ブロックナウAP: ").Append(attackerHpBeforeExchange).Append('-').Append(blockApCombat).Append('=').Append(rawAttackHpMinusBlockAp)
            .Append(" -> 交換後HP:").Append(attackerHpAfterExchange).AppendLine();
        Debug.Log(sb.ToString());
    }

    /// <summary>ユニット戦の与ダメージ AP。OnAction 等の powerModifiers を CurrentPower 経由で反映（0 なら与ダメージなし）。</summary>
    private static int GetUnitStrikeDamagePower(CardController unit)
    {
        if (unit == null)
        {
            return 0;
        }

        return Mathf.Max(0, unit.CurrentPower);
    }

    /// <summary>「このバトル中」の時限修飾・付与を解除する。</summary>
    private void ClearEndOfBattleCombatModifiers(string reason)
    {
        ClearTimedStatModifiersForAllInPlayCards(EffectDuration.UntilEndOfBattle);
        ClearAttackActiveEnemyGrants(EffectDuration.UntilEndOfBattle);
        ClearBreachUntilEndOfBattleGrantsForAllInPlayUnits();
        ClearFirstStrikeUntilEndOfBattleGrantsForAllInPlayUnits();
        ClearTheBlueGiantBattleDamageImmunityForAllInPlayUnits();
        ClearBattleDamageImmunityUntilEndOfBattleGrantsForAllInPlayUnits();
        ClearSuppressUntilEndOfBattleGrantsForAllInPlayUnits();
        ClearShieldAreaImmunityFromEnemyUnitLevelOrLess();
        ClearObservedUnitWatchesAtEndOfBattle();
        ClearIncomingBattleDamageRedirectUntilEndOfBattleForAllInPlayUnits();
        // ゾーンリスト漏れ対策: 配備パネル直下も走査
        ClearTimedStatModifiersOnDeployPanels(EffectDuration.UntilEndOfBattle);
        if (!string.IsNullOrEmpty(reason))
        {
            Debug.Log($"[UntilEndOfBattle] Cleared combat modifiers ({reason})");
        }
    }

    /// <summary>
    /// エンド時アクションなど戦闘外で付与された「この戦闘中」は、戦闘終了イベントが来ない。
    /// 次ターン開始と同時に解除する（戦闘中に付与された分は既に戦闘終了で落ちている）。
    /// Familial Love 等の AP バフが相手ターン以降も残らないようにする。
    /// </summary>
    private void ExpireUntilEndOfBattleModifiersAtTurnStart()
    {
        ClearEndOfBattleCombatModifiers("turn start (end-action この戦闘中)");
    }

    private void ClearTimedStatModifiersOnDeployPanels(EffectDuration duration)
    {
        ClearTimedStatModifiersOnTransform(cardGameRule != null ? cardGameRule.PlayerDeployPanel : null, duration);
        ClearTimedStatModifiersOnTransform(enemyCardGameRule != null ? enemyCardGameRule.PlayerDeployPanel : null, duration);
    }

    private static void ClearTimedStatModifiersOnTransform(Transform root, EffectDuration duration)
    {
        if (root == null)
        {
            return;
        }

        for (int i = 0; i < root.childCount; i++)
        {
            CardController c = root.GetChild(i).GetComponent<CardController>();
            if (c != null)
            {
                c.ClearTimedStatModifiersByDuration(duration);
            }
        }
    }

    /// <summary>
    /// OnAttack の Self Buff/Debuff（AP）を盤面修飾せず加算値として返す。
    /// Zee Zulu 等「このバトル中」自己 AP 増、および Permanent のストライク専任バフを含む。
    /// </summary>
    private int ComputeOnAttackSelfApBonus(CardController attacker, PlayerType ownerType)
    {
        if (attacker == null || attacker.Data == null)
        {
            return 0;
        }

        int bonus = ComputeOnAttackSelfApBonusFromSource(attacker, ownerType, attacker.Data);
        if (attacker.MountedPilot != null && attacker.MountedPilot.Data != null)
        {
            bonus += ComputeOnAttackSelfApBonusFromSource(attacker, ownerType, attacker.MountedPilot.Data);
        }

        return bonus;
    }

    private int ComputeOnAttackSelfApBonusFromSource(
        CardController attacker,
        PlayerType ownerType,
        CardData data)
    {
        if (attacker == null || data?.timedEffects == null)
        {
            return 0;
        }

        CardController effectSource = data == attacker.Data ? attacker : attacker.MountedPilot;
        if (effectSource == null)
        {
            return 0;
        }

        EffectActivationContext activationContext = BuildOnAttackActivationContext(ownerType, attacker);
        int bonus = 0;
        for (int i = 0; i < data.timedEffects.Count; i++)
        {
            TimedEffectData timed = data.timedEffects[i];
            if (timed == null || timed.timing != EffectTiming.OnAttack || !timed.HasResolvedEffects())
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, activationContext))
            {
                continue;
            }

            IReadOnlyList<EffectData> resolvedOnAttack = timed.GetResolvedEffects();
            for (int j = 0; j < resolvedOnAttack.Count; j++)
            {
                EffectData effect = resolvedOnAttack[j];
                if (effect == null
                    || (effect.type != EffectType.Buff && effect.type != EffectType.Debuff)
                    || effect.target != TargetType.Self)
                {
                    continue;
                }

                // UntilEndOfTurn Self はプレコンバットで盤面付与済み（二重加算しない）
                if (effect.duration == EffectDuration.UntilEndOfTurn)
                {
                    continue;
                }

                if (effect.statTarget != EffectStatTarget.AP && effect.statTarget != EffectStatTarget.Both)
                {
                    continue;
                }

                if (effect.HasEffectActivationConditions()
                    && !EffectActivationEvaluator.AreAllConditionsMet(
                        effect.effectActivationConditions,
                        activationContext))
                {
                    continue;
                }

                int magnitude = ResolveEffectMagnitude(effect, ownerType, effectSource);
                if (magnitude <= 0)
                {
                    continue;
                }

                int signed = effect.type == EffectType.Buff ? magnitude : -magnitude;
                bonus += signed;
                Debug.Log(
                    $"[OnAttack] Strike-only Self AP {effect.type} {signed} (duration:{effect.duration}) "
                    + $"source:{effectSource.Data?.cardName} attackingPlayer:{activationContext.SourceAttackingEnemyPlayer}");
            }
        }

        return bonus;
    }

    /// <summary>
    /// OnAttack 効果を適用したうえで攻防の strike AP を確定する。
    /// OnAction コマンドの AP デバフは既に CurrentPower に載っている前提（戦闘直前に OnAction 済み）。
    /// Self AP バフ（ザクⅡ等）は盤面に残さず strike 加算のみ。
    /// </summary>
    private void ResolveUnitVsUnitCombatStrikePowers(
        CardController attacker,
        PlayerType attackerOwner,
        CardController defender,
        out int attackerStrikePower,
        out int defenderStrikePower,
        bool applyOnAttackPairEffects = true)
    {
        // 攻撃レスト後の【リンク中】REST 連動 AP（キュリオス等）を打撃確定前に載せる
        RefreshRestDependentFieldSelfStatPassives();

        int defenderPowerBeforeOnAttackResolve = defender != null ? defender.CurrentPower : 0;
        int attackerPowerBeforeOnAttackResolve = attacker != null ? attacker.CurrentPower : 0;

        if (applyOnAttackPairEffects)
        {
            ApplyOnAttackPreCombatEffectsImmediately(attacker, attackerOwner);
            ApplyOnAttackEffectsForCombatPair(attacker, attackerOwner, defender);
        }

        int selfApBonus = applyOnAttackPairEffects
            ? ComputeOnAttackSelfApBonus(attacker, attackerOwner)
            : 0;
        attackerStrikePower = Mathf.Max(0, GetUnitStrikeDamagePower(attacker) + selfApBonus);
        defenderStrikePower = GetUnitStrikeDamagePower(defender);

        Debug.Log(
            $"[CombatPower] attackerStrike:{attackerStrikePower} "
            + $"(base:{attackerPowerBeforeOnAttackResolve} selfBonus:{selfApBonus}) "
            + $"defenderStrike:{defenderStrikePower} (pre:{defenderPowerBeforeOnAttackResolve})");
    }

    private void ApplyOnAttackEffectsForCombatPair(CardController attacker, PlayerType attackerOwner, CardController defender)
    {
        if (attacker == null || attacker.Data == null || defender == null || defender.Data == null)
        {
            return;
        }

        ApplyOnAttackEffectsFromSourceToDefender(attacker, attackerOwner, attacker.Data, defender);
        if (attacker.MountedPilot != null && attacker.MountedPilot.Data != null)
        {
            ApplyOnAttackEffectsFromSourceToDefender(attacker, attackerOwner, attacker.MountedPilot.Data, defender);
        }
    }

    private void ApplyOnAttackEffectsFromSourceToDefender(
        CardController attacker,
        PlayerType ownerType,
        CardData data,
        CardController defender)
    {
        if (attacker == null || attacker.Data == null || data == null || data.timedEffects == null || defender == null)
        {
            return;
        }

        CardController effectSource = data == attacker.Data ? attacker : attacker.MountedPilot;
        if (effectSource == null)
        {
            return;
        }

        EffectActivationContext activationContext = BuildOnAttackActivationContext(ownerType, attacker);
        for (int i = 0; i < data.timedEffects.Count; i++)
        {
            TimedEffectData timed = data.timedEffects[i];
            if (timed == null || timed.timing != EffectTiming.OnAttack || !timed.HasResolvedEffects())
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, activationContext))
            {
                continue;
            }

            IReadOnlyList<EffectData> resolvedOnAttack = timed.GetResolvedEffects();
            for (int j = 0; j < resolvedOnAttack.Count; j++)
            {
                EffectData effect = resolvedOnAttack[j];
                if (effect == null)
                {
                    continue;
                }

                // Draw 等は攻撃前チェーン（TryBeginOnAttackPreCombatEffectChain）で解決済み。
                if (IsOnAttackNonCombatEffect(effect))
                {
                    continue;
                }

                // 敵ユニット対象／Destroy 等の手動選択は TryOpenOnAttackEnemySelectionPanel で攻撃前に解決済み。
                if (effect.target.IsOpponentUnitTarget()
                    || effect.type.UsesTargetCountValue()
                    || effect.type.RequiresManualUnitSelection()
                    || effect.opponentChoosesTarget)
                {
                    continue;
                }

                // Self AP Buff/Debuff は ComputeOnAttackSelfApBonus（ストライク加算）専任。盤面修飾しない。
                if ((effect.type == EffectType.Buff || effect.type == EffectType.Debuff)
                    && effect.target == TargetType.Self)
                {
                    continue;
                }

                // それ以外の味方対象時限バフ等も戦闘ペア経路では扱わない
                if ((effect.type == EffectType.Buff || effect.type == EffectType.Debuff)
                    && !effect.target.IsOpponentUnitTarget())
                {
                    continue;
                }

                if (effect.HasEffectActivationConditions()
                    && !EffectActivationEvaluator.AreAllConditionsMet(
                        effect.effectActivationConditions,
                        activationContext))
                {
                    continue;
                }

                ApplyEffect(effectSource, ownerType, effect);
            }
        }
    }

    private void TriggerMountedPilotOnAttackEffects(CardController attacker, PlayerType attackerOwner)
    {
        if (attacker == null || attacker.Data == null || !attacker.Data.IsUnitLike())
        {
            return;
        }

        CardController pilot = attacker.MountedPilot;
        if (pilot == null || pilot.Data == null)
        {
            return;
        }

        TriggerCardEffects(pilot, attackerOwner, EffectTiming.OnAttack);
    }

    /// <summary>選択ユニットへ攻撃をリダイレクトすべきか（<see cref="CardData.isBlocker"/> または旧 BlockRedirect）。</summary>
    private bool ShouldRedirectAttackToBlocker(CardController reactionUnit, PlayerType defenderOwner)
    {
        if (reactionUnit == null || reactionUnit.Data == null)
        {
            return false;
        }

        EffectActivationContext ctx = BuildActivationContext(defenderOwner, reactionUnit);
        bool shouldRedirect = reactionUnit.IsBlockerEligible(ctx);
        if (shouldRedirect)
        {
            return true;
        }

        if (reactionUnit.Data.timedEffects == null)
        {
            return false;
        }

        for (int i = 0; i < reactionUnit.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = reactionUnit.Data.timedEffects[i];
            if (timed == null || timed.timing != EffectTiming.OnEnemyAttack || !timed.HasResolvedEffects())
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, ctx))
            {
                continue;
            }

            IReadOnlyList<EffectData> resolvedOnEnemyAttack = timed.GetResolvedEffects();
            for (int j = 0; j < resolvedOnEnemyAttack.Count; j++)
            {
                EffectData effect = resolvedOnEnemyAttack[j];
                if (effect != null && effect.type == EffectType.BlockRedirect)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>OnEnemyAttack の BlockRedirect 以外の効果のみ適用（リダイレクト可否は別判定）。</summary>
    private void ApplyDefenderOnAttackReactionEffects(
        CardController reactionUnit,
        CardController attacker,
        PlayerType defenderOwner,
        bool includeDrawEffects = false)
    {
        if (reactionUnit == null || reactionUnit.Data == null || reactionUnit.Data.timedEffects == null)
        {
            return;
        }

        EffectActivationContext ctx = BuildActivationContext(defenderOwner, reactionUnit);
        for (int i = 0; i < reactionUnit.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = reactionUnit.Data.timedEffects[i];
            if (timed == null || timed.timing != EffectTiming.OnEnemyAttack || !timed.HasResolvedEffects())
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, ctx))
            {
                continue;
            }

            if (timed.oncePerTurn && HasUsedPaidActivationThisTurn(defenderOwner, reactionUnit, i))
            {
                continue;
            }

            IReadOnlyList<EffectData> resolvedOnEnemyAttack = timed.GetResolvedEffects();
            bool appliedAny = false;
            for (int j = 0; j < resolvedOnEnemyAttack.Count; j++)
            {
                EffectData effect = resolvedOnEnemyAttack[j];
                if (effect == null || effect.type == EffectType.BlockRedirect)
                {
                    continue;
                }

                if (ShouldSkipOnlineNonOwnerOnEnemyAttackOwnerZoneEffect(effect, defenderOwner))
                {
                    continue;
                }

                if (!includeDrawEffects && IsOnEnemyAttackOwnerDrawEffect(effect))
                {
                    continue;
                }

                if (includeDrawEffects && !IsOnEnemyAttackOwnerDrawEffect(effect))
                {
                    continue;
                }

                    bool enemyUnitTarget = effect.target.IsOpponentUnitTarget();
                    if (enemyUnitTarget && attacker != null)
                    {
                        if (effect.target.IsSingleOpponentUnitPickTarget())
                        {
                            if (effect.target != TargetType.RestEnemyUnit || attacker.IsRestState)
                            {
                                ApplyEffectToSpecificTargets(
                                    reactionUnit,
                                    defenderOwner,
                                    effect,
                                    new List<CardController> { attacker });
                                appliedAny = true;
                            }
                        }
                        else
                        {
                            ApplyEffect(reactionUnit, defenderOwner, effect);
                            appliedAny = true;
                        }
                    }
                else
                {
                    ApplyEffect(reactionUnit, defenderOwner, effect);
                    appliedAny = true;
                }
            }

            if (appliedAny && timed.oncePerTurn)
            {
                MarkPaidActivationUsedThisTurn(defenderOwner, reactionUnit, i);
            }
        }
    }

    private bool ShouldSkipOnlineNonOwnerOnEnemyAttackOwnerZoneEffect(EffectData effect, PlayerType defenderOwner)
    {
        if (!IsOnlineBattle() || _applyingRemoteBattleAction)
        {
            return false;
        }

        if (defenderOwner != PlayerType.Enemy)
        {
            return false;
        }

        return IsOnEnemyAttackOwnerDrawEffect(effect);
    }

    /// <summary>被攻撃時にオーナーの山札／手札を動かす効果（アクションステップへ遅延する）。</summary>
    private static bool IsOnEnemyAttackOwnerDrawEffect(EffectData effect)
    {
        return effect != null
            && (effect.type == EffectType.Draw
                || effect.type == EffectType.Look
                || effect.type == EffectType.AddSelfToHand
                || effect.type == EffectType.AddFromTrashToHand
                || effect.type == EffectType.MillTopToTrash
                || effect.type == EffectType.ExileFromDeck);
    }

    /// <summary>
    /// 攻撃アクションステップ開始時：被攻撃ユニットのターン1回ドローを所有者側で解決する。
    /// </summary>
    private void TryResolveWhenAttackedDrawsAtActionStep(
        PlayerType actingSide,
        bool treatAsAttackContext = false)
    {
        bool attackContext = treatAsAttackContext
            || (_actionStepSession != null && _actionStepSession.IsAttackContext);
        if (!attackContext)
        {
            return;
        }

        CardController attacker = attackFlowAttackerUnit != null
            ? attackFlowAttackerUnit
            : (_actionStepSession != null ? _actionStepSession.AttackingUnit : null);
        if (attacker == null)
        {
            return;
        }
        CardController declared = attackFlowDeclaredDefenderUnit != null
            ? attackFlowDeclaredDefenderUnit
            : (_actionStepSession != null ? _actionStepSession.DefendingUnit : null);
        CardController blocker = attackFlowBlockRedirectUnit;

        TryApplyWhenAttackedDrawForActionStep(declared, attacker, actingSide);
        if (blocker != null && !IsSameBattleUnit(blocker, declared))
        {
            TryApplyWhenAttackedDrawForActionStep(blocker, attacker, actingSide);
        }
    }

    private void TryApplyWhenAttackedDrawForActionStep(
        CardController unit,
        CardController attacker,
        PlayerType actingSide)
    {
        if (unit == null || unit.Data == null || unit.CurrentHp <= 0)
        {
            return;
        }

        PlayerType owner = ResolveCardOwner(unit.transform);
        if (owner != actingSide)
        {
            return;
        }

        ApplyDefenderOnAttackReactionEffects(unit, attacker, owner, includeDrawEffects: true);
    }

    private const int KouUrakiCardId = 1000826;

    private static bool IsKouUrakiCard(CardController card)
    {
        return card != null && card.Data != null && card.Data.id == KouUrakiCardId;
    }

    private bool ExecuteDefenderOnAttackReaction(
        CardController reactionUnit,
        CardController attacker,
        PlayerType defenderOwner)
    {
        if (reactionUnit == null || reactionUnit.Data == null)
        {
            return false;
        }

        bool shouldRedirect = ShouldRedirectAttackToBlocker(reactionUnit, defenderOwner);
        ApplyDefenderOnAttackReactionEffects(reactionUnit, attacker, defenderOwner);
        return shouldRedirect;
    }

    private void CommitBlockRedirectSelection(
        CardController attacker,
        CardController blocker,
        ref CardController defender,
        ref PlayerType defenderOwner)
    {
        if (blocker == null || blocker.Data == null)
        {
            return;
        }

        PlayerType blockerOwner = ResolveCardOwner(blocker.transform);
        if (!IsBlockRedirectReactionReady(blocker, blockerOwner))
        {
            Debug.LogWarning(
                $"[BlockRedirect] ブロック不可のユニットが選択されました: {blocker.Data.cardName} "
                + $"{(blocker.IsRestState ? "REST" : "ACTIVE")}");
            return;
        }

        ApplyDefenderOnAttackReactionEffects(blocker, attacker, blockerOwner);
        attackFlowBlockRedirectUnit = blocker;
        attackFlowBlockRedirectEngaged = true;
        defender = blocker;
        defenderOwner = blockerOwner;
        Debug.Log(
            $"[BlockRedirect] ブロッカー確定: {blocker.Data.cardName}(id:{blocker.Data.id}) owner:{blockerOwner}");
    }

    private bool IsBlockRedirectReactionReady(CardController unit, PlayerType defenderOwner)
    {
        if (unit == null || unit.Data == null || unit.IsRestState)
        {
            return false;
        }

        if (IsDamagedBlockerLockedByCurrentAttacker(unit))
        {
            return false;
        }

        EffectActivationContext ctx = BuildActivationContext(defenderOwner, unit);
        return unit.IsBlockerEligible(ctx)
            || unit.HasCopiedBlockerUntilEndOfTurn
            || unit.HasBlockerAbility
            || AllyRestedUnitGrantsBlockerTo(unit, defenderOwner);
    }

    /// <summary>
    /// 防御側の生存ユニット。ゾーン一覧に無い相手盤面の実体も含める。
    /// </summary>
    private List<CardController> CollectDefenderFieldUnits(PlayerType attackerOwner)
    {
        AbsorbDeployedFieldUnitsIntoBattleZoneLists();
        PlayerType defenderOwner = attackerOwner == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
        List<CardController> units = GetAliveEnemyUnits(attackerOwner);
        CardGameRule rule = defenderOwner == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        if (rule?.PlayerDeployPanel == null)
        {
            return units;
        }

        CardController[] nested = rule.PlayerDeployPanel.GetComponentsInChildren<CardController>(true);
        if (nested == null)
        {
            return units;
        }

        for (int i = 0; i < nested.Length; i++)
        {
            CardController unit = nested[i];
            if (unit == null
                || unit.Data == null
                || !unit.Data.IsUnitLike()
                || unit.CurrentHp <= 0
                || IsNestedUnderAnotherFieldUnit(unit)
                || units.Contains(unit))
            {
                continue;
            }

            units.Add(unit);
        }

        return units;
    }

    private List<CardController> CollectSelectableBlockRedirectUnits(PlayerType attackerOwner)
    {
        PlayerType defenderOwner = attackerOwner == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
        List<CardController> defenderUnits = CollectDefenderFieldUnits(attackerOwner);
        List<CardController> result = new List<CardController>();
        for (int i = 0; i < defenderUnits.Count; i++)
        {
            CardController unit = defenderUnits[i];
            if (IsBlockRedirectReactionReady(unit, defenderOwner))
            {
                result.Add(unit);
            }
        }

        return result;
    }

    /// <summary>防御側バトルゾーンの BlockRedirect 持ちユニット（REST 含む。表示用）。</summary>
    private List<CardController> CollectBlockRedirectCapableUnits(PlayerType attackerOwner)
    {
        PlayerType defenderOwner = attackerOwner == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
        List<CardController> defenderUnits = CollectDefenderFieldUnits(attackerOwner);
        List<CardController> result = new List<CardController>();
        for (int i = 0; i < defenderUnits.Count; i++)
        {
            CardController unit = defenderUnits[i];
            if (unit == null || unit.Data == null)
            {
                continue;
            }

            if (unit.HasBlockerAbility
                || unit.HasCopiedBlockerUntilEndOfTurn
                || AllyRestedUnitGrantsBlockerTo(unit, defenderOwner))
            {
                result.Add(unit);
            }
        }

        return result;
    }

    /// <summary>
    /// 防御側が AI、またはプレイヤーで選択可能ブロッカーが1体だけのとき自動で BlockRedirect を適用する。
    /// </summary>
    private bool TryAutoApplyBlockRedirectFromAttack(
        PlayerType attackerOwner,
        CardController attacker,
        out CardController blockUnit,
        out PlayerType blockOwner)
    {
        blockUnit = null;
        blockOwner = attackerOwner == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
        if (attacker == null)
        {
            return false;
        }

        List<CardController> selectable = CollectSelectableBlockRedirectUnits(attackerOwner);
        if (selectable.Count == 0)
        {
            return false;
        }

        CardController pick;
        if (blockOwner == PlayerType.Enemy)
        {
            pick = PickEnemyAiBlockRedirectUnit(attacker, selectable);
        }
        else
        {
            // プレイヤー防御は手動選択（攻撃元表示パネル）。AI のみ自動。
            return false;
        }

        if (pick == null)
        {
            return false;
        }

        if (!IsBlockRedirectReactionReady(pick, blockOwner))
        {
            return false;
        }

        ApplyDefenderOnAttackReactionEffects(pick, attacker, blockOwner);
        blockUnit = pick;
        Debug.Log(
            $"[BlockRedirect] auto applied blocker:{pick.Data.cardName}(id:{pick.Data.id}) owner:{blockOwner} "
            + $"attacker:{attacker.Data?.cardName}");
        return true;
    }

    private static CardController PickEnemyAiBlockRedirectUnit(CardController attacker, List<CardController> selectable)
    {
        if (selectable == null || selectable.Count == 0)
        {
            return null;
        }

        CardController best = selectable[0];
        for (int i = 1; i < selectable.Count; i++)
        {
            CardController c = selectable[i];
            if (c == null)
            {
                continue;
            }

            if (c.CurrentHp < best.CurrentHp)
            {
                best = c;
            }
        }

        return best;
    }

    private void AppendAttackerPreviewToDefensePanel(GameObject root, CardController attacker)
    {
        if (root == null || attacker == null || attacker.Data == null || CardImagePrefab == null)
        {
            return;
        }

        TextMeshProUGUI attackerLabel = root.CreateChildTextCustom("AttackerLabel", UIAnchor.TopCenter, 240, 28);
        attackerLabel.SetLocalizedText("攻撃元", "Attacker");
        attackerLabel.fontSize = 18;
        attackerLabel.color = Color.white;
        attackerLabel.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -58f);

        GameObject attackerCard = Instantiate(CardImagePrefab, root.transform);
        RectTransform attackerRt = attackerCard.GetComponent<RectTransform>();
        if (attackerRt != null)
        {
            attackerRt.anchorMin = new Vector2(0.5f, 1f);
            attackerRt.anchorMax = new Vector2(0.5f, 1f);
            attackerRt.pivot = new Vector2(0.5f, 1f);
            attackerRt.sizeDelta = new Vector2(120f, 168f);
            attackerRt.anchoredPosition = new Vector2(0f, -88f);
        }

        CardController preview = attackerCard.GetComponent<CardController>();
        if (preview != null)
        {
            preview.SetUp(attacker.Data, _ => { });
        }

        TextMeshProUGUI attackerStat = attackerCard.CreateChildTextCustom(
            "AttackerStat",
            UIAnchor.BottomCenter,
            110,
            26);
        attackerStat.text = $"AP:{attacker.CurrentPower} HP:{attacker.CurrentHp} {(attacker.IsRestState ? "REST" : "ACTIVE")}";
        attackerStat.fontSize = 13;
        attackerStat.color = Color.white;
        attackerStat.alignment = TextAlignmentOptions.Center;

        Button attackerBtn = attackerCard.GetComponent<Button>();
        if (attackerBtn != null)
        {
            attackerBtn.interactable = false;
        }
    }

    private void AppendDefensePanelUnitCard(
        RectTransform content,
        CardController unit,
        bool canSelect,
        string statusSuffix,
        System.Action onPicked)
    {
        if (content == null || unit == null || unit.Data == null || CardImagePrefab == null)
        {
            return;
        }

        GameObject cardItem = Instantiate(CardImagePrefab, content);
        CardController itemCc = cardItem.GetComponent<CardController>();
        if (itemCc != null)
        {
            itemCc.SetUp(unit.Data, _ => { });
            itemCc.ApplyFieldUnitPickPreview(unit);
        }

        GameObject statBg = new GameObject("StatBg", typeof(RectTransform), typeof(Image));
        statBg.transform.SetParent(cardItem.transform, false);
        RectTransform statBgRt = statBg.GetComponent<RectTransform>();
        statBgRt.anchorMin = new Vector2(0f, 0f);
        statBgRt.anchorMax = new Vector2(1f, 0f);
        statBgRt.pivot = new Vector2(0.5f, 0f);
        statBgRt.sizeDelta = new Vector2(0f, 28f);
        statBgRt.anchoredPosition = Vector2.zero;
        Image statBgImg = statBg.GetComponent<Image>();
        statBgImg.color = new Color(0f, 0f, 0f, 0.55f);
        statBgImg.raycastTarget = false;

        TextMeshProUGUI statText = statBg.CreateChildTextCustom("StatText", UIAnchor.FullSize, 120, 24);
        statText.text = $"AP:{unit.CurrentPower} HP:{unit.CurrentHp} {(unit.IsRestState ? "REST" : "ACTIVE")}{statusSuffix}";
        statText.fontSize = 14;
        statText.color = canSelect ? Color.white : new Color(0.75f, 0.75f, 0.75f, 1f);
        statText.alignment = TextAlignmentOptions.Center;

        Button btn = cardItem.GetComponent<Button>();
        if (btn == null)
        {
            btn = cardItem.AddComponent<Button>();
        }

        btn.interactable = canSelect;
        if (canSelect)
        {
            btn.onClick.AddListener(() =>
            {
                onPicked?.Invoke();
                statText.color = new Color(1f, 0.35f, 0.35f, 1f);
            });
        }
    }

    private bool TryOpenAttackedSideUnitsPanel(
        PlayerType attackerOwner,
        CardController attackingUnitForDisplay,
        System.Action<CardController> onSelectDefender,
        System.Action onCloseResume,
        System.Action onBlockPassOrCancel = null,
        CardController declaredAttackTargetForDisplay = null)
    {
        Canvas canvas = ResolveBattleCanvas();
        if (canvas == null)
        {
            return false;
        }

        List<CardController> selectableBlockRedirects = CollectSelectableBlockRedirectUnits(attackerOwner);
        if (selectableBlockRedirects.Count <= 0)
        {
            return false;
        }

        if (activeAttackFlowDebugPanelRoot != null)
        {
            Destroy(activeAttackFlowDebugPanelRoot);
            activeAttackFlowDebugPanelRoot = null;
        }

        GameObject root = new GameObject("AttackFlowDebugPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        activeAttackFlowDebugPanelRoot = root;
        activeOnActionPopupRoot = root;
        isOnActionPopupOpen = true;
        isAttackedSidePanelOpen = true;
        root.transform.SetParent(canvas.transform, false);
        root.transform.SetAsLastSibling();
        root.SetFullSize();

        Image dim = root.GetComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.5f);
        dim.raycastTarget = true;

        TextMeshProUGUI title = root.CreateChildTextCustom("AttackedSideUnitsTitle", UIAnchor.TopCenter, AttackFlowPopupContentWidth, 48);
        title.color = Color.white;
        title.fontSize = 22;
        title.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -24f);

        PlayerType defenderOwner = attackerOwner == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
        bool enemyAttackingPlayer = attackerOwner == PlayerType.Enemy
            && attackingUnitForDisplay != null
            && attackingUnitForDisplay.Data != null;
        List<CardController> blockRedirectUnits = CollectBlockRedirectCapableUnits(attackerOwner);

        if (enemyAttackingPlayer)
        {
            title.text = enableAttackFlowActionThinkTest
                ? "blockthink — Select an ACTIVE blocker, then Close"
                : "Enemy attack — Select an ACTIVE blocker, then Close";
        }
        else
        {
            title.text = enableAttackFlowActionThinkTest ? "blockthink" : "Select a blocker, then Close";
        }

        // ブロッカー一覧（上）。下は Close 直上にバトル予定を固定表示
        const int scrollHeight = 300;
        GameObject scrollGo = root.CreateGridScrollView(AttackFlowPopupContentWidth, scrollHeight, UIAnchor.TopCenter);
        RectTransform scrollRt = scrollGo.GetComponent<RectTransform>();
        scrollRt.anchoredPosition = new Vector2(0f, -86f);
        scrollGo.ConfigureGridCellFromViewportHeight(0.78f, 56f);
        ScrollRect sr = scrollGo.GetComponent<ScrollRect>();
        RectTransform content = sr != null ? sr.content : null;
        if (content == null)
        {
            Destroy(root);
            activeAttackFlowDebugPanelRoot = null;
            if (activeOnActionPopupRoot == root)
            {
                activeOnActionPopupRoot = null;
                isOnActionPopupOpen = false;
            }
            isAttackedSidePanelOpen = false;
            return false;
        }

        CardController selectedDefender = null;
        if (blockRedirectUnits.Count == 0)
        {
            TextMeshProUGUI empty = root.CreateChildTextCustom("AttackedSideEmpty", UIAnchor.TopCenter, AttackFlowPopupContentWidth, 40);
            empty.text = enemyAttackingPlayer
                ? "No ACTIVE blocker on the battlefield"
                : "No blockers available";
            empty.fontSize = 18;
            empty.color = Color.white;
            empty.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -126f);
        }
        else
        {
            for (int i = 0; i < blockRedirectUnits.Count; i++)
            {
                CardController unit = blockRedirectUnits[i];
                if (unit == null || unit.Data == null)
                {
                    continue;
                }

                bool canSelect = IsBlockRedirectReactionReady(unit, defenderOwner);
                bool grantedThisTurn = unit.HasCopiedBlockerUntilEndOfTurn && !unit.Data.isBlocker;
                Debug.Log(
                    $"[AttackedSidePanelList] index:{i} card:{unit.Data.cardName} AP:{unit.CurrentPower} HP:{unit.CurrentHp} "
                    + $"{(unit.IsRestState ? "REST" : "ACTIVE")} selectable:{canSelect} granted:{grantedThisTurn}");

                string status = canSelect
                    ? (grantedThisTurn ? "(Can block · gained this turn)" : "(Can block)")
                    : (IsDamagedBlockerLockedByCurrentAttacker(unit)
                        ? " (Damaged — cannot block)"
                        : " (REST — cannot block)");
                AppendDefensePanelUnitCard(
                    content,
                    unit,
                    canSelect,
                    status,
                    () =>
                    {
                        selectedDefender = unit;
                        title.text = $"Blocker selected: {unit.Data.cardName}";
                    });
            }
        }

        // 画面下部（Close/Cancel の直上）に攻撃元 → 攻撃先
        CardController matchupAttacker = attackingUnitForDisplay != null && attackingUnitForDisplay.Data != null
            ? attackingUnitForDisplay
            : attackFlowAttackerUnit;
        CardController matchupDefender = declaredAttackTargetForDisplay != null
            && declaredAttackTargetForDisplay.Data != null
                ? declaredAttackTargetForDisplay
                : ResolveAttackFlowDefenderForPreview();
        string shieldFallback = attackFlowStrikeKind == AttackFlowStrikeKind.Shield
            ? GameLocale.T("シールド", "Shield")
            : null;
        if (matchupAttacker != null && matchupAttacker.Data != null)
        {
            AppendAttackMatchupPreviewAboveBottomButtons(
                root,
                matchupAttacker,
                matchupDefender,
                GameLocale.T("バトル予定（誰が誰に攻撃）", "Battle preview (who attacks whom)"),
                shieldFallback);
            Debug.Log(
                $"[BlockPanelMatchup] attacker:{matchupAttacker.Data.cardName} "
                + $"defender:{(matchupDefender != null ? matchupDefender.Data.cardName : shieldFallback ?? "none")} "
                + $"strike:{attackFlowStrikeKind}");
        }

        Button closeBtn = root.CreateChildButton("Close");
        RectTransform closeRt = closeBtn.GetComponent<RectTransform>();
        closeRt.sizeDelta = new Vector2(140f, 48f);
        closeRt.anchorMin = new Vector2(0.5f, 0f);
        closeRt.anchorMax = new Vector2(0.5f, 0f);
        closeRt.pivot = new Vector2(0.5f, 0f);
        closeRt.anchoredPosition = new Vector2(100f, 36f);

        Button cancelBtn = root.CreateChildButton("Cancel");
        RectTransform cancelRt = cancelBtn.GetComponent<RectTransform>();
        cancelRt.sizeDelta = new Vector2(140f, 48f);
        cancelRt.anchorMin = new Vector2(0.5f, 0f);
        cancelRt.anchorMax = new Vector2(0.5f, 0f);
        cancelRt.pivot = new Vector2(0.5f, 0f);
        cancelRt.anchoredPosition = new Vector2(-100f, 36f);
        closeBtn.transform.SetAsLastSibling();
        cancelBtn.transform.SetAsLastSibling();

        void CloseAttackedSidePanel()
        {
            isAttackedSidePanelOpen = false;
            isOnActionPopupOpen = false;

            if (activeAttackFlowDebugPanelRoot == root)
            {
                activeAttackFlowDebugPanelRoot = null;
            }

            if (activeOnActionPopupRoot == root)
            {
                activeOnActionPopupRoot = null;
            }

            Destroy(root);
        }

        closeBtn.onClick.AddListener(() =>
        {
            CardController chosen = selectedDefender;
            CloseAttackedSidePanel();
            onSelectDefender?.Invoke(chosen);
            if (chosen != null)
            {
                onCloseResume?.Invoke();
            }
            else if (onBlockPassOrCancel != null)
            {
                onBlockPassOrCancel.Invoke();
            }
            else
            {
                onCloseResume?.Invoke();
            }
        });
        cancelBtn.onClick.AddListener(() =>
        {
            selectedDefender = null;
            CloseAttackedSidePanel();
            if (onBlockPassOrCancel != null)
            {
                onBlockPassOrCancel.Invoke();
            }
            else
            {
                ClearPendingBlockRedirectSelection();
                onSelectDefender?.Invoke(null);
                onCloseResume?.Invoke();
            }
        });

        return true;
    }

    private void ApplyOnAttackAutoTargetEffects(CardController attacker, PlayerType attackerOwner, CardController defender)
    {
        if (attacker == null || attacker.Data == null || defender == null || defender.Data == null)
        {
            return;
        }

        ApplyOnAttackAutoTargetEffectsFromData(attacker, attackerOwner, attacker.Data, defender);
        if (attacker.MountedPilot != null && attacker.MountedPilot.Data != null)
        {
            ApplyOnAttackAutoTargetEffectsFromData(attacker.MountedPilot, attackerOwner, attacker.MountedPilot.Data, defender);
        }
    }

    /// <summary>
    /// ユニット戦で相手へバトルダメージを与えたあと、
    /// resolveAfterDealtBattleDamage の OnAttack（攻撃対象限定）を解決する。
    /// 防御側が実際にバトルダメージを与えたときは、【リンク中】の同系統効果と、
    /// バトルダメージ監視（GD04-115 等）を見る。
    /// </summary>
    private void TryResolveOnDealtBattleDamageEffects(
        CardController attacker,
        PlayerType attackerOwner,
        CardController defender,
        int attackerStrike,
        int defenderHpBefore,
        int defenderHpAfter,
        int defenderStrike = -1,
        int attackerHpBefore = -1,
        int attackerHpAfter = -1)
    {
        if (attacker == null || attacker.Data == null || defender == null || defender.Data == null)
        {
            return;
        }

        PlayerType defenderOwner = attackerOwner == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;

        // AP0 はダメージを与えたことにならない。HP が減っていない場合も同様。
        bool attackerDealtBattleDamage = attackerStrike > 0 && defenderHpAfter < defenderHpBefore;
        if (attackerDealtBattleDamage && defenderHpAfter > 0)
        {
            TryResolveOnDealtBattleDamageFromSource(attacker, attackerOwner, defender);
            if (attacker.MountedPilot != null && attacker.MountedPilot.Data != null)
            {
                TryResolveOnDealtBattleDamageFromSource(attacker.MountedPilot, attackerOwner, defender, attacker);
            }

            TriggerObservedUnitWatchEffects(
                defender,
                defenderOwner,
                attacker,
                attackerOwner,
                ObservedUnitTriggerKind.DealtBattleDamageToEnemyUnit,
                onComplete: null,
                destroyedByBattleDamage: true);
        }

        // ブロック側など、防御ユニットがバトルダメージを与えた場合。
        // 【アタック時】だけの効果（ヴァーチェ等）は防御側では発火させない。
        bool defenderDealtBattleDamage = defenderStrike > 0
            && attackerHpBefore >= 0
            && attackerHpAfter < attackerHpBefore;
        if (defenderDealtBattleDamage && attackerHpAfter > 0)
        {
            TryResolveOnDealtBattleDamageFromSource(
                defender,
                defenderOwner,
                attacker,
                defender,
                duringLinkOnly: true);
            if (defender.MountedPilot != null && defender.MountedPilot.Data != null)
            {
                TryResolveOnDealtBattleDamageFromSource(
                    defender.MountedPilot,
                    defenderOwner,
                    attacker,
                    defender,
                    duringLinkOnly: true);
            }

            // 監視中の味方が防御側でも、相手ユニットへバトルダメージを与えたら報酬を解決する。
            TriggerObservedUnitWatchEffects(
                attacker,
                attackerOwner,
                defender,
                defenderOwner,
                ObservedUnitTriggerKind.DealtBattleDamageToEnemyUnit,
                onComplete: null,
                destroyedByBattleDamage: true);
        }
    }

    private void TryResolveOnDealtBattleDamageFromSource(
        CardController sourceCard,
        PlayerType ownerType,
        CardController defender,
        CardController attackHost = null,
        bool duringLinkOnly = false)
    {
        if (sourceCard?.Data?.timedEffects == null || defender == null)
        {
            return;
        }

        // 既に場から消えていれば何もしない。
        if (!IsUnitAliveOnAnyDeployField(defender))
        {
            return;
        }

        CardController hostForContext = attackHost != null ? attackHost : sourceCard;
        EffectActivationContext activationContext = BuildOnAttackActivationContext(ownerType, hostForContext);
        for (int i = 0; i < sourceCard.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = sourceCard.Data.timedEffects[i];
            if (timed == null || timed.timing != EffectTiming.OnAttack || !timed.HasResolvedEffects())
            {
                continue;
            }

            // 防御側のバトルダメージでは【リンク中】条件がある効果だけを解決する。
            if (duringLinkOnly && !timed.HasSourceUnitIsLinkedActivationRequirement())
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, activationContext))
            {
                continue;
            }

            IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
            for (int j = 0; j < resolved.Count; j++)
            {
                EffectData effect = resolved[j];
                if (effect == null
                    || !effect.resolveAfterDealtBattleDamage
                    || !effect.target.IsOpponentUnitTarget())
                {
                    continue;
                }

                // 攻撃対象限定以外は「その攻撃でダメージを与えたユニット」に限定できないためスキップ
                if (!effect.selectionMode.IsAttackedTargetOnlyMode()
                    && effect.selectionMode != EffectSelectionMode.Unset)
                {
                    continue;
                }

                if (effect.target == TargetType.RestEnemyUnit && !defender.IsRestState)
                {
                    continue;
                }

                if (effect.HasEffectActivationConditions()
                    && !EffectActivationEvaluator.AreAllConditionsMet(
                        effect.effectActivationConditions,
                        activationContext))
                {
                    continue;
                }

                List<CardController> singleTarget = new List<CardController> { defender };
                FilterTargetsByUnitCondition(singleTarget, effect, sourceCard, ownerType);
                if (singleTarget.Count == 0)
                {
                    continue;
                }

                System.Action applyDefenderTarget = () =>
                    ApplyEffectToSpecificTargets(sourceCard, ownerType, effect, singleTarget);
                if (ownerType == PlayerType.Player)
                {
                    InvokePlayerManualUnitSelectionCallback(applyDefenderTarget);
                }
                else
                {
                    applyDefenderTarget();
                }

                if (!IsUnitAliveOnAnyDeployField(defender))
                {
                    return;
                }
            }
        }
    }

    private void ApplyOnAttackAutoTargetEffectsFromData(CardController sourceCard, PlayerType ownerType, CardData data, CardController defender)
    {
        if (data == null || data.timedEffects == null)
        {
            return;
        }

        for (int i = 0; i < data.timedEffects.Count; i++)
        {
            TimedEffectData timed = data.timedEffects[i];
            if (timed == null || timed.timing != EffectTiming.OnAttack || !timed.HasResolvedEffects())
            {
                continue;
            }

            IReadOnlyList<EffectData> resolvedOnAttack = timed.GetResolvedEffects();
            for (int j = 0; j < resolvedOnAttack.Count; j++)
            {
                EffectData effect = resolvedOnAttack[j];
                if (effect == null)
                {
                    continue;
                }

                if (!effect.target.IsOpponentUnitTarget() || !effect.selectionMode.IsAttackedTargetOnlyMode())
                {
                    continue;
                }

                // バトルダメージ後解決は TryResolveOnDealtBattleDamageEffects 専任
                if (effect.resolveAfterDealtBattleDamage)
                {
                    continue;
                }

                if (effect.target == TargetType.RestEnemyUnit && (defender == null || !defender.IsRestState))
                {
                    continue;
                }

                List<CardController> singleTarget = new List<CardController> { defender };
                FilterTargetsByUnitCondition(singleTarget, effect, sourceCard, ownerType);
                if (singleTarget.Count == 0)
                {
                    continue;
                }

                System.Action applyDefenderTarget = () =>
                    ApplyEffectToSpecificTargets(sourceCard, ownerType, effect, singleTarget);
                if (ownerType == PlayerType.Player)
                {
                    InvokePlayerManualUnitSelectionCallback(applyDefenderTarget);
                }
                else
                {
                    applyDefenderTarget();
                }
            }
        }
    }

    private void DumpTurnResourceUsageLogs(PlayerType side, string context)
    {
        Gundam2024RuleScript.PlayerSide ruleSide = ToRuleSide(side);
        IReadOnlyList<Gundam2024RuleScript.ResourceUsageLog> logs = gundamRule.GetCurrentTurnResourceUsageLogs(ruleSide);
        if (logs == null || logs.Count == 0)
        {
            Debug.Log($"[ResourceUsageDump] context:{context} side:{side} logs:empty");
            return;
        }

        Debug.Log($"[ResourceUsageDump] context:{context} side:{side} count:{logs.Count}");
        for (int i = 0; i < logs.Count; i++)
        {
            var log = logs[i];
            Debug.Log($"[ResourceUsageDump] #{i} turn:{log.turnIndex} side:{log.side} cardId:{log.cardId} resourceUsed:{log.resourceUsed} exUsed:{log.exUsed}");
        }
    }

    private void HandleDirectAttackWinLose(PlayerType attackerOwner)
    {
        if (isMatchFinished)
        {
            return;
        }

        TriggerAllTimedEffectsForSide(PlayerType.Player, EffectTiming.OnEndOfGame);
        TriggerAllTimedEffectsForSide(PlayerType.Enemy, EffectTiming.OnEndOfGame);
        isMatchFinished = true;
        bool playerWin = attackerOwner == PlayerType.Player;
        ShowResultOverlay(playerWin ? "WIN" : "LOSE");
    }

    private void TriggerAllTimedEffectsForSide(PlayerType ownerType, EffectTiming timing)
    {
        List<CardController> source = ownerType == PlayerType.Player ? playerBattleZoneCards : enemyBattleZoneCards;
        for (int i = 0; i < source.Count; i++)
        {
            CardController card = source[i];
            if (card == null || card.Data == null)
            {
                continue;
            }
            TriggerCardEffects(card, ownerType, timing);
        }
    }

    /// <summary>
    /// 手札に入ったカードの OnHandAuto を即時適用（プレイヤー操作・リソース消費なし）。
    /// 条件付きブロックは <see cref="RefreshAllHandsConditionalOnHandAuto"/> で適用する。
    /// </summary>
    /// <param name="skipHandZoneCheck">CardAddtoHand 直後など、手札判定を省略して適用する。</param>
    private void TriggerOnHandAutoEffects(CardController card, PlayerType ownerType, bool skipHandZoneCheck = false)
    {
        if (ShouldSkipAutomaticEffectsInTestPlay())
        {
            // TestPlay でも手札の条件付きコスト／Lv パッシブは盤面に追従させる
            RefreshAllHandsConditionalOnHandAuto();
            return;
        }

        if (card == null || card.Data == null || !onHandAutoProcessing.Add(card))
        {
            return;
        }

        try
        {
            if (!skipHandZoneCheck && !IsCardInOwnerHand(card, ownerType))
            {
                Debug.LogWarning(
                    $"[OnHandAuto] skipped (not in hand) card:{card.Data.cardName}(id:{card.Data.id}) side:{ownerType}");
                return;
            }

            if (!HasEffectTiming(card.Data, EffectTiming.OnHandAuto))
            {
                return;
            }

            for (int ti = 0; ti < card.Data.timedEffects.Count; ti++)
            {
                TimedEffectData timed = card.Data.timedEffects[ti];
                if (timed == null || timed.timing != EffectTiming.OnHandAuto || !timed.HasResolvedEffects())
                {
                    continue;
                }

                if (timed.HasActivationConditions())
                {
                    continue;
                }

                IReadOnlyList<EffectData> resolvedOnHandAuto = timed.GetResolvedEffects();
                Debug.Log(
                    $"[OnHandAuto] unconditional block side:{ownerType} card:{card.Data.cardName}(id:{card.Data.id}) "
                    + $"costBefore:{card.CurrentCost} effects:{resolvedOnHandAuto.Count}");
                for (int ei = 0; ei < resolvedOnHandAuto.Count; ei++)
                {
                    EffectData effect = resolvedOnHandAuto[ei];
                    if (effect == null)
                    {
                        continue;
                    }

                    ApplyEffectForOnHandAuto(card, ownerType, effect, null);
                }

                Debug.Log(
                    $"[OnHandAuto] unconditional done card:{card.Data.cardName}(id:{card.Data.id}) costAfter:{card.CurrentCost}");
            }
        }
        finally
        {
            onHandAutoProcessing.Remove(card);
        }

        RefreshAllHandsConditionalOnHandAuto();
    }

    /// <summary>
    /// OnHandAuto 用。Self への Buff/Debuff は手札の <see cref="CardController"/> に直接付与する。
    /// </summary>
    /// <param name="passiveSourceKey">条件付きパッシブ時は非 null（除去用）。無条件ワンショットは null。</param>
    private void ApplyEffectForOnHandAuto(CardController source, PlayerType ownerType, EffectData effect, string passiveSourceKey)
    {
        int magnitude = ResolveEffectMagnitude(effect, ownerType, source);
        if (magnitude == 0)
        {
            return;
        }

        switch (effect.type)
        {
            case EffectType.Buff:
            case EffectType.Debuff:
                int sign = effect.type == EffectType.Buff ? 1 : -1;
                int signedValue = sign * magnitude;
                if (effect.target == TargetType.Self)
                {
                    int costBefore = source.CurrentCost;
                    int levelBefore = source.CurrentLevel;
                    ApplyStatEffect(source, signedValue, effect.statTarget, effect.duration, passiveSourceKey);
                    int scaleCount = effect.valueMode == EffectValueMode.MultiplyByBoardCount
                        ? EffectMagnitudeResolver.CountForValueScale(
                            effect,
                            BuildActivationContext(ownerType, source),
                            source)
                        : 0;
                    Debug.Log(
                        $"[OnHandAuto] Self {effect.type} stat:{effect.statTarget} mode:{effect.valueMode} "
                        + $"value:{effect.value} resolved:{magnitude}"
                        + (effect.valueMode == EffectValueMode.MultiplyByBoardCount ? $" count:{scaleCount}" : string.Empty)
                        + $" cost:{costBefore}->{source.CurrentCost} level:{levelBefore}->{source.CurrentLevel} "
                        + $"card:{source.Data.cardName}(id:{source.Data.id})");
                    return;
                }

                break;
        }

        ApplyEffect(source, ownerType, effect);
    }

    private static List<CardController> CollectHandControllers(CardGameRule rule)
    {
        List<CardController> list = new List<CardController>();
        if (rule?.HandScrollContent == null)
        {
            return list;
        }

        RectTransform hand = rule.HandScrollContent;
        for (int i = 0; i < hand.childCount; i++)
        {
            CardController cc = hand.GetChild(i).GetComponent<CardController>();
            if (cc != null)
            {
                list.Add(cc);
            }
        }

        return list;
    }

    /// <summary>いまの攻撃フローの攻撃者か（ST03-011 のアタック時《高機動》判定用）。</summary>
    public bool IsAttackFlowAttacker(CardController unit)
    {
        return IsSameBattleUnit(unit, attackFlowAttackerUnit);
    }

    /// <summary>
    /// 条件付き《高機動》判定用。トラッシュ枚数条件（Val Walo 等）を評価できるコンテキストを返す。
    /// </summary>
    public bool TryBuildHighMobilityActivationContext(CardController unit, out EffectActivationContext context)
    {
        context = null;
        if (unit == null)
        {
            return false;
        }

        PlayerType ownerType = ResolveCardOwner(unit.transform);
        CardGameRule ownerRule = ownerType == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        CardGameRule opponentRule = ownerType == PlayerType.Player ? enemyCardGameRule : cardGameRule;
        Gundam2024RuleScript.PlayerState ownerStateForHm = null;
        if (gundamRule != null)
        {
            ownerStateForHm = ownerType == PlayerType.Player ? gundamRule.Player : gundamRule.Enemy;
        }

        context = new EffectActivationContext(
            ownerType,
            unit,
            playerBattleZoneCards,
            enemyBattleZoneCards,
            CollectHandControllers(cardGameRule),
            CollectHandControllers(enemyCardGameRule),
            isOwnerTurn: ownerType == currentPlayerType,
            mountHostUnit: unit,
            mountedPilot: unit.MountedPilot,
            ownerTrashCardIds: ownerRule != null ? ownerRule.GetTrashCardIds() : null,
            opponentTrashCardIds: opponentRule != null ? opponentRule.GetTrashCardIds() : null,
            ownerActivatedSpecialMoveCommandThisTurn: HasOwnerActivatedSpecialMoveCommandThisTurn(ownerType),
            ownerHasDeployedBase: HasOwnerBaseOrExForActivation(ownerType),
            opponentHasDeployedBase: HasOpponentActiveBaseLayer(ownerType),
            ownerTotalLevel: ownerStateForHm != null ? ownerStateForHm.TotalLevel : -1,
            ownerExResource: ownerStateForHm != null ? ownerStateForHm.TotalExResource : -1,
            ownerActivatedResourceByEffectThisTurn: HasOwnerActivatedResourceByEffectThisTurn(ownerType),
            ownerPaidUnitEffectCostThisTurn: GetPaidUnitEffectCostThisTurn(ownerType),
            ownerDrewWithEffectThisTurn: HasOwnerDrewWithEffectThisTurn(ownerType),
            ownerDeployedBase: GetDeployedBaseForRuleSide(ToRuleSide(ownerType)),
            opponentUnitsHaveAttackedThisTurn: HasOpponentUnitsAttackedThisTurn(ownerType),
            opponentShieldCount: ResolveOpponentShieldCount(ownerType),
            opponentExResource: ResolveOpponentExResource(ownerType),
            ownerAllyBattleDamageKillFeatureIdsThisTurn:
                GetOwnerAllyBattleDamageKillFeatureIdsThisTurn(ownerType));
        return true;
    }

    /// <summary>相手プレイヤーの EX リソース枚数。未解決時は -1。</summary>
    private int ResolveOpponentExResource(PlayerType ownerType)
    {
        if (gundamRule == null)
        {
            return -1;
        }

        Gundam2024RuleScript.PlayerState opponentState =
            ownerType == PlayerType.Player ? gundamRule.Enemy : gundamRule.Player;
        return opponentState != null ? opponentState.TotalExResource : -1;
    }

    /// <summary>相手プレイヤーのシールド枚数。未解決時は -1。</summary>
    private int ResolveOpponentShieldCount(PlayerType ownerType)
    {
        CardGameRule opponentRule = ownerType == PlayerType.Player ? enemyCardGameRule : cardGameRule;
        if (opponentRule == null)
        {
            return -1;
        }

        return opponentRule.GetShieldZoneCardCount();
    }

    /// <summary>
    /// 相手のシールドエリアに配備ベースカードがある。
    /// EXベースは「ベース」カードではないので見ない（開始時から EX があるため、見ると常に不発になる）。
    /// </summary>
    private bool HasOpponentActiveBaseLayer(PlayerType ownerType)
    {
        PlayerType opponent = ownerType == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
        return HasActiveDeployedBaseForRuleSide(ToRuleSide(opponent));
    }

    private EffectActivationContext BuildActivationContext(
        PlayerType ownerType,
        CardController sourceCard,
        CardController mountHostUnit = null)
    {
        Gundam2024RuleScript.PlayerState ownerState = ownerType == PlayerType.Player
            ? gundamRule.Player
            : gundamRule.Enemy;

        EffectActivationContext ctx = new EffectActivationContext(
            ownerType,
            sourceCard,
            playerBattleZoneCards,
            enemyBattleZoneCards,
            CollectHandControllers(cardGameRule),
            CollectHandControllers(enemyCardGameRule),
            isOwnerTurn: IsOwnerTurnForEffectActivation(ownerType),
            mountHostUnit: mountHostUnit,
            observedCards: GetActiveObservedCardsForActivation(),
            ownerTrashCardIds: cardGameRule.GetTrashCardIds(),
            opponentTrashCardIds: enemyCardGameRule.GetTrashCardIds(),
            priorChainDealtDamage: GetEffectChainDealtDamage(),
            ownerActivatedSpecialMoveCommandThisTurn: HasOwnerActivatedSpecialMoveCommandThisTurn(ownerType),
            ownerHasDeployedBase: HasOwnerBaseOrExForActivation(ownerType),
            opponentHasDeployedBase: HasOpponentActiveBaseLayer(ownerType),
            ownerTotalLevel: ownerState.TotalLevel,
            ownerExResource: ownerState.TotalExResource,
            ownerActivatedResourceByEffectThisTurn: HasOwnerActivatedResourceByEffectThisTurn(ownerType),
            ownerPaidUnitEffectCostThisTurn: GetPaidUnitEffectCostThisTurn(ownerType),
            ownerDrewWithEffectThisTurn: HasOwnerDrewWithEffectThisTurn(ownerType),
            ownerDeployedBase: GetDeployedBaseForRuleSide(ToRuleSide(ownerType)),
            opponentUnitsHaveAttackedThisTurn: HasOpponentUnitsAttackedThisTurn(ownerType),
            opponentShieldCount: ResolveOpponentShieldCount(ownerType),
            opponentExResource: ResolveOpponentExResource(ownerType),
            ownerAllyBattleDamageKillFeatureIdsThisTurn:
                GetOwnerAllyBattleDamageKillFeatureIdsThisTurn(ownerType));
        ctx.CurrentAttackingUnit = ResolveCurrentAttackingUnit();
        ctx.OwnerPaidOtherMilitiaOrDianaCounterUnitEffectThisTurn =
            HasPaidOtherMilitiaOrDianaCounterUnitEffectThisTurn(ownerType, sourceCard);
        return ctx;
    }

    /// <summary>攻撃宣言中のユニット。無ければ null。</summary>
    private CardController ResolveCurrentAttackingUnit()
    {
        CardController attacker = attackFlowAttackerUnit != null
            ? attackFlowAttackerUnit
            : pendingUnitAttackAttacker;
        if (attacker == null || attacker.Data == null || !attacker.Data.IsUnitLike() || attacker.CurrentHp <= 0)
        {
            return null;
        }

        return attacker;
    }

    /// <summary>
    /// 【起動・アクション】判定用。攻撃フロー中のソースならシールド／ユニット交戦フラグを載せる。
    /// </summary>
    private EffectActivationContext BuildOnActionActivationContext(PlayerType ownerType, CardController sourceCard)
    {
        CardController host = ResolveEffectSourceBattleHost(sourceCard);
        if (host == null)
        {
            host = sourceCard;
        }

        if (host != null
            && host.Data != null
            && host.Data.IsUnitLike()
            && attackFlowAttackerUnit != null
            && IsSameBattleUnit(host, attackFlowAttackerUnit))
        {
            return BuildOnAttackActivationContext(ownerType, host);
        }

        Gundam2024RuleScript.PlayerState ownerState = ownerType == PlayerType.Player
            ? gundamRule.Player
            : gundamRule.Enemy;
        CardController mountHost = host != null && host.Data != null && host.Data.IsUnitLike()
            ? host
            : null;
        CardController mountedPilot = mountHost != null
            ? mountHost.MountedPilot
            : sourceCard != null ? sourceCard.MountedPilot : null;
        EffectActivationContext actionCtx = new EffectActivationContext(
            ownerType,
            sourceCard,
            playerBattleZoneCards,
            enemyBattleZoneCards,
            CollectHandControllers(cardGameRule),
            CollectHandControllers(enemyCardGameRule),
            isOwnerTurn: IsOwnerTurnForEffectActivation(ownerType),
            mountHostUnit: mountHost,
            mountedPilot: mountedPilot,
            observedCards: GetActiveObservedCardsForActivation(),
            ownerTrashCardIds: cardGameRule.GetTrashCardIds(),
            opponentTrashCardIds: enemyCardGameRule.GetTrashCardIds(),
            priorChainDealtDamage: GetEffectChainDealtDamage(),
            ownerActivatedSpecialMoveCommandThisTurn: HasOwnerActivatedSpecialMoveCommandThisTurn(ownerType),
            ownerHasDeployedBase: HasOwnerBaseOrExForActivation(ownerType),
            opponentHasDeployedBase: HasOpponentActiveBaseLayer(ownerType),
            sourceAttackingEnemyUnit: IsSourceAttackingEnemyUnit(mountHost),
            sourceAttackingEnemyPlayer: IsSourceAttackingEnemyPlayer(mountHost),
            battlingEnemyUnit: ResolveBattlingEnemyUnitFor(mountHost),
            ownerTotalLevel: ownerState != null ? ownerState.TotalLevel : -1,
            ownerExResource: ownerState != null ? ownerState.TotalExResource : -1,
            ownerActivatedResourceByEffectThisTurn: HasOwnerActivatedResourceByEffectThisTurn(ownerType),
            ownerPaidUnitEffectCostThisTurn: GetPaidUnitEffectCostThisTurn(ownerType),
            ownerDrewWithEffectThisTurn: HasOwnerDrewWithEffectThisTurn(ownerType),
            ownerDeployedBase: GetDeployedBaseForRuleSide(ToRuleSide(ownerType)),
            opponentUnitsHaveAttackedThisTurn: HasOpponentUnitsAttackedThisTurn(ownerType),
            opponentShieldCount: ResolveOpponentShieldCount(ownerType),
            opponentExResource: ResolveOpponentExResource(ownerType),
            ownerAllyBattleDamageKillFeatureIdsThisTurn:
                GetOwnerAllyBattleDamageKillFeatureIdsThisTurn(ownerType));
        actionCtx.CurrentAttackingUnit = ResolveCurrentAttackingUnit();
        return actionCtx;
    }

    /// <summary>OnAttack 効果の発動条件（搭乗パイロット等）評価用。攻撃ユニットの Mount 情報を明示する。</summary>
    private EffectActivationContext BuildOnAttackActivationContext(
        PlayerType ownerType,
        CardController attacker,
        CardController battlingEnemyOverride = null)
    {
        CardController host = attacker;
        CardController pilot = attacker != null ? attacker.MountedPilot : null;
        CardController battlingEnemy = battlingEnemyOverride != null
            ? battlingEnemyOverride
            : ResolveBattlingEnemyUnitFor(attacker);
        Gundam2024RuleScript.PlayerState ownerState = ownerType == PlayerType.Player
            ? gundamRule.Player
            : gundamRule.Enemy;
        EffectActivationContext attackCtx = new EffectActivationContext(
            ownerType,
            attacker,
            playerBattleZoneCards,
            enemyBattleZoneCards,
            CollectHandControllers(cardGameRule),
            CollectHandControllers(enemyCardGameRule),
            isOwnerTurn: IsOwnerTurnForEffectActivation(ownerType),
            mountHostUnit: host,
            mountedPilot: pilot,
            observedCards: GetActiveObservedCardsForActivation(),
            ownerTrashCardIds: cardGameRule.GetTrashCardIds(),
            opponentTrashCardIds: enemyCardGameRule.GetTrashCardIds(),
            priorChainDealtDamage: GetEffectChainDealtDamage(),
            ownerActivatedSpecialMoveCommandThisTurn: HasOwnerActivatedSpecialMoveCommandThisTurn(ownerType),
            ownerHasDeployedBase: HasOwnerBaseOrExForActivation(ownerType),
            opponentHasDeployedBase: HasOpponentActiveBaseLayer(ownerType),
            sourceAttackingEnemyUnit: IsSourceAttackingEnemyUnit(attacker),
            sourceAttackingEnemyPlayer: IsSourceAttackingEnemyPlayer(attacker),
            battlingEnemyUnit: battlingEnemy,
            ownerTotalLevel: ownerState != null ? ownerState.TotalLevel : -1,
            ownerExResource: ownerState != null ? ownerState.TotalExResource : -1,
            ownerActivatedResourceByEffectThisTurn: HasOwnerActivatedResourceByEffectThisTurn(ownerType),
            ownerPaidUnitEffectCostThisTurn: GetPaidUnitEffectCostThisTurn(ownerType),
            ownerDrewWithEffectThisTurn: HasOwnerDrewWithEffectThisTurn(ownerType),
            ownerDeployedBase: GetDeployedBaseForRuleSide(ToRuleSide(ownerType)),
            opponentUnitsHaveAttackedThisTurn: HasOpponentUnitsAttackedThisTurn(ownerType),
            opponentShieldCount: ResolveOpponentShieldCount(ownerType),
            opponentExResource: ResolveOpponentExResource(ownerType),
            ownerAllyBattleDamageKillFeatureIdsThisTurn:
                GetOwnerAllyBattleDamageKillFeatureIdsThisTurn(ownerType));
        attackCtx.CurrentAttackingUnit = ResolveCurrentAttackingUnit();
        return attackCtx;
    }

    /// <summary>現在の攻撃フローがシールドではなく敵ユニットを対象にしているか。</summary>
    /// <param name="allowDestroyedDefender">
    /// true のとき、破壊処理中で対戦相手 HP が 0 以下でも敵ユニット攻撃とみなす
    /// （OnEnemyUnitDestroyed の「アタックしている間」判定用）。
    /// </param>
    private bool IsSourceAttackingEnemyUnit(CardController attacker, bool allowDestroyedDefender = false)
    {
        if (attacker == null || attackFlowAttackerUnit == null)
        {
            return false;
        }

        // 攻撃フロー中の攻撃者と同一ユニットであること（「このユニットがアタックしている間」）
        if (!IsSameBattleUnit(attacker, attackFlowAttackerUnit))
        {
            return false;
        }

        CardController defender = attackFlowBlockRedirectUnit != null
            ? attackFlowBlockRedirectUnit
            : attackFlowDeclaredDefenderUnit;
        if (defender == null || defender.Data == null || !defender.Data.IsUnitLike())
        {
            return false;
        }

        if (!allowDestroyedDefender && defender.CurrentHp <= 0)
        {
            return false;
        }

        PlayerType attackerOwner = ResolveCardOwner(attacker.transform);
        PlayerType defenderOwner = ResolveCardOwner(defender.transform);
        return attackerOwner != defenderOwner;
    }

    /// <summary>シールド／プレイヤー攻撃を宣言しているか（ブロック後も宣言種別は Shield のまま）。</summary>
    private bool IsSourceAttackingEnemyPlayer(CardController attacker)
    {
        if (attacker == null || attackFlowAttackerUnit == null)
        {
            return false;
        }

        if (!IsSameBattleUnit(attacker, attackFlowAttackerUnit))
        {
            return false;
        }

        return attackFlowStrikeKind == AttackFlowStrikeKind.Shield;
    }

    /// <summary>source から見た現在バトルの相手ユニット（ブロック後の最終対戦相手）。</summary>
    /// <summary>
    /// 効果ソースのバトルホスト。パイロットなら搭乗ユニット（MountedUnit 欠落時は盤面から逆引き）。
    /// </summary>
    private CardController ResolveEffectSourceBattleHost(CardController source)
    {
        if (source == null || source.Data == null)
        {
            return null;
        }

        if (source.Data.IsUnitLike())
        {
            return source;
        }

        if (!source.Data.IsPilot())
        {
            return source;
        }

        if (source.MountedUnit != null
            && source.MountedUnit.Data != null
            && source.MountedUnit.Data.IsUnitLike())
        {
            return source.MountedUnit;
        }

        return FindHostUnitMountingPilot(source);
    }

    /// <summary>盤面から「このパイロットを乗せているユニット」を探す。</summary>
    private CardController FindHostUnitMountingPilot(CardController pilot)
    {
        if (pilot == null)
        {
            return null;
        }

        CardController fromPlayer = FindHostUnitMountingPilotInZone(playerBattleZoneCards, pilot);
        if (fromPlayer != null)
        {
            return fromPlayer;
        }

        CardController fromEnemy = FindHostUnitMountingPilotInZone(enemyBattleZoneCards, pilot);
        if (fromEnemy != null)
        {
            return fromEnemy;
        }

        CardController fromPlayerPanel = FindHostUnitMountingPilotOnDeployPanel(cardGameRule, pilot);
        if (fromPlayerPanel != null)
        {
            return fromPlayerPanel;
        }

        return FindHostUnitMountingPilotOnDeployPanel(enemyCardGameRule, pilot);
    }

    private static CardController FindHostUnitMountingPilotOnDeployPanel(CardGameRule rule, CardController pilot)
    {
        Transform panel = rule != null ? rule.PlayerDeployPanel : null;
        if (panel == null || pilot == null)
        {
            return null;
        }

        CardController[] nested = panel.GetComponentsInChildren<CardController>(true);
        if (nested == null)
        {
            return null;
        }

        for (int i = 0; i < nested.Length; i++)
        {
            CardController unit = nested[i];
            if (unit == null || unit.CurrentHp <= 0 || unit.Data == null || !unit.Data.IsUnitLike())
            {
                continue;
            }

            if (unit.MountedPilot == null)
            {
                continue;
            }

            if (ReferenceEquals(unit.MountedPilot, pilot)
                || (pilot.BattleInstanceId > 0
                    && unit.MountedPilot.BattleInstanceId == pilot.BattleInstanceId))
            {
                return unit;
            }
        }

        return null;
    }

    private static CardController FindHostUnitMountingPilotInZone(
        List<CardController> zone,
        CardController pilot)
    {
        if (zone == null || pilot == null)
        {
            return null;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (unit == null || unit.CurrentHp <= 0)
            {
                continue;
            }

            if (unit.MountedPilot == null)
            {
                continue;
            }

            if (ReferenceEquals(unit.MountedPilot, pilot)
                || (pilot.BattleInstanceId > 0
                    && unit.MountedPilot.BattleInstanceId == pilot.BattleInstanceId))
            {
                return unit;
            }
        }

        return null;
    }

    /// <summary>
    /// ソース（ユニットまたは搭乗パイロット）と現在バトル中の相手ユニット。
    /// 自分攻撃・相手攻撃のどちらでも、ホストが攻撃者／現防衛者なら相手を返す。
    /// </summary>
    private CardController ResolveBattlingEnemyUnitFor(CardController source)
    {
        CardController attacker = attackFlowAttackerUnit != null
            ? attackFlowAttackerUnit
            : pendingUnitAttackAttacker;
        if (source == null || attacker == null)
        {
            return null;
        }

        // ブロック確定後はブロッカーが「バトル中」の相手。未ブロックなら宣言された防衛ユニット。
        CardController defender = attackFlowBlockRedirectUnit != null
            ? attackFlowBlockRedirectUnit
            : attackFlowDeclaredDefenderUnit;
        if (defender == null || defender.Data == null || !defender.Data.IsUnitLike())
        {
            return null;
        }

        CardController host = ResolveEffectSourceBattleHost(source);
        if (host == null || host.CurrentHp <= 0)
        {
            return null;
        }

        if (IsSameBattleUnit(host, attacker))
        {
            return defender;
        }

        if (IsSameBattleUnit(host, defender))
        {
            return attacker;
        }

        return null;
    }

    private EffectActivationContext BuildPilotMountActivationContext(
        PlayerType ownerType,
        CardController sourceCard,
        CardController hostUnit,
        CardController pilot)
    {
        CardGameRule ownerRule = ownerType == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        CardGameRule opponentRule = ownerType == PlayerType.Player ? enemyCardGameRule : cardGameRule;
        return new EffectActivationContext(
            ownerType,
            sourceCard,
            playerBattleZoneCards,
            enemyBattleZoneCards,
            CollectHandControllers(cardGameRule),
            CollectHandControllers(enemyCardGameRule),
            isOwnerTurn: ownerType == currentPlayerType,
            mountHostUnit: hostUnit,
            mountedPilot: pilot,
            observedCards: GetActiveObservedCardsForActivation(),
            ownerTrashCardIds: ownerRule != null ? ownerRule.GetTrashCardIds() : null,
            opponentTrashCardIds: opponentRule != null ? opponentRule.GetTrashCardIds() : null,
            priorChainDealtDamage: GetEffectChainDealtDamage(),
            ownerHasDeployedBase: HasOwnerBaseOrExForActivation(ownerType),
            opponentHasDeployedBase: HasOpponentActiveBaseLayer(ownerType),
            ownerDeployedBase: GetDeployedBaseForRuleSide(ToRuleSide(ownerType)));
    }

    private void RefreshAllHandsConditionalOnHandAuto()
    {
        RefreshHandConditionalOnHandAuto(PlayerType.Player);
        RefreshHandConditionalOnHandAuto(PlayerType.Enemy);
        RefreshConditionalFieldSelfStatPassives();
    }

    private void RefreshHandConditionalOnHandAuto(PlayerType side)
    {
        CardGameRule rule = side == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        RectTransform hand = rule?.HandScrollContent;
        if (hand == null)
        {
            return;
        }

        for (int i = 0; i < hand.childCount; i++)
        {
            CardController cc = hand.GetChild(i).GetComponent<CardController>();
            ApplyConditionalOnHandAutoPassiveToCard(cc, side);
        }
    }

    private static string MakeOnHandAutoPassiveSourceKey(CardController handCard, int timedBlockIndex)
    {
        return $"OnHandAutoPassive:{handCard.GetEntityId()}:{timedBlockIndex}";
    }

    private void ApplyConditionalOnHandAutoPassiveToCard(CardController cc, PlayerType ownerType)
    {
        if (cc == null || cc.Data == null || cc.Data.timedEffects == null)
        {
            return;
        }

        EffectActivationContext activationContext = BuildActivationContext(ownerType, cc);
        for (int bi = 0; bi < cc.Data.timedEffects.Count; bi++)
        {
            TimedEffectData timed = cc.Data.timedEffects[bi];
            if (timed == null || !timed.HasResolvedEffects())
            {
                continue;
            }

            if (!timed.IsHandConditionalPassiveBlock())
            {
                continue;
            }

            string key = MakeOnHandAutoPassiveSourceKey(cc, bi);
            cc.RemoveStatModifiersBySource(key);
            if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, activationContext))
            {
                continue;
            }

            IReadOnlyList<EffectData> resolvedHandPassive = timed.GetResolvedEffects();
            for (int ei = 0; ei < resolvedHandPassive.Count; ei++)
            {
                EffectData effect = resolvedHandPassive[ei];
                if (effect == null)
                {
                    continue;
                }

                ApplyEffectForOnHandAuto(cc, ownerType, effect, key);
            }
        }
    }

    private bool IsCardInOwnerHand(CardController card, PlayerType ownerType)
    {
        CardGameRule rule = ownerType == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        return rule != null
            && rule.HandScrollContent != null
            && card.transform.IsChildOf(rule.HandScrollContent);
    }

    private void TriggerCardEffects(CardController sourceCard, PlayerType ownerType, EffectTiming timing)
    {
        if (ShouldSkipAutomaticEffectsInTestPlay())
        {
            return;
        }

        if (sourceCard == null || sourceCard.Data == null || sourceCard.Data.timedEffects == null)
        {
            return;
        }

        if (timing == EffectTiming.OnPlayed)
        {
            TriggerOnPlayedEffects(sourceCard, ownerType, null);
            return;
        }

        if (timing == EffectTiming.OnDestroyed || timing == EffectTiming.OnUnitDestroyed)
        {
            RunOrDeferOnDestroyedEffects(sourceCard, ownerType, null);
            return;
        }

        if (timing == EffectTiming.OnEnemyUnitDestroyed)
        {
            return;
        }

        if (timing == EffectTiming.OnObservedUnitTrigger)
        {
            return;
        }

        if (timing == EffectTiming.OnPilotMounted || timing == EffectTiming.OnLink)
        {
            return;
        }

        if (timing == EffectTiming.OnAllyUnitRestedByOpponentEffect
            || timing == EffectTiming.OnAllyUnitTookEffectDamage
            || timing == EffectTiming.OnThisUnitTookEffectDamage
            || timing == EffectTiming.OnThisUnitActivatedByEffect
            || timing == EffectTiming.OnEffectDamageTakenFromOpponent
            || timing == EffectTiming.OnAllyUnitDamagedByOpponent
            || timing == EffectTiming.OnThisUnitReceivesDamageFromOpponent)
        {
            return;
        }

        EffectActivationContext activationContext = timing == EffectTiming.OnAttack
            ? BuildOnAttackActivationContext(ownerType, sourceCard)
            : BuildActivationContext(ownerType, sourceCard);

        for (int i = 0; i < sourceCard.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = sourceCard.Data.timedEffects[i];
            if (timed == null || timed.timing != timing || !timed.HasResolvedEffects())
            {
                continue;
            }

            if (timed.IsFieldOwnerTurnSelfStatPassiveBlock())
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, activationContext))
            {
                continue;
            }

            IReadOnlyList<EffectData> resolvedTimed = timed.GetResolvedEffects();
            for (int j = 0; j < resolvedTimed.Count; j++)
            {
                EffectData effect = resolvedTimed[j];
                if (effect == null)
                {
                    continue;
                }
                if (timing == EffectTiming.OnAttack && effect.target.IsOpponentUnitTarget())
                {
                    // Enemy unit target effects are resolved before attack target decision.
                    continue;
                }

                // Self AP バフ（ザクⅡ等）は strike 加算専用。ここで Apply すると盤面に残る。
                if (timing == EffectTiming.OnAttack
                    && (effect.type == EffectType.Buff || effect.type == EffectType.Debuff)
                    && effect.target == TargetType.Self)
                {
                    continue;
                }

                // 非戦闘 OnAttack（除外→シールドダメージ等）はプレコンバットチェーン専任。
                // ここでの再適用は観測リークにより「除外なしダメージ」が他ユニット／翌ターンへ残る。
                if (timing == EffectTiming.OnAttack && IsOnAttackNonCombatEffect(effect))
                {
                    continue;
                }

                // トラッシュ返却チェーン（Return→Activate→FirstStrike）は専用経路のみ。
                if (timing == EffectTiming.OnAttack
                    && TimedBlockContainsReturnFromTrash(timed)
                    && (effect.type == EffectType.ReturnFromTrashToDeckAndShuffle
                        || effect.type == EffectType.Activate
                        || effect.type == EffectType.FirstStrike))
                {
                    continue;
                }

                if (effect.requireChainObservationContext && !HasEffectChainObservation)
                {
                    continue;
                }

                if (effect.HasEffectActivationConditions()
                    && !EffectActivationEvaluator.AreAllConditionsMet(
                        effect.effectActivationConditions,
                        activationContext))
                {
                    continue;
                }

                if (EffectRequiresManualUnitSelection(effect))
                {
                    continue;
                }

                ApplyEffect(sourceCard, ownerType, effect);
            }
        }
    }

    /// <summary>パイロット搭乗時（OnPilotMounted）。ユニット／パイロット双方にあれば順番選択 UI。</summary>
    private void TriggerOnPilotMountedEffects(
        CardController hostUnit,
        CardController pilot,
        PlayerType ownerType,
        System.Action onComplete)
    {
        if (hostUnit == null || pilot == null || hostUnit.Data == null || pilot.Data == null)
        {
            onComplete?.Invoke();
            return;
        }

        UnitLinkExtensions.ResolveOnPilotMountedExecutionPlan(
            hostUnit.Data,
            out bool resolveUnit,
            out bool resolvePilot,
            out _);

        List<TimedEffectData> unitBlocks = resolveUnit
            ? CollectMountTimedBlocks(hostUnit, ownerType, hostUnit, pilot, EffectTiming.OnPilotMounted)
            : new List<TimedEffectData>();
        List<TimedEffectData> pilotBlocks = resolvePilot
            ? CollectMountTimedBlocks(pilot, ownerType, hostUnit, pilot, EffectTiming.OnPilotMounted)
            : new List<TimedEffectData>();

        if (resolvePilot && pilot.Data.id == 1000648)
        {
            ApplySt11011SetBuff(hostUnit, pilot, ownerType);
            // ST11-011のデータ定義ブロックは専用処理と二重適用しない。
            pilotBlocks.Clear();
        }

        void FinishAllyPilotMountWatchAndComplete()
        {
            NotifyAllyPilotMounted(ownerType, hostUnit, pilot, () =>
            {
                RefreshAllFieldOwnerTurnPassives();
            onComplete?.Invoke();
            });
        }

        if (unitBlocks.Count == 0 && pilotBlocks.Count == 0)
        {
            FinishAllyPilotMountWatchAndComplete();
            return;
        }

        Debug.Log(
            $"[OnPilotMounted] 開始: {pilot.Data.cardName} → {hostUnit.Data.cardName} "
            + $"source:{hostUnit.Data.pilotMountOnPilotMountedSource} "
            + $"unitBlocks:{unitBlocks.Count} pilotBlocks:{pilotBlocks.Count}");

        void FinishPilotMountChain()
        {
            _pilotMountEffectHostUnit = null;
            EndEffectChainObservationScope();
            FinishAllyPilotMountWatchAndComplete();
        }

        _pilotMountEffectHostUnit = hostUnit;
        BeginEffectChainObservationScope();
        ResolveUnitPilotEffectOrder(
            ownerType,
            hostUnit,
            pilot,
            unitBlocks,
            pilotBlocks,
            hostUnit.Data,
            ordered =>
            {
                if (ordered == null || ordered.Count == 0)
                {
                    FinishPilotMountChain();
                    return;
                }

                RunOrderedUnitPilotEffectEntries(
                    ownerType,
                    ordered,
                    0,
                    hostUnit,
                    pilot,
                    FinishPilotMountChain);
            });
    }

    private void ApplySt11011SetBuff(
        CardController hostUnit,
        CardController pilot,
        PlayerType ownerType)
    {
        HashSet<CardController> uniqueTargets = new HashSet<CardController>();
        List<CardController> ownerZone =
            ownerType == PlayerType.Player ? playerBattleZoneCards : enemyBattleZoneCards;
        if (ownerZone != null)
        {
            for (int i = 0; i < ownerZone.Count; i++)
            {
                uniqueTargets.Add(ownerZone[i]);
            }
        }

        uniqueTargets.Add(hostUnit);
        CardGameRule ownerRule = ownerType == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        if (ownerRule?.PlayerDeployPanel != null)
        {
            CardController[] fieldCards =
                ownerRule.PlayerDeployPanel.GetComponentsInChildren<CardController>(true);
            for (int i = 0; i < fieldCards.Length; i++)
            {
                uniqueTargets.Add(fieldCards[i]);
            }
        }

        List<CardController> aquaticUnits = new List<CardController>();
        foreach (CardController unit in uniqueTargets)
        {
            if (unit == null
                || unit.Data == null
                || !unit.Data.IsUnitLike()
                || unit.CurrentHp <= 0
                || !unit.HasFeatureId(76))
            {
                continue;
            }

            aquaticUnits.Add(unit);
        }

        EffectData buff = new EffectData
        {
            type = EffectType.Buff,
            value = 1,
            target = TargetType.AllyAllUnits,
            statTarget = EffectStatTarget.AP,
            duration = EffectDuration.UntilEndOfTurn
        };
        ApplyEffectToSpecificTargets(pilot, ownerType, buff, aquaticUnits);
        Debug.Log($"[ST11-011] セット時〔水中〕AP+1 targets:{aquaticUnits.Count}");
    }

    /// <summary>Link 条件を満たす搭乗時（OnLink）。双方にあれば順番選択 UI。</summary>
    private void TriggerOnLinkEffects(
        CardController hostUnit,
        CardController pilot,
        PlayerType ownerType,
        System.Action onComplete)
    {
        if (hostUnit == null || pilot == null || hostUnit.Data == null || pilot.Data == null)
        {
            onComplete?.Invoke();
            return;
        }

        if (!UnitLinkExtensions.HasValidLinkPilot(hostUnit.Data, pilot))
        {
            onComplete?.Invoke();
            return;
        }

        UnitLinkExtensions.ResolveOnPilotMountedExecutionPlan(
            hostUnit.Data,
            out bool resolveUnit,
            out bool resolvePilot,
            out _);

        List<TimedEffectData> unitBlocks = resolveUnit
            ? CollectMountTimedBlocks(hostUnit, ownerType, hostUnit, pilot, EffectTiming.OnLink)
            : new List<TimedEffectData>();
        List<TimedEffectData> pilotBlocks = resolvePilot
            ? CollectMountTimedBlocks(pilot, ownerType, hostUnit, pilot, EffectTiming.OnLink)
            : new List<TimedEffectData>();

        if (unitBlocks.Count == 0 && pilotBlocks.Count == 0)
        {
            RefreshAllFieldOwnerTurnPassives();
            NotifyAllyUnitLinked(ownerType, hostUnit, pilot, onComplete);
            return;
        }

        Debug.Log(
            $"[OnLink] 開始: {pilot.Data.cardName} → {hostUnit.Data.cardName} "
            + $"source:{hostUnit.Data.pilotMountOnPilotMountedSource} "
            + $"unitBlocks:{unitBlocks.Count} pilotBlocks:{pilotBlocks.Count}");

        void FinishOnLinkChain()
        {
            _pilotMountEffectHostUnit = null;
            EndEffectChainObservationScope();
            RefreshAllFieldOwnerTurnPassives();
            NotifyAllyUnitLinked(ownerType, hostUnit, pilot, onComplete);
        }

        _pilotMountEffectHostUnit = hostUnit;
        BeginEffectChainObservationScope();
        ResolveUnitPilotEffectOrder(
            ownerType,
            hostUnit,
            pilot,
            unitBlocks,
            pilotBlocks,
            hostUnit.Data,
            ordered =>
            {
                if (ordered == null || ordered.Count == 0)
                {
                    FinishOnLinkChain();
                    return;
                }

                RunOrderedUnitPilotEffectEntries(
                    ownerType,
                    ordered,
                    0,
                    hostUnit,
                    pilot,
                    FinishOnLinkChain);
            });
    }

    private List<TimedEffectData> CollectMountTimedBlocks(
        CardController sourceCard,
        PlayerType ownerType,
        CardController hostUnit,
        CardController pilot,
        EffectTiming mountTiming)
    {
        List<TimedEffectData> blocks = new List<TimedEffectData>();
        if (sourceCard == null || sourceCard.Data == null || sourceCard.Data.timedEffects == null)
        {
            return blocks;
        }

        EffectActivationContext activationContext =
            BuildPilotMountActivationContext(ownerType, sourceCard, hostUnit, pilot);
        string timingLabel = mountTiming == EffectTiming.OnLink ? "OnLink" : "OnPilotMounted";
        for (int i = 0; i < sourceCard.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = sourceCard.Data.timedEffects[i];
            if (timed == null || !IsMountResolutionBlock(timed, mountTiming))
            {
                continue;
            }

            if (timed.oncePerTurn && HasUsedPaidActivationThisTurn(ownerType, sourceCard, i))
            {
                continue;
            }

            if (mountTiming == EffectTiming.OnPilotMounted
                && (timed.IsFieldOwnerTurnStatPassiveBlock()
                    || timed.IsFieldNotOwnerTurnStatPassiveBlock()
                    || timed.MatchesOwnerTurnMountFieldPassivePattern()
                    || timed.IsDuringLinkAllyFieldStatPassiveBlock()))
            {
                continue;
            }

            // 【リンク中】Self ステータスは搭乗時ワンショットにせず RefreshDuringLinkSelfStatPassives で維持する。
            if (timed.IsDuringLinkSelfStatPassiveBlock()
                || timed.HasDistinctTrashPilotOrCommandNameValueScale())
            {
                continue;
            }

            if (!timed.ShouldDeferActivationToRunTime()
                && !EffectActivationEvaluator.AreTimedConditionsMet(timed, activationContext))
            {
                Debug.Log(
                    $"[{timingLabel}] 条件未達: {sourceCard.Data.cardName}(id:{sourceCard.Data.id}) block:{i}");
                continue;
            }

            blocks.Add(timed);
        }

        return blocks;
    }

    private static bool IsMountResolutionBlock(TimedEffectData timed, EffectTiming mountTiming)
    {
        return mountTiming == EffectTiming.OnLink
            ? timed.IsOnLinkResolutionBlock()
            : timed.IsOnPilotMountedResolutionBlock();
    }

    private void RunMountTimedBlocks(
        CardController sourceCard,
        PlayerType ownerType,
        List<TimedEffectData> blocks,
        int blockIndex,
        System.Action onComplete,
        CardController mountHostUnit = null,
        CardController mountPilot = null)
    {
        if (blocks == null || blockIndex >= blocks.Count)
        {
            onComplete?.Invoke();
            return;
        }

        TimedEffectData block = blocks[blockIndex];
        if (block.IsFieldOwnerTurnStatPassiveBlock()
            || block.IsFieldNotOwnerTurnStatPassiveBlock()
            || block.MatchesOwnerTurnMountFieldPassivePattern()
            || block.IsDuringLinkAllyFieldStatPassiveBlock())
        {
            RunMountTimedBlocks(
                sourceCard,
                ownerType,
                blocks,
                blockIndex + 1,
                onComplete,
                mountHostUnit,
                mountPilot);
            return;
        }

        EffectActivationContext activationContext = mountHostUnit != null || mountPilot != null
            ? BuildPilotMountActivationContext(ownerType, sourceCard, mountHostUnit ?? sourceCard, mountPilot)
            : BuildActivationContext(ownerType, sourceCard);
        if (!CanRunTimedBlockAtChainTime(block, activationContext, "MountChain"))
        {
            RunMountTimedBlocks(
                sourceCard,
                ownerType,
                blocks,
                blockIndex + 1,
                onComplete,
                mountHostUnit,
                mountPilot);
            return;
        }

        if (block.oncePerTurn && sourceCard.Data.timedEffects != null)
        {
            int timedIndex = sourceCard.Data.timedEffects.IndexOf(block);
            if (timedIndex >= 0)
            {
                if (HasUsedPaidActivationThisTurn(ownerType, sourceCard, timedIndex))
                {
                    RunMountTimedBlocks(
                        sourceCard,
                        ownerType,
                        blocks,
                        blockIndex + 1,
                        onComplete,
                        mountHostUnit,
                        mountPilot);
                    return;
                }

                MarkPaidActivationUsedThisTurn(ownerType, sourceCard, timedIndex);
            }
        }

        TryExecuteOnPlayedEffectChain(
            sourceCard,
            ownerType,
            block.GetResolvedEffects(),
            0,
            () => RunMountTimedBlocks(
                sourceCard,
                ownerType,
                blocks,
                blockIndex + 1,
                onComplete,
                mountHostUnit,
                mountPilot));
    }

    private bool IsOnPlayedEffectResolving => _onPlayedEffectResolveDepth > 0;

    /// <summary>場に出した時（OnPlayed）。条件付きブロック内の効果を順に解決し、敵ユニット選択が必要なら UI を出す。</summary>
    private void TriggerOnPlayedEffects(CardController sourceCard, PlayerType ownerType, System.Action onComplete)
    {
        _onPlayedEffectResolveDepth++;
        System.Action finish = () =>
        {
            if (_onPlayedEffectResolveDepth > 0)
            {
                _onPlayedEffectResolveDepth--;
            }

            onComplete?.Invoke();
        };

        bool skipNonLookAutosInTestPlay = ShouldSkipAutomaticEffectsInTestPlay();

        // ST12-001【配備時】はカードデータの汎用対象解決を介さず、ベース領域へ直接解決する。
        // 配備ベース／EXベースがなければ不発。ユニットとシールドには波及しない。
        if (sourceCard?.Data?.id == 1000654)
        {
            if (skipNonLookAutosInTestPlay)
            {
                finish();
                return;
            }

            Gundam2024RuleScript.PlayerSide targetSide =
                ToRuleSide(ownerType == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player);
            if (!ApplyEffectDamageToBaseAreaOnly(targetSide, 5, sourceCard))
            {
                Debug.Log("[ST12-001] 相手に配備ベースもEXベースもないため、配備時5ダメージをスキップ。");
            }

            finish();
            return;
        }

        if (sourceCard == null || sourceCard.Data == null || sourceCard.Data.timedEffects == null)
        {
            finish();
            return;
        }

        EffectActivationContext activationContext = BuildActivationContext(ownerType, sourceCard);
        List<TimedEffectData> blocks = new List<TimedEffectData>();
        for (int i = 0; i < sourceCard.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = sourceCard.Data.timedEffects[i];
            if (timed == null || !timed.IsOnFieldPlayedResolutionBlock())
            {
                continue;
            }

            // TestPlay は自動効果を抑止するが、山札 Look は確認のため解決する。
            if (skipNonLookAutosInTestPlay && !timed.ContainsLookEffect())
            {
                continue;
            }

            if (!timed.ShouldDeferActivationToRunTime()
                && !EffectActivationEvaluator.AreTimedConditionsMet(timed, activationContext))
            {
                Debug.Log(
                    $"[OnPlayed] 条件未達のためスキップ: {sourceCard.Data.cardName}(id:{sourceCard.Data.id}) block:{i}");
                continue;
            }

            blocks.Add(timed);
        }

        if (blocks.Count == 0)
        {
            Debug.Log(
                $"[OnPlayed] 解決対象ブロックなし: {sourceCard.Data.cardName}(id:{sourceCard.Data.id}) "
                + $"(手札パッシブ専用・効果未設定・発動条件未達のいずれか)");
            finish();
            return;
        }

        Debug.Log(
            $"[OnPlayed] 開始: {sourceCard.Data.cardName}(id:{sourceCard.Data.id}) blocks:{blocks.Count}");
        BeginEffectChainObservationScope();
        RunOnPlayedTimedBlocks(sourceCard, ownerType, blocks, 0, () =>
        {
            EndEffectChainObservationScope();
            finish();
        });
    }

    /// <summary>破壊時（OnDestroyed / OnUnitDestroyed）。条件付きブロック内の効果を順に解決する。
    /// 自分／相手ターン・アクションステップ中など、破壊が発生したタイミングを問わず実行する。</summary>
    private void TriggerOnDestroyedEffects(
        CardController sourceCard,
        PlayerType ownerType,
        System.Action onComplete,
        CardController destroyedBy = null)
    {
        List<TimedEffectData> blocks = CollectOnDestroyedTimedBlocks(sourceCard, ownerType, destroyedBy);
        if (blocks.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        Debug.Log(
            $"[OnDestroyed] 開始: {sourceCard.Data.cardName}(id:{sourceCard.Data.id}) blocks:{blocks.Count} "
            + $"owner:{ownerType} turn:{currentPlayerType} phase:{currentPhase} "
            + $"destroyedBy:{(destroyedBy != null && destroyedBy.Data != null ? destroyedBy.Data.cardName : "-")}");
        RunOnDestroyedTimedBlocks(sourceCard, ownerType, blocks, 0, onComplete);
    }

    private List<TimedEffectData> CollectOnDestroyedTimedBlocks(
        CardController sourceCard,
        PlayerType ownerType,
        CardController destroyedBy = null,
        CardController detachedMountedPilot = null,
        CardController destroyedHostUnit = null,
        bool destroyedUnitWasLinkedHint = false)
    {
        List<TimedEffectData> blocks = new List<TimedEffectData>();
        if (sourceCard == null || sourceCard.Data == null || sourceCard.Data.timedEffects == null)
        {
            return blocks;
        }

        // 枠上にいるユニットが一覧から落ちていると「このユニット以外の〔特徴〕ユニット」を見落とす。
        AbsorbDeployedFieldUnitsIntoBattleZoneLists();

        // GD06-129 フィフス・ルナ：シールドが1枚以上残っているときのみ Axis トークンを配備する。
        if (sourceCard.Data.id == FifthLunaCardId)
        {
            CardGameRule lunaOwnerRule = ownerType == PlayerType.Player ? cardGameRule : enemyCardGameRule;
            if (lunaOwnerRule == null || lunaOwnerRule.GetShieldZoneCardCount() <= 0)
            {
                Debug.Log(
                    $"[GD06-129] シールドが無いため破壊時の Axis トークン配備をスキップ owner:{ownerType}");
                return blocks;
            }
        }

        // ST12-009【破壊時】：どちらかのプレイヤーのシールドが3枚以下の場合のみ解決する。
        if (sourceCard.Data.id == 1000662)
        {
            int playerShields = cardGameRule != null ? cardGameRule.GetShieldZoneCardCount() : int.MaxValue;
            int enemyShields = enemyCardGameRule != null ? enemyCardGameRule.GetShieldZoneCardCount() : int.MaxValue;
            if (playerShields > 3 && enemyShields > 3)
            {
                Debug.Log(
                    $"[ST12-009] 双方のシールドが4枚以上のため破壊時効果をスキップ "
                    + $"(Player:{playerShields} Enemy:{enemyShields})");
                return blocks;
            }
        }

        EffectActivationContext activationContext = BuildOnDestroyedActivationContext(
            ownerType,
            sourceCard,
            destroyedBy,
            detachedMountedPilot,
            destroyedHostUnit,
            destroyedUnitWasLinkedHint);
        for (int i = 0; i < sourceCard.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = sourceCard.Data.timedEffects[i];
            if (timed == null || !timed.IsOnUnitDestroyedResolutionBlock())
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, activationContext))
            {
                Debug.Log(
                    $"[OnDestroyed] 条件未達のためスキップ: {sourceCard.Data.cardName}(id:{sourceCard.Data.id}) block:{i}");
                continue;
            }

            blocks.Add(timed);
        }

        return blocks;
    }

    private EffectActivationContext BuildOnDestroyedActivationContext(
        PlayerType ownerType,
        CardController sourceCard,
        CardController destroyedBy,
        CardController detachedMountedPilot = null,
        CardController destroyedHostUnit = null,
        bool destroyedUnitWasLinkedHint = false)
    {
        bool hasDestroyerOwner = false;
        PlayerType destroyerOwner = default;
        if (destroyedBy != null)
        {
            destroyerOwner = ResolveCardOwner(destroyedBy.transform);
            hasDestroyerOwner = true;
        }

        CardController mountHost = null;
        CardController mountedPilot = detachedMountedPilot;
        if (sourceCard != null && sourceCard.Data != null && sourceCard.Data.IsUnitLike())
        {
            mountHost = sourceCard;
            if (mountedPilot == null)
            {
                mountedPilot = sourceCard.MountedPilot;
            }
        }
        else if (sourceCard != null && sourceCard.Data != null && sourceCard.Data.IsPilot())
        {
            mountedPilot = sourceCard;
            if (sourceCard.MountedUnit != null
                && sourceCard.MountedUnit.Data != null
                && sourceCard.MountedUnit.Data.IsUnitLike())
            {
                mountHost = sourceCard.MountedUnit;
            }
            else if (destroyedHostUnit != null
                && destroyedHostUnit.Data != null
                && destroyedHostUnit.Data.IsUnitLike())
            {
                mountHost = destroyedHostUnit;
            }
        }

        bool destroyedUnitWasLinked = destroyedUnitWasLinkedHint
            || (mountHost != null
                && mountHost.Data != null
                && mountedPilot != null
                && mountedPilot.Data != null
                && UnitLinkExtensions.HasValidLinkPilot(mountHost.Data, mountedPilot));

        // 【リンク中】【破壊時】の「EXリソースがないなら」は、破壊解決時点の枚数で判定する。
        // 未設定(-1)のままだと条件が常に不成立になる（GD04-086 ガルマ・ザビ）。
        Gundam2024RuleScript.PlayerState ownerState = null;
        if (gundamRule != null)
        {
            ownerState = ownerType == PlayerType.Player ? gundamRule.Player : gundamRule.Enemy;
        }

        return new EffectActivationContext(
            ownerType,
            sourceCard,
            playerBattleZoneCards,
            enemyBattleZoneCards,
            CollectHandControllers(cardGameRule),
            CollectHandControllers(enemyCardGameRule),
            isOwnerTurn: ResolveDestroyDeclaredDuringOwnerTurn(sourceCard, ownerType),
            mountHostUnit: mountHost,
            mountedPilot: mountedPilot,
            observedCards: GetActiveObservedCardsForActivation(),
            ownerTrashCardIds: CopyTrashIdsIncludingPendingDestroyed(
                cardGameRule != null ? cardGameRule.GetTrashCardIds() : null,
                sourceCard,
                ownerType == PlayerType.Player),
            opponentTrashCardIds: CopyTrashIdsIncludingPendingDestroyed(
                enemyCardGameRule != null ? enemyCardGameRule.GetTrashCardIds() : null,
                sourceCard,
                ownerType == PlayerType.Enemy),
            priorChainDealtDamage: GetEffectChainDealtDamage(),
            destroyingCard: destroyedBy,
            hasDestroyingCardOwner: hasDestroyerOwner,
            destroyingCardOwner: destroyerOwner,
            destroyedUnitWasLinked: destroyedUnitWasLinked,
            ownerHasDeployedBase: HasOwnerBaseOrExForActivation(ownerType),
            opponentHasDeployedBase: HasOpponentActiveBaseLayer(ownerType),
            ownerExResource: ownerState != null ? ownerState.TotalExResource : -1,
            ownerDeployedBase: GetDeployedBaseForRuleSide(ToRuleSide(ownerType)));
    }

    /// <summary>
    /// 【破壊時】解決時点ではまだ FinishSendCardToTrash 前のため、破壊中のカードをトラッシュ枚数に含める。
    /// バエル等「トラッシュに〔特徴〕がN枚以上」は、破壊された自身も数える。
    /// </summary>
    private static List<int> CopyTrashIdsIncludingPendingDestroyed(
        IReadOnlyList<int> trashIds,
        CardController pendingDestroyed,
        bool includePending)
    {
        List<int> result = trashIds != null ? new List<int>(trashIds) : new List<int>();
        if (!includePending || pendingDestroyed == null || pendingDestroyed.Data == null)
        {
            return result;
        }

        int cardId = pendingDestroyed.Data.id;
        if (cardId > 0)
        {
            result.Add(cardId);
        }

        return result;
    }

    private void RunOnDestroyedTimedBlocks(
        CardController sourceCard,
        PlayerType ownerType,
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
        TryExecuteOnDestroyedEffectChain(
            sourceCard,
            ownerType,
            block.GetResolvedEffects(),
            0,
            () => RunOnDestroyedTimedBlocks(sourceCard, ownerType, blocks, blockIndex + 1, onComplete));
    }

    private void TryExecuteOnDestroyedEffectChain(
        CardController sourceCard,
        PlayerType ownerType,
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
            TryExecuteOnDestroyedEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
            return;
        }

        if (effect.type == EffectType.AddFromTrashToHand)
        {
            // 回収できた場合だけ後続の「手札を1枚捨てる」へ進む。
            // 選択UIにはキャンセル操作がないため、候補がある場合は必ず1枚選択する。
            if (CollectAddFromTrashToHandCandidates(ownerType, effect).Count == 0)
            {
                Debug.Log(
                    $"[OnDestroyed] AddFromTrashToHand 候補なし。後続効果を中止 "
                    + $"(cardId:{sourceCard?.Data?.id})");
                onDone?.Invoke();
                return;
            }

            ApplyAddFromTrashToHandEffect(
                sourceCard,
                ownerType,
                effect,
                () => TryExecuteOnDestroyedEffectChain(sourceCard, ownerType, effects, index + 1, onDone));
            return;
        }

        if (EffectRequiresManualHandSelection(effect))
        {
            TryExecuteManualHandSelectionEffect(
                sourceCard,
                ownerType,
                effect,
                success =>
                {
                    if (!success && effect.abortRemainingChainOnSkip)
                    {
                        onDone?.Invoke();
                        return;
                    }

                    TryExecuteOnDestroyedEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                });
            return;
        }

        if (effect.type == EffectType.ReturnMountedPilotToHand)
        {
            ApplyReturnMountedPilotToHandEffect(sourceCard, ownerType, effect);
            TryExecuteOnDestroyedEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
            return;
        }

        if (EffectRequiresManualUnitSelection(effect))
        {
            List<CardController> candidates = ResolveSelectableEffectTargets(sourceCard, ownerType, effect);
            FilterOutUnitsPendingSendToTrash(candidates);
            if (candidates.Count == 0)
            {
                TryExecuteOnDestroyedEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                return;
            }

            if (ownerType == PlayerType.Enemy)
            {
                EnemyAiEffectPickContext pickCtx = BuildEnemyAiEffectPickContext(ownerType, sourceCard, null, null);
                CardController picked = PickEnemyAiEffectTarget(effect, pickCtx, candidates);
                if (picked != null)
                {
                    ApplyEffectToSpecificTargets(sourceCard, ownerType, effect, new List<CardController> { picked });
                }

                TryExecuteOnDestroyedEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                return;
            }

            OpenManualUnitTargetSelectionUI(
                sourceCard,
                ownerType,
                effect,
                candidates,
                null,
                picked =>
                {
                    if (picked != null)
                    {
                        ApplyEffectToSpecificTargets(
                            sourceCard,
                            ownerType,
                            effect,
                            new List<CardController> { picked });
                    }

                    // オンライン: 対象選択が終わったら待機中の相手 effectthink を早めに解除し得るよう通知
                    // （Look OK と同様。完了はチェーン終了時にも送るが二重送信はガード済み）
                    NotifyOnlineOnDestroyedPlayerAcknowledged();

            TryExecuteOnDestroyedEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                });
            return;
        }

        ApplyEffectRespectingLookAsync(
            sourceCard,
            ownerType,
            effect,
            () => TryExecuteOnDestroyedEffectChain(sourceCard, ownerType, effects, index + 1, onDone));
    }

    /// <summary>
    /// このカードが敵ユニットを破壊した時。
    /// キル元ユニット本体および搭乗パイロットの OnEnemyUnitDestroyed を解決する
    /// （戦闘ダメージ破壊・エフェクトバトル破壊の双方。効果適用元は常にキル元ユニット＝Self はペア本体）。
    /// </summary>
    private void TriggerOnEnemyUnitDestroyedEffects(
        CardController destroyedUnit,
        PlayerType destroyedOwner,
        CardController destroyedBy,
        bool destroyedByBattleDamage,
        bool destroyedByEffectDamage,
        bool destroyedUnitWasLinked,
        CardData destroyedUnitMountedPilotData,
        System.Action onComplete)
    {
        if (!TryResolveEnemyUnitKillContext(destroyedUnit, destroyedOwner, destroyedBy, out CardController killer, out PlayerType killerOwner))
        {
            onComplete?.Invoke();
            return;
        }

        if (TryResolveArmedLibraAfterPilotBattleKill(
            killer,
            killerOwner,
            destroyedByBattleDamage,
            () => TriggerOnEnemyUnitDestroyedEffects(
                destroyedUnit,
                destroyedOwner,
                destroyedBy,
                destroyedByBattleDamage,
                destroyedByEffectDamage,
                destroyedUnitWasLinked,
                destroyedUnitMountedPilotData,
                onComplete)))
        {
            return;
        }

        // ST12-001 は戦闘または効果の「ダメージ」で破壊した場合のみ誘発する。
        if (killer?.Data?.id == 1000654
            && !destroyedByBattleDamage
            && !destroyedByEffectDamage)
        {
            onComplete?.Invoke();
            return;
        }

        if (killer?.Data?.id == 1000654
            && killerOwner == currentPlayerType
            && killer.MountedPilot?.Data != null
            && killer.MountedPilot.Data.IsPilot()
            && killer.MountedPilot.CurrentLevel >= 5)
        {
            EffectData epyonDamage = new EffectData
            {
                type = EffectType.Damage,
                value = 2,
                target = TargetType.EnemyAllUnits,
                selectionMode = EffectSelectionMode.Unset,
                targetUnitFilterStat = EffectTargetUnitFilterStat.AP,
                targetUnitStatCompareOp = EffectCompareOperator.LessOrEqual,
                targetUnitStatCompareValue = 5
            };
            ApplyEffect(killer, killerOwner, epyonDamage);
        }

        EffectActivationContext activationContext = new EffectActivationContext(
            killerOwner,
            killer,
            playerBattleZoneCards,
            enemyBattleZoneCards,
            CollectHandControllers(cardGameRule),
            CollectHandControllers(enemyCardGameRule),
            isOwnerTurn: killerOwner == currentPlayerType,
            mountHostUnit: killer,
            mountedPilot: killer.MountedPilot,
            observedCards: GetActiveObservedCardsForActivation(),
            ownerTrashCardIds: cardGameRule.GetTrashCardIds(),
            opponentTrashCardIds: enemyCardGameRule.GetTrashCardIds(),
            priorChainDealtDamage: GetEffectChainDealtDamage(),
            destroyingCard: destroyedBy,
            hasDestroyingCardOwner: true,
            destroyingCardOwner: killerOwner,
            destroyedByBattleDamage: destroyedByBattleDamage,
            destroyedByEffectDamage: destroyedByEffectDamage,
            sourceAttackingEnemyUnit: IsSourceAttackingEnemyUnit(killer, allowDestroyedDefender: true),
            destroyedUnitWasLinked: destroyedUnitWasLinked,
            sourceAttackingEnemyPlayer: IsSourceAttackingEnemyPlayer(killer),
            destroyedUnitMountedPilotData: destroyedUnitMountedPilotData);
        List<TimedEffectData> unitBlocks = new List<TimedEffectData>();
        List<TimedEffectData> pilotBlocks = new List<TimedEffectData>();
        AppendOnEnemyUnitDestroyedBlocks(killer, activationContext, unitBlocks);
        CardController killerPilot = killer.MountedPilot;
        if (killerPilot != null)
        {
            AppendOnEnemyUnitDestroyedBlocks(killerPilot, activationContext, pilotBlocks);
        }

        if (unitBlocks.Count == 0 && pilotBlocks.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        string pilotName = killerPilot?.Data != null ? killerPilot.Data.cardName : "-";
        Debug.Log(
            $"[OnEnemyUnitDestroyed] キル:{killer.Data.cardName}(id:{killer.Data.id}) pilot:{pilotName} "
            + $"→ 破壊:{destroyedUnit.Data.cardName}(id:{destroyedUnit.Data.id}) "
            + $"battleDmg:{destroyedByBattleDamage} linked:{destroyedUnitWasLinked} "
            + $"attackingEnemy:{activationContext.SourceAttackingEnemyUnit} "
            + $"unitBlocks:{unitBlocks.Count} pilotBlocks:{pilotBlocks.Count}");

        ResolveUnitPilotEffectOrder(
            killerOwner,
            killer,
            killerPilot,
            unitBlocks,
            pilotBlocks,
            killer.Data,
            ordered =>
            {
                if (ordered == null || ordered.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

                // パイロット効果も Self＝ホストユニットとして解決する
                RunOrderedOnEnemyUnitDestroyedEntries(killer, killerOwner, ordered, 0, onComplete);
            });
    }

    private void RunOrderedOnEnemyUnitDestroyedEntries(
        CardController killer,
        PlayerType killerOwner,
        List<UnitPilotEffectOrderEntry> ordered,
        int index,
        System.Action onComplete)
    {
        if (ordered == null || index >= ordered.Count)
        {
            onComplete?.Invoke();
            return;
        }

        UnitPilotEffectOrderEntry entry = ordered[index];
        if (entry == null || entry.Blocks == null || entry.Blocks.Count == 0)
        {
            RunOrderedOnEnemyUnitDestroyedEntries(killer, killerOwner, ordered, index + 1, onComplete);
            return;
        }

        RunOnEnemyUnitDestroyedTimedBlocks(
            killer,
            killerOwner,
            entry.Source,
            entry.Blocks,
            0,
            () => RunOrderedOnEnemyUnitDestroyedEntries(
                killer,
                killerOwner,
                ordered,
                index + 1,
                onComplete));
    }

    private void AppendOnEnemyUnitDestroyedBlocks(
        CardController effectSource,
        EffectActivationContext activationContext,
        List<TimedEffectData> blocks)
    {
        CardData data = effectSource?.Data;
        if (data?.timedEffects == null || blocks == null)
        {
            return;
        }

        // ST12-001 本体効果は TriggerOnEnemyUnitDestroyedEffects でダメージ破壊条件込みで直接解決する。
        if (data.id == 1000654)
        {
            return;
        }

        for (int i = 0; i < data.timedEffects.Count; i++)
        {
            TimedEffectData timed = data.timedEffects[i];
            if (timed == null || !timed.IsOnEnemyUnitDestroyedResolutionBlock())
            {
                continue;
            }

            if (timed.oncePerTurn && HasUsedPaidActivationThisTurn(activationContext.OwnerType, effectSource, i))
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, activationContext))
            {
                continue;
            }

            blocks.Add(timed);
        }
    }

    private void RunOnEnemyUnitDestroyedTimedBlocks(
        CardController sourceCard,
        PlayerType beneficiary,
        CardController effectOwner,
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
        if (block != null && block.oncePerTurn && effectOwner != null)
        {
            int timedIndex = IndexOfTimedEffectOnCard(effectOwner, block);
            if (timedIndex >= 0)
            {
                MarkPaidActivationUsedThisTurn(beneficiary, effectOwner, timedIndex);
            }
        }

        TryExecuteOnEnemyUnitDestroyedEffectChain(
            sourceCard,
            beneficiary,
            block.GetResolvedEffects(),
            0,
            () => RunOnEnemyUnitDestroyedTimedBlocks(
                sourceCard,
                beneficiary,
                effectOwner,
                blocks,
                blockIndex + 1,
                onComplete));
    }

    private void TryExecuteOnEnemyUnitDestroyedEffectChain(
        CardController sourceCard,
        PlayerType beneficiary,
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
            TryExecuteOnEnemyUnitDestroyedEffectChain(sourceCard, beneficiary, effects, index + 1, onDone);
            return;
        }

        if (effect.type == EffectType.AddFromTrashToHand)
        {
            if (CollectAddFromTrashToHandCandidates(beneficiary, effect).Count == 0)
            {
                TryExecuteOnEnemyUnitDestroyedEffectChain(sourceCard, beneficiary, effects, index + 1, onDone);
                return;
            }

            ApplyAddFromTrashToHandEffect(
                sourceCard,
                beneficiary,
                effect,
                () => TryExecuteOnEnemyUnitDestroyedEffectChain(sourceCard, beneficiary, effects, index + 1, onDone));
            return;
        }

        if (EffectRequiresManualUnitSelection(effect))
        {
            List<CardController> candidates = ResolveSelectableEffectTargets(sourceCard, beneficiary, effect);
            if (candidates.Count == 0)
            {
                TryExecuteOnEnemyUnitDestroyedEffectChain(sourceCard, beneficiary, effects, index + 1, onDone);
                return;
            }

            if (beneficiary == PlayerType.Enemy)
            {
                EnemyAiEffectPickContext pickCtx = BuildEnemyAiEffectPickContext(beneficiary, sourceCard, null, null);
                CardController picked = PickEnemyAiEffectTarget(effect, pickCtx, candidates);
                if (picked != null)
                {
                    ApplyEffectToSpecificTargets(sourceCard, beneficiary, effect, new List<CardController> { picked });
                }

                TryExecuteOnEnemyUnitDestroyedEffectChain(sourceCard, beneficiary, effects, index + 1, onDone);
                return;
            }

                bool abortRemainingOnSkip = effect.abortRemainingChainOnSkip;
                void ContinueAfterManual()
                {
                    TryExecuteOnEnemyUnitDestroyedEffectChain(
                        sourceCard, beneficiary, effects, index + 1, onDone);
                }

                void SkipManual()
                {
                    if (abortRemainingOnSkip)
                    {
                        onDone?.Invoke();
                    }
                    else
                    {
                        ContinueAfterManual();
                    }
                }

                void RunManualSelection()
                {
                    // 撃破時の回復は、自身を含む〔A-Laws〕など候補が複数でも選択 UI で選ぶ。
                    // ここで UI なし適用するとプレイヤー操作が拒否され、回復しない。
                    TryExecuteManualUnitSelectionEffect(
                        sourceCard,
                        beneficiary,
                        effect,
                        null,
                        ContinueAfterManual,
                        SkipManual);
                }

                if (effect.optionalPlayerConfirm)
                {
                    TryBeginOptionalConfirmedEffect(
                        sourceCard,
                        beneficiary,
                        effect,
                        onAccepted: RunManualSelection,
                        onDeclined: SkipManual);
                    return;
                }

                RunManualSelection();
            return;
        }

        ApplyEffectRespectingLookAsync(
            sourceCard,
            beneficiary,
            effect,
            () => TryExecuteOnEnemyUnitDestroyedEffectChain(sourceCard, beneficiary, effects, index + 1, onDone));
    }

    private void RunOnPlayedTimedBlocks(
        CardController sourceCard,
        PlayerType ownerType,
        List<TimedEffectData> blocks,
        int blockIndex,
        System.Action onComplete,
        EffectActivationContext activationContext = null)
    {
        if (blocks == null || blockIndex >= blocks.Count)
        {
            onComplete?.Invoke();
            return;
        }

        TimedEffectData block = blocks[blockIndex];
        // 配備監視等は MountHost / ObservedCards 付きコンテキストを渡す。
        // ここで作り直すと MountHostIsNotSource 等が落ちて効果が消える。
        EffectActivationContext ctx = activationContext ?? BuildActivationContext(ownerType, sourceCard);
        if (!CanRunTimedBlockAtChainTime(block, ctx, "OnPlayed"))
        {
            RunOnPlayedTimedBlocks(
                sourceCard,
                ownerType,
                blocks,
                blockIndex + 1,
                onComplete,
                activationContext);
            return;
        }

        TryExecuteOnPlayedEffectChain(
            sourceCard,
            ownerType,
            block.GetResolvedEffects(),
            0,
            () => RunOnPlayedTimedBlocks(
                sourceCard,
                ownerType,
                blocks,
                blockIndex + 1,
                onComplete,
                activationContext));
    }

    private void TryExecuteOnPlayedEffectChain(
        CardController sourceCard,
        PlayerType ownerType,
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
            TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
            return;
        }

        EffectActivationContext activationContext = BuildActivationContext(ownerType, sourceCard);
        if (!ShouldApplyChainedEffect(effect, activationContext, "EffectChain"))
        {
            TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
            return;
        }

        if (TryExecutePriorChainPickedTargetEffect(
            sourceCard,
            ownerType,
            effect,
            () => TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone)))
        {
            return;
        }

        if (effect.type == EffectType.DeployBase && effect.RequiresDeployBaseFromTrashSelection())
        {
            int baseMagnitude = ResolveEffectMagnitude(effect, ownerType, sourceCard);
            ApplyDeployBaseEffect(
                sourceCard,
                ownerType,
                effect,
                baseMagnitude > 0 ? baseMagnitude : 1,
                allowBurstSource: false,
                onComplete: () => TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone));
            return;
        }

        if (effect.type == EffectType.DeployUnit && effect.RequiresDeployUnitZoneSelection())
        {
            ApplyDeployUnitEffect(
                sourceCard,
                ownerType,
                effect,
                () => TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone));
            return;
        }

        if (effect.type == EffectType.ExileFromTrash)
        {
            bool abortRemainingOnSkip = ShouldAbortRemainingOnPlayedEffectsWhenSkipped(sourceCard, effect);
            ApplyExileFromTrashEffect(
                sourceCard,
                ownerType,
                effect,
                onComplete: () => TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone),
                onSkipped: () =>
                {
                    if (abortRemainingOnSkip)
                    {
                        onDone?.Invoke();
                    }
                    else
                    {
                        TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                    }
                });
            return;
        }

        if (effect.type == EffectType.AddFromTrashToHand)
        {
            if (CollectAddFromTrashToHandCandidates(ownerType, effect).Count == 0)
            {
                Debug.Log(
                    $"[OnPlayed] AddFromTrashToHand 候補なし。効果をスキップ "
                    + $"(cardId:{sourceCard?.Data?.id})");
                onDone?.Invoke();
                return;
            }

            ApplyAddFromTrashToHandEffect(
                sourceCard,
                ownerType,
                effect,
                onComplete: () => TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone),
                onSkipped: () =>
                {
                    if (effect.abortRemainingChainOnSkip)
                    {
                        onDone?.Invoke();
                        return;
                    }

                    TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                });
            return;
        }

        if (EffectRequiresManualHandSelection(effect))
        {
            TryExecuteManualHandSelectionEffect(
                sourceCard,
                ownerType,
                effect,
                succeeded =>
                {
                    // 「そうしたなら」：捨て札スキップ時は Look 等の後続を打ち切る（GD02-094 等）
                    if (!succeeded && effect.abortRemainingChainOnSkip)
                    {
                        Debug.Log(
                            "[OnPlayed] DiscardFromHand 未完了のため後続を打ち切り "
                            + $"(cardId:{sourceCard?.Data?.id})");
                        onDone?.Invoke();
                        return;
                    }

                    TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                });
            return;
        }

        if (effect.type == EffectType.ActivateObservedSpecialMoveCommandOnMain)
        {
            ApplyActivateObservedSpecialMoveCommandOnMain(
                sourceCard,
                ownerType,
                effect,
                () => TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone));
            return;
        }

        if (effect.type == EffectType.ActivateSelfOnMain)
        {
            ApplyActivateSelfOnMain(
                sourceCard,
                ownerType,
                () => TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone));
            return;
        }

        if (effect.type == EffectType.DestroyEnemyDeployedBase)
        {
            TryApplyDestroyEnemyDeployedBase(effect, ownerType);
            TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
            return;
        }

        if (effect.damageAllDeployedBases)
        {
            BeginOnlineEffectSyncBatch(ownerType);
            TryApplyDamageAllDeployedBases(effect, sourceCard, ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
            return;
        }

        if (EffectRequiresManualUnitSelection(effect))
        {
            bool abortRemainingOnSkip = ShouldAbortRemainingOnPlayedEffectsWhenSkipped(sourceCard, effect);
            if (TryBeginSelectEnemyBaseOrExDamage(
                    sourceCard,
                    ownerType,
                    effect,
                    () => TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone),
                    () =>
                    {
                        if (abortRemainingOnSkip)
                        {
                            onDone?.Invoke();
                        }
                        else
                        {
                            TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                        }
                    }))
            {
                return;
            }
            // AllyOtherUnit 等で候補0（例: 95Sazabi 自身しかいない）なら UI を出さず終了
            List<CardController> preCandidates = ResolveSelectableEffectTargets(sourceCard, ownerType, effect);
            if (preCandidates.Count == 0
                || ResolveManualSelectMaxCount(sourceCard, ownerType, effect, preCandidates.Count) <= 0)
            {
                if (abortRemainingOnSkip)
                {
                    onDone?.Invoke();
                }
                else
                {
                    TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                }
                return;
            }

            void RunManualSelection()
        {
            TryExecuteManualUnitSelectionEffect(
                sourceCard,
                ownerType,
                effect,
                null,
                    () => TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone),
                    () =>
                    {
                        if (abortRemainingOnSkip)
                        {
                            onDone?.Invoke();
                        }
                        else
                        {
                            TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                        }
                    });
            }

            if (effect.optionalPlayerConfirm)
            {
                TryBeginOptionalConfirmedEffect(
                    sourceCard,
                    ownerType,
                    effect,
                    onAccepted: RunManualSelection,
                    onDeclined: () =>
                    {
                        if (abortRemainingOnSkip)
                        {
                            onDone?.Invoke();
                        }
                        else
                        {
                            TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                        }
                    });
                return;
            }

            RunManualSelection();
            return;
        }

        if (IsFieldWideUnitDamageEffect(effect))
        {
            TryApplyFieldWideDamageWithPreviewAsync(
                sourceCard,
                ownerType,
                effect,
                () => TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone));
            return;
        }

        void ContinueAfterAutoApply()
        {
            if (ShouldAbortRemainingChainAfterManualUnitEffect(effect))
            {
                onDone?.Invoke();
                return;
            }

            TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
        }

        // Rest Self 等は選択 UI を出さないため、optionalPlayerConfirm をここで処理する（GD04-046）。
        if (effect.optionalPlayerConfirm)
        {
            TryBeginOptionalConfirmedEffect(
                sourceCard,
                ownerType,
                effect,
                onAccepted: () => ApplyEffectRespectingLookAsync(
                    sourceCard,
                    ownerType,
                    effect,
                    ContinueAfterAutoApply),
                onDeclined: () =>
                {
                    if (effect.abortRemainingChainOnSkip)
                    {
                        onDone?.Invoke();
                    }
                    else
                    {
                        TryExecuteOnPlayedEffectChain(sourceCard, ownerType, effects, index + 1, onDone);
                    }
                });
            return;
        }

        ApplyEffectRespectingLookAsync(
            sourceCard,
            ownerType,
            effect,
            ContinueAfterAutoApply);
    }

    private void ApplyUnitDamageAndTrackChain(
        CardController targetUnit,
        int damageAmount,
        PlayerType? damageSourceOwner = null)
    {
        if (targetUnit == null)
        {
            return;
        }

        // 対象を選んでダメージ効果を解決した時点でフラグを立てる。
        // 無効化・軽減で実ダメージ0でも、後続の自傷（鉄華団等）は「選択できれば」続行する。
            MarkEffectChainDealtDamage();

        if (damageAmount > 0)
        {
            damageAmount = targetUnit.ConsumeNextIncomingDamageReduction(damageAmount);
        }

        if (damageAmount > 0 && damageSourceOwner.HasValue)
        {
            PlayerType targetOwner = ResolveCardOwner(targetUnit.transform);
            if (targetOwner != damageSourceOwner.Value)
            {
                damageAmount = ApplyOncePerTurnOpponentDamageReduction(
                    targetUnit,
                    damageSourceOwner.Value,
                    damageAmount);
            }
        }

        if (damageAmount <= 0)
        {
            return;
        }

        targetUnit.ApplyDamage(damageAmount);
    }

    private void TryExecuteManualUnitSelectionEffect(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect,
        CardController attackingUnitInAttackFlow,
        System.Action onDone,
        System.Action onSkipped = null)
    {
        // キャンセル／NO で onSkipped 未指定だと効果チェーンが止まり、攻撃フローがフリーズする
        System.Action skipAction = onSkipped ?? onDone;

        if (effect == null)
        {
            onDone?.Invoke();
            return;
        }

        if (TryBeginSelectEnemyBaseOrExDamage(sourceCard, ownerType, effect, onDone, skipAction))
        {
            return;
        }

        // オンライン相手ミラー等：AI 自動選択で EffectSync 誤送信しない。
        // ローカル Player の防御誘発（Argama 等）は相手ターンでも選択 UI を出す。
        if (_applyingRemoteBattleAction && ownerType != PlayerType.Player)
        {
            skipAction?.Invoke();
            return;
        }

        List<CardController> candidates = ResolveSelectableEffectTargets(sourceCard, ownerType, effect);
        AppendSamePrintedLevelEnemiesForLowestHpDestroy(ownerType, effect, candidates);
        var attackDestroyBlocked = new List<CardController>();
        if (attackingUnitInAttackFlow != null)
        {
            CollectOnAttackDestroyBlockedUnits(
                effect,
                attackingUnitInAttackFlow,
                attackedTarget: null,
                attackDestroyBlocked);
            RemoveUnitsFromList(candidates, attackDestroyBlocked);
        }

        if (effect.opponentChoosesTarget
            && TryResolveOpponentChoosesUnitSelection(
                sourceCard,
                ownerType,
                effect,
                candidates,
                onApplied: onDone,
                onSkipped: skipAction))
        {
            return;
        }

        // 最高／最低ステータスが1体に決まるときは選択UIを待たず適用する。
        // 同値（最低HPが同じ等）が複数いるときは候補を残し、下の選択 UI で選ばせる。
        if ((effect.autoSelectHighestUnitStat || effect.autoSelectLowestUnitStat)
            && candidates.Count == 1)
        {
            InvokePlayerManualUnitSelectionCallback(
                () => ApplyEffectToSpecificTargets(sourceCard, ownerType, effect, candidates));
            onDone?.Invoke();
            return;
        }

        bool canDestroyEnemyExBase = CanOfferEnemyExBaseAsUnitOrBaseDestroyTarget(ownerType, effect);
        System.Action onEnemyExBasePicked = canDestroyEnemyExBase
            ? () =>
            {
                DestroyChosenEnemyExBase(ownerType);
                onDone?.Invoke();
            }
            : null;

        if (candidates.Count == 0)
        {
            if (canDestroyEnemyExBase)
            {
                if (ownerType == PlayerType.Enemy && !RequiresInteractiveManualUnitSelectionUi(ownerType))
                {
                    DestroyChosenEnemyExBase(ownerType);
                    onDone?.Invoke();
                    return;
                }

                OpenManualUnitTargetSelectionUI(
                    sourceCard,
                    ownerType,
                    effect,
                    candidates,
                    attackingUnitInAttackFlow,
                    picked =>
                    {
                        if (picked != null)
                        {
                            ApplyEffectToSpecificTargets(
                                sourceCard,
                                ownerType,
                                effect,
                                new List<CardController> { picked });
                            onDone?.Invoke();
                        }
                        else
                        {
                            skipAction?.Invoke();
                        }
                    },
                    onEnemyExBasePicked);
                return;
            }

            // Sazabi 等: 攻撃ユニット自身だけが候補のときはグレイ表示＋Cancel の UI を出す
            if (attackingUnitInAttackFlow != null
                && effect != null
                && effect.type == EffectType.Destroy
                && attackDestroyBlocked.Count > 0
                && RequiresInteractiveManualUnitSelectionUi(ownerType))
            {
                OpenManualUnitTargetSelectionUI(
                    sourceCard,
                    ownerType,
                    effect,
                    candidates,
                    attackingUnitInAttackFlow,
                    picked =>
                    {
                        if (picked != null)
                        {
                            ApplyEffectToSpecificTargets(
                                sourceCard,
                                ownerType,
                                effect,
                                new List<CardController> { picked });
                            onDone?.Invoke();
                        }
                        else
                        {
                            skipAction?.Invoke();
                        }
                    });
                return;
            }

            Debug.Log(
                $"[Effect] 選択可能な対象がありません ({effect.FormatEffectSelectionSummary()})。");
            skipAction?.Invoke();
            return;
        }

        if (ownerType == PlayerType.Enemy && !RequiresInteractiveManualUnitSelectionUi(ownerType))
        {
            EnemyAiEffectPickContext pickCtx = BuildEnemyAiEffectPickContext(ownerType, sourceCard, null, null);
            if (effect.selectionMode.IsMultipleUnitPickMode())
            {
                List<CardController> aiPicks = PickEnemyAiEffectTargets(effect, pickCtx, candidates);
                if (aiPicks.Count > 0)
                {
                    ApplyEffectToSpecificTargets(sourceCard, ownerType, effect, aiPicks);
                    onDone?.Invoke();
                }
                else if (canDestroyEnemyExBase)
                {
                    DestroyChosenEnemyExBase(ownerType);
                    onDone?.Invoke();
                }
                else
                {
                    skipAction?.Invoke();
                }
            }
            else
            {
                CardController picked = PickEnemyAiEffectTarget(effect, pickCtx, candidates);
                if (picked != null)
                {
                    ApplyEffectToSpecificTargets(sourceCard, ownerType, effect, new List<CardController> { picked });
                    onDone?.Invoke();
                }
                else if (canDestroyEnemyExBase)
                {
                    DestroyChosenEnemyExBase(ownerType);
                    onDone?.Invoke();
                }
                else
                {
                    skipAction?.Invoke();
                }
            }

            return;
        }

        if (effect.selectionMode.IsMultipleUnitPickMode())
        {
            OpenManualMultiUnitTargetSelectionUI(
                sourceCard,
                ownerType,
                effect,
                candidates,
                attackingUnitInAttackFlow,
                selected =>
                {
                    if (selected != null && selected.Count > 0)
                    {
                        ApplyEffectToSpecificTargets(sourceCard, ownerType, effect, selected);
                        onDone?.Invoke();
                    }
                    else
                    {
                        skipAction?.Invoke();
                    }
                });
            return;
        }

        // 人間操作側は SelectSingle 系を常に UI 経由（候補1体の自動適用を禁止）
        if (RequiresInteractiveManualUnitSelectionUi(ownerType) && effect.selectionMode.RequiresManualUnitPick())
        {
            OpenManualUnitTargetSelectionUI(
                sourceCard,
                ownerType,
                effect,
                candidates,
                attackingUnitInAttackFlow,
                picked =>
                {
                    if (picked != null)
                    {
                        ApplyEffectToSpecificTargets(sourceCard, ownerType, effect, new List<CardController> { picked });
                    onDone?.Invoke();
                    }
                    else
                    {
                        skipAction?.Invoke();
                    }
                },
                onEnemyExBasePicked);
            return;
        }

        // 人間操作側は Debuff/Damage 等も常に UI（selectionMode 未設定でも）
        if (RequiresInteractiveManualUnitSelectionUi(ownerType) && effect.type.RequiresManualUnitSelection())
        {
            OpenManualUnitTargetSelectionUI(
                sourceCard,
                ownerType,
                effect,
                candidates,
                attackingUnitInAttackFlow,
                picked =>
                {
                    if (picked != null)
                    {
                        ApplyEffectToSpecificTargets(sourceCard, ownerType, effect, new List<CardController> { picked });
                        onDone?.Invoke();
                    }
                    else
                    {
                        skipAction?.Invoke();
                    }
                },
                onEnemyExBasePicked);
            return;
        }

        // 「Choose 1 …」系は候補1体でも UI を出し、キャンセルで不発にできる
        bool forceSelectionUi = effect.type == EffectType.GrantAttackFlag
            || effect.type == EffectType.EffectBattle
            || effect.IsAttackActiveEnemyAllyGrant()
            || effect.type == EffectType.PreventNextStartPhaseActive
            || effect.type == EffectType.Debuff
            || effect.type == EffectType.Damage
            || effect.type == EffectType.Bounce
            || effect.type == EffectType.RecoverHp
            || effect.abortRemainingChainOnSkip
            || effect.optionalPlayerConfirm;
        // 人間操作側は候補1体でも自動適用禁止（必ず UI で明示選択）
        if (!forceSelectionUi && candidates.Count == 1 && !RequiresInteractiveManualUnitSelectionUi(ownerType))
        {
            ApplyEffectToSpecificTargets(sourceCard, ownerType, effect, candidates);
            onDone?.Invoke();
            return;
        }

        OpenManualUnitTargetSelectionUI(
            sourceCard,
            ownerType,
            effect,
            candidates,
            attackingUnitInAttackFlow,
            picked =>
            {
                if (picked != null)
                {
                    ApplyEffectToSpecificTargets(sourceCard, ownerType, effect, new List<CardController> { picked });
                onDone?.Invoke();
                }
                else
                {
                    skipAction?.Invoke();
                }
            },
            onEnemyExBasePicked);
    }

    private static bool ShouldAbortRemainingOnPlayedEffectsWhenSkipped(CardController sourceCard, EffectData effect)
    {
        if (effect != null && effect.abortRemainingChainOnSkip)
        {
            return true;
        }

        return sourceCard != null
            && sourceCard.Data != null
            && sourceCard.Data.id == 95
            && effect != null
            && effect.type == EffectType.Destroy
            && effect.target == TargetType.AllyOtherUnit;
    }

    /// <summary>
    /// OnAttack 破壊選択で選択不可にするユニット（攻撃中の自分／攻撃対象）。
    /// 候補から外しつつ UI ではグレイアウト表示する。
    /// </summary>
    private static void CollectOnAttackDestroyBlockedUnits(
        EffectData effect,
        CardController attackingUnit,
        CardController attackedTarget,
        List<CardController> blockedOut)
    {
        if (blockedOut == null || effect == null || effect.type != EffectType.Destroy)
        {
            return;
        }

        if (effect.target.IsAllyUnitPickTarget()
            && attackingUnit != null
            && attackingUnit.Data != null
            && attackingUnit.Data.IsUnitLike()
            && attackingUnit.CurrentHp > 0)
        {
            blockedOut.Add(attackingUnit);
        }

        if ((effect.opponentChoosesTarget || effect.target.IsOpponentUnitTarget())
            && attackedTarget != null
            && attackedTarget.Data != null
            && attackedTarget.Data.IsUnitLike()
            && attackedTarget.CurrentHp > 0)
        {
            blockedOut.Add(attackedTarget);
        }
    }

    private static void RemoveUnitsFromList(List<CardController> list, List<CardController> remove)
    {
        if (list == null || remove == null || remove.Count == 0)
        {
            return;
        }

        for (int i = list.Count - 1; i >= 0; i--)
        {
            CardController unit = list[i];
            for (int j = 0; j < remove.Count; j++)
            {
                if (ReferenceEquals(unit, remove[j]))
                {
                    list.RemoveAt(i);
                    break;
                }
            }
        }
    }

    private static List<CardController> BuildUnitPickDisplayList(
        List<CardController> selectable,
        List<CardController> blocked)
    {
        var display = new List<CardController>();
        if (selectable != null)
        {
            for (int i = 0; i < selectable.Count; i++)
            {
                CardController unit = selectable[i];
                if (unit != null && !display.Contains(unit))
                {
                    display.Add(unit);
                }
            }
        }

        if (blocked != null)
        {
            for (int i = 0; i < blocked.Count; i++)
            {
                CardController unit = blocked[i];
                if (unit != null && !display.Contains(unit))
                {
                    display.Add(unit);
                }
            }
        }

        return display;
    }

    private static bool IsUnitInList(List<CardController> list, CardController unit)
    {
        if (list == null || unit == null)
        {
            return false;
        }

        for (int i = 0; i < list.Count; i++)
        {
            if (ReferenceEquals(list[i], unit))
            {
                return true;
            }
        }

        return false;
    }

    private static void ApplyUnitPickCardGrayedOut(GameObject cardGo, bool grayedOut)
    {
        ApplyTrashSelectionCardGrayedOut(cardGo, grayedOut);
    }

    private void OpenManualUnitTargetSelectionUI(
        CardController source,
        PlayerType ownerType,
        EffectData effect,
        List<CardController> candidates,
        CardController attackingUnitInAttackFlow,
        System.Action<CardController> onPicked,
        System.Action onEnemyExBasePicked = null)
    {
        bool offerEnemyExBase = onEnemyExBasePicked != null
            && CanOfferEnemyExBaseAsUnitOrBaseDestroyTarget(ownerType, effect);
        Canvas canvas = ResolveBattleCanvas();
        if (canvas == null)
        {
            if (offerEnemyExBase)
            {
                onEnemyExBasePicked.Invoke();
                return;
            }

            onPicked?.Invoke(null);
            return;
        }

        var blocked = new List<CardController>();
        if (attackingUnitInAttackFlow != null)
        {
            CollectOnAttackDestroyBlockedUnits(
                effect,
                attackingUnitInAttackFlow,
                attackedTarget: null,
                blocked);
        }

        List<CardController> selectable = candidates != null
            ? new List<CardController>(candidates)
            : new List<CardController>();
        RemoveUnitsFromList(selectable, blocked);
        List<CardController> displayUnits = BuildUnitPickDisplayList(selectable, blocked);

        DestroyActiveOnActionPopupIfAny();
        GameObject root = new GameObject(
            "ManualUnitTargetSelect",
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
        dim.color = new Color(0f, 0f, 0f, 0.55f);
        dim.raycastTarget = true;

        TextMeshProUGUI title = root.CreateChildTextCustom("ManualUnitTargetTitle", UIAnchor.TopCenter, 720, 48);
        title.text = FormatManualUnitSelectionTitle(effect, attackingUnitInAttackFlow);
        title.color = Color.white;
        title.fontSize = 24;
        title.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -20f);

        if (effect != null)
        {
            TextMeshProUGUI summary = root.CreateChildTextCustom("ManualUnitTargetSummary", UIAnchor.TopCenter, 720, 32);
            summary.text = effect.FormatEffectSelectionSummary();
            summary.color = new Color(0.9f, 0.9f, 0.9f);
            summary.fontSize = 18;
            summary.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -58f);
        }

        if (CardImagePrefab != null && source != null && source.Data != null)
        {
            GameObject sourceCardGo = Instantiate(CardImagePrefab, root.transform);
            RectTransform sourceRt = sourceCardGo.GetComponent<RectTransform>();
            if (sourceRt != null)
            {
                sourceRt.anchorMin = new Vector2(0.5f, 1f);
                sourceRt.anchorMax = new Vector2(0.5f, 1f);
                sourceRt.pivot = new Vector2(0.5f, 1f);
                sourceRt.sizeDelta = new Vector2(120f, 168f);
                sourceRt.anchoredPosition = new Vector2(0f, -98f);
            }

            CardController preview = sourceCardGo.GetComponent<CardController>();
            if (preview != null)
            {
                preview.SetUp(source.Data, _ => { });
                preview.ApplyFieldUnitPickPreview(source);
            }

            Button sourceBlocker = sourceCardGo.GetComponent<Button>();
            if (sourceBlocker != null)
            {
                sourceBlocker.interactable = false;
            }
        }

        GameObject scrollGo = root.CreateGridScrollView(680, 360, UIAnchor.TopCenter);
        RectTransform scrollRt = scrollGo.GetComponent<RectTransform>();
        scrollRt.anchoredPosition = new Vector2(0f, -290f);
        scrollGo.ConfigureGridCellFromViewportHeight(0.78f, 56f);
        ScrollRect sr = scrollGo.GetComponent<ScrollRect>();
        RectTransform content = sr != null ? sr.content : null;

        bool resolved = false;
        bool acceptPickInput = true;
        List<Button> pickButtons = new List<Button>();
        for (int i = 0; i < displayUnits.Count; i++)
        {
            CardController candidate = displayUnits[i];
            if (content == null || candidate == null || candidate.Data == null || CardImagePrefab == null)
            {
                continue;
            }

            bool isBlocked = IsUnitInList(blocked, candidate);
            GameObject go = Instantiate(CardImagePrefab, content);
            CardController cc = go.GetComponent<CardController>();
            if (cc != null)
            {
                cc.SetUp(candidate.Data, _ => { });
                cc.ApplyFieldUnitPickPreview(candidate);
            }

            TextMeshProUGUI statLabel = go.CreateChildTextCustom(
                "TargetStat",
                UIAnchor.BottomCenter,
                100,
                28);
            if (isBlocked)
            {
                statLabel.SetLocalizedText(
                    "AP:" + candidate.CurrentPower + " HP:" + candidate.CurrentHp + "（選択不可）",
                    "AP:" + candidate.CurrentPower + " HP:" + candidate.CurrentHp + " (Unavailable)");
            }
            else if (effect != null && effect.type == EffectType.GrantAttackFlag)
            {
                string atkJa = candidate.AttackFlgState == AttackFlg.True ? "可" : "不可";
                string atkEn = candidate.AttackFlgState == AttackFlg.True ? "ON" : "OFF";
                statLabel.SetLocalizedText(
                    "AP:" + candidate.CurrentPower + " HP:" + candidate.CurrentHp + " 攻撃:" + atkJa,
                    "AP:" + candidate.CurrentPower + " HP:" + candidate.CurrentHp + " Atk:" + atkEn);
            }
            else
            {
                statLabel.text = "AP:" + candidate.CurrentPower + " HP:" + candidate.CurrentHp;
            }

            statLabel.fontSize = 14;
            statLabel.color = Color.white;
            statLabel.alignment = TextAlignmentOptions.Center;

            Button btn = go.GetComponent<Button>();
            if (btn == null)
            {
                btn = go.AddComponent<Button>();
            }

            btn.interactable = !isBlocked;
            ApplyUnitPickCardGrayedOut(go, isBlocked);
            TryAttachPairedPilotPickThumbnail(go, candidate, effect);
            if (isBlocked)
            {
                continue;
            }

            pickButtons.Add(btn);

            CardController pickedRef = candidate;
            btn.onClick.AddListener(() =>
            {
                if (resolved || !acceptPickInput)
                {
                    return;
                }

                resolved = true;
                Destroy(root);
                activeOnActionPopupRoot = null;
                isOnActionPopupOpen = false;
                InvokePlayerManualUnitSelectionCallback(() => onPicked?.Invoke(pickedRef));
            });
        }

        if (offerEnemyExBase)
        {
            PlayerType enemy = ownerType == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
            Gundam2024RuleScript.PlayerState enemyState = gundamRule != null
                ? (enemy == PlayerType.Player ? gundamRule.Player : gundamRule.Enemy)
                : null;
            int exHp = enemyState != null ? enemyState.exBase : 0;
            Button exBtn = root.CreateChildButton(
                GameLocale.T($"EXベース（HP {exHp}）を破壊", $"Destroy EX Base (HP {exHp})"));
            RectTransform exRt = exBtn.GetComponent<RectTransform>();
            exRt.sizeDelta = new Vector2(360f, 48f);
            exRt.anchorMin = new Vector2(0.5f, 0f);
            exRt.anchorMax = new Vector2(0.5f, 0f);
            exRt.pivot = new Vector2(0.5f, 0f);
            exRt.anchoredPosition = new Vector2(0f, 92f);
            pickButtons.Add(exBtn);
            exBtn.onClick.AddListener(() =>
            {
                if (resolved || !acceptPickInput)
                {
                    return;
                }

                resolved = true;
                Destroy(root);
                activeOnActionPopupRoot = null;
                isOnActionPopupOpen = false;
                InvokePlayerManualUnitSelectionCallback(() => onEnemyExBasePicked?.Invoke());
            });
        }

        StartCoroutine(CoEnableManualUnitPickButtonsAfterOpen(pickButtons, () => acceptPickInput = true));

        bool mandatoryUnitPick =
            (source?.Data?.id == 1000666 && effect?.type == EffectType.EffectBattle)
            || source?.Data?.id == 1000668
            || source?.Data?.id == 1000669
            || source?.Data?.id == 1000670
            || (effect != null && effect.forbidSkipUnitPick && (selectable.Count > 0 || offerEnemyExBase));
        if (!mandatoryUnitPick)
        {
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
            Image overlay = root.GetComponent<Image>();
            if (overlay != null)
            {
                overlay.raycastTarget = false;
            }

            Destroy(root);
            activeOnActionPopupRoot = null;
            isOnActionPopupOpen = false;
            onPicked?.Invoke(null);
        });
        }
    }

    /// <summary>手動選択 UI 表示直後のクリック漏れ（搭乗ボタン等）を防ぐ。</summary>
    private IEnumerator CoEnableManualUnitPickButtonsAfterOpen(List<Button> pickButtons, System.Action onReady)
    {
        yield return null;
        yield return null;
        yield return null;
        onReady?.Invoke();
        if (pickButtons == null)
        {
            yield break;
        }

        for (int i = 0; i < pickButtons.Count; i++)
        {
            Button btn = pickButtons[i];
            if (btn != null)
            {
                btn.interactable = true;
            }
        }
    }

    private static readonly Color ManualMultiSelectHighlightColor = new Color(0.25f, 0.95f, 0.4f, 1f);

    private void OpenManualMultiUnitTargetSelectionUI(
        CardController source,
        PlayerType ownerType,
        EffectData effect,
        List<CardController> candidates,
        CardController attackingUnitInAttackFlow,
        System.Action<List<CardController>> onConfirmed)
    {
        Canvas canvas = ResolveBattleCanvas();
        if (canvas == null)
        {
            onConfirmed?.Invoke(new List<CardController>());
            return;
        }

        DestroyActiveOnActionPopupIfAny();
        CloseResourcePaymentOverlay(_activeResourcePaymentOverlay);
        GameObject root = new GameObject(
            "ManualMultiUnitTargetSelect",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        activeOnActionPopupRoot = root;
        isOnActionPopupOpen = true;
        root.transform.SetParent(canvas.transform, false);
        root.transform.SetAsLastSibling();
        root.SetFullSize();
        // 支払い overlay(540) より前面。閉じた直後のレイキャスト残りを避ける
        EnsureOnActionPopupOverlayCanvas(root, 560);
        Image dim = root.GetComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.55f);
        dim.raycastTarget = true;

        TextMeshProUGUI title = root.CreateChildTextCustom("ManualMultiUnitTargetTitle", UIAnchor.TopCenter, 720, 48);
        title.text = FormatManualUnitSelectionTitle(effect, attackingUnitInAttackFlow);
        title.color = Color.white;
        title.fontSize = 24;
        title.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -20f);

        if (effect != null)
        {
            TextMeshProUGUI summary = root.CreateChildTextCustom("ManualMultiUnitTargetSummary", UIAnchor.TopCenter, 720, 32);
            string rangeLabel = effect.FormatSelectCountRangeLabel();
            if (string.IsNullOrEmpty(rangeLabel))
            {
                summary.SetLocalizedText(
                    "カードをタップで選択（緑＝選択、再タップで解除）→ OK で確定",
                    "Tap cards to select (green = selected, tap again to deselect) → OK to confirm");
            }
            else
            {
                summary.SetLocalizedText(
                    $"カードをタップで選択（緑＝選択、再タップで解除）{rangeLabel} → OK で確定",
                    $"Tap cards to select (green = selected, tap again to deselect){rangeLabel} → OK to confirm");
            }

            summary.color = new Color(0.9f, 0.9f, 0.9f);
            summary.fontSize = 18;
            summary.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -58f);
        }

        if (CardImagePrefab != null && source != null && source.Data != null)
        {
            GameObject sourceCardGo = Instantiate(CardImagePrefab, root.transform);
            RectTransform sourceRt = sourceCardGo.GetComponent<RectTransform>();
            if (sourceRt != null)
            {
                sourceRt.anchorMin = new Vector2(0.5f, 1f);
                sourceRt.anchorMax = new Vector2(0.5f, 1f);
                sourceRt.pivot = new Vector2(0.5f, 1f);
                sourceRt.sizeDelta = new Vector2(120f, 168f);
                sourceRt.anchoredPosition = new Vector2(0f, -98f);
            }

            CardController preview = sourceCardGo.GetComponent<CardController>();
            preview?.SetUp(source.Data, _ => { });
            Button sourceBlocker = sourceCardGo.GetComponent<Button>();
            if (sourceBlocker != null)
            {
                sourceBlocker.interactable = false;
            }
        }

        GameObject scrollGo = root.CreateGridScrollView(680, 360, UIAnchor.TopCenter);
        RectTransform scrollRt = scrollGo.GetComponent<RectTransform>();
        // 下端の OK と重ならないよう、画面下 100px を空ける
        scrollRt.anchorMin = new Vector2(0.5f, 0f);
        scrollRt.anchorMax = new Vector2(0.5f, 1f);
        scrollRt.pivot = new Vector2(0.5f, 1f);
        scrollRt.sizeDelta = new Vector2(680f, -390f);
        scrollRt.anchoredPosition = new Vector2(0f, -290f);
        scrollGo.ConfigureGridCellFromViewportHeight(0.78f, 56f);
        ScrollRect sr = scrollGo.GetComponent<ScrollRect>();
        RectTransform content = sr != null ? sr.content : null;

        List<CardController> selected = new List<CardController>();
        bool resolved = false;
        int selectMin = effect != null ? effect.GetSelectMinCount() : 1;
        int selectMax = effect != null
            ? ResolveManualSelectMaxCount(source, ownerType, effect, candidates.Count)
            : candidates.Count;
        bool forbidSkip = effect != null
            && effect.forbidSkipUnitPick
            && candidates != null
            && candidates.Count >= selectMin;
        Button okBtn = null;
        TextMeshProUGUI okLabel = null;

        bool pickInputReady = false;
        void RefreshOkButton()
        {
            if (okBtn == null)
            {
                return;
            }

            bool ready = pickInputReady && selected.Count >= selectMin;
            okBtn.interactable = ready;
            if (okLabel != null)
            {
                okLabel.color = ready
                    ? Color.white
                    : new Color(0.55f, 0.55f, 0.55f, 1f);
            }
        }

        void CloseWithSelection(List<CardController> picks)
        {
            if (resolved)
            {
                return;
            }

            resolved = true;
            Destroy(root);
            activeOnActionPopupRoot = null;
            isOnActionPopupOpen = false;
            List<CardController> confirmed = picks ?? new List<CardController>();
            if (confirmed.Count > 0)
            {
                InvokePlayerManualUnitSelectionCallback(() => onConfirmed?.Invoke(confirmed));
            }
            else
            {
                onConfirmed?.Invoke(confirmed);
            }
        }

        for (int i = 0; i < candidates.Count; i++)
        {
            CardController candidate = candidates[i];
            if (content == null || candidate == null || candidate.Data == null || CardImagePrefab == null)
            {
                continue;
            }

            GameObject go = Instantiate(CardImagePrefab, content);
            CardController cc = go.GetComponent<CardController>();
            cc?.SetUp(candidate.Data, _ => { });
            cc?.ApplyFieldUnitPickPreview(candidate);
            TryAttachPairedPilotPickThumbnail(go, candidate, effect);

            TextMeshProUGUI statLabel = go.CreateChildTextCustom(
                "TargetStat",
                UIAnchor.BottomCenter,
                100,
                28);
            statLabel.text = $"AP:{candidate.CurrentPower} HP:{candidate.CurrentHp}";
            statLabel.fontSize = 14;
            statLabel.color = Color.white;
            statLabel.alignment = TextAlignmentOptions.Center;

            Button btn = go.GetComponent<Button>() ?? go.AddComponent<Button>();
            Image baseImage = go.GetComponent<Image>();
            Color original = baseImage != null ? baseImage.color : Color.white;
            CardController pickedRef = candidate;
            btn.onClick.AddListener(() =>
            {
                if (resolved)
                {
                    return;
                }

                if (selected.Contains(pickedRef))
                {
                    selected.Remove(pickedRef);
                    if (baseImage != null)
                    {
                        baseImage.color = original;
                    }
                }
                else
                {
                    if (selected.Count >= selectMax)
                    {
                        Debug.Log($"効果対象は最大{selectMax}体まで選択できます。");
                        return;
                    }

                    selected.Add(pickedRef);
                    if (baseImage != null)
                    {
                        baseImage.color = ManualMultiSelectHighlightColor;
                    }
                }

                RefreshOkButton();
            });
        }

        okBtn = root.CreateChildButton("OK");
        RectTransform okRt = okBtn.GetComponent<RectTransform>();
        okRt.sizeDelta = new Vector2(160f, 44f);
        okRt.anchorMin = new Vector2(0.5f, 0f);
        okRt.anchorMax = new Vector2(0.5f, 0f);
        okRt.pivot = new Vector2(0.5f, 0f);
        okRt.anchoredPosition = forbidSkip ? new Vector2(0f, 36f) : new Vector2(-90f, 36f);
        okLabel = okBtn.GetComponentInChildren<TextMeshProUGUI>();
        if (okLabel != null)
        {
            okLabel.text = "OK";
        }

        okBtn.interactable = false;
        okBtn.onClick.AddListener(() =>
        {
            if (!pickInputReady || selected.Count < selectMin)
            {
                Debug.Log($"効果対象を{selectMin}体以上選択してください。");
                return;
            }

            CloseWithSelection(new List<CardController>(selected));
        });
        RefreshOkButton();
        StartCoroutine(CoEnableManualUnitPickButtonsAfterOpen(null, () =>
        {
            pickInputReady = true;
            RefreshOkButton();
        }));

        if (forbidSkip)
        {
            return;
        }

        Button cancel = root.CreateChildButton(GameLocale.T("キャンセル", "Cancel"));
        RectTransform cancelRt = cancel.GetComponent<RectTransform>();
        cancelRt.sizeDelta = new Vector2(160f, 44f);
        cancelRt.anchorMin = new Vector2(0.5f, 0f);
        cancelRt.anchorMax = new Vector2(0.5f, 0f);
        cancelRt.pivot = new Vector2(0.5f, 0f);
        cancelRt.anchoredPosition = new Vector2(90f, 36f);
        cancel.onClick.AddListener(() => CloseWithSelection(new List<CardController>()));
    }

    private List<CardController> PickEnemyAiEffectTargets(
        EffectData effect,
        EnemyAiEffectPickContext pickCtx,
        List<CardController> candidates)
    {
        List<CardController> picks = new List<CardController>();
        if (candidates == null || candidates.Count == 0)
        {
            return picks;
        }

        if (effect != null && effect.type == EffectType.Damage)
        {
            if (effect.selectionMode.IsMultipleUnitPickMode()
                && (effect.forbidSkipUnitPick || effect.selectMaxCount > 0))
            {
                int min = effect.GetSelectMinCount();
                int max = ResolveManualSelectMaxCount(pickCtx.SourceCard, pickCtx.OwnerSide, effect, candidates.Count);
                List<CardController> ranked = new List<CardController>();
                for (int i = 0; i < candidates.Count; i++)
                {
                    CardController candidate = candidates[i];
                    if (candidate != null && candidate.CurrentHp > 0)
                    {
                        ranked.Add(candidate);
                    }
                }

                ranked.Sort((a, b) => ComputeEnemyAiUnitThreatScore(b.CurrentPower, b.CurrentHp)
                    .CompareTo(ComputeEnemyAiUnitThreatScore(a.CurrentPower, a.CurrentHp)));
                if (ranked.Count < min)
                {
                    return picks;
                }

                int pickCount = Mathf.Clamp(ranked.Count, min, max);
                for (int i = 0; i < pickCount; i++)
                {
                    picks.Add(ranked[i]);
                }

                return picks;
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                CardController candidate = candidates[i];
                if (candidate != null && candidate.CurrentHp > 0)
                {
                    picks.Add(candidate);
                }
            }

            return picks;
        }

        if (effect != null && effect.selectionMode.IsMultipleUnitPickMode())
        {
            int min = effect.GetSelectMinCount();
            int max = ResolveManualSelectMaxCount(pickCtx.SourceCard, pickCtx.OwnerSide, effect, candidates.Count);
            List<CardController> ranked = new List<CardController>(candidates);
            ranked.Sort((a, b) => ComputeEnemyAiUnitThreatScore(b.CurrentPower, b.CurrentHp)
                .CompareTo(ComputeEnemyAiUnitThreatScore(a.CurrentPower, a.CurrentHp)));
            int pickCount = Mathf.Clamp(ranked.Count, min, max);
            if (ranked.Count < min)
            {
                return picks;
            }

            for (int i = 0; i < pickCount; i++)
            {
                picks.Add(ranked[i]);
            }

            return picks;
        }

        CardController single = PickEnemyAiEffectTarget(effect, pickCtx, candidates);
        if (single != null)
        {
            picks.Add(single);
        }

        return picks;
    }

    private void FilterOutUnitsPendingSendToTrash(List<CardController> candidates)
    {
        if (candidates == null || candidates.Count == 0)
        {
            return;
        }

        for (int i = candidates.Count - 1; i >= 0; i--)
        {
            CardController c = candidates[i];
            if (c == null || unitsPendingSendToTrash.Contains(c))
            {
                candidates.RemoveAt(i);
            }
        }
    }

    private static bool EffectRequiresManualUnitSelection(EffectData effect)
    {
        if (effect == null)
        {
            return false;
        }

        // 直前に選んだユニットへ自動適用（ST05-013 自傷後バフ等）。選択 UI は出さない。
        if (effect.selectionMode.IsUsePriorChainPickedTargetMode())
        {
            return false;
        }

        // Self は選択 UI 不要（Gyunei の Activate Self / NotDirectAttack Self など）
        if (effect.target == TargetType.Self)
        {
            return false;
        }

        if (effect.damageAllDeployedBases)
        {
            return false;
        }

        // 全体対象は自動適用（Widespread Annihilation の Lv4以下すべて破壊など）
        if (effect.target == TargetType.AllyAllUnits
            || effect.target == TargetType.EnemyAllUnits
            || effect.target == TargetType.TokenUnit
            || effect.target == TargetType.EnemyTokenUnit)
        {
            return false;
        }

        if (effect.type.RequiresManualUnitSelection())
        {
            return true;
        }

        // AttackActiveEnemyUnit の味方付与は選択 UI 必須（自身含む AllyUnit）
        if (effect.IsAttackActiveEnemyAllyGrant())
        {
            return true;
        }

        // 武力介入等：味方1体を選んでアタック先を変える（selectionMode 未設定でも UI 必須）
        if (IsOnActionAttackTargetRedirectEffect(effect))
        {
            return true;
        }

        return IsEffectTargetRequiringUnitSelection(effect.target)
            && effect.selectionMode.RequiresManualUnitPick();
    }

    /// <summary>
    /// 効果源ユニット自身と現在バトル中の相手ユニットのみ残す（GD03-073 等）。
    /// シールド／ベース攻撃は対象外。
    /// </summary>
    private void FilterToUnitsBattlingSourceUnit(
        List<CardController> targets,
        EffectData effect,
        CardController sourceCard)
    {
        if (targets == null || effect == null || !effect.requireTargetBattlingSourceUnit)
        {
            return;
        }

        CardController battlingEnemy = ResolveBattlingEnemyUnitFor(sourceCard);
        if (battlingEnemy == null
            || battlingEnemy.Data == null
            || !battlingEnemy.Data.IsUnitLike()
            || battlingEnemy.CurrentHp <= 0)
        {
            targets.Clear();
            return;
        }

        for (int i = targets.Count - 1; i >= 0; i--)
        {
            if (!IsSameBattleUnit(targets[i], battlingEnemy))
            {
                targets.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// 現在相手ユニットとバトル中のユニットのみ残す（GD03-102 特権階級等）。
    /// シールド／ベース攻撃は対象外。
    /// </summary>
    private void FilterToUnitsBattlingEnemyUnit(List<CardController> targets, EffectData effect)
    {
        if (targets == null || effect == null || !effect.requireTargetBattlingEnemyUnit)
        {
            return;
        }

        ResolveCurrentCombatPairForEffect(out CardController attacker, out CardController defender);
        if (attacker == null
            || defender == null
            || attacker.Data == null
            || defender.Data == null
            || !attacker.Data.IsUnitLike()
            || !defender.Data.IsUnitLike()
            || attacker.CurrentHp <= 0
            || defender.CurrentHp <= 0)
        {
            targets.Clear();
            return;
        }

        PlayerType attackerOwner = ResolveBattleZoneUnitOwner(attacker);
        PlayerType defenderOwner = ResolveBattleZoneUnitOwner(defender);
        if (attackerOwner == defenderOwner)
        {
            targets.Clear();
            return;
        }

        for (int i = targets.Count - 1; i >= 0; i--)
        {
            CardController unit = targets[i];
            if (!IsSameBattleUnit(unit, attacker) && !IsSameBattleUnit(unit, defender))
            {
                targets.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// 現在バトル中の相手ユニットが《ブロッカー》を持つユニットのみ残す（GD07-111 等）。
    /// </summary>
    private void FilterToUnitsBattlingEnemyWithBlocker(List<CardController> targets, EffectData effect)
    {
        if (targets == null || effect == null || !effect.requireTargetBattlingEnemyHasBlocker)
        {
            return;
        }

        ResolveCurrentCombatPairForEffect(out CardController attacker, out CardController defender);
        if (attacker == null
            || defender == null
            || attacker.Data == null
            || defender.Data == null
            || !attacker.Data.IsUnitLike()
            || !defender.Data.IsUnitLike()
            || attacker.CurrentHp <= 0
            || defender.CurrentHp <= 0)
        {
            targets.Clear();
            return;
        }

        PlayerType attackerOwner = ResolveBattleZoneUnitOwner(attacker);
        PlayerType defenderOwner = ResolveBattleZoneUnitOwner(defender);
        if (attackerOwner == defenderOwner)
        {
            targets.Clear();
            return;
        }

        for (int i = targets.Count - 1; i >= 0; i--)
        {
            CardController unit = targets[i];
            CardController enemy = null;
            if (IsSameBattleUnit(unit, attacker))
            {
                enemy = defender;
            }
            else if (IsSameBattleUnit(unit, defender))
            {
                enemy = attacker;
            }

            if (enemy == null || !enemy.HasBlockerKeywordForEffectTarget())
            {
                targets.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// 《ブロッカー》を持つ味方ユニットと現在バトル中の相手ユニットのみ残す（GD02-118 等）。
    /// シールド／ベース攻撃は対象外。HP などの他条件は後続フィルタで見る。
    /// </summary>
    private void FilterToUnitsBattlingFriendlyBlocker(
        List<CardController> targets,
        EffectData effect,
        PlayerType friendlyOwner)
    {
        if (targets == null || effect == null || !effect.requireTargetBattlingFriendlyBlocker)
        {
            return;
        }

        ResolveCurrentCombatPairForEffect(out CardController attacker, out CardController defender);
        if (attacker == null
            || defender == null
            || attacker.Data == null
            || defender.Data == null
            || !attacker.Data.IsUnitLike()
            || !defender.Data.IsUnitLike()
            || attacker.CurrentHp <= 0
            || defender.CurrentHp <= 0)
        {
            targets.Clear();
            return;
        }

        PlayerType attackerOwner = ResolveBattleZoneUnitOwner(attacker);
        PlayerType defenderOwner = ResolveBattleZoneUnitOwner(defender);
        if (attackerOwner == defenderOwner)
        {
            targets.Clear();
            return;
        }

        for (int i = targets.Count - 1; i >= 0; i--)
        {
            if (!IsUnitBattlingFriendlyBlocker(targets[i], attacker, defender, friendlyOwner))
            {
                targets.RemoveAt(i);
            }
        }
    }

    private bool IsUnitBattlingFriendlyBlocker(
        CardController candidate,
        CardController attacker,
        CardController defender,
        PlayerType friendlyOwner)
    {
        if (candidate == null)
        {
            return false;
        }

        CardController friendlyPartner = null;
        if (IsSameBattleUnit(candidate, attacker))
        {
            friendlyPartner = defender;
        }
        else if (IsSameBattleUnit(candidate, defender))
        {
            friendlyPartner = attacker;
        }

        if (friendlyPartner == null || friendlyPartner.Data == null || !friendlyPartner.Data.IsUnitLike())
        {
            return false;
        }

        if (ResolveBattleZoneUnitOwner(friendlyPartner) != friendlyOwner)
        {
            return false;
        }

        return friendlyPartner.HasBlockerKeywordForEffectTarget();
    }

    /// <summary>
    /// 味方の指定特徴ユニットと現在バトル中の相手ユニットのみ残す（GD06-112 等）。
    /// </summary>
    private void FilterToUnitsBattlingFriendlyFeature(
        List<CardController> targets,
        EffectData effect,
        PlayerType friendlyOwner)
    {
        if (targets == null || effect == null || !effect.requireTargetBattlingFriendlyFeature)
        {
            return;
        }

        ResolveCurrentCombatPairForEffect(out CardController attacker, out CardController defender);
        if (attacker == null || defender == null)
        {
            targets.Clear();
            return;
        }

        IReadOnlyList<CardFeatureData> required = effect.GetTargetFeatures();
        for (int i = targets.Count - 1; i >= 0; i--)
        {
            if (!IsUnitBattlingFriendlyFeature(targets[i], attacker, defender, friendlyOwner, required, effect.targetFeatureId))
            {
                targets.RemoveAt(i);
            }
        }
    }

    /// <summary>アクション／攻撃フロー中の交戦ペア（ブロッカー優先）。</summary>
    private void ResolveCurrentCombatPairForEffect(out CardController attacker, out CardController defender)
    {
        SyncActionStepCombatPairToAttackFlow();

        attacker = attackFlowAttackerUnit != null && attackFlowAttackerUnit.CurrentHp > 0
            ? attackFlowAttackerUnit
            : null;
        if (attacker == null && pendingUnitAttackAttacker != null && pendingUnitAttackAttacker.CurrentHp > 0)
        {
            attacker = pendingUnitAttackAttacker;
        }

        if (attacker == null
            && _actionStepSession != null
            && _actionStepSession.AttackingUnit != null
            && _actionStepSession.AttackingUnit.CurrentHp > 0)
        {
            attacker = _actionStepSession.AttackingUnit;
        }

        defender = attackFlowBlockRedirectUnit != null && attackFlowBlockRedirectUnit.CurrentHp > 0
            ? attackFlowBlockRedirectUnit
            : null;
        if (defender == null && attackFlowDeclaredDefenderUnit != null && attackFlowDeclaredDefenderUnit.CurrentHp > 0)
        {
            defender = attackFlowDeclaredDefenderUnit;
        }

        if (defender == null)
        {
            defender = ResolveAttackFlowDefenderForPreview();
        }

        if (defender == null
            && _actionStepSession != null
            && _actionStepSession.DefendingUnit != null
            && _actionStepSession.DefendingUnit.CurrentHp > 0)
        {
            defender = _actionStepSession.DefendingUnit;
        }
    }

    private bool IsUnitBattlingFriendlyFeature(
        CardController candidate,
        CardController attacker,
        CardController defender,
        PlayerType friendlyOwner,
        IReadOnlyList<CardFeatureData> requiredFeatures,
        int requiredFeatureId)
    {
        if (candidate == null)
        {
            return false;
        }

        CardController friendlyPartner = null;
        if (IsSameBattleUnit(candidate, attacker))
        {
            friendlyPartner = defender;
        }
        else if (IsSameBattleUnit(candidate, defender))
        {
            friendlyPartner = attacker;
        }

        if (friendlyPartner == null || friendlyPartner.Data == null || !friendlyPartner.Data.IsUnitLike())
        {
            return false;
        }

        if (ResolveBattleZoneUnitOwner(friendlyPartner) != friendlyOwner)
        {
            return false;
        }

        return UnitOrMountedPilotHasBattlingFeature(friendlyPartner, requiredFeatures, requiredFeatureId);
    }

    private static bool UnitOrMountedPilotHasBattlingFeature(
        CardController unit,
        IReadOnlyList<CardFeatureData> requiredFeatures,
        int requiredFeatureId)
    {
        if (unit == null)
        {
            return false;
        }

        if ((requiredFeatures == null || requiredFeatures.Count == 0) && requiredFeatureId <= 0)
        {
            return true;
        }

        if (requiredFeatures != null && requiredFeatures.Count > 0)
        {
            if (unit.HasAnyFeature(requiredFeatures))
            {
                return true;
            }

            if (unit.MountedPilot != null && unit.MountedPilot.HasAnyFeature(requiredFeatures))
            {
                return true;
            }
        }

        if (requiredFeatureId > 0)
        {
            if (unit.HasFeatureId(requiredFeatureId))
            {
                return true;
            }

            if (unit.MountedPilot != null && unit.MountedPilot.HasFeatureId(requiredFeatureId))
            {
                return true;
            }
        }

        return false;
    }

    private void FilterTargetsByUnitCondition(
        List<CardController> targets,
        EffectData effect,
        CardController sourceCard = null,
        PlayerType? effectOwnerType = null,
        CardController statCompareReference = null)
    {
        if (targets == null || effect == null)
        {
            return;
        }

        PlayerType battlingOwner = effectOwnerType
            ?? (sourceCard != null ? ResolveCardOwner(sourceCard.transform) : currentPlayerType);
        FilterToUnitsBattlingFriendlyFeature(targets, effect, battlingOwner);
        if (effect.requireTargetBattlingFriendlyFeature)
        {
            return;
        }

        FilterToUnitsBattlingFriendlyBlocker(targets, effect, battlingOwner);
        FilterToUnitsBattlingSourceUnit(targets, effect, sourceCard);
        FilterToUnitsBattlingEnemyUnit(targets, effect);
        FilterToUnitsBattlingEnemyWithBlocker(targets, effect);

        if (!effect.HasTargetUnitFilter())
        {
            return;
        }

        if (effect.autoSelectLowestUnitStat && effect.type == EffectType.ReturnUnitToDeckBottom)
        {
            return;
        }

        // 最高/最低の自動選択は比較閾値（既定 Lv≤0 等）で候補を消さない。
        if (effect.autoSelectHighestUnitStat || effect.autoSelectLowestUnitStat)
        {
            return;
        }

        PlayerType sourceOwner = effectOwnerType
            ?? (sourceCard != null ? ResolveCardOwner(sourceCard.transform) : currentPlayerType);
        CardGameRule ownerRule = sourceOwner == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        IReadOnlyList<int> ownerTrashIds = ownerRule != null ? ownerRule.GetTrashCardIds() : null;

        // ST14-014: トラッシュのコマンドが4枚以上なら Lv 絞り込みを完全スキップ
        if (IsBlazingMobileSuitRiderTrashRelaxEffect(sourceCard, effect)
            && ShouldRelaxUnitStatFilterByTrashCommands(sourceCard, effect, sourceOwner, ownerTrashIds))
        {
            Debug.Log(
                $"[TrashQuery] ST14-014 skip Lv filter — owner:{sourceOwner} "
                + $"commands:{CountOwnerTrashCommands(sourceOwner, ownerTrashIds)} "
                + $"trashTotal:{ownerTrashIds?.Count ?? 0} candidates:{targets.Count}");
            return;
        }

        IReadOnlyList<int> trashIdsForMatch = null;
        if (effect.relaxTargetUnitStatFilterWhenTrashHasSourceCopies
            || effect.relaxTargetUnitStatFilterWhenTrashHasCommands
            || effect.relaxTargetUnitStatFilterWhenTrashHasFeature
            || effect.relaxTargetUnitStatCompareWhenOwnerTrashCount
            || IsBlazingMobileSuitRiderTrashRelaxEffect(sourceCard, effect))
        {
            trashIdsForMatch = ownerTrashIds;
            if (effect.relaxTargetUnitStatFilterWhenTrashHasSourceCopies
                && effect.ShouldRelaxTargetUnitStatFilter(sourceCard, ownerTrashIds)
                && sourceCard?.Data != null)
            {
                Debug.Log(
                    $"[TrashQuery] relax target Lv filter — trash has "
                    + $"{TrashCardQuery.CountByCardId(ownerTrashIds, sourceCard.Data.id)} of "
                    + $"{sourceCard.Data.cardName}(id:{sourceCard.Data.id})");
            }
        }

        int? priorChainStatCompareValue = null;
        if (effect.compareTargetStatToPriorChainPicked)
        {
            EffectTargetUnitFilterStat statFilter = effect.GetTargetUnitFilterStat();
            if (statFilter == EffectTargetUnitFilterStat.Unset)
            {
                statFilter = EffectTargetUnitFilterStat.AP;
            }

            List<CardController> prior = GetAliveEffectChainLastPickedTargets();
            if (prior.Count == 0)
            {
                targets.Clear();
                return;
            }

            priorChainStatCompareValue = EffectDataExtensions.GetTargetUnitFilterStatValue(prior[0], statFilter);
        }

        bool ownerHasLinkedUnit = false;
        if (effect.relaxTargetUnitStatFilterWhenOwnerHasLinkedUnit && sourceCard != null)
        {
            ownerHasLinkedUnit = EffectActivationEvaluator.OwnerHasAnyLinkedUnit(
                BuildActivationContext(sourceOwner, sourceCard));
        }

        for (int i = targets.Count - 1; i >= 0; i--)
        {
            if (!effect.MatchesTargetUnitFilter(
                    targets[i],
                    sourceCard,
                    trashIdsForMatch,
                    priorChainStatCompareValue,
                    ownerHasLinkedUnit,
                    statCompareReference ?? ResolveMountHostFallbackForPilotStatCompare(sourceCard)))
            {
                targets.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// トラッシュのコマンド枚数で対象ユニットのステータス絞り込みを外すか。
    /// ST14-014 はフラグ欠落時もカード ID で判定する。
    /// </summary>
    private bool ShouldRelaxUnitStatFilterByTrashCommands(
        CardController sourceCard,
        EffectData effect,
        PlayerType ownerType,
        IReadOnlyList<int> ownerTrashIds)
    {
        if (effect == null)
        {
            return false;
        }

        bool wantsRelax = effect.relaxTargetUnitStatFilterWhenTrashHasCommands
            || IsBlazingMobileSuitRiderTrashRelaxEffect(sourceCard, effect);
        if (!wantsRelax)
        {
            return false;
        }

        int need = effect.trashRelaxFilterMinCopies > 0 ? effect.trashRelaxFilterMinCopies : 4;
        // ST14-014 の名前付き効果で minCopies が欠落すると default 2 になるため、カード ID 時は最低 4
        if (IsBlazingMobileSuitRiderTrashRelaxEffect(sourceCard, effect) && need < 4)
        {
            need = 4;
        }

        int commandCount = CountOwnerTrashCommands(ownerType, ownerTrashIds);
        bool ok = commandCount >= need;
        Debug.Log(
            $"[TrashQuery] trash-command relax — {commandCount}/{need} ok:{ok} owner:{ownerType} "
            + $"flag:{effect.relaxTargetUnitStatFilterWhenTrashHasCommands} "
            + $"source:{sourceCard?.Data?.cardName}(id:{sourceCard?.Data?.id})");
        return ok;
    }

    /// <summary>効果オーナーのトラッシュ内コマンド枚数（詳細ログ付き）。</summary>
    private int CountOwnerTrashCommands(PlayerType ownerType, IReadOnlyList<int> ownerTrashIds = null)
    {
        if (ownerTrashIds == null)
        {
            CardGameRule ownerRule = ownerType == PlayerType.Player ? cardGameRule : enemyCardGameRule;
            ownerTrashIds = ownerRule != null ? ownerRule.GetTrashCardIds() : null;
        }

        if (ownerTrashIds == null || ownerTrashIds.Count == 0)
        {
            return 0;
        }

        int count = TrashCardQuery.CountCommands(ownerTrashIds);
        if (count > 0)
        {
            return count;
        }

        // TrashCardQuery が 0 のとき、DeckSettin / CardDatabase で再集計
        int fallback = 0;
        for (int i = 0; i < ownerTrashIds.Count; i++)
        {
            int id = ownerTrashIds[i];
            CardData data = null;
            if (DeckSettinObject.Instance != null)
            {
                data = DeckSettinObject.Instance.GetCardDataById(id);
            }

            if (data == null && CardDatabase.Instance != null)
            {
                data = CardDatabase.Instance.GetById(id);
            }

            bool isCmd = data != null && data.IsCommand();
            if (isCmd)
            {
                fallback++;
            }

            Debug.Log(
                $"[TrashQuery] trash[{i}] id:{id} name:{(data != null ? data.cardName : "?")} "
                + $"type:{(data != null ? data.type.ToString() : "null")} isCommand:{isCmd}");
        }

        return fallback;
    }

    /// <summary>ST14-014 炎のモビルスーツ乗り：トラッシュコマンド4枚以上で Lv 制限解除対象。</summary>
    private static bool IsBlazingMobileSuitRiderTrashRelaxEffect(CardController sourceCard, EffectData effect)
    {
        if (sourceCard?.Data == null || effect == null)
        {
            return false;
        }

        if (sourceCard.Data.id != 1000699
            && !string.Equals(sourceCard.Data.gcgOfficialId, "ST14-014", System.StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return effect.type == EffectType.Debuff;
    }

    /// <summary>
    /// パイロット効果の compareTargetStatToSource / MountHost 比較用に搭乗先を解決する。
    /// MountedUnit が取れないタイミング向けのフォールバック。
    /// </summary>
    private CardController ResolveMountHostFallbackForPilotStatCompare(CardController sourceCard)
    {
        if (_allyUnitAttackStatCompareReference != null)
        {
            return _allyUnitAttackStatCompareReference;
        }

        if (sourceCard == null)
        {
            return null;
        }

        if (sourceCard.MountedUnit != null)
        {
            return sourceCard.MountedUnit;
        }

        if (sourceCard.Data == null || !sourceCard.Data.IsPilot())
        {
            return null;
        }

        if (_onDestroyedStatCompareHost != null
            && _onDestroyedStatCompareHost.Data != null
            && _onDestroyedStatCompareHost.Data.IsUnitLike())
        {
            return _onDestroyedStatCompareHost;
        }

        if (_pilotMountEffectHostUnit != null
            && _pilotMountEffectHostUnit.MountedPilot == sourceCard)
        {
            return _pilotMountEffectHostUnit;
        }

        if (_pendingOnAttackPreCombatResolvedAttacker != null
            && _pendingOnAttackPreCombatResolvedAttacker.MountedPilot == sourceCard)
        {
            return _pendingOnAttackPreCombatResolvedAttacker;
        }

        if (pendingOnAttackEffectResolvedAttacker != null
            && pendingOnAttackEffectResolvedAttacker.MountedPilot == sourceCard)
        {
            return pendingOnAttackEffectResolvedAttacker;
        }

        if (attackFlowAttackerUnit != null
            && attackFlowAttackerUnit.MountedPilot == sourceCard)
        {
            return attackFlowAttackerUnit;
        }

        return null;
    }

    /// <summary>
    /// AttackActiveEnemyUnit の味方付与候補を Lv 下限で絞る（valueCountMinUnitLevel）。
    /// 攻撃できる敵の条件（targetUnitFilterStat）とは別用途。
    /// </summary>
    private static void FilterAttackActiveEnemyGrantTargetsByMinLevel(
        List<CardController> targets,
        int minLevel)
    {
        if (targets == null || minLevel <= 0)
        {
            return;
        }

        for (int i = targets.Count - 1; i >= 0; i--)
        {
            CardController unit = targets[i];
            if (unit == null || unit.Data == null || !unit.Data.IsUnitLike())
            {
                targets.RemoveAt(i);
                continue;
            }

            int level = unit.Data.IsUnitToken() ? 0 : unit.CurrentLevel;
            if (level < minLevel)
            {
                targets.RemoveAt(i);
            }
        }
    }

    private static void FilterSelectableEffectTargets(List<CardController> targets, EffectData effect)
    {
        if (targets == null || effect == null)
        {
            return;
        }

        for (int i = targets.Count - 1; i >= 0; i--)
        {
            if (!effect.MatchesSelectableBattleZoneTarget(targets[i]))
            {
                targets.RemoveAt(i);
            }
        }
    }
    // 効果を適用する
    private void ApplyEffect(CardController sourceCard, PlayerType ownerType, EffectData effect)
    {
        if (effect != null
            && effect.type == EffectType.GrantNextBattleDamageReduction
            && !EffectRequiresManualUnitSelection(effect))
        {
            CardController host = ResolveEffectSourceBattleHost(sourceCard) ?? sourceCard;
            int amount = effect.value > 0 ? effect.value : 2;
            if (host != null)
            {
                host.AddNextBattleDamageReduction(amount);
                Debug.Log(
                    $"[NextBattleDmg] {host.Data?.cardName}(id:{host.Data?.id}) 次のバトルダメージ-{amount}");
            }

            return;
        }

        if (effect != null && effect.type == EffectType.AttackActiveEnemyUnit)
        {
            if (effect.IsAttackActiveEnemyAllyGrant())
            {
                Debug.LogWarning(
                    $"[Effect] Skipped auto-apply for AttackActiveEnemyUnit ally grant "
                    + $"(cardId:{sourceCard?.Data?.id}). Use manual selection path.");
                return;
            }

            TryApplyAttackActiveEnemyUnitMarker(sourceCard, ownerType, effect);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (EffectRequiresManualUnitSelection(effect))
        {
            Debug.LogWarning(
                $"[Effect] Skipped auto-apply for manual unit selection (type:{effect.type} target:{effect.target} cardId:{sourceCard?.Data?.id}).");
            return;
        }

        if (EffectRequiresManualHandSelection(effect))
        {
            Debug.LogWarning(
                $"[Effect] Skipped auto-apply for manual hand selection (type:{effect.type} cardId:{sourceCard?.Data?.id}).");
            return;
        }

        if (ShouldRevealDrawnCards(effect, ownerType))
        {
            Debug.LogWarning(
                $"[Effect] Skipped sync apply for reveal draw (cardId:{sourceCard?.Data?.id}). Use effect chain async path.");
            return;
        }

        if (effect.type == EffectType.DeployBase && effect.RequiresDeployBaseFromTrashSelection())
        {
            Debug.LogWarning(
                $"[Effect] Skipped sync apply for DeployBase from trash (cardId:{sourceCard?.Data?.id}). Use effect chain async path.");
            return;
        }

        if (effect.type == EffectType.DeployUnit && effect.RequiresDeployUnitZoneSelection())
        {
            Debug.LogWarning(
                $"[Effect] Skipped sync apply for DeployUnit zone selection (cardId:{sourceCard?.Data?.id}).");
            return;
        }

        if (effect.type == EffectType.AddSelfToHand)
        {
            int addCount = ResolveEffectMagnitude(effect, ownerType, sourceCard);
            ApplyAddSelfToHandEffect(sourceCard, ownerType, effect, addCount > 0 ? addCount : 1);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.DeploySelfAsBattleUnit)
        {
            TryApplyDeploySelfAsBattleUnit(sourceCard, ownerType, effect);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.AddShieldToHand)
        {
            int shieldToHandCount = ResolveEffectMagnitude(effect, ownerType, sourceCard);
            ApplyAddShieldToHandEffect(sourceCard, ownerType, effect, shieldToHandCount > 0 ? shieldToHandCount : 1);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.DeployBase && burstDeployBasePreferSourceCard)
        {
            int deployMagnitude = ResolveEffectMagnitude(effect, ownerType, sourceCard);
            ApplyDeployBaseEffect(
                sourceCard,
                ownerType,
                effect,
                deployMagnitude > 0 ? deployMagnitude : 1,
                allowBurstSource: true);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.DeploySelfToShield)
        {
            int deployCount = ResolveEffectMagnitude(effect, ownerType, sourceCard);
            ApplyDeploySelfToShieldEffect(sourceCard, ownerType, effect, deployCount > 0 ? deployCount : 1);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.AddExResource)
        {
            ApplyAddExResourceEffect(sourceCard, ownerType, effect);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.RestResource)
        {
            ApplyRestResourceEffect(sourceCard, ownerType, effect);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.ActivateResource)
        {
            ApplyActivateResourceEffect(sourceCard, ownerType, effect);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.ArmOwnerEffectDestroyFlag)
        {
            if (sourceCard != null)
            {
                sourceCard.ArmOwnerEffectDestroyWatch();
                Debug.Log(
                    $"[Effect] ArmOwnerEffectDestroyFlag on {sourceCard.Data?.cardName}(id:{sourceCard.Data?.id})");
            }

            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.MarkObservedUnit)
        {
            // AllyAllUnits 等の自動対象は選択 UI を出さず、ここで監視を登録する。
            List<CardController> markTargets = ResolveEffectTargets(sourceCard, ownerType, effect);
            RegisterObservedUnitWatch(sourceCard, ownerType, effect, markTargets);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        // Self / 自動解決の NotDirectAttack（Gyunei 等）。手動選択経路の ApplyEffectToSpecificTargets と同等。
        if (effect.type == EffectType.NotDirectAttack)
        {
            int notDirectMagnitude = ResolveEffectMagnitude(effect, ownerType, sourceCard);
            if (notDirectMagnitude == 0 && !effect.type.UsesTargetCountValue())
            {
                return;
            }

            List<CardController> notDirectTargets = ResolveEffectTargets(sourceCard, ownerType, effect);
            if (TryApplyNotDirectAttackMarker(effect, notDirectTargets))
            {
                SetEffectChainLastPickedTargets(notDirectTargets);
            }

            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.CannotBeChosenAsAttackTarget
            && effect.duration != EffectDuration.Permanent)
        {
            BeginOnlineEffectSyncBatch(ownerType);
            List<CardController> protectTargets = ResolveEffectTargets(sourceCard, ownerType, effect);
            if (TryApplyCannotBeChosenAsAttackTargetMarker(effect, protectTargets))
            {
                SetEffectChainLastPickedTargets(protectTargets);
            }

            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.FirstStrike)
        {
            // value=0 は「対象上限なし」のマーカー付与。量0としてスキップしない（GD07-111 等）。
            List<CardController> firstStrikeTargets = ResolveEffectTargets(sourceCard, ownerType, effect);
            if (TryApplyFirstStrikeMarker(effect, firstStrikeTargets))
            {
                SetEffectChainLastPickedTargets(firstStrikeTargets);
            }

            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.HighMobility)
        {
            List<CardController> highMobilityTargets = ResolveEffectTargets(sourceCard, ownerType, effect);
            if (TryApplyHighMobilityMarker(effect, highMobilityTargets))
            {
                SetEffectChainLastPickedTargets(highMobilityTargets);
                BeginOnlineEffectSyncBatch(ownerType);
                FlushOnlineEffectSyncBatch();
                SyncAllResourceViewsFromRule();
                return;
            }

            // Permanent マーカーのみ（付与不要）ならここで終了。value=0 の UntilEOT 失敗時も後続の magnitude==0 return で落とさない。
            if (effect.duration == EffectDuration.Permanent)
            {
                return;
            }
        }

        if (effect.type == EffectType.BattleDamageImmunityFromLowApEnemy)
        {
            List<CardController> immunityTargets = ResolveEffectTargets(sourceCard, ownerType, effect);
            if (TryApplyBattleDamageImmunityFromLowApEnemyMarker(effect, immunityTargets, ownerType))
            {
                SetEffectChainLastPickedTargets(immunityTargets);
                BeginOnlineEffectSyncBatch(ownerType);
                FlushOnlineEffectSyncBatch();
                SyncAllResourceViewsFromRule();
                return;
            }

            if (effect.duration == EffectDuration.Permanent)
            {
                return;
            }
        }

        if (effect.type == EffectType.GrantAttackDeal1UntilEndOfTurn
            || effect.type == EffectType.GrantDamagedEnemyBlockerLockUntilEndOfTurn)
        {
            List<CardController> gd07GrantTargets = ResolveEffectTargets(sourceCard, ownerType, effect);
            if (TryApplyGrantAttackDeal1UntilEndOfTurn(effect, gd07GrantTargets)
                || TryApplyGrantDamagedEnemyBlockerLockUntilEndOfTurn(effect, gd07GrantTargets))
            {
                SetEffectChainLastPickedTargets(gd07GrantTargets);
            }

            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.GrantBreach)
        {
            List<CardController> breachTargets = ResolveEffectTargets(sourceCard, ownerType, effect);
            if (TryApplyGrantBreachMarker(effect, breachTargets))
            {
                SetEffectChainLastPickedTargets(breachTargets);
            }

            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        // SelfPlayer 対象のため targets 空でも付与する（穏やかな音色等）
        if (effect.type == EffectType.GrantShieldAreaImmunityFromEnemyUnitLevelOrLess)
        {
            int maxLevel = ResolveEffectMagnitude(effect, ownerType, sourceCard);
            if (maxLevel <= 0)
            {
                maxLevel = effect.value > 0 ? effect.value : 4;
            }

            BeginOnlineEffectSyncBatch(ownerType);
            GrantShieldAreaImmunityFromEnemyUnitLevelOrLess(ownerType, maxLevel);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.GrantShieldAreaImmunityFromEnemyUnitApOrLess)
        {
            int maxAp = ResolveEffectMagnitude(effect, ownerType, sourceCard);
            if (maxAp <= 0)
            {
                maxAp = effect.value > 0 ? effect.value : 6;
            }

            BeginOnlineEffectSyncBatch(ownerType);
            GrantShieldAreaImmunityFromEnemyUnitApOrLess(ownerType, maxAp);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.GrantShieldAreaEnemyEffectDamageReduction)
        {
            int reduction = ResolveEffectMagnitude(effect, ownerType, sourceCard);
            if (reduction <= 0)
            {
                reduction = effect.value > 0 ? effect.value : 5;
            }

            BeginOnlineEffectSyncBatch(ownerType);
            GrantShieldAreaEnemyEffectDamageReduction(ownerType, reduction);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.GrantTurnEndRepair)
        {
            List<CardController> repairTargets = ResolveEffectTargets(sourceCard, ownerType, effect);
            if (TryApplyGrantTurnEndRepair(effect, repairTargets))
            {
                SetEffectChainLastPickedTargets(repairTargets);
            }

            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.GrantTurnEndActivateResource)
        {
            TryApplyGrantTurnEndActivateResource(effect, sourceCard);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.type == EffectType.DestroyEnemyDeployedBase)
        {
            TryApplyDestroyEnemyDeployedBase(effect, ownerType);
            BeginOnlineEffectSyncBatch(ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        if (effect.damageAllDeployedBases)
        {
            BeginOnlineEffectSyncBatch(ownerType);
            TryApplyDamageAllDeployedBases(effect, sourceCard, ownerType);
            FlushOnlineEffectSyncBatch();
            SyncAllResourceViewsFromRule();
            return;
        }

        int magnitude = ResolveEffectMagnitude(effect, ownerType, sourceCard);
        if (magnitude == 0
            && !effect.type.UsesTargetCountValue()
            && effect.type != EffectType.DeployUnit
            && effect.type != EffectType.GrantAttackFlag
            && effect.type != EffectType.AddSelfToHand
            && effect.type != EffectType.DeploySelfAsBattleUnit
            && effect.type != EffectType.DeploySelfToShield
            && effect.type != EffectType.MarkObservedUnit
            && effect.type != EffectType.PreventAllyDestroyByEnemyEffect
            && effect.type != EffectType.CopyKeywordsFromTrashUnit
            && effect.type != EffectType.DeployExBase
            && effect.type != EffectType.HighMobility
            && effect.type != EffectType.DestroyEnemyDeployedBase
            && effect.type != EffectType.TrashLookedRemainder)
        {
            return;
        }

        List<CardController> targets = ResolveEffectTargets(sourceCard, ownerType, effect);
        bool nestedBatch = _onlineEffectSyncActive;
        if (!nestedBatch)
        {
        BeginOnlineEffectSyncBatch(ownerType);
            if (!_onlineEffectSyncActive)
            {
                Debug.LogWarning(
                    $"[EffectSync] Batch did not start; remote effect sync will be skipped. owner:{ownerType}");
            }
        }

        switch (effect.type)
        {
            case EffectType.Draw:
                PlayerType drawOwner = ResolveDrawRecipient(ownerType, effect);
                CardGameRule rule = drawOwner == PlayerType.Player ? cardGameRule : enemyCardGameRule;
                int drawn = 0;
                for (int i = 0; i < magnitude; i++)
                {
                    CardAddtoHand(rule, drawOwner);
                    drawn++;
                }
                NoteOnDestroyedWaiterDrawIfNeeded(drawOwner, drawn);
                Debug.Log($"[Effect] Draw x{drawn} target:{drawOwner} by cardId:{sourceCard.Data.id}");
                break;

            case EffectType.Look:
                ApplyLookEffect(sourceCard, ownerType, effect, null);
                break;

            case EffectType.MillTopToTrash:
                ApplyMillTopToTrashEffect(sourceCard, ownerType, effect);
                break;

            case EffectType.ExileFromDeck:
                ApplyExileFromDeckEffect(sourceCard, ownerType, effect);
                break;

            case EffectType.ExileFromTrash:
                ApplyExileFromTrashEffect(sourceCard, ownerType, effect);
                break;

            case EffectType.ActivateTrashSpecialMoveThenExile:
                ApplyActivateTrashSpecialMoveThenExile(sourceCard, ownerType, effect, null);
                break;

            case EffectType.ReturnFromTrashToDeckAndShuffle:
                Debug.LogWarning(
                    $"[Effect] ReturnFromTrashToDeckAndShuffle は非同期チェーン経由で解決してください (cardId:{sourceCard?.Data?.id})。");
                break;

            case EffectType.AddObservedToHandFromTrash:
                ApplyAddObservedToHandFromTrashEffect(sourceCard, ownerType, effect);
                break;

            case EffectType.AddToHandFromLooked:
                Debug.LogWarning(
                    $"[Effect] AddToHandFromLooked は OnLook 専用です (cardId:{sourceCard?.Data?.id})。");
                break;

            case EffectType.DeployUnitFromLooked:
                Debug.LogWarning(
                    $"[Effect] DeployUnitFromLooked は OnLook 専用です (cardId:{sourceCard?.Data?.id})。");
                break;

            case EffectType.MountPilotFromLooked:
                Debug.LogWarning(
                    $"[Effect] MountPilotFromLooked は OnLook 専用です (cardId:{sourceCard?.Data?.id})。");
                break;

            case EffectType.ReturnLookedRemainderToDeckTop:
            case EffectType.ShuffleLookedRemainderToDeckBottom:
            case EffectType.ChooseLookedRemainderDisposition:
            case EffectType.ChooseLookedToDeckTopThenTrashRemainder:
            case EffectType.ChooseLookedToDeckTopThenBottomRemainder:
                Debug.LogWarning(
                    $"[Effect] {effect.type} は OnLook 専用です (cardId:{sourceCard?.Data?.id})。");
                break;

            case EffectType.AddShieldToHand:
                ApplyAddShieldToHandEffect(sourceCard, ownerType, effect, magnitude);
                break;

            case EffectType.AddSelfToHand:
                ApplyAddSelfToHandEffect(sourceCard, ownerType, effect, magnitude);
                break;

            case EffectType.DeploySelfAsBattleUnit:
                TryApplyDeploySelfAsBattleUnit(sourceCard, ownerType, effect);
                break;

            case EffectType.DeploySelfToShield:
                ApplyDeploySelfToShieldEffect(sourceCard, ownerType, effect, magnitude);
                break;

            case EffectType.DeployShieldFromHand:
                ApplyDeployShieldFromHandEffect(sourceCard, ownerType, effect, magnitude);
                break;

            case EffectType.DeployBase:
                ApplyDeployBaseEffect(
                    sourceCard,
                    ownerType,
                    effect,
                    magnitude,
                    burstDeployBasePreferSourceCard);
                break;

            case EffectType.Damage:
            {
                List<CardController> pendingEffectDamageTrash = null;
                // 効果ダメージによる破壊も「カード効果による破壊」として通知するため、適用前に確保する。
                List<EffectDestroyWatcher> effectDamageDestroyWatchers = CollectEffectDestroyWatchers();
                for (int i = 0; i < targets.Count; i++)
                {
                    CardController targetUnit = targets[i];
                    int damageAmount = ResolveEffectDamageAmount(magnitude, targetUnit, ownerType, sourceCard, effect);
                    int hpBefore = targetUnit.CurrentHp;
                    bool isCloseCombat = IsCloseCombatCard(sourceCard);
                    Debug.Log(
                        $"[EffectDamage][LocalBefore] closeCombat:{isCloseCombat} owner:{ownerType} "
                        + $"source:{FormatEffectDamageSourceDebugSnap(sourceCard)} "
                        + $"target:{FormatEffectDamageUnitDebugSnap(targetUnit)} "
                        + $"rawMagnitude:{magnitude} resolvedDamage:{damageAmount}");
                    ApplyUnitDamageAndTrackChain(targetUnit, damageAmount, ownerType);
                    Debug.Log(
                        $"[EffectDamage][LocalAfter] closeCombat:{isCloseCombat} owner:{ownerType} "
                        + $"source:{FormatEffectDamageSourceDebugSnap(sourceCard)} "
                        + $"target:{FormatEffectDamageUnitDebugSnap(targetUnit)} "
                        + $"HP:{hpBefore}->{targetUnit.CurrentHp} willTrash:{targetUnit.CurrentHp <= 0}");
                    int effectDmgTakenRequestId = NotifyOpponentEffectDamageTakenIfNeeded(
                        sourceCard,
                        ownerType,
                        targetUnit,
                        hpBefore);
                    NotifyAllyUnitTookEffectDamageIfNeeded(targetUnit, hpBefore);
                    NotifyAllyDamagedByOpponentIfNeeded(targetUnit, ownerType, hpBefore);
                    QueueOnlineUnitDamage(
                        targetUnit,
                        ResolveUnitKillSourceForTrash(sourceCard, targetUnit),
                        effectDmgTakenRequestId > 0 ? 1 : 0,
                        effectDmgTakenRequestId);
                    bool destroyedBase = FinishEffectDamageOnDeployedBaseIfNeeded(targetUnit);
                    if (!destroyedBase && targetUnit.CurrentHp <= 0)
                    {
                        pendingEffectDamageTrash ??= new List<CardController>();
                        pendingEffectDamageTrash.Add(targetUnit);
                    }
                }

                FlushOnlineEffectSyncBatchAfterDamageQueue(nestedBatch);

                if (pendingEffectDamageTrash != null)
                {
                    // 破壊されたユニットが場から外れる前に通知する（監視カード自身の破壊も対象にするため）
                    NotifyOwnerEffectUnitsDestroyed(
                        ownerType,
                        sourceCard,
                        effectDamageDestroyWatchers,
                        pendingEffectDamageTrash);
                    for (int i = 0; i < pendingEffectDamageTrash.Count; i++)
                    {
                        CardController targetUnit = pendingEffectDamageTrash[i];
                        PlayerType targetOwner = ResolveCardOwner(targetUnit.transform);
                        bool isCloseCombat = IsCloseCombatCard(sourceCard);
                        Debug.Log(
                            $"[EffectDamage][LocalDestroyQueue] closeCombat:{isCloseCombat} "
                            + $"target:{FormatEffectDamageUnitDebugSnap(targetUnit)}");
                        TryLogAttackBlockCloseCombatTrioDestroy("ApplyEffectSync_Damage", targetUnit, sourceCard);
                        NotifyAttackFlowParticipantRemovedDuringOnAction(targetUnit);
                        SendCardToTrash(
                            targetUnit,
                            targetOwner,
                            ResolveUnitKillSourceForTrash(sourceCard, targetUnit),
                            destroyedByEffectDamage: true);
                    }
                }

                if (effect.target == TargetType.EnemyPlayer || effect.target == TargetType.SelfPlayer)
                {
                    Gundam2024RuleScript.PlayerSide targetSide = effect.target == TargetType.EnemyPlayer
                        ? ToRuleSide(ownerType == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player)
                        : ToRuleSide(ownerType);
                    CardController areaDamageSource = ResolveUnitSourceForShieldAreaDamage(sourceCard);
                    ApplyEffectDamageToPlayerAreaAllowBattlingShield(targetSide, magnitude, areaDamageSource);
                }

                Debug.Log($"[Effect] Damage {magnitude} target:{effect.target} by cardId:{sourceCard.Data.id}");
                break;
            }

            case EffectType.Buff:
            case EffectType.Debuff:
            {
                int sign = effect.type == EffectType.Buff ? 1 : -1;
                int signedValue = sign * magnitude;
                string modifierSourceKey = ResolveStatModifierSourceKeyForEffect(sourceCard, effect);
                for (int i = 0; i < targets.Count; i++)
                {
                    ApplyStatEffect(targets[i], signedValue, effect.statTarget, effect.duration, modifierSourceKey, effect);
                    int apReducedRequestId = 0;
                    if (effect.type == EffectType.Debuff)
                    {
                        apReducedRequestId = NotifyApReducedByOpponentIfNeeded(
                            sourceCard,
                            ownerType,
                            targets[i],
                            effect,
                            signedValue);
                    }

                    QueueOnlineUnitStat(
                        targets[i],
                        signedValue,
                        effect.statTarget,
                        effect.duration,
                        modifierSourceKey,
                        apReducedRequestId > 0 ? 1 : 0,
                        apReducedRequestId);
                }

                TryRegisterPilotMountAllyFieldAura(sourceCard, ownerType, effect, signedValue);
                if (effect.statTarget == EffectStatTarget.AP || effect.statTarget == EffectStatTarget.Both)
                {
                    RefreshConditionalBlockerAbilities();
                    RefreshDuringLinkFeatureGrants();
                    RefreshDuringLinkSelfStatPassives();
                }

                Debug.Log(
                    $"[Effect] {effect.type} {magnitude} target:{effect.target} "
                    + $"stat:{effect.statTarget} by cardId:{sourceCard.Data.id} targets:{targets.Count}");
                break;
            }

            case EffectType.BlockRedirect:
                // BlockRedirect は戦闘フロー分岐で解釈するため、ここでは何もしない。
                Debug.Log($"[Effect] BlockRedirect marker by cardId:{sourceCard.Data.id}");
                break;

            case EffectType.HighMobility:
                if (TryApplyHighMobilityMarker(effect, targets))
                {
                    Debug.Log(
                        $"[Effect] HighMobility UntilEndOfTurn granted by cardId:{sourceCard.Data.id} "
                        + $"targets:{targets?.Count ?? 0}");
                }
                else
                {
                    // Permanent は攻撃フロー分岐で解釈するため、ここでは何もしない。
                Debug.Log($"[Effect] HighMobility marker by cardId:{sourceCard.Data.id}");
                }

                break;

            case EffectType.GrantBlockerUntilEndOfTurn:
                if (TryApplyGrantBlockerUntilEndOfTurn(effect, targets))
                {
                    Debug.Log(
                        $"[Effect] GrantBlockerUntilEndOfTurn granted by cardId:{sourceCard.Data.id} "
                        + $"targets:{targets?.Count ?? 0}");
                }
                else
                {
                    Debug.Log($"[Effect] GrantBlockerUntilEndOfTurn 対象なし cardId:{sourceCard.Data.id}");
                }

                break;

            case EffectType.BattleDamageImmunityFromLowApEnemy:
                if (TryApplyBattleDamageImmunityFromLowApEnemyMarker(effect, targets, ownerType))
                {
                    Debug.Log(
                        $"[Effect] BattleDamageImmunity {effect.duration} granted by cardId:{sourceCard.Data.id} "
                        + $"targets:{targets?.Count ?? 0}");
                }
                else
                {
                    Debug.Log($"[Effect] BattleDamageImmunity marker by cardId:{sourceCard.Data.id}");
                }

                break;

            case EffectType.AttackActiveEnemyUnit:
                // 付与処理は TryApplyAttackActiveEnemyUnitMarker で行う。
                Debug.Log($"[Effect] AttackActiveEnemyUnit marker by cardId:{sourceCard.Data.id}");
                break;

            case EffectType.ForceEnemyAttackTarget:
                if (effect.duration == EffectDuration.UntilEndOfTurn
                    && effect.chosenUnitBecomesForcedAttackTarget)
                {
                    for (int forceIndex = 0; forceIndex < targets.Count; forceIndex++)
                    {
                        RegisterDestinedBattleForcedTarget(targets[forceIndex], ownerType);
                    }
                }
                else
                {
                    Debug.Log($"[Effect] ForceEnemyAttackTarget marker by cardId:{sourceCard.Data.id}");
                }

                break;

            case EffectType.CannotBeChosenAsAttackTarget:
                // Permanent は攻撃対象判定のみ。UntilEndOfTurn 付与は TryApplyCannotBeChosenAsAttackTargetMarker。
                if (effect.duration == EffectDuration.UntilEndOfTurn)
                {
                    TryApplyCannotBeChosenAsAttackTargetMarker(effect, targets);
                }
                else
                {
                    Debug.Log($"[Effect] CannotBeChosenAsAttackTarget marker by cardId:{sourceCard.Data.id}");
                }

                break;

            case EffectType.GrantShieldAreaEnemyEffectDamageReduction:
            {
                int reduction = magnitude > 0 ? magnitude : 5;
                if (effect.duration == EffectDuration.UntilEndOfTurn || effect.duration == EffectDuration.Permanent)
                {
                    GrantShieldAreaEnemyEffectDamageReduction(ownerType, reduction);
                }
                else
                {
                    Debug.LogWarning(
                        $"[Effect] GrantShieldAreaEnemyEffectDamageReduction は UntilEndOfTurn 想定 "
                        + $"(cardId:{sourceCard?.Data?.id} duration:{effect.duration})");
                    GrantShieldAreaEnemyEffectDamageReduction(ownerType, reduction);
                }

                break;
            }

            case EffectType.GrantShieldAreaImmunityFromEnemyUnitLevelOrLess:
            {
                int maxLevel = magnitude > 0 ? magnitude : 4;
                if (effect.duration == EffectDuration.UntilEndOfBattle)
                {
                    GrantShieldAreaImmunityFromEnemyUnitLevelOrLess(ownerType, maxLevel);
                }
                else
                {
                    Debug.LogWarning(
                        $"[Effect] GrantShieldAreaImmunityFromEnemyUnitLevelOrLess は UntilEndOfBattle 想定 "
                        + $"(cardId:{sourceCard?.Data?.id} duration:{effect.duration})");
                    GrantShieldAreaImmunityFromEnemyUnitLevelOrLess(ownerType, maxLevel);
                }

                break;
            }

            case EffectType.GrantShieldAreaImmunityFromEnemyUnitApOrLess:
            {
                int maxAp = magnitude > 0 ? magnitude : 6;
                if (effect.duration == EffectDuration.UntilEndOfBattle)
                {
                    GrantShieldAreaImmunityFromEnemyUnitApOrLess(ownerType, maxAp);
                }
                else
                {
                    Debug.LogWarning(
                        $"[Effect] GrantShieldAreaImmunityFromEnemyUnitApOrLess は UntilEndOfBattle 想定 "
                        + $"(cardId:{sourceCard?.Data?.id} duration:{effect.duration})");
                    GrantShieldAreaImmunityFromEnemyUnitApOrLess(ownerType, maxAp);
                }

                break;
            }

            case EffectType.PreventEnemyActivateByEnemyEffectsDuringPair:
            case EffectType.ModifyTrashPrintedCostAndLevel:
                break;

            case EffectType.Suppress:
                ApplyTimedSuppressGrant(sourceCard, ownerType, effect, targets);
                break;

            case EffectType.Breach:
                // 突破は敵ユニット撃破時（SendCardToTrash）でのみ解決する。
                break;

            case EffectType.EffectDamageImmunityFromAmountOrLess:
                // 配備ベース常時パッシブ。効果ダメージ量判定でのみ参照する。
                break;

            case EffectType.AllyEnemyEffectDamageImmunity:
                // 場ユニット常時パッシブ。効果ダメージ判定でのみ参照する。
                Debug.Log($"[Effect] AllyEnemyEffectDamageImmunity marker by cardId:{sourceCard.Data.id}");
                break;

            case EffectType.ForceNonTokenLowLevelUnitsDeployRested:
                Debug.Log(
                    $"[Effect] ForceNonTokenLowLevelUnitsDeployRested marker by cardId:{sourceCard?.Data?.id}");
                break;

            case EffectType.ThisDeployedBaseImmunityFromEnemyNonTokenUnitLevelOrLess:
                Debug.Log(
                    $"[Effect] ThisDeployedBaseImmunityFromEnemyNonTokenUnitLevelOrLess marker "
                    + $"by cardId:{sourceCard?.Data?.id}");
                break;

            case EffectType.FriendlyBasesImmunityFromEnemyUnitsLevelOrLessThanThisUnit:
                Debug.Log(
                    $"[Effect] FriendlyBasesImmunityFromEnemyUnitsLevelOrLessThanThisUnit marker "
                    + $"by cardId:{sourceCard?.Data?.id}");
                break;

            case EffectType.AllyShieldsImmunityFromEnemyUnitBattleDamageWhileRested:
                Debug.Log(
                    $"[Effect] AllyShieldsImmunityFromEnemyUnitBattleDamageWhileRested marker "
                    + $"by cardId:{sourceCard?.Data?.id}");
                break;

            case EffectType.ReplaceFriendlyBaseRestWithSelf:
                Debug.Log(
                    $"[Effect] ReplaceFriendlyBaseRestWithSelf marker "
                    + $"by cardId:{sourceCard?.Data?.id}");
                break;

            case EffectType.CanOnlyAttackIfOwnerDeployedTargetFeatureUnitThisTurn:
                Debug.Log(
                    $"[Effect] CanOnlyAttackIfOwnerDeployedTargetFeatureUnitThisTurn marker "
                    + $"by cardId:{sourceCard?.Data?.id}");
                break;

            case EffectType.ReturnFromHandToDeckBottom:
                Debug.LogWarning(
                    $"[Effect] ReturnFromHandToDeckBottom は手札選択経路専用です (cardId:{sourceCard?.Data?.id})");
                break;

            case EffectType.PreventOpponentStartPhaseActiveLowestRestUnits:
                // 場ユニット常時パッシブ。スタートフェイズのアクティブステップでのみ参照する。
                Debug.Log(
                    $"[Effect] PreventOpponentStartPhaseActiveLowestRestUnits marker "
                    + $"by cardId:{sourceCard?.Data?.id}");
                break;

            case EffectType.PreventNextStartPhaseActive:
                TryApplyPreventNextStartPhaseActiveMarker(effect, targets);
                break;

            case EffectType.Bounce:
                ApplyBounceEffect(effect, targets);
                break;
            case EffectType.ReturnUnitToDeckBottom:
                ApplyReturnUnitToDeckBottomEffect(effect, targets);
                break;
            case EffectType.Rest:
                ApplyRestEffect(effect, targets, sourceCard, ownerType);
                break;
            case EffectType.Activate:
                ApplyActivateEffect(effect, ownerType, targets);
                break;
            case EffectType.Destroy:
                ApplyDestroyEffect(sourceCard, ownerType, effect, targets);
                break;

            case EffectType.PreventAllyDestroyByEnemyEffect:
                GrantPreventAllyDestroyByEnemyEffect(ownerType);
                Debug.Log(
                    $"[Effect] PreventAllyDestroyByEnemyEffect until EOT by cardId:{sourceCard?.Data?.id} owner:{ownerType}");
                break;

            case EffectType.CopyKeywordsFromTrashUnit:
                Debug.LogWarning(
                    $"[Effect] CopyKeywordsFromTrashUnit は非同期チェーン経由で解決してください (cardId:{sourceCard?.Data?.id})。");
                break;

            case EffectType.ReturnMountedPilotToHand:
                ApplyReturnMountedPilotToHandEffect(sourceCard, ownerType, effect);
                break;

            case EffectType.DeployUnit:
                ApplyDeployUnitEffect(sourceCard, ownerType, effect);
                break;

            case EffectType.GrantAttackFlag:
                ApplyGrantAttackFlagEffect(effect, ownerType, targets);
                break;

            case EffectType.RecoverHp:
                ApplyRecoverHpEffect(targets, magnitude, sourceCard);
                break;

            case EffectType.SyncTurnEndRepairBonus:
                ApplySyncTurnEndRepairBonusEffect(sourceCard, ownerType, effect);
                break;

            case EffectType.AddExResource:
                ApplyAddExResourceEffect(sourceCard, ownerType, effect);
                break;

            case EffectType.DeployExBase:
                ApplyDeployExBaseEffect(sourceCard, ownerType, effect);
                break;

            case EffectType.RestResource:
                ApplyRestResourceEffect(sourceCard, ownerType, effect);
                break;

            case EffectType.ActivateResource:
                ApplyActivateResourceEffect(sourceCard, ownerType, effect);
                break;

            case EffectType.ChooseOne:
                Debug.LogWarning(
                    $"[Effect] ChooseOne は非同期チェーン経由で解決してください (cardId:{sourceCard?.Data?.id})。");
                break;

            case EffectType.AddFromTrashToHand:
                Debug.LogWarning(
                    $"[Effect] AddFromTrashToHand は非同期チェーン経由で解決してください (cardId:{sourceCard?.Data?.id})。");
                break;
        }

        if (!nestedBatch)
        {
        FlushOnlineEffectSyncBatch();
        }

        SyncAllResourceViewsFromRule();
    }
    // ステータス変更の効果を適用する
    private static void ApplyStatEffect(
        CardController target,
        int signedValue,
        EffectStatTarget statTarget,
        EffectDuration duration,
        string statModifierSourceKey = null,
        EffectData effect = null)
    {
        int powerDelta = 0;
        int hpDelta = 0;
        int costDelta = 0;
        int levelDelta = 0;
        int effectDamageDelta = 0;
        int effectDamageImmunityDelta = 0;
        int incomingDamageReductionDelta = 0;
        int battleDamageFromEnemyUnitReductionDelta = 0;
        Debug.Log($"{signedValue}はなんの値？");
        if (statTarget == EffectStatTarget.NextIncomingDamageReduction)
        {
            if (target != null && signedValue > 0)
            {
                target.AddNextIncomingDamageReduction(signedValue);
            }

            return;
        }

        switch (statTarget)
        {
            case EffectStatTarget.AP:
                powerDelta = signedValue;
                break;
            case EffectStatTarget.HP:
                hpDelta = signedValue;
                break;
            case EffectStatTarget.Cost:
                costDelta = signedValue;
                break;
            case EffectStatTarget.Level:
                levelDelta = signedValue;
                break;
            case EffectStatTarget.EffectDamage:
                effectDamageDelta = signedValue;
                break;
            case EffectStatTarget.EffectDamageImmunity:
                effectDamageImmunityDelta = signedValue > 0 ? 1 : (signedValue < 0 ? -1 : 0);
                break;
            case EffectStatTarget.IncomingDamageReduction:
                incomingDamageReductionDelta = signedValue;
                break;
            case EffectStatTarget.BattleDamageFromEnemyUnitReduction:
                battleDamageFromEnemyUnitReductionDelta = signedValue;
                break;
            default:
                powerDelta = signedValue;
                hpDelta = signedValue;
                costDelta = signedValue;
                levelDelta = signedValue;
                break;
        }
        target.AddEffectStatBonus(
            powerDelta,
            hpDelta,
            costDelta,
            levelDelta,
            duration,
            statModifierSourceKey,
            effectDamageDelta,
            effectDamageImmunityDelta,
            incomingDamageReductionDelta,
            battleDamageFromEnemyUnitReductionDelta,
            effect != null && effect.requireBattleDamageSourceLevelAtMostTarget);
    }

    /// <summary>
    /// EffectDamage 修飾の実効値。
    /// 負値（軽減）は「相手から効果ダメージを受けるとき」のみ適用する（シルヴァ・バレト等）。
    /// </summary>
    private static int ResolveEffectiveEffectDamageModifier(
        int rawModifier,
        PlayerType? damageTargetOwner,
        PlayerType? effectSourceOwner)
    {
        if (rawModifier >= 0)
        {
            return rawModifier;
        }

        // 軽減は相手からの効果ダメージ限定。自傷・味方効果には適用しない。
        if (!damageTargetOwner.HasValue || !effectSourceOwner.HasValue)
        {
            return 0;
        }

        if (damageTargetOwner.Value == effectSourceOwner.Value)
        {
            return 0;
        }

        return rawModifier;
    }

    /// <summary>
    /// 効果ダメージ（EffectType.Damage 等）の実際の与ダメージ量。戦闘交換には使わない。
    /// 無効化・修飾は effectDamageTarget 自身のレイヤーに加え、配備ベースのオーラも参照する。
    /// EffectDamage の負修飾（軽減）は相手からのダメージにのみ適用する。
    /// </summary>
    private int ResolveEffectDamageAmount(
        int baseMagnitude,
        CardController effectDamageTarget = null,
        PlayerType? effectSourceOwner = null,
        CardController effectSourceCard = null,
        EffectData effect = null)
    {
        bool cannotCancel = effect != null && effect.cannotCancelDamage;
        if (!cannotCancel && effectDamageTarget != null && effectDamageTarget.HasEffectDamageImmunity)
        {
            return 0;
        }

        if (!cannotCancel
            && ShouldIgnoreEnemyUnitEffectDamageByChosenAllyGrant(
                effectDamageTarget,
                effectSourceOwner,
                effectSourceCard))
        {
            return 0;
        }

        int rawModifier = effectDamageTarget != null ? effectDamageTarget.CurrentEffectDamageModifier : 0;
        PlayerType? targetOwner = effectDamageTarget != null
            ? ResolveBattleZoneUnitOwner(effectDamageTarget)
            : (PlayerType?)null;
        int modifier = ResolveEffectiveEffectDamageModifier(rawModifier, targetOwner, effectSourceOwner);
        int amount = Mathf.Max(0, baseMagnitude + modifier);
        // GD06-033：味方〔エゥーゴ〕が敵ユニットへ与えるダメージ+1 等。無効化判定より先に加算する
        // （自身の【配備時】2ダメージも、自身が〔エゥーゴ〕なら3になる）。
        if (amount > 0
            && effectSourceCard != null
            && effectDamageTarget != null
            && effectSourceOwner.HasValue)
        {
            amount += ResolveAllyFeatureOutgoingDamageBonus(
                effectSourceOwner.Value,
                effectSourceCard,
                effectDamageTarget);
        }

        if (amount <= 0 || effectDamageTarget == null || !effectSourceOwner.HasValue)
        {
            return amount;
        }

        if (cannotCancel)
        {
            return amount;
        }

        if (ShouldIgnoreEnemyEffectDamageByDeployedBase(
                effectDamageTarget,
                effectSourceOwner.Value,
                amount))
        {
            return 0;
        }

        if (ShouldIgnoreEnemyEffectDamageByAllyProtector(
                effectDamageTarget,
                effectSourceOwner.Value,
                effectSourceCard))
        {
            return 0;
        }

        return amount;
    }

    /// <summary>
    /// Archangel 等：配備ベースの EffectDamageImmunityFromAmountOrLess で敵効果ダメージを無効化するか。
    /// </summary>
    private bool ShouldIgnoreEnemyEffectDamageByDeployedBase(
        CardController effectDamageTarget,
        PlayerType effectSourceOwner,
        int resolvedAmount)
    {
        if (effectDamageTarget == null || effectDamageTarget.Data == null || !effectDamageTarget.Data.IsUnitLike())
        {
            return false;
        }

        PlayerType targetOwner = ResolveBattleZoneUnitOwner(effectDamageTarget);
        if (targetOwner == effectSourceOwner)
        {
            return false;
        }

        Gundam2024RuleScript.PlayerSide targetSide = targetOwner == PlayerType.Player
            ? Gundam2024RuleScript.PlayerSide.Player
            : Gundam2024RuleScript.PlayerSide.Enemy;
        CardController protectingBase = GetDeployedBaseForRuleSide(targetSide);
        if (protectingBase == null)
        {
            return false;
        }

        bool isTargetOwnerTurn = targetOwner == currentPlayerType;
        return CardBaseAllyEffectDamageImmunityExtensions.ShouldIgnoreEnemyEffectDamageFromAmount(
            effectDamageTarget,
            protectingBase,
            targetOwner,
            effectSourceOwner,
            isTargetOwnerTurn,
            resolvedAmount);
    }

    /// <summary>
    /// GD04-119：選んだ味方が、このターン中に相手ユニットからの効果ダメージを受けないか。
    /// コマンド由来と自分側の効果ダメージは通す。搭乗パイロットの効果は、そのユニットの効果として扱う。
    /// </summary>
    private bool ShouldIgnoreEnemyUnitEffectDamageByChosenAllyGrant(
        CardController effectDamageTarget,
        PlayerType? effectSourceOwner,
        CardController effectSourceCard)
    {
        if (effectDamageTarget == null
            || !effectDamageTarget.IgnoresEnemyUnitEffectDamageUntilEndOfTurn
            || !effectSourceOwner.HasValue
            || !IsEnemyUnitEffectDamageSource(effectSourceCard, effectSourceOwner.Value, effectDamageTarget))
        {
            return false;
        }

        Debug.Log(
            $"[EffectDamage] GD04-119 により相手ユニットの効果ダメージを無効 "
            + $"target:{effectDamageTarget.Data?.cardName} source:{effectSourceCard?.Data?.cardName}");
        return true;
    }

    /// <summary>効果ダメージの発生源が、対象から見て相手のユニット（またはその搭乗パイロット）か。</summary>
    private bool IsEnemyUnitEffectDamageSource(
        CardController effectSourceCard,
        PlayerType effectSourceOwner,
        CardController effectDamageTarget)
    {
        if (effectSourceCard == null || effectSourceCard.Data == null || effectDamageTarget == null)
        {
            return false;
        }

        PlayerType targetOwner = ResolveBattleZoneUnitOwner(effectDamageTarget);
        if (targetOwner == effectSourceOwner)
        {
            return false;
        }

        if (effectSourceCard.Data.IsUnitLike())
        {
            return true;
        }

        if (!effectSourceCard.Data.IsPilot())
        {
            return false;
        }

        CardController host = ResolveEffectSourceBattleHost(effectSourceCard);
        return host != null && host.Data != null && host.Data.IsUnitLike();
    }

    /// <summary>
    /// GD04-119：選んだ味方へ、このターン中の相手ユニット効果ダメージ無効を付与する。
    /// 場の常時パッシブ（UntilEndOfTurn 以外）はここでは扱わない。
    /// </summary>
    private bool TryGrantChosenAllyIgnoreEnemyUnitEffectDamageUntilEndOfTurn(
        PlayerType ownerType,
        EffectData effect,
        List<CardController> targets)
    {
        if (effect == null
            || effect.type != EffectType.AllyEnemyEffectDamageImmunity
            || effect.duration != EffectDuration.UntilEndOfTurn
            || effect.target != TargetType.AllyUnit)
        {
            return false;
        }

        bool ownedBatch = !_onlineEffectSyncActive;
        if (ownedBatch)
        {
            BeginOnlineEffectSyncBatch(ownerType);
        }

        int granted = 0;
        if (targets != null)
        {
            for (int i = 0; i < targets.Count; i++)
            {
                CardController unit = targets[i];
                if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || unit.CurrentHp <= 0)
                {
                    continue;
                }

                if (!effect.MatchesTargetUnitFilter(unit, null))
                {
                    continue;
                }

                unit.GrantIgnoreEnemyUnitEffectDamageUntilEndOfTurn();
                QueueOnlineIgnoreEnemyUnitEffectDamageUntilEndOfTurn(unit);
                granted++;
                Debug.Log(
                    $"[Effect] GD04-119 相手ユニット効果ダメージ無効を付与 "
                    + $"unit:{unit.Data.cardName} owner:{ownerType}");
            }
        }

        if (ownedBatch)
        {
            FlushOnlineEffectSyncBatch();
        }

        return granted > 0 || targets != null;
    }

    /// <summary>
    /// Acguy 等：味方場ユニットの AllyEnemyEffectDamageImmunity で敵効果ダメージを無効化するか。
    /// </summary>
    private bool ShouldIgnoreEnemyEffectDamageByAllyProtector(
        CardController effectDamageTarget,
        PlayerType effectSourceOwner,
        CardController effectSourceCard = null)
    {
        if (effectDamageTarget == null || effectDamageTarget.Data == null || !effectDamageTarget.Data.IsUnitLike())
        {
            return false;
        }

        PlayerType targetOwner = ResolveBattleZoneUnitOwner(effectDamageTarget);
        if (targetOwner == effectSourceOwner)
        {
            return false;
        }

        List<CardController> allies = targetOwner == PlayerType.Player
            ? playerBattleZoneCards
            : enemyBattleZoneCards;
        bool isTargetOwnerTurn = targetOwner == currentPlayerType;
        return CardAllyEnemyEffectDamageImmunityExtensions.ShouldIgnoreEnemyEffectDamageByAllyProtector(
            effectDamageTarget,
            allies,
            targetOwner,
            effectSourceOwner,
            isTargetOwnerTurn,
            cardGameRule != null ? cardGameRule.GetTrashCardIds() : null,
            enemyCardGameRule != null ? enemyCardGameRule.GetTrashCardIds() : null,
            effectSourceCard);
    }

    private int ResolveEffectDamageAmountForVirtualPlayerLog(
        int baseMagnitude,
        List<VirtualPlayerUnitSnap> workingPlayerOverrides,
        CardController effectDamageTarget = null,
        PlayerType? effectSourceOwner = null,
        EffectData effect = null)
    {
        bool cannotCancel = effect != null && effect.cannotCancelDamage;
        if (effectDamageTarget != null)
        {
            VirtualPlayerUnitSnap snap = workingPlayerOverrides != null
                ? FindPlayerVirtualSnap(workingPlayerOverrides, effectDamageTarget)
                : null;
            if (!cannotCancel
                && (snap != null ? snap.EffectDamageImmunityCount > 0 : effectDamageTarget.HasEffectDamageImmunity))
            {
                return 0;
            }

            int rawModifier = snap != null ? snap.EffectDamageMod : effectDamageTarget.CurrentEffectDamageModifier;
            PlayerType? targetOwner = ResolveBattleZoneUnitOwner(effectDamageTarget);
            int modifier = ResolveEffectiveEffectDamageModifier(rawModifier, targetOwner, effectSourceOwner);
            int amount = Mathf.Max(0, baseMagnitude + modifier);
            if (!cannotCancel
                && amount > 0
                && effectSourceOwner.HasValue
                && (ShouldIgnoreEnemyEffectDamageByDeployedBase(
                        effectDamageTarget,
                        effectSourceOwner.Value,
                        amount)
                    || ShouldIgnoreEnemyEffectDamageByAllyProtector(
                        effectDamageTarget,
                        effectSourceOwner.Value,
                        null)))
            {
                return 0;
            }

            return amount;
        }

        return Mathf.Max(0, baseMagnitude);
    }

    private List<CardController> ResolveEffectTargets(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect)
    {
        if (effect == null)
        {
            return new List<CardController>();
        }

        IReadOnlyList<CardFeatureData> requiredFeatures = effect.requireTargetBattlingFriendlyFeature
            || effect.requireTargetMountedPilotHasTargetFeature
            ? System.Array.Empty<CardFeatureData>()
            : effect.GetTargetFeatures();
        List<CardController> allies = ownerType == PlayerType.Player ? playerBattleZoneCards : enemyBattleZoneCards;
        List<CardController> enemies = ownerType == PlayerType.Player ? enemyBattleZoneCards : playerBattleZoneCards;
        List<CardController> result = new List<CardController>();

        // ST12-011 専用（他カードの selectionMode には一切干渉しない）
        if (IsMilliardoPeacecraftCard(sourceCard) && effect.type == EffectType.Damage)
        {
            CardController milliardoTarget = ResolveMilliardoForcedDamageTarget(sourceCard);
            if (milliardoTarget != null && milliardoTarget.CurrentHp > 0)
            {
                result.Add(milliardoTarget);
            }

            return result;
        }

        switch (effect.target)
        {
            case TargetType.Self:
                // パイロット効果の「自身」は搭乗ユニット（公式：パイロット効果はユニット側として解決）
                {
                    CardController selfTarget = ResolveEffectSourceBattleHost(sourceCard) ?? sourceCard;
                    if (selfTarget != null)
                    {
                        result.Add(selfTarget);
                    }
                }
                break;
            case TargetType.AllyUnit:
                AddFirstAliveUnit(allies, result, null, requiredFeatures);
                break;
            case TargetType.AllyOtherUnit:
                // Unset（盤面オーラ等）は他の味方全員。SelectSingle の自動解決だけ従来どおり先頭1体。
                if (effect.selectionMode.RequiresManualUnitPick())
                {
                AddFirstAliveUnit(allies, result, sourceCard, requiredFeatures);
                }
                else
                {
                    CardController excludeSelf = ResolveEffectSourceBattleHost(sourceCard) ?? sourceCard;
                    AddAllAliveUnits(allies, result, excludeSelf, requiredFeatures);
                }
                break;
            case TargetType.TokenUnit:
                AddAllAliveTokenUnits(allies, result, null, requiredFeatures);
                break;
            case TargetType.EnemyTokenUnit:
                AddAllAliveTokenUnits(enemies, result, null, requiredFeatures);
                break;
            case TargetType.EnemyUnit:
                
                if (effect.autoSelectLowestUnitStat || effect.autoSelectHighestUnitStat)
                {
                    AddAllAliveUnits(enemies, result, null, requiredFeatures);
                }
                else
                {
                    AddFirstAliveUnit(enemies, result, null, requiredFeatures);
                }
                break;
            case TargetType.RestEnemyUnit:
                AddFirstAliveRestUnit(enemies, result, requiredFeatures);
                break;
            case TargetType.AllyAllUnits:
                AddAllAliveUnits(allies, result, null, requiredFeatures);
                EnsureAllyUnitSelfInCandidateList(sourceCard, result, requiredFeatures);
                EnsurePilotMountHostInAllyCandidateList(result, requiredFeatures);
                break;
            case TargetType.EnemyAllUnits:
                AddAllAliveUnits(enemies, result, null, requiredFeatures);
                break;
            case TargetType.AnyUnit:
                AddAllAliveUnits(allies, result, null, requiredFeatures);
                AddAllAliveUnits(enemies, result, null, requiredFeatures);
                break;
        }

        TryAddOwnerDeployedBaseForFriendlyRestOrHeal(ownerType, effect, result);
        TryAddEnemyDeployedBaseForUnitOrBaseDestroy(ownerType, effect, result);

        // パイロットの【セット時】解決中は、搭乗先が一時的に盤面リストから外れる場合がある。
        // 味方全体効果ではセット先も対象へ戻し、ST11-011等の対象数0を防ぐ。
        if (effect.target == TargetType.AllyAllUnits
            && _pilotMountEffectHostUnit != null
            && _pilotMountEffectHostUnit.Data != null
            && _pilotMountEffectHostUnit.Data.IsUnitLike()
            && _pilotMountEffectHostUnit.CurrentHp > 0
            && !result.Contains(_pilotMountEffectHostUnit)
            && MatchesRequiredFeatures(_pilotMountEffectHostUnit.Data, requiredFeatures))
        {
            result.Add(_pilotMountEffectHostUnit);
        }

        FilterTargetsByUnitCondition(result, effect, sourceCard, ownerType);
        FilterSelectableEffectTargets(result, effect);
        if (effect.type == EffectType.Rest && !effect.allowAlreadyRestedTargets)
        {
            FilterOutAlreadyRestedUnits(result);
        }

        // Self の ACTIVE 化は既に ACTIVE でも「そうしたなら」後続へ進めるため、REST 絞り込みしない
        if (effect.type == EffectType.Activate && effect.target != TargetType.Self)
        {
            FilterOutNonRestedUnits(result);
        }

        if (effect.type == EffectType.Activate)
        {
            FilterOutActivateBlockedByDuringPair(result, ownerType);
            FilterOutCannotBecomeActiveUnits(result);
        }

        if (effect.requireTargetIsRest)
        {
            FilterOutNonRestedUnits(result);
        }

        if (effect.requireTargetIsNotRest)
        {
            FilterOutRestedUnits(result);
        }

        FilterToLowestStatTiedUnitsIfNeeded(result, effect);
        FilterToHighestStatTiedUnitsIfNeeded(result, effect);

        return result;
    }

    private static void AddFirstAliveUnit(
        List<CardController> source,
        List<CardController> result,
        CardController exclude = null,
        IReadOnlyList<CardFeatureData> requiredFeatures = null)
    {
        for (int i = 0; i < source.Count; i++)
        {
            CardController c = source[i];
            if (c == null || c == exclude || c.Data == null || !c.Data.IsUnitLike() || c.CurrentHp <= 0)
            {
                continue;
            }

            if (!MatchesRequiredFeatures(c, requiredFeatures))
            {
                continue;
            }

            result.Add(c);
            return;
        }
    }

    private static void AddFirstAliveRestUnit(
        List<CardController> source,
        List<CardController> result,
        IReadOnlyList<CardFeatureData> requiredFeatures = null)
    {
        for (int i = 0; i < source.Count; i++)
        {
            CardController c = source[i];
            if (c == null || c.Data == null || !c.Data.IsUnitLike() || c.CurrentHp <= 0 || !c.IsRestState)
            {
                continue;
            }

            if (!MatchesRequiredFeatures(c, requiredFeatures))
            {
                continue;
            }

            result.Add(c);
            return;
        }
    }

    private static void AddAllAliveUnits(
        List<CardController> source,
        List<CardController> result,
        CardController exclude = null,
        IReadOnlyList<CardFeatureData> requiredFeatures = null)
    {
        for (int i = 0; i < source.Count; i++)
        {
            CardController c = source[i];
            if (c == null || c == exclude || c.Data == null || !c.Data.IsUnitLike() || c.CurrentHp <= 0)
            {
                continue;
            }

            if (!MatchesRequiredFeatures(c, requiredFeatures))
            {
                continue;
            }

            if (result.Contains(c))
            {
                continue;
            }

            result.Add(c);
        }
    }

    private static void AddAllAliveTokenUnits(
        List<CardController> source,
        List<CardController> result,
        CardController exclude = null,
        IReadOnlyList<CardFeatureData> requiredFeatures = null)
    {
        for (int i = 0; i < source.Count; i++)
        {
            CardController c = source[i];
            if (c == null || c == exclude || c.Data == null || !c.Data.IsUnitToken() || c.CurrentHp <= 0)
            {
                continue;
            }

            if (!MatchesRequiredFeatures(c, requiredFeatures))
            {
                continue;
            }

            result.Add(c);
        }
    }

    private static bool MatchesRequiredFeatures(CardData card, IReadOnlyList<CardFeatureData> requiredFeatures)
    {
        if (requiredFeatures == null || requiredFeatures.Count == 0)
        {
            return true;
        }

        if (card == null)
        {
            return false;
        }

        card.EnsureFeaturesResolved();
        return card.HasAnyFeature(requiredFeatures);
        }

    private static bool MatchesRequiredFeatures(CardController unit, IReadOnlyList<CardFeatureData> requiredFeatures)
        {
        if (requiredFeatures == null || requiredFeatures.Count == 0)
            {
                return true;
        }

        if (unit?.Data == null)
        {
        return false;
        }

        return unit.HasAnyFeature(requiredFeatures);
    }

    private void ClearTimedStatModifiersOnHand(PlayerType side, EffectDuration duration)
    {
        RectTransform hand = side == PlayerType.Player
            ? cardGameRule.HandScrollContent
            : enemyCardGameRule.HandScrollContent;
        if (hand == null)
        {
            return;
        }

        for (int i = 0; i < hand.childCount; i++)
        {
            CardController c = hand.GetChild(i).GetComponent<CardController>();
            if (c != null)
            {
                c.ClearTimedStatModifiersByDuration(duration);
            }
        }
    }

    private static void ClearTimedStatModifiersOnCardList(List<CardController> cards, EffectDuration duration)
    {
        if (cards == null)
        {
            return;
        }

        for (int i = 0; i < cards.Count; i++)
        {
            CardController c = cards[i];
            if (c != null)
            {
                c.ClearTimedStatModifiersByDuration(duration);
            }
        }
    }

    private void ClearTimedStatModifiersForSide(PlayerType side, EffectDuration duration)
    {
        List<CardController> zone = side == PlayerType.Player ? playerBattleZoneCards : enemyBattleZoneCards;
        ClearTimedStatModifiersOnCardList(zone, duration);
        ClearTimedStatModifiersOnHand(side, duration);
    }

    private void ClearTimedStatModifiersForAllInPlayCards(EffectDuration duration)
    {
        ClearTimedStatModifiersForSide(PlayerType.Player, duration);
        ClearTimedStatModifiersForSide(PlayerType.Enemy, duration);
    }

    /// <summary>GD04-107 の強制アタック先をターン終了で外す。</summary>
    private void ClearForcedAttackTargetUntilEndOfTurnGrants()
    {
        _destinedBattleForcedTargets.Clear();
        ClearForcedAttackTargetUntilEndOfTurnOnZone(playerBattleZoneCards);
        ClearForcedAttackTargetUntilEndOfTurnOnZone(enemyBattleZoneCards);
        ClearForcedAttackTargetFlagsOnDeployPanel(cardGameRule);
        ClearForcedAttackTargetFlagsOnDeployPanel(enemyCardGameRule);
    }

    private static void ClearForcedAttackTargetFlagsOnDeployPanel(CardGameRule rule)
    {
        if (rule?.PlayerDeployPanel == null)
        {
            return;
        }

        CardController[] nested = rule.PlayerDeployPanel.GetComponentsInChildren<CardController>(true);
        for (int i = 0; i < nested.Length; i++)
        {
            nested[i]?.ClearForcedAttackTargetUntilEndOfTurn();
        }
    }

    private static void ClearForcedAttackTargetUntilEndOfTurnOnZone(List<CardController> zone)
    {
        if (zone == null)
        {
            return;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            zone[i]?.ClearForcedAttackTargetUntilEndOfTurn();
        }
    }

    private void ClearAttackActiveEnemyGrants(EffectDuration duration)
    {
        if (duration != EffectDuration.UntilEndOfTurn && duration != EffectDuration.UntilEndOfBattle)
        {
            return;
        }

        ClearAttackActiveEnemyGrantsOnZone(playerBattleZoneCards, duration);
        ClearAttackActiveEnemyGrantsOnZone(enemyBattleZoneCards, duration);
    }

    private static void ClearAttackActiveEnemyGrantsOnZone(List<CardController> zone, EffectDuration duration)
    {
        if (zone == null)
        {
            return;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (unit == null)
            {
                continue;
            }

            if (duration == EffectDuration.UntilEndOfTurn)
            {
                unit.ClearAttackActiveEnemyUntilEndOfTurnGrants();
            }
            else if (duration == EffectDuration.UntilEndOfBattle)
            {
                unit.ClearAttackActiveEnemyUntilEndOfBattleGrants();
            }
        }
    }

    /// <summary>AttackActiveEnemyUnit マーカーを解決（UntilEndOfTurn 等はここでランタイム付与）。
    /// 味方選択付与（AllyUnit）は <see cref="ApplyAttackActiveEnemyGrantsToTargets"/> を使う。</summary>
    private bool TryApplyAttackActiveEnemyUnitMarker(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect)
    {
        if (effect == null || effect.type != EffectType.AttackActiveEnemyUnit)
        {
            return false;
        }

        if (effect.IsAttackActiveEnemyAllyGrant())
        {
            return false;
        }

        if (effect.duration == EffectDuration.Permanent)
        {
            return true;
        }

        CardController grantHost = ResolveAttackActiveEnemyGrantHost(sourceCard);
        if (grantHost == null || grantHost.Data == null || !grantHost.Data.IsUnitLike())
        {
            Debug.LogWarning(
                $"[AttackActiveEnemyUnit] 付与先ユニットを解決できません source:{sourceCard?.Data?.cardName} owner:{ownerType}");
            return true;
        }

        GrantAttackActiveEnemyToUnit(grantHost, effect, ownerType, sourceCard);
        return true;
    }

    /// <summary>選択した味方ユニットへ AttackActiveEnemyUnit をランタイム付与する。</summary>
    private void ApplyAttackActiveEnemyGrantsToTargets(
        EffectData effect,
        PlayerType ownerType,
        List<CardController> targets)
    {
        if (effect == null || effect.type != EffectType.AttackActiveEnemyUnit || targets == null)
        {
            return;
        }

        if (effect.duration == EffectDuration.Permanent)
        {
            Debug.LogWarning(
                "[AttackActiveEnemyUnit] 味方付与では Permanent は未対応です。UntilEndOfTurn / UntilEndOfBattle を指定してください。");
            return;
        }

        int applied = 0;
        for (int i = 0; i < targets.Count; i++)
        {
            CardController target = targets[i];
            if (target == null || target.Data == null || !target.Data.IsUnitLike() || target.CurrentHp <= 0)
            {
                continue;
            }

            if (!IsCardOnBattleZone(target)
                && !ReferenceEquals(target, _pilotMountEffectHostUnit))
            {
                continue;
            }

            GrantAttackActiveEnemyToUnit(target, effect, ownerType, sourceCard: null);
            applied++;
        }

        Debug.Log(
            $"[AttackActiveEnemyUnit] 味方付与 applied:{applied}/{targets.Count} "
            + $"duration:{effect.duration} filter:{effect.FormatTargetUnitFilterDescription()} owner:{ownerType}");
    }

    private void GrantAttackActiveEnemyToUnit(
        CardController grantHost,
        EffectData effect,
        PlayerType ownerType,
        CardController sourceCard)
    {
        if (grantHost == null || grantHost.Data == null || effect == null)
        {
            return;
        }

        EffectData runtimeGrant = CloneAttackActiveEnemyRuntimeGrant(effect);
        EffectDuration duration = runtimeGrant.duration;
        if (duration == EffectDuration.UntilEndOfTurn)
        {
            grantHost.AddAttackActiveEnemyUntilEndOfTurnGrant(runtimeGrant);
            Debug.Log(
                $"[AttackActiveEnemyUnit] UntilEndOfTurn 付与: {grantHost.Data.cardName} "
                + $"attackFilter:{FormatAttackActiveEnemyAttackFilter(runtimeGrant)} "
                + $"(source:{sourceCard?.Data?.cardName} owner:{ownerType})");
        }
        else if (duration == EffectDuration.UntilEndOfBattle)
        {
            grantHost.AddAttackActiveEnemyUntilEndOfBattleGrant(runtimeGrant);
            Debug.Log(
                $"[AttackActiveEnemyUnit] UntilEndOfBattle 付与: {grantHost.Data.cardName} "
                + $"attackFilter:{FormatAttackActiveEnemyAttackFilter(runtimeGrant)} "
                + $"(source:{sourceCard?.Data?.cardName} owner:{ownerType})");
        }
        else
        {
            return;
        }

        QueueOnlineAttackActiveEnemyGrant(grantHost, runtimeGrant);
    }

    /// <summary>
    /// 味方付与用の AttackActiveEnemyUnit を、攻撃判定用のランタイム定義にコピーする。
    /// 付与先 Feature は落とす。Unset の stat に残った AP≤0 などは攻撃条件にしない。
    /// </summary>
    private static EffectData CloneAttackActiveEnemyRuntimeGrant(EffectData source)
    {
        EffectData clone = new EffectData
        {
            type = EffectType.AttackActiveEnemyUnit,
            duration = source.duration == EffectDuration.Permanent
                ? EffectDuration.UntilEndOfTurn
                : source.duration,
            target = TargetType.Self,
            selectionMode = EffectSelectionMode.Unset,
            requireTargetDamaged = source.requireTargetDamaged,
            compareTargetStatToSource = source.compareTargetStatToSource,
            requireTargetHasKeywordEffect = source.requireTargetHasKeywordEffect
        };

        bool keepStatFilter = source.HasTargetUnitStatFilter()
            && (source.compareTargetStatToSource || source.targetUnitStatCompareValue != 0);
        if (keepStatFilter)
        {
            clone.targetUnitFilterStat = source.GetTargetUnitFilterStat();
            clone.targetUnitStatCompareOp = source.targetUnitStatCompareOp;
            clone.targetUnitStatCompareValue = source.targetUnitStatCompareValue;
        }
        else
        {
            clone.targetUnitFilterStat = EffectTargetUnitFilterStat.Unset;
        }

        return clone;
    }

    private static string FormatAttackActiveEnemyAttackFilter(EffectData effect)
    {
        if (effect == null)
        {
            return "any ACTIVE";
        }

        string stat = effect.HasAttackActiveEnemyTargetStatFilter()
            ? effect.FormatAttackActiveEnemyTargetStatDescription()
            : string.Empty;
        if (effect.requireTargetHasKeywordEffect)
        {
            return string.IsNullOrEmpty(stat) ? "keyword ACTIVE" : stat + " keyword";
        }

        return string.IsNullOrEmpty(stat) ? "any ACTIVE" : stat;
    }

    private CardController ResolveAttackActiveEnemyGrantHost(CardController sourceCard)
    {
        if (sourceCard == null || sourceCard.Data == null)
        {
            return null;
        }

        if (sourceCard.Data.IsUnitLike())
        {
            return sourceCard;
        }

        if (sourceCard.Data.IsPilot())
        {
            if (sourceCard.MountedUnit != null)
        {
            return sourceCard.MountedUnit;
            }

            if (_pilotMountEffectHostUnit != null
                && _pilotMountEffectHostUnit.Data != null
                && _pilotMountEffectHostUnit.Data.IsUnitLike()
                && _pilotMountEffectHostUnit.MountedPilot == sourceCard)
            {
                return _pilotMountEffectHostUnit;
            }
        }

        return sourceCard;
    }

    private bool LogHandOnActionCandidates(PlayerType ownerType, string context, System.Action onClose = null)
    {
        return LogHandOnActionCandidates(ownerType, context, true, onClose);
    }

    private bool LogHandOnActionCandidates(PlayerType ownerType, string context, bool showPopup, System.Action onClose = null)
    {
        RectTransform hand = ownerType == PlayerType.Player
            ? cardGameRule.HandScrollContent
            : enemyCardGameRule.HandScrollContent;
        if (hand == null)
        {
            return false;
        }

        List<string> candidates = new List<string>();
        List<CardData> cards = new List<CardData>();
        for (int i = 0; i < hand.childCount; i++)
        {
            CardController cc = hand.GetChild(i).GetComponent<CardController>();
            if (cc == null || cc.Data == null)
            {
                continue;
            }

            if (IsOnActionCommandSelectable(ownerType, cc))
            {
                candidates.Add($"{cc.Data.id}:{cc.Data.cardName}");
                cards.Add(cc.Data);
            }
        }

        if (candidates.Count == 0)
        {
            Debug.Log($"[OnActionCandidates] context:{context} side:{ownerType} none");
            return false;
        }

        Debug.Log($"[OnActionCandidates] context:{context} side:{ownerType} cards:{string.Join(", ", candidates)}");
        if (showPopup)
        {
            ShowOnActionHandCandidatesPopup(ownerType, context, cards, onClose);
        }
        return true;
    }

    /// <summary>
    /// エネミー OnAction：手札の利用可能なコマンドカードをログ出力し、一覧ポップアップを出す。候補があるとき true（Close まで攻撃フロー待機）。
    /// </summary>
    private bool TryShowEnemyOnActionCommandCandidatesPopup(
        string context,
        System.Action onStepDone,
        CardController attackingUnitInAttackFlow = null)
    {
        RectTransform hand = enemyCardGameRule != null ? enemyCardGameRule.HandScrollContent : null;
        List<CardData> commandCards = new List<CardData>();
        List<CardController> eligibleEnemyHandCommands = new List<CardController>();
        List<string> logLines = new List<string>();
        if (hand != null)
        {
            for (int i = 0; i < hand.childCount; i++)
            {
                CardController cc = hand.GetChild(i).GetComponent<CardController>();
                if (cc == null || cc.Data == null || !cc.Data.IsCommand())
                {
                    continue;
                }

                if (!IsOnActionCommandSelectable(PlayerType.Enemy, cc))
                {
                    continue;
                }

                eligibleEnemyHandCommands.Add(cc);
                commandCards.Add(cc.Data);
                logLines.Add($"{cc.Data.cardName} (id:{cc.Data.id}, cost:{cc.CurrentCost}, lv:{cc.CurrentLevel})");
            }
        }

        if (commandCards.Count == 0)
        {
            Debug.Log($"[EnemyOnActionCommands] context:{context} (none)");
            return false;
        }

        Debug.Log(
            $"[EnemyOnActionCommands] context:{context} count:{commandCards.Count} → {string.Join(" | ", logLines)}");

        LogFullBoardSnapshotForCommandTiming(context, PlayerType.Enemy, attackingUnitInAttackFlow);
        LogEnemyAiOnActionHypotheticalSearchSpace(context, eligibleEnemyHandCommands, attackingUnitInAttackFlow);

        if (hand != null)
        {
            for (int vi = 0; vi < hand.childCount; vi++)
            {
                CardController cc = hand.GetChild(vi).GetComponent<CardController>();
                if (cc == null || cc.Data == null || !cc.Data.IsCommand())
                {
                    continue;
                }

                if (!IsOnActionCommandSelectable(PlayerType.Enemy, cc))
                {
                    continue;
                }

                LogVirtualOnActionCommandOutcomeForPlayerUnits(cc, PlayerType.Enemy, context);
                if (attackFlowBlockRedirectUnit != null)
                {
                    LogVirtualOnActionCommandOutcomeForFocusBlockerUnit(cc, PlayerType.Enemy, attackFlowBlockRedirectUnit, context);
                }
            }
        }

        if (CardImagePrefab == null || ResolveBattleCanvas() == null)
        {
            Debug.LogWarning("[EnemyOnActionCommands] CardImagePrefab or canvas missing — skip popup.");
            onStepDone?.Invoke();
            return false;
        }

        ShowOnActionHandCandidatesPopup(PlayerType.Enemy, $"{context} [commands]", commandCards, onStepDone);
        return true;
    }


    private bool TryRunAttackBlockSteps(PlayerType defenderSide, PlayerType attackerSide, System.Action onComplete, CardController attackingUnitInAttackFlow = null)
    {
        return TryRunAttackActionSteps(defenderSide, attackerSide, onComplete, attackingUnitInAttackFlow);
    }

    /// <summary>
    /// ターン終了時の OnAction。非ターンプレイヤー→ターンプレイヤー→交互。両者 ActionEnd で終了。
    /// </summary>
    private bool TryRunTurnEndOnActionPhases(PlayerType endingTurnSide, System.Action onComplete)
    {
        PlayerType nonTurnSide = OpponentSide(endingTurnSide);
        BeginActionStepSession(
            endingTurnSide,
            nonTurnSide,
            isAttackContext: false,
            defenderContext: "turn end:enemy-action",
            attackerContext: "turn end:player-action",
            attackingUnit: null,
            onComplete);
        return true;
    }

    /// <summary>
    /// 攻撃フロー後半：ブロック応答後の OnAction（防御側→攻撃側）。
    /// 【起動・アクション】はアクション一覧から条件付きで選択する。
    /// </summary>
    private bool TryRunAttackOnActionPhasesAfterBlock(
        PlayerType defenderSide,
        PlayerType attackerSide,
        System.Action onComplete,
        CardController attackingUnitInAttackFlow = null,
        CardController defendingUnitInAttackFlow = null)
    {
        string defenderContext = defenderSide == PlayerType.Player
            ? "attack:player-action"
            : "attack:enemy-action";
        string attackerContext = attackerSide == PlayerType.Player
            ? "attack:player-action"
            : "attack:enemy-action";

        CardController defendingUnitForSession = defendingUnitInAttackFlow;
        if (defendingUnitForSession == null || defendingUnitForSession.CurrentHp <= 0)
        {
            defendingUnitForSession = attackFlowBlockRedirectUnit != null
                ? attackFlowBlockRedirectUnit
                : attackFlowDeclaredDefenderUnit;
        }

        if (attackingUnitInAttackFlow != null)
        {
            attackFlowAttackerUnit = attackingUnitInAttackFlow;
            pendingUnitAttackAttacker = attackingUnitInAttackFlow;
            AssignBattleInstanceIdIfNeeded(attackingUnitInAttackFlow);
        }

        if (defendingUnitForSession != null)
        {
            if (attackFlowBlockRedirectUnit == null
                || !IsSameBattleUnit(attackFlowBlockRedirectUnit, defendingUnitForSession))
            {
                attackFlowDeclaredDefenderUnit = defendingUnitForSession;
            }

            AssignBattleInstanceIdIfNeeded(defendingUnitForSession);
        }

        BeginActionStepSession(
            attackerSide,
            defenderSide,
            isAttackContext: true,
            defenderContext,
            attackerContext,
            attackingUnitInAttackFlow,
            onComplete,
            defendingUnitForSession);
        return true;
    }

    private bool TryRunAttackActionSteps(
        PlayerType defenderSide,
        PlayerType attackerSide,
        System.Action onComplete,
        CardController attackingUnitInAttackFlow = null,
        CardController defendingUnitInAttackFlow = null)
    {
        if (enableShieldAttackFlowDebugLog)
        {
            Debug.Log(
                $"[AttackFlow] OnAction order: defender action step → attacker action step "
                + $"(defender:{defenderSide} attacker:{attackerSide})");
        }

        if (IsOnPlayedEffectResolving)
        {
            Debug.Log(
                "[AttackFlow] Defer opponent action step until OnPlayed (attack-time deploy effects) settle.");
            StartCoroutine(CoTryRunAttackActionStepsAfterOnPlayedSettled(
                defenderSide,
                attackerSide,
                onComplete,
                attackingUnitInAttackFlow,
                defendingUnitInAttackFlow));
            return true;
        }

        return TryRunAttackOnActionPhasesAfterBlock(
            defenderSide,
            attackerSide,
            onComplete,
            attackingUnitInAttackFlow,
            defendingUnitInAttackFlow);
    }

    private IEnumerator CoTryRunAttackActionStepsAfterOnPlayedSettled(
        PlayerType defenderSide,
        PlayerType attackerSide,
        System.Action onComplete,
        CardController attackingUnitInAttackFlow,
        CardController defendingUnitInAttackFlow)
    {
        yield return new WaitUntil(() => !IsOnPlayedEffectResolving);
        TryRunAttackOnActionPhasesAfterBlock(
            defenderSide,
            attackerSide,
            onComplete,
            attackingUnitInAttackFlow,
            defendingUnitInAttackFlow);
    }

    /// <summary>プレイヤー盤面ユニットの仮想 HP/AP（本番の CardController は変更しない）。</summary>
    private sealed class VirtualPlayerUnitSnap
    {
        public CardController Controller;
        public int Slot;
        public string Name;
        public int Id;
        public int Hp;
        public int Ap;
        public int EffectDamageMod;
        public int EffectDamageImmunityCount;
    }

    /// <summary>味方・敵バトルゾーン両方の仮想ユニット（アタック時 OnAction の A/B 仮想ログ用）。</summary>
    private sealed class VirtualBattleUnitSnap
    {
        public CardController Controller;
        public PlayerType FieldOwner;
        public int Slot;
        public string Name;
        public int Id;
        public int Hp;
        public int Ap;
        public bool IsRest;
        public int EffectDamageMod;
        public int EffectDamageImmunityCount;
        public bool FirstStrike;
    }

    private List<VirtualBattleUnitSnap> BuildFullBattleVirtualSnapshot()
    {
        List<VirtualBattleUnitSnap> list = new List<VirtualBattleUnitSnap>();
        if (playerBattleZoneCards != null)
        {
            for (int i = 0; i < playerBattleZoneCards.Count; i++)
            {
                CardController c = playerBattleZoneCards[i];
                if (c == null || c.Data == null || !c.Data.IsUnitLike())
                {
                    continue;
                }

                list.Add(new VirtualBattleUnitSnap
                {
                    Controller = c,
                    FieldOwner = PlayerType.Player,
                    Slot = i,
                    Name = c.Data.cardName,
                    Id = c.Data.id,
                    Hp = c.CurrentHp,
                    Ap = c.CurrentPower,
                    IsRest = c.IsRestState,
                    EffectDamageMod = c.CurrentEffectDamageModifier,
                    EffectDamageImmunityCount = c.CurrentEffectDamageImmunityCount,
                    FirstStrike = c.HasFirstStrike(),
                });
            }
        }

        if (enemyBattleZoneCards != null)
        {
            for (int i = 0; i < enemyBattleZoneCards.Count; i++)
            {
                CardController c = enemyBattleZoneCards[i];
                if (c == null || c.Data == null || !c.Data.IsUnitLike())
                {
                    continue;
                }

                list.Add(new VirtualBattleUnitSnap
                {
                    Controller = c,
                    FieldOwner = PlayerType.Enemy,
                    Slot = i,
                    Name = c.Data.cardName,
                    Id = c.Data.id,
                    Hp = c.CurrentHp,
                    Ap = c.CurrentPower,
                    IsRest = c.IsRestState,
                    EffectDamageMod = c.CurrentEffectDamageModifier,
                    EffectDamageImmunityCount = c.CurrentEffectDamageImmunityCount,
                    FirstStrike = c.HasFirstStrike(),
                });
            }
        }

        return list;
    }

    private List<VirtualPlayerUnitSnap> BuildVirtualPlayerZoneSnapshot()
    {
        List<VirtualPlayerUnitSnap> list = new List<VirtualPlayerUnitSnap>();
        if (playerBattleZoneCards == null)
        {
            return list;
        }

        for (int i = 0; i < playerBattleZoneCards.Count; i++)
        {
            CardController c = playerBattleZoneCards[i];
            if (c == null || c.Data == null || !c.Data.IsUnitLike())
            {
                continue;
            }

            list.Add(new VirtualPlayerUnitSnap
            {
                Controller = c,
                Slot = i,
                Name = c.Data.cardName,
                Id = c.Data.id,
                Hp = c.CurrentHp,
                Ap = c.CurrentPower,
                EffectDamageMod = c.CurrentEffectDamageModifier,
                EffectDamageImmunityCount = c.CurrentEffectDamageImmunityCount,
            });
        }

        return list;
    }

    private static List<VirtualPlayerUnitSnap> CloneVirtualPlayerSnaps(List<VirtualPlayerUnitSnap> source)
    {
        List<VirtualPlayerUnitSnap> dst = new List<VirtualPlayerUnitSnap>(source.Count);
        for (int i = 0; i < source.Count; i++)
        {
            VirtualPlayerUnitSnap s = source[i];
            dst.Add(new VirtualPlayerUnitSnap
            {
                Controller = s.Controller,
                Slot = s.Slot,
                Name = s.Name,
                Id = s.Id,
                Hp = s.Hp,
                Ap = s.Ap,
                EffectDamageMod = s.EffectDamageMod,
                EffectDamageImmunityCount = s.EffectDamageImmunityCount,
            });
        }

        return dst;
    }

    private static VirtualPlayerUnitSnap FindPlayerVirtualSnap(List<VirtualPlayerUnitSnap> list, CardController unit)
    {
        if (unit == null || list == null)
        {
            return null;
        }

        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Controller == unit)
            {
                return list[i];
            }
        }

        return null;
    }

    private static void ApplyVirtualStatToSnap(VirtualPlayerUnitSnap snap, int signedValue, EffectStatTarget statTarget)
    {
        switch (statTarget)
        {
            case EffectStatTarget.AP:
                snap.Ap = Mathf.Max(0, snap.Ap + signedValue);
                break;
            case EffectStatTarget.HP:
                snap.Hp = Mathf.Max(0, snap.Hp + signedValue);
                break;
            case EffectStatTarget.EffectDamage:
                snap.EffectDamageMod += signedValue;
                break;
            case EffectStatTarget.EffectDamageImmunity:
                snap.EffectDamageImmunityCount = Mathf.Max(0, snap.EffectDamageImmunityCount + (signedValue > 0 ? 1 : signedValue < 0 ? -1 : 0));
                break;
            case EffectStatTarget.IncomingDamageReduction:
            case EffectStatTarget.BattleDamageFromEnemyUnitReduction:
                // 仮想評価では HP/AP を変えず、実戦闘側の軽減レイヤーに委ねる
                break;
            default:
                snap.Ap = Mathf.Max(0, snap.Ap + signedValue);
                snap.Hp = Mathf.Max(0, snap.Hp + signedValue);
                break;
        }
    }

    private static string FormatVirtualPlayerUnitsLine(List<VirtualPlayerUnitSnap> snaps)
    {
        if (snaps == null || snaps.Count == 0)
        {
            return "(no player units on field)";
        }

        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        for (int i = 0; i < snaps.Count; i++)
        {
            VirtualPlayerUnitSnap s = snaps[i];
            if (i > 0)
            {
                sb.Append("  |  ");
            }

            sb.Append('#').Append(s.Slot).Append(':').Append(s.Name).Append("(id:").Append(s.Id).Append(") AP=").Append(s.Ap).Append(" HP=").Append(s.Hp);
        }

        return sb.ToString();
    }

    private static List<VirtualBattleUnitSnap> CloneVirtualBattleSnaps(List<VirtualBattleUnitSnap> source)
    {
        if (source == null)
        {
            return new List<VirtualBattleUnitSnap>();
        }

        List<VirtualBattleUnitSnap> dst = new List<VirtualBattleUnitSnap>(source.Count);
        for (int i = 0; i < source.Count; i++)
        {
            VirtualBattleUnitSnap s = source[i];
            dst.Add(new VirtualBattleUnitSnap
            {
                Controller = s.Controller,
                FieldOwner = s.FieldOwner,
                Slot = s.Slot,
                Name = s.Name,
                Id = s.Id,
                Hp = s.Hp,
                Ap = s.Ap,
                IsRest = s.IsRest,
                EffectDamageMod = s.EffectDamageMod,
                EffectDamageImmunityCount = s.EffectDamageImmunityCount,
                FirstStrike = s.FirstStrike,
            });
        }

        return dst;
    }

    private static VirtualBattleUnitSnap FindBattleVirtualSnap(List<VirtualBattleUnitSnap> list, CardController unit)
    {
        if (unit == null || list == null)
        {
            return null;
        }

        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Controller == unit)
            {
                return list[i];
            }
        }

        return null;
    }

    private static void ApplyVirtualStatToBattleSnap(VirtualBattleUnitSnap snap, int signedValue, EffectStatTarget statTarget)
    {
        switch (statTarget)
        {
            case EffectStatTarget.AP:
                snap.Ap = Mathf.Max(0, snap.Ap + signedValue);
                break;
            case EffectStatTarget.HP:
                snap.Hp = Mathf.Max(0, snap.Hp + signedValue);
                break;
            case EffectStatTarget.EffectDamage:
                snap.EffectDamageMod += signedValue;
                break;
            case EffectStatTarget.EffectDamageImmunity:
                snap.EffectDamageImmunityCount = Mathf.Max(0, snap.EffectDamageImmunityCount + (signedValue > 0 ? 1 : signedValue < 0 ? -1 : 0));
                break;
            case EffectStatTarget.IncomingDamageReduction:
            case EffectStatTarget.BattleDamageFromEnemyUnitReduction:
                break;
            default:
                snap.Ap = Mathf.Max(0, snap.Ap + signedValue);
                snap.Hp = Mathf.Max(0, snap.Hp + signedValue);
                break;
        }
    }

    private static int ResolveVirtualEffectDamageAmount(
        int baseMagnitude,
        List<VirtualBattleUnitSnap> working,
        VirtualBattleUnitSnap effectDamageTarget = null,
        PlayerType? effectSourceOwner = null)
    {
        if (effectDamageTarget != null && effectDamageTarget.EffectDamageImmunityCount > 0)
        {
            return 0;
        }

        if (effectDamageTarget == null)
        {
            return Mathf.Max(0, baseMagnitude);
        }

        int modifier = ResolveEffectiveEffectDamageModifier(
            effectDamageTarget.EffectDamageMod,
            effectDamageTarget.FieldOwner,
            effectSourceOwner);
        return Mathf.Max(0, baseMagnitude + modifier);
    }

    private static void ApplyVirtualBattleEffectToTargetsOnSnaps(
        List<VirtualBattleUnitSnap> working,
        EffectData effect,
        List<CardController> targets,
        int magnitude,
        CardController sourceCard = null,
        PlayerType? effectSourceOwner = null)
    {
        if (working == null || effect == null || targets == null)
        {
            return;
        }

        if (!effectSourceOwner.HasValue && sourceCard != null && working != null)
        {
            VirtualBattleUnitSnap sourceSnap = FindBattleVirtualSnap(working, sourceCard);
            if (sourceSnap != null)
            {
                effectSourceOwner = sourceSnap.FieldOwner;
            }
        }

        if (magnitude == 0 && !effect.type.UsesTargetCountValue())
        {
            return;
        }

        if (effect.type == EffectType.Draw || effect.type == EffectType.Look || effect.type == EffectType.AddToHandFromLooked
            || effect.type == EffectType.DeployUnitFromLooked
            || effect.type == EffectType.MountPilotFromLooked
            || effect.type == EffectType.ReturnLookedRemainderToDeckTop
            || effect.type == EffectType.ShuffleLookedRemainderToDeckBottom
            || effect.type == EffectType.ChooseLookedRemainderDisposition
            || effect.type == EffectType.ChooseLookedToDeckTopThenTrashRemainder
            || effect.type == EffectType.ChooseLookedToDeckTopThenBottomRemainder
            || effect.type == EffectType.MillTopToTrash
            || effect.type == EffectType.ExileFromDeck
            || effect.type == EffectType.ExileFromTrash
            || effect.type == EffectType.ReturnFromTrashToDeckAndShuffle
            || effect.type == EffectType.ReturnFromTrashToDeckAndShuffle
            || effect.type == EffectType.BlockRedirect || effect.type == EffectType.HighMobility
            || effect.type == EffectType.BattleDamageImmunityFromLowApEnemy
            || effect.type == EffectType.AttackActiveEnemyUnit
            || effect.type == EffectType.PreventNextStartPhaseActive
            || effect.type == EffectType.AddShieldToHand || effect.type == EffectType.AddSelfToHand
            || effect.type == EffectType.DeploySelfToShield || effect.type == EffectType.DeployShieldFromHand
            || effect.type == EffectType.DeployBase
            || effect.type == EffectType.DeploySelfAsBattleUnit
            || effect.type == EffectType.Suppress
            || effect.type == EffectType.Breach
            || effect.type == EffectType.EffectBattle
            || effect.type == EffectType.RecoverHp
            || effect.type == EffectType.ChooseOne
            || effect.type == EffectType.RestResource
            || effect.type == EffectType.ActivateResource
            || effect.type == EffectType.AddFromTrashToHand
            || effect.type == EffectType.AddObservedToHandFromTrash
            || effect.type == EffectType.MountSelfFromTrashAsPilot
            || effect.type == EffectType.ActivateMountedCardOnMain
            || effect.type == EffectType.ActivateMountedCardOnAction
            || effect.type == EffectType.ActivateObservedSpecialMoveCommandOnMain
            || effect.type == EffectType.ActivateSelfOnMain)
        {
            return;
        }

        if (effect.type == EffectType.Bounce)
        {
            int limit = effect.value > 0 ? effect.value : targets.Count;
            int removed = 0;
            for (int i = 0; i < targets.Count && removed < limit; i++)
            {
                CardController t = targets[i];
                if (t == null)
                {
                    continue;
                }

                VirtualBattleUnitSnap snap = FindBattleVirtualSnap(working, t);
                if (snap != null && working.Remove(snap))
                {
                    removed++;
                }
            }

            return;
        }

        if (effect.type == EffectType.Rest)
        {
            int limit = ResolveRestEffectApplyLimit(effect, targets.Count);
            int rested = 0;
            for (int i = 0; i < targets.Count && rested < limit; i++)
            {
                CardController t = targets[i];
                if (t == null)
                {
                    continue;
                }

                VirtualBattleUnitSnap snap = FindBattleVirtualSnap(working, t);
                if (snap == null || snap.IsRest)
                {
                    continue;
                }

                snap.IsRest = true;
                rested++;
            }

            return;
        }

        if (effect.type == EffectType.Destroy)
        {
            int limit = effect.value > 0 ? effect.value : targets.Count;
            int removed = 0;
            for (int i = 0; i < targets.Count && removed < limit; i++)
            {
                CardController t = targets[i];
                if (t == null)
                {
                    continue;
                }

                VirtualBattleUnitSnap snap = FindBattleVirtualSnap(working, t);
                if (snap != null && working.Remove(snap))
                {
                    removed++;
                }
            }

            return;
        }

        for (int i = 0; i < targets.Count; i++)
        {
            CardController t = targets[i];
            if (t == null || t.Data == null)
            {
                continue;
            }

            VirtualBattleUnitSnap snap = FindBattleVirtualSnap(working, t);
            if (snap == null)
            {
                continue;
            }

            switch (effect.type)
            {
                case EffectType.Damage:
                {
                    int damageAmount = ResolveVirtualEffectDamageAmount(
                        magnitude,
                        working,
                        snap,
                        effectSourceOwner);
                    snap.Hp = Mathf.Max(0, snap.Hp - damageAmount);
                    break;
                }
                case EffectType.Buff:
                    ApplyVirtualStatToBattleSnap(snap, magnitude, effect.statTarget);
                    break;
                case EffectType.Debuff:
                    ApplyVirtualStatToBattleSnap(snap, -magnitude, effect.statTarget);
                    break;
            }
        }
    }

    private static string FormatVirtualBattleFieldLine(List<VirtualBattleUnitSnap> snaps)
    {
        if (snaps == null || snaps.Count == 0)
        {
            return "(empty)";
        }

        System.Text.StringBuilder sb = new System.Text.StringBuilder(snaps.Count * 48);
        sb.Append("味方 ");
        AppendVirtualBattleSideSlice(sb, snaps, PlayerType.Player);
        sb.Append(" | 敵 ");
        AppendVirtualBattleSideSlice(sb, snaps, PlayerType.Enemy);
        return sb.ToString();
    }

    private static void AppendVirtualBattleSideSlice(
        System.Text.StringBuilder sb,
        List<VirtualBattleUnitSnap> snaps,
        PlayerType owner)
    {
        List<int> indices = new List<int>();
        for (int i = 0; i < snaps.Count; i++)
        {
            if (snaps[i].FieldOwner == owner)
            {
                indices.Add(i);
            }
        }

        indices.Sort((a, b) => snaps[a].Slot.CompareTo(snaps[b].Slot));
        if (indices.Count == 0)
        {
            sb.Append("(none)");
            return;
        }

        for (int k = 0; k < indices.Count; k++)
        {
            if (k > 0)
            {
                sb.Append("  |  ");
            }

            VirtualBattleUnitSnap s = snaps[indices[k]];
            sb.Append('#').Append(s.Slot).Append(':').Append(s.Name).Append("(id:").Append(s.Id).Append(") AP=").Append(s.Ap).Append(" HP=").Append(s.Hp);
        }
    }

    /// <summary>仮想枝の見出し用。0→PatternA, 1→PatternB …（26 超は Pattern27 形式）。</summary>
    private static string FormatHypothesisPatternLetterLabel(int zeroBasedIndex)
    {
        if (zeroBasedIndex < 0)
        {
            zeroBasedIndex = 0;
        }

        if (zeroBasedIndex < 26)
        {
            return "Pattern" + (char)('A' + zeroBasedIndex);
        }

        return "Pattern" + (zeroBasedIndex + 1);
    }

    /// <summary>ユニットが座っているバトルゾーンのスロット番号（見つからなければ -1）。</summary>
    private int TryGetUnitBattleZoneSlotIndex(CardController unit)
    {
        if (unit == null)
        {
            return -1;
        }

        if (playerBattleZoneCards != null)
        {
            for (int i = 0; i < playerBattleZoneCards.Count; i++)
            {
                if (playerBattleZoneCards[i] == unit)
                {
                    return i;
                }
            }
        }

        if (enemyBattleZoneCards != null)
        {
            for (int i = 0; i < enemyBattleZoneCards.Count; i++)
            {
                if (enemyBattleZoneCards[i] == unit)
                {
                    return i;
                }
            }
        }

        return -1;
    }

    /// <summary>
    /// OnAction 仮想適用後の盤面スナップ上で、攻撃中ユニット vs 宣言／ブロック防御ユニットの 1 交換を簡易計算してログする（本番は変更しない）。
    /// 計算式は <see cref="TryUnitVsUnitAttack"/> の相互 ApplyDamage に合わせ AP をダメージ量とする（OnAttack 連鎖は未再現）。
    /// </summary>
    private void LogVirtualHypotheticalBattleExchangeAfterOnActionCommand(
        List<VirtualBattleUnitSnap> snapsAfterOnActionCommand,
        CardController hypotheticalCommandTarget,
        string patternLabel,
        int pickIndex,
        CardController command,
        PlayerType commandOwnerSide,
        CardController attackingUnitInAttackFlow,
        string relatedHypotheticalLogTag)
    {
        if (!EnableVerboseBattleDebugLogs)
        {
            return;
        }

        if (snapsAfterOnActionCommand == null || hypotheticalCommandTarget?.Data == null || command?.Data == null
            || attackingUnitInAttackFlow == null || attackingUnitInAttackFlow.Data == null)
        {
            return;
        }

        if (attackFlowStrikeKind == AttackFlowStrikeKind.None)
        {
            return;
        }

        if (attackFlowStrikeKind == AttackFlowStrikeKind.Shield)
        {
            Debug.Log(
                "[OnActionHypotheticalBattleSim] relatedTag:" + relatedHypotheticalLogTag + " patternLabel:" + patternLabel + " pickIndex:"
                + pickIndex + " hypotheticalCommandPick:" + hypotheticalCommandTarget.Data.cardName + "(id:" + hypotheticalCommandTarget.Data.id
                + ") cmdId:" + command.Data.id + " note:strike:Shield — unitVsUnit exchange sim skipped.");
            return;
        }

        if (attackFlowStrikeKind != AttackFlowStrikeKind.UnitVsUnit)
        {
            return;
        }

        CardController combatDefender = attackFlowBlockRedirectUnit != null ? attackFlowBlockRedirectUnit : attackFlowDeclaredDefenderUnit;
        if (combatDefender == null || combatDefender.Data == null || !combatDefender.Data.IsUnitLike())
        {
            Debug.Log(
                "[OnActionHypotheticalBattleSim] relatedTag:" + relatedHypotheticalLogTag + " patternLabel:" + patternLabel + " pickIndex:"
                + pickIndex + " note:UnitVsUnit but no combat defender in AttackContext — exchange sim skipped.");
            return;
        }

        List<VirtualBattleUnitSnap> battle = CloneVirtualBattleSnaps(snapsAfterOnActionCommand);
        VirtualBattleUnitSnap atkSnap = FindBattleVirtualSnap(battle, attackingUnitInAttackFlow);
        VirtualBattleUnitSnap defSnap = FindBattleVirtualSnap(battle, combatDefender);
        if (atkSnap == null || defSnap == null)
        {
            Debug.Log(
                "[OnActionHypotheticalBattleSim] relatedTag:" + relatedHypotheticalLogTag + " patternLabel:" + patternLabel + " pickIndex:"
                + pickIndex + " note:attacker or defender not in virtual snapshot — exchange sim skipped.");
            return;
        }

        int atkPower = atkSnap.Ap;
        int defPower = defSnap.Ap;
        int atkHpBefore = atkSnap.Hp;
        int defHpBefore = defSnap.Hp;
        if (atkHpBefore <= 0)
        {
            Debug.Log(
                "[OnActionHypotheticalBattleSim] relatedTag:" + relatedHypotheticalLogTag + " patternLabel:" + patternLabel + " pickIndex:"
                + pickIndex + " note:virtual attacker HP<=0 after command — exchange sim skipped.");
            return;
        }

        defSnap.Hp = Mathf.Max(0, defSnap.Hp - atkPower);
        atkSnap.Hp = Mathf.Max(0, atkSnap.Hp - defPower);

        System.Text.StringBuilder sb = new System.Text.StringBuilder(900);
        sb.Append("[OnActionHypotheticalBattleSim] relatedTag:").Append(relatedHypotheticalLogTag).Append(" patternLabel:").Append(patternLabel)
            .Append(" pickIndex:").Append(pickIndex).Append(" hypotheticalCommandPick:").Append(hypotheticalCommandTarget.Data.cardName).Append("(id:")
            .Append(hypotheticalCommandTarget.Data.id).Append(") cmd:").Append(command.Data.cardName).Append("(id:").Append(command.Data.id).Append(") side:")
            .Append(commandOwnerSide).AppendLine();
        sb.AppendLine(
            "  note:Virtual 1-exchange after OnAction on field: defender.HP -= attacker.AP; attacker.HP -= defender.AP (AP from virtual snap post-command). OnAttack-timing modifiers not re-applied.");
        sb.Append("  combatAttacker:").Append(attackingUnitInAttackFlow.Data.cardName).Append("(id:").Append(attackingUnitInAttackFlow.Data.id)
            .Append(") virtualAP=").Append(atkPower).Append(" virtualHP_beforeExchange=").Append(atkHpBefore).AppendLine();
        sb.Append("  combatDefender:").Append(combatDefender.Data.cardName).Append("(id:").Append(combatDefender.Data.id).Append(") virtualAP=")
            .Append(defPower).Append(" virtualHP_beforeExchange=").Append(defHpBefore);
        if (attackFlowBlockRedirectUnit != null && combatDefender == attackFlowBlockRedirectUnit)
        {
            sb.Append(" [defenderIsBlockRedirectUnit]");
        }

        sb.AppendLine();
        sb.Append("  exchangeCalc: defenderHP ").Append(defHpBefore).Append(" - attackerAP ").Append(atkPower).Append(" -> ").Append(defSnap.Hp)
            .Append("; attackerHP ").Append(atkHpBefore).Append(" - defenderAP ").Append(defPower).Append(" -> ").Append(atkSnap.Hp).AppendLine();
        sb.Append("  virtualFieldOneLineAfterCommandAndCombat: ").Append(FormatVirtualBattleFieldLine(battle)).AppendLine();
        sb.AppendLine("  === VirtualField_AP_HP_by_side_afterCommandAndCombat (攻撃中=[ユニットナウ] / ブロック中=[ブロックナウ]) ===");
        AppendCompactVirtualSideUnitsApHpLine(sb, "味方", playerBattleZoneCards, battle, PlayerType.Player, attackingUnitInAttackFlow, attackFlowBlockRedirectUnit);
        AppendCompactVirtualSideUnitsApHpLine(sb, "敵", enemyBattleZoneCards, battle, PlayerType.Enemy, attackingUnitInAttackFlow, attackFlowBlockRedirectUnit);
        if (attackingUnitInAttackFlow != null && attackFlowBlockRedirectUnit != null)
        {
            AppendAttackBlockNowVsAttackNowCalcLines(sb, attackingUnitInAttackFlow, attackFlowBlockRedirectUnit, battle);
        }

        Debug.Log(sb.ToString());
    }

    /// <summary>
    /// OnAction で敵ユニット候補ごとに「そのユニットを選んだ場合の仮想盤面」を、本番スナップショットと同型でログする（ゲーム状態は変更しない）。
    /// </summary>
    /// <param name="logTagPrimary">先頭 1 行のタグ（敵 AI 探索用は <c>[EnemyAiOnActionHypothetical]</c> など）。</param>
    /// <param name="logTagDetail">詳細盤面ログのタグ。</param>
    /// <param name="searchRole">ログ上の発生源（AI 向けに区別）。</param>
    private void LogOnActionHypotheticalBoardForEnemyPick(
        CardController command,
        PlayerType commandOwnerSide,
        EffectData effect,
        CardController hypotheticalEnemyTarget,
        int candidateIndex,
        CardController attackingUnitInAttackFlow,
        int commandQueueIndex,
        int commandQueueCount,
        string logTagPrimary = "[OnActionHypotheticalBoard]",
        string logTagDetail = "[OnActionHypotheticalBoardDetail]",
        string searchRole = "OnActionTargetPicker")
    {
        if (!EnableVerboseBattleDebugLogs)
        {
            return;
        }

        if (command == null || command.Data == null || effect == null || hypotheticalEnemyTarget == null
            || hypotheticalEnemyTarget.Data == null)
        {
            return;
        }

        string patternLabel = FormatHypothesisPatternLetterLabel(candidateIndex);
        int targetSlot = TryGetUnitBattleZoneSlotIndex(hypotheticalEnemyTarget);

        List<VirtualBattleUnitSnap> before = BuildFullBattleVirtualSnapshot();
        List<VirtualBattleUnitSnap> after = CloneVirtualBattleSnaps(before);
        int hypotheticalMagnitude = ResolveEffectMagnitude(effect, commandOwnerSide, command);
        ApplyVirtualBattleEffectToTargetsOnSnaps(
            after,
            effect,
            new List<CardController> { hypotheticalEnemyTarget },
            hypotheticalMagnitude,
            command,
            commandOwnerSide);
        LogVirtualHypotheticalBattleExchangeAfterOnActionCommand(
            after,
            hypotheticalEnemyTarget,
            patternLabel,
            candidateIndex,
            command,
            commandOwnerSide,
            attackingUnitInAttackFlow,
            logTagPrimary);
        System.Text.StringBuilder header = new System.Text.StringBuilder(512);
        header.AppendLine(
            logTagPrimary + " patternRow:" + patternLabel + " pickIndex:" + candidateIndex + " targetUnit:"
            + hypotheticalEnemyTarget.Data.cardName + "(id:" + hypotheticalEnemyTarget.Data.id + ") zoneSlotIndex:#" + targetSlot
            + " cmdId:" + command.Data.id);
        header.Append(logTagPrimary).Append(" searchRole:").Append(searchRole).Append(" patternLabel:").Append(patternLabel)
            .Append(" hypothesisPattern:PickEnemyIndex_").Append(candidateIndex).Append("_IfPick_")
            .Append(hypotheticalEnemyTarget.Data.cardName).Append("(id:").Append(hypotheticalEnemyTarget.Data.id).Append(")")
            .Append(" command:").Append(command.Data.cardName).Append("(id:").Append(command.Data.id).Append(")")
            .Append(" effect:").Append(effect.type).Append(" value:").Append(effect.value).Append(" stat:").Append(effect.statTarget)
            .Append(" side:").Append(commandOwnerSide).Append(" zoneSlotIndex:#").Append(targetSlot);
        if (commandQueueIndex >= 0 && commandQueueCount > 0)
        {
            header.Append(" queue:").Append(commandQueueIndex + 1).Append("/").Append(commandQueueCount);
        }

        header.Append(' ').Append(FormatBlockRedirectProbeInline(commandOwnerSide));
        Debug.Log(header.ToString());

        System.Text.StringBuilder sb = new System.Text.StringBuilder(4096);
        sb.Append(logTagDetail).Append(" searchRole:").Append(searchRole).Append(" patternLabel:").Append(patternLabel)
            .Append(" hypothesisPattern:PickEnemyIndex_").Append(candidateIndex).Append(" (same pick as previous line)")
            .AppendLine();
        sb.Append("  -------- ").Append(patternLabel).Append(" / target:").Append(hypotheticalEnemyTarget.Data.cardName).Append("(id:")
            .Append(hypotheticalEnemyTarget.Data.id).Append(") zoneSlotIndex:#").Append(targetSlot).Append(" --------").AppendLine();
        sb.AppendLine(
            "  note:Virtual field AP/HP below = if this command's EnemyUnit effect resolves on hypotheticalPick only (Damage/Buff/Debuff). Draw/trash/resource unchanged vs live.");
        sb.Append("  summaryOneLine:before ").Append(FormatVirtualBattleFieldLine(before)).AppendLine();
        sb.Append("  summaryOneLine:after  ").Append(FormatVirtualBattleFieldLine(after)).AppendLine();

        System.Text.StringBuilder ctx = new System.Text.StringBuilder(192);
        ctx.Append("onActionHypothetical|").Append(searchRole).Append("|").Append(patternLabel).Append("|PickEnemyIndex_").Append(candidateIndex)
            .Append("|ifPickId:").Append(hypotheticalEnemyTarget.Data.id).Append("|cmdId:").Append(command.Data.id).Append("|side:")
            .Append(commandOwnerSide);
        if (commandQueueIndex >= 0 && commandQueueCount > 0)
        {
            ctx.Append("|queue:").Append(commandQueueIndex + 1).Append('/').Append(commandQueueCount);
        }

        AppendHypotheticalOnActionBoardSnapshotLines(sb, ctx.ToString(), commandOwnerSide, attackingUnitInAttackFlow, after);
        Debug.Log(sb.ToString());
    }

    /// <summary>
    /// エネミー手札の OnAction コマンドごとに、対プレイヤー（<see cref="TargetType.EnemyUnit"/>）の仮想枝と盤面を列挙する。評価関数・後続 AI 用。
    /// </summary>
    private void LogEnemyAiOnActionHypotheticalSearchSpace(
        string flowContext,
        List<CardController> eligibleEnemyHandCommands,
        CardController attackingUnitInAttackFlow)
    {
        if (!EnableVerboseBattleDebugLogs)
        {
            return;
        }

        if (eligibleEnemyHandCommands == null || eligibleEnemyHandCommands.Count == 0)
        {
            return;
        }

        int approxBranchRows = 0;
        for (int i = 0; i < eligibleEnemyHandCommands.Count; i++)
        {
            CardController c = eligibleEnemyHandCommands[i];
            if (c?.Data == null)
            {
                continue;
            }

            List<EffectData> fx = GetEffectsByTiming(c.Data, EffectTiming.OnAction);
            EffectData enemyPick = fx.Find(e => e != null && EffectRequiresManualUnitSelection(e));
            approxBranchRows += enemyPick != null
                ? ResolveSelectableEffectTargets(c, PlayerType.Enemy, enemyPick).Count
                : 1;
        }

        Debug.Log(
            "[EnemyAiOnActionSearch] phase:HypotheticalSpaceOpening flowContext:" + flowContext + " eligibleHandCommands:"
            + eligibleEnemyHandCommands.Count + " approxHypotheticalLogs:" + approxBranchRows
            + " tags:[EnemyAiOnActionHypothetical] one-line + [EnemyAiOnActionHypotheticalDetail] board "
            + FormatBlockRedirectProbeInline(PlayerType.Enemy));

        int nCmd = eligibleEnemyHandCommands.Count;
        for (int ci = 0; ci < nCmd; ci++)
        {
            CardController cmd = eligibleEnemyHandCommands[ci];
            if (cmd?.Data == null)
            {
                continue;
            }

            List<EffectData> onActionEffects = GetEffectsByTiming(cmd.Data, EffectTiming.OnAction);
            if (onActionEffects == null || onActionEffects.Count == 0)
            {
                Debug.Log(
                    "[EnemyAiOnActionSearch] commandSkip cmdId:" + cmd.Data.id + " reason:noOnActionEffects flowContext:" + flowContext);
                continue;
            }

            EffectData enemyTargetEffect = onActionEffects.Find(e => e != null && EffectRequiresManualUnitSelection(e));
            if (enemyTargetEffect != null)
            {
                List<CardController> playerSideTargets = ResolveSelectableEffectTargets(
                    cmd,
                    PlayerType.Enemy,
                    enemyTargetEffect);
                Debug.Log(
                    "[EnemyAiOnActionSearch] commandBranch source:Hand cmdIndex:" + ci + "/" + nCmd + " cmdId:" + cmd.Data.id
                    + " name:" + cmd.Data.cardName + " playerSideUnitBranches:" + playerSideTargets.Count + " cost:" + cmd.CurrentCost
                    + " flowContext:" + flowContext);
                System.Text.StringBuilder patternTable = new System.Text.StringBuilder(256);
                patternTable.Append("[EnemyAiOnActionSearch] patternTable cmdQueue:").Append(ci + 1).Append('/').Append(nCmd).Append(" cmdId:")
                    .Append(cmd.Data.id).Append(' ').Append(FormatBlockRedirectProbeInline(PlayerType.Enemy)).AppendLine();
                for (int pi = 0; pi < playerSideTargets.Count; pi++)
                {
                    CardController pt = playerSideTargets[pi];
                    if (pt?.Data == null)
                    {
                        continue;
                    }

                    int ps = TryGetUnitBattleZoneSlotIndex(pt);
                    patternTable.Append("  patternRow:").Append(FormatHypothesisPatternLetterLabel(pi)).Append(" → target:")
                        .Append(pt.Data.cardName).Append("(id:").Append(pt.Data.id).Append(") zoneSlotIndex:#").Append(ps).AppendLine();
                }

                Debug.Log(patternTable.ToString());
                for (int ti = 0; ti < playerSideTargets.Count; ti++)
                {
                    LogOnActionHypotheticalBoardForEnemyPick(
                        cmd,
                        PlayerType.Enemy,
                        enemyTargetEffect,
                        playerSideTargets[ti],
                        ti,
                        attackingUnitInAttackFlow,
                        ci,
                        Mathf.Max(1, nCmd),
                        "[EnemyAiOnActionHypothetical]",
                        "[EnemyAiOnActionHypotheticalDetail]",
                        "EnemyAiHandCommandSearch");
                }
            }
            else
            {
                Debug.Log(
                    "[EnemyAiOnActionSearch] commandBranch source:Hand cmdIndex:" + ci + "/" + nCmd + " cmdId:" + cmd.Data.id
                    + " name:" + cmd.Data.cardName + " noEnemyUnitPickerEffect flowContext:" + flowContext);
                LogEnemyAiHypotheticalDirectOnActionEffectChain(
                    cmd,
                    PlayerType.Enemy,
                    onActionEffects,
                    attackingUnitInAttackFlow,
                    ci,
                    Mathf.Max(1, nCmd),
                    flowContext);
            }
        }
    }

    /// <summary>
    /// EnemyUnit 選択を伴わない OnAction の連鎖を、仮想盤面として 1 枝ログする（Draw/BlockRedirect はスキップ）。
    /// </summary>
    private void LogEnemyAiHypotheticalDirectOnActionEffectChain(
        CardController command,
        PlayerType commandOwnerSide,
        List<EffectData> onActionEffects,
        CardController attackingUnitInAttackFlow,
        int commandIndex,
        int commandCount,
        string flowContext)
    {
        if (!EnableVerboseBattleDebugLogs)
        {
            return;
        }

        if (command?.Data == null || onActionEffects == null)
        {
            return;
        }

        List<VirtualBattleUnitSnap> before = BuildFullBattleVirtualSnapshot();
        List<VirtualBattleUnitSnap> working = CloneVirtualBattleSnaps(before);
        System.Text.StringBuilder trace = new System.Text.StringBuilder(128);
        for (int ei = 0; ei < onActionEffects.Count; ei++)
        {
            EffectData eff = onActionEffects[ei];
            if (eff == null)
            {
                continue;
            }

            if (eff.type == EffectType.Draw || eff.type == EffectType.Look || eff.type == EffectType.AddToHandFromLooked
                || eff.type == EffectType.DeployUnitFromLooked
                || eff.type == EffectType.MountPilotFromLooked
                || eff.type == EffectType.ReturnLookedRemainderToDeckTop
                || eff.type == EffectType.ShuffleLookedRemainderToDeckBottom
                || eff.type == EffectType.ChooseLookedRemainderDisposition
                || eff.type == EffectType.ChooseLookedToDeckTopThenTrashRemainder
                || eff.type == EffectType.ChooseLookedToDeckTopThenBottomRemainder
                || eff.type == EffectType.MillTopToTrash
                || eff.type == EffectType.ExileFromDeck
                || eff.type == EffectType.ExileFromTrash
                || eff.type == EffectType.ReturnFromTrashToDeckAndShuffle
                || eff.type == EffectType.BlockRedirect || eff.type == EffectType.HighMobility
                || eff.type == EffectType.AttackActiveEnemyUnit)
            {
                trace.Append('[').Append(ei).Append(':').Append(eff.type).Append(" skip] ");
                continue;
            }

            int magnitude = ResolveEffectMagnitude(eff, commandOwnerSide, command);
            if (magnitude == 0 && !eff.type.UsesTargetCountValue())
            {
                continue;
            }

            List<CardController> targets = ResolveEffectTargets(command, commandOwnerSide, eff);
            if (targets == null || targets.Count == 0)
            {
                trace.Append('[').Append(ei).Append(":noTargets] ");
                continue;
            }

            ApplyVirtualBattleEffectToTargetsOnSnaps(working, eff, targets, magnitude, command, commandOwnerSide);
            trace.Append('[').Append(ei).Append(':').Append(eff.type).Append('x').Append(targets.Count).Append("] ");
        }

        System.Text.StringBuilder header = new System.Text.StringBuilder(384);
        string patternLabel = "PatternCmd_" + FormatHypothesisPatternLetterLabel(commandIndex);
        header.AppendLine(
            "[EnemyAiOnActionHypothetical] patternRow:" + patternLabel + " cmdQueueIndex:" + commandIndex + " cmdId:" + command.Data.id
            + " flowContext:" + flowContext);
        header.Append("[EnemyAiOnActionHypothetical] searchRole:EnemyAiHandCommandSearch patternLabel:").Append(patternLabel)
            .Append(" hypothesisPattern:DirectChain_cmdIdx_")
            .Append(commandIndex).Append("_cmdId_").Append(command.Data.id).Append(" command:").Append(command.Data.cardName)
            .Append(" side:").Append(commandOwnerSide).Append(" queue:").Append(commandIndex + 1).Append("/").Append(commandCount)
            .Append(" flowContext:").Append(flowContext).Append(" virtualTrace:").Append(trace.Length > 0 ? trace.ToString() : "(none)")
            .Append(' ').Append(FormatBlockRedirectProbeInline(commandOwnerSide));
        Debug.Log(header.ToString());

        System.Text.StringBuilder sb = new System.Text.StringBuilder(4096);
        sb.Append("[EnemyAiOnActionHypotheticalDetail] patternLabel:").Append(patternLabel)
            .Append(" hypothesisPattern:DirectChain_cmdIdx_").Append(commandIndex).Append(" (same branch as previous line)")
            .AppendLine();
        sb.Append("  -------- ").Append(patternLabel).Append(" / DirectOnActionEffectChain cmdId:").Append(command.Data.id).Append(" --------")
            .AppendLine();
        sb.AppendLine(
            "  note:Virtual field = sequential Damage/Buff/Debuff from ResolveEffectTargets per effect; Draw/BlockRedirect skipped. Rules unchanged vs live.");
        sb.Append("  summaryOneLine:before ").Append(FormatVirtualBattleFieldLine(before)).AppendLine();
        sb.Append("  summaryOneLine:after  ").Append(FormatVirtualBattleFieldLine(working)).AppendLine();
        System.Text.StringBuilder ctx = new System.Text.StringBuilder(192);
        ctx.Append("enemyAiOnActionHypothetical|DirectChain|").Append(patternLabel).Append("|cmdIdx_").Append(commandIndex).Append("|cmdId:")
            .Append(command.Data.id).Append("|side:").Append(commandOwnerSide).Append("|flow:").Append(flowContext);
        AppendHypotheticalOnActionBoardSnapshotLines(sb, ctx.ToString(), commandOwnerSide, attackingUnitInAttackFlow, working);
        Debug.Log(sb.ToString());
    }

    /// <summary>
    /// アタック系 OnAction でコマンドを使わず閉じたときの盤面スナップショット。
    /// </summary>
    private void LogAttackOnActionDecisionWithBoard(
        string pattern,
        string flowContext,
        PlayerType side,
        CardController attackingUnitInAttackFlow)
    {
        if (!EnableVerboseBattleDebugLogs)
        {
            return;
        }

        if (string.IsNullOrEmpty(flowContext) || !flowContext.Contains("attack"))
        {
            return;
        }

        System.Text.StringBuilder sb = new System.Text.StringBuilder(1400);
        sb.Append("[AttackOnActionDecision] pattern:").Append(pattern).Append(" flowContext:").Append(flowContext).Append(" side:")
            .Append(side).AppendLine();
        AppendBoardStateSnapshotLines(sb, "attackOnActionDecision|" + pattern + "|" + flowContext, side, attackingUnitInAttackFlow);
        Debug.Log(sb.ToString());
    }

    /// <summary>
    /// OnAction の効果を、プレイヤー盤面ユニットへの影響だけ数値シミュレーションしてログする（ゲーム状態は変更しない）。
    /// </summary>
    private void LogVirtualOnActionCommandOutcomeForPlayerUnits(CardController commandCard, PlayerType commandOwner, string contextTag)
    {
        if (!EnableVerboseBattleDebugLogs)
        {
            return;
        }

        if (commandCard == null || commandCard.Data == null)
        {
            return;
        }

        List<EffectData> effects = GetEffectsByTiming(commandCard.Data, EffectTiming.OnAction);
        if (effects == null || effects.Count == 0)
        {
            return;
        }

        List<VirtualPlayerUnitSnap> before = BuildVirtualPlayerZoneSnapshot();
        List<VirtualPlayerUnitSnap> working = CloneVirtualPlayerSnaps(before);
        System.Text.StringBuilder notes = new System.Text.StringBuilder();

        for (int ei = 0; ei < effects.Count; ei++)
        {
            EffectData effect = effects[ei];
            if (effect == null)
            {
                continue;
            }

            int magnitude = ResolveEffectMagnitude(effect, commandOwner, commandCard);
            switch (effect.type)
            {
                case EffectType.BlockRedirect:
                    notes.Append("[BlockRedirect] ");
                    continue;
                case EffectType.HighMobility:
                    notes.Append("[HighMobility] ");
                    continue;
                case EffectType.BattleDamageImmunityFromLowApEnemy:
                    notes.Append("[BattleDamageImmunity] ");
                    continue;
                case EffectType.AttackActiveEnemyUnit:
                    notes.Append("[AttackActiveEnemyUnit] ");
                    continue;
                case EffectType.ForceEnemyAttackTarget:
                    notes.Append("[ForceEnemyAttackTarget] ");
                    continue;
                case EffectType.CannotBeChosenAsAttackTarget:
                    notes.Append("[CannotBeChosenAsAttackTarget] ");
                    continue;
                case EffectType.GrantShieldAreaEnemyEffectDamageReduction:
                    notes.Append("[ShieldAreaDmgReduction ").Append(magnitude).Append("] ");
                    continue;
                case EffectType.GrantShieldAreaImmunityFromEnemyUnitLevelOrLess:
                    notes.Append("[ShieldAreaUnitDmgImmunity Lv≤").Append(magnitude).Append("] ");
                    continue;
                case EffectType.GrantShieldAreaImmunityFromEnemyUnitApOrLess:
                    notes.Append("[ShieldAreaUnitDmgImmunity AP≤").Append(magnitude).Append("] ");
                    continue;
                case EffectType.PreventOpponentStartPhaseActiveLowestRestUnits:
                    notes.Append("[PreventStartPhaseActiveLowestRest] ");
                    continue;
                case EffectType.PreventNextStartPhaseActive:
                    notes.Append("[PreventNextStartPhaseActive] ");
                    continue;
                case EffectType.Draw:
                    notes.Append("[Draw ").Append(magnitude).Append("] ");
                    continue;
                case EffectType.AddShieldToHand:
                    notes.Append("[AddShieldToHand ").Append(magnitude).Append("] ");
                    continue;
                case EffectType.AddSelfToHand:
                    notes.Append("[AddSelfToHand] ");
                    continue;
                case EffectType.DeploySelfToShield:
                    notes.Append("[DeploySelfToShield] ");
                    continue;
                case EffectType.DeployShieldFromHand:
                    notes.Append("[DeployShieldFromHand ").Append(magnitude).Append("] ");
                    continue;
                case EffectType.DeployBase:
                    notes.Append("[DeployBase ").Append(magnitude).Append("] ");
                    continue;
                case EffectType.Suppress:
                    notes.Append("[Suppress] ");
                    continue;
            }

            if (magnitude == 0)
            {
                continue;
            }

            switch (effect.type)
            {
                case EffectType.Damage:
                {
                    List<CardController> dmgTargets = ResolveEffectTargets(commandCard, commandOwner, effect);
                    for (int ti = 0; ti < dmgTargets.Count; ti++)
                    {
                        CardController dmgTarget = dmgTargets[ti];
                        VirtualPlayerUnitSnap snap = FindPlayerVirtualSnap(working, dmgTarget);
                        if (snap != null)
                        {
                            int damageAmount = ResolveEffectDamageAmountForVirtualPlayerLog(
                                magnitude,
                                working,
                                dmgTarget,
                                commandOwner,
                                effect);
                            snap.Hp = Mathf.Max(0, snap.Hp - damageAmount);
                        }
                    }

                    if (effect.target == TargetType.EnemyPlayer || effect.target == TargetType.SelfPlayer)
                    {
                        notes.Append("[AreaDamage mag=").Append(magnitude).Append(" target=").Append(effect.target).Append(" → unit HP/AP には未反映] ");
                    }

                    break;
                }
                case EffectType.Buff:
                case EffectType.Debuff:
                {
                    int sign = effect.type == EffectType.Buff ? 1 : -1;
                    int signedValue = sign * magnitude;
                    List<CardController> statTargets = ResolveEffectTargets(commandCard, commandOwner, effect);
                    for (int ti = 0; ti < statTargets.Count; ti++)
                    {
                        VirtualPlayerUnitSnap snap = FindPlayerVirtualSnap(working, statTargets[ti]);
                        if (snap != null)
                        {
                            ApplyVirtualStatToSnap(snap, signedValue, effect.statTarget);
                        }
                    }

                    break;
                }
            }
        }

        string beforeLine = FormatVirtualPlayerUnitsLine(before);
        string afterLine = FormatVirtualPlayerUnitsLine(working);
        Debug.Log(
            $"[VirtualOnAction→PlayerUnits] ctx:{contextTag} commandOwner:{commandOwner} card:{commandCard.Data.cardName}(id:{commandCard.Data.id})\n"
            + $"  before: {beforeLine}\n"
            + $"  after:  {afterLine}\n"
            + $"  notes: {(notes.Length > 0 ? notes.ToString() : "(none)")}");
    }

    /// <summary>
    /// ブロック／リダイレクトしたユニット 1 体にだけ、OnAction コマンドが当たった場合の仮想 HP/AP（ログのみ）。
    /// </summary>
    private void LogVirtualOnActionCommandOutcomeForFocusBlockerUnit(
        CardController commandCard,
        PlayerType commandOwner,
        CardController focusUnit,
        string contextTag)
    {
        if (!EnableVerboseBattleDebugLogs)
        {
            return;
        }

        if (commandCard == null
            || commandCard.Data == null
            || focusUnit == null
            || focusUnit.Data == null
            || !focusUnit.Data.IsUnitLike())
        {
            return;
        }

        if (string.IsNullOrEmpty(contextTag) || !contextTag.Contains("attack"))
        {
            return;
        }

        List<EffectData> effects = GetEffectsByTiming(commandCard.Data, EffectTiming.OnAction);
        if (effects == null || effects.Count == 0)
        {
            return;
        }

        List<VirtualPlayerUnitSnap> before = new List<VirtualPlayerUnitSnap>
        {
            new VirtualPlayerUnitSnap
            {
                Controller = focusUnit,
                Slot = -1,
                Name = focusUnit.Data.cardName,
                Id = focusUnit.Data.id,
                Hp = focusUnit.CurrentHp,
                Ap = focusUnit.CurrentPower,
                EffectDamageMod = focusUnit.CurrentEffectDamageModifier,
                EffectDamageImmunityCount = focusUnit.CurrentEffectDamageImmunityCount,
            },
        };
        List<VirtualPlayerUnitSnap> working = CloneVirtualPlayerSnaps(before);
        System.Text.StringBuilder notes = new System.Text.StringBuilder();

        for (int ei = 0; ei < effects.Count; ei++)
        {
            EffectData effect = effects[ei];
            if (effect == null)
            {
                continue;
            }

            int magnitude = ResolveEffectMagnitude(effect, commandOwner, commandCard);
            switch (effect.type)
            {
                case EffectType.BlockRedirect:
                    notes.Append("[BlockRedirect] ");
                    continue;
                case EffectType.HighMobility:
                    notes.Append("[HighMobility] ");
                    continue;
                case EffectType.BattleDamageImmunityFromLowApEnemy:
                    notes.Append("[BattleDamageImmunity] ");
                    continue;
                case EffectType.AttackActiveEnemyUnit:
                    notes.Append("[AttackActiveEnemyUnit] ");
                    continue;
                case EffectType.ForceEnemyAttackTarget:
                    notes.Append("[ForceEnemyAttackTarget] ");
                    continue;
                case EffectType.CannotBeChosenAsAttackTarget:
                    notes.Append("[CannotBeChosenAsAttackTarget] ");
                    continue;
                case EffectType.GrantShieldAreaEnemyEffectDamageReduction:
                    notes.Append("[ShieldAreaDmgReduction ").Append(magnitude).Append("] ");
                    continue;
                case EffectType.GrantShieldAreaImmunityFromEnemyUnitLevelOrLess:
                    notes.Append("[ShieldAreaUnitDmgImmunity Lv≤").Append(magnitude).Append("] ");
                    continue;
                case EffectType.GrantShieldAreaImmunityFromEnemyUnitApOrLess:
                    notes.Append("[ShieldAreaUnitDmgImmunity AP≤").Append(magnitude).Append("] ");
                    continue;
                case EffectType.PreventOpponentStartPhaseActiveLowestRestUnits:
                    notes.Append("[PreventStartPhaseActiveLowestRest] ");
                    continue;
                case EffectType.PreventNextStartPhaseActive:
                    notes.Append("[PreventNextStartPhaseActive] ");
                    continue;
                case EffectType.Draw:
                    notes.Append("[Draw ").Append(magnitude).Append("] ");
                    continue;
                case EffectType.AddShieldToHand:
                    notes.Append("[AddShieldToHand ").Append(magnitude).Append("] ");
                    continue;
                case EffectType.AddSelfToHand:
                    notes.Append("[AddSelfToHand] ");
                    continue;
                case EffectType.DeploySelfToShield:
                    notes.Append("[DeploySelfToShield] ");
                    continue;
                case EffectType.DeployShieldFromHand:
                    notes.Append("[DeployShieldFromHand ").Append(magnitude).Append("] ");
                    continue;
                case EffectType.DeployBase:
                    notes.Append("[DeployBase ").Append(magnitude).Append("] ");
                    continue;
                case EffectType.Suppress:
                    notes.Append("[Suppress] ");
                    continue;
            }

            if (magnitude == 0)
            {
                continue;
            }

            switch (effect.type)
            {
                case EffectType.Damage:
                {
                    List<CardController> dmgTargets = ResolveEffectTargets(commandCard, commandOwner, effect);
                    bool hitsFocus = false;
                    for (int ti = 0; ti < dmgTargets.Count; ti++)
                    {
                        if (dmgTargets[ti] == focusUnit)
                        {
                            hitsFocus = true;
                            break;
                        }
                    }

                    if (hitsFocus)
                    {
                        VirtualPlayerUnitSnap snap = FindPlayerVirtualSnap(working, focusUnit);
                        if (snap != null)
                        {
                            int damageAmount = ResolveEffectDamageAmountForVirtualPlayerLog(
                                magnitude,
                                working,
                                focusUnit,
                                commandOwner,
                                effect);
                            snap.Hp = Mathf.Max(0, snap.Hp - damageAmount);
                        }
                    }
                    else if (effect.target == TargetType.EnemyPlayer || effect.target == TargetType.SelfPlayer)
                    {
                        notes.Append("[AreaDamage → blocker unit には未反映] ");
                    }

                    break;
                }
                case EffectType.Buff:
                case EffectType.Debuff:
                {
                    int sign = effect.type == EffectType.Buff ? 1 : -1;
                    int signedValue = sign * magnitude;
                    List<CardController> statTargets = ResolveEffectTargets(commandCard, commandOwner, effect);
                    bool hitsFocus = false;
                    for (int ti = 0; ti < statTargets.Count; ti++)
                    {
                        if (statTargets[ti] == focusUnit)
                        {
                            hitsFocus = true;
                            break;
                        }
                    }

                    if (hitsFocus)
                    {
                        VirtualPlayerUnitSnap snap = FindPlayerVirtualSnap(working, focusUnit);
                        if (snap != null)
                        {
                            ApplyVirtualStatToSnap(snap, signedValue, effect.statTarget);
                        }
                    }

                    break;
                }
            }
        }

        string beforeLine = FormatVirtualPlayerUnitsLine(before);
        string afterLine = FormatVirtualPlayerUnitsLine(working);
        Debug.Log(
            $"[VirtualOnAction→BlockerUnit] ctx:{contextTag} commandOwner:{commandOwner} card:{commandCard.Data.cardName}(id:{commandCard.Data.id}) focus:{focusUnit.Data.cardName}(id:{focusUnit.Data.id})\n"
            + $"  before: {beforeLine}\n"
            + $"  after:  {afterLine}\n"
            + $"  notes: {(notes.Length > 0 ? notes.ToString() : "(none)")}");
    }

    /// <summary>盤面（Rule / AttackContext / ゾーン / AttackingUnit）を StringBuilder に追記。先頭の [タグ] 行は呼び出し側。</summary>
    private void AppendBoardStateSnapshotLines(
        System.Text.StringBuilder sb,
        string context,
        PlayerType activeSide,
        CardController attackingUnitInAttackFlow)
    {
        sb.Append("  context:").Append(context).Append(" activeSide:").Append(activeSide)
            .Append(" battlePhase:").Append(currentPhase).Append(" currentPlayerType:").Append(currentPlayerType).AppendLine();

        Gundam2024RuleScript.PlayerState p = gundamRule.Player;
        Gundam2024RuleScript.PlayerState e = gundamRule.Enemy;
        sb.Append("  Rule_Player: level:").Append(p.level).Append(" exResource:").Append(p.exResource).Append(" TotalLevel:").Append(p.TotalLevel)
            .Append(" resource:").Append(p.resource).Append(" shield:").Append(p.shield).Append(" exBase:").Append(p.exBase)
            .Append(" handCount:").Append(p.handCount).Append(" deckCount:").Append(p.deckCount).AppendLine();
        sb.Append("  Rule_Enemy: level:").Append(e.level).Append(" exResource:").Append(e.exResource).Append(" TotalLevel:").Append(e.TotalLevel)
            .Append(" resource:").Append(e.resource).Append(" shield:").Append(e.shield).Append(" exBase:").Append(e.exBase)
            .Append(" handCount:").Append(e.handCount).Append(" deckCount:").Append(e.deckCount).AppendLine();

        AppendAttackFlowContextToSnapshot(sb, activeSide);

        sb.AppendLine("  === Field: AP/HP (味方・敵 同時) ===");
        AppendCompactSideUnitsApHpLine(sb, "味方", playerBattleZoneCards, attackingUnitInAttackFlow, attackFlowBlockRedirectUnit);
        AppendCompactSideUnitsApHpLine(sb, "敵", enemyBattleZoneCards, attackingUnitInAttackFlow, attackFlowBlockRedirectUnit);
        if (attackingUnitInAttackFlow != null && attackFlowBlockRedirectUnit != null)
        {
            AppendAttackBlockNowVsAttackNowCalcLines(sb, attackingUnitInAttackFlow, attackFlowBlockRedirectUnit, null);
        }

        AppendBattleZoneDetailSnapshotLines(sb, "詳細 PlayerBattleZone", playerBattleZoneCards, PlayerType.Player);
        AppendBattleZoneDetailSnapshotLines(sb, "詳細 EnemyBattleZone", enemyBattleZoneCards, PlayerType.Enemy);

        if (attackingUnitInAttackFlow != null && attackingUnitInAttackFlow.Data != null)
        {
            PlayerType atkOwner = ResolveCardOwner(attackingUnitInAttackFlow.transform);
            sb.Append("  AttackingUnit: ").Append(attackingUnitInAttackFlow.Data.cardName).Append("(id:").Append(attackingUnitInAttackFlow.Data.id)
                .Append(") AP=").Append(attackingUnitInAttackFlow.CurrentPower).Append(" HP=").Append(attackingUnitInAttackFlow.CurrentHp)
                .Append(" REST:").Append(attackingUnitInAttackFlow.IsRestState).Append(" AtkFlg:").Append(attackingUnitInAttackFlow.AttackFlgState)
                .Append(" owner:").Append(atkOwner).AppendLine();
        }
        else
        {
            sb.AppendLine("  AttackingUnit: (none)");
        }
    }

    /// <summary>
    /// OnAction で「敵ユニット X を選んだ場合」の仮想盤面を、<see cref="AppendBoardStateSnapshotLines"/> と同じ構成で追記（フィールド AP/HP のみ仮想値）。
    /// </summary>
    private void AppendHypotheticalOnActionBoardSnapshotLines(
        System.Text.StringBuilder sb,
        string context,
        PlayerType activeSide,
        CardController attackingUnitInAttackFlow,
        List<VirtualBattleUnitSnap> virtualSnaps)
    {
        sb.Append("  context:").Append(context).Append(" activeSide:").Append(activeSide)
            .Append(" battlePhase:").Append(currentPhase).Append(" currentPlayerType:").Append(currentPlayerType).AppendLine();

        Gundam2024RuleScript.PlayerState p = gundamRule.Player;
        Gundam2024RuleScript.PlayerState e = gundamRule.Enemy;
        sb.Append("  Rule_Player: level:").Append(p.level).Append(" exResource:").Append(p.exResource).Append(" TotalLevel:").Append(p.TotalLevel)
            .Append(" resource:").Append(p.resource).Append(" shield:").Append(p.shield).Append(" exBase:").Append(p.exBase)
            .Append(" handCount:").Append(p.handCount).Append(" deckCount:").Append(p.deckCount).AppendLine();
        sb.Append("  Rule_Enemy: level:").Append(e.level).Append(" exResource:").Append(e.exResource).Append(" TotalLevel:").Append(e.TotalLevel)
            .Append(" resource:").Append(e.resource).Append(" shield:").Append(e.shield).Append(" exBase:").Append(e.exBase)
            .Append(" handCount:").Append(e.handCount).Append(" deckCount:").Append(e.deckCount).AppendLine();

        AppendAttackFlowContextToSnapshot(sb, activeSide);

        sb.AppendLine("  === Virtual Field: if command resolves against hypothetical pick (unit AP/HP only) ===");
        AppendCompactVirtualSideUnitsApHpLine(sb, "味方", playerBattleZoneCards, virtualSnaps, PlayerType.Player, attackingUnitInAttackFlow, attackFlowBlockRedirectUnit);
        AppendCompactVirtualSideUnitsApHpLine(sb, "敵", enemyBattleZoneCards, virtualSnaps, PlayerType.Enemy, attackingUnitInAttackFlow, attackFlowBlockRedirectUnit);
        if (attackingUnitInAttackFlow != null && attackFlowBlockRedirectUnit != null)
        {
            AppendAttackBlockNowVsAttackNowCalcLines(sb, attackingUnitInAttackFlow, attackFlowBlockRedirectUnit, virtualSnaps);
        }

        AppendVirtualBattleZoneDetailSnapshotLines(sb, "詳細 PlayerBattleZone", playerBattleZoneCards, virtualSnaps, PlayerType.Player);
        AppendVirtualBattleZoneDetailSnapshotLines(sb, "詳細 EnemyBattleZone", enemyBattleZoneCards, virtualSnaps, PlayerType.Enemy);

        if (attackingUnitInAttackFlow != null && attackingUnitInAttackFlow.Data != null)
        {
            int ap = attackingUnitInAttackFlow.CurrentPower;
            int hp = attackingUnitInAttackFlow.CurrentHp;
            VirtualBattleUnitSnap vs = FindBattleVirtualSnap(virtualSnaps, attackingUnitInAttackFlow);
            if (vs != null)
            {
                ap = vs.Ap;
                hp = vs.Hp;
            }

            PlayerType atkOwner = ResolveCardOwner(attackingUnitInAttackFlow.transform);
            sb.Append("  AttackingUnit: ").Append(attackingUnitInAttackFlow.Data.cardName).Append("(id:").Append(attackingUnitInAttackFlow.Data.id)
                .Append(") AP=").Append(ap).Append(" HP=").Append(hp).Append(" REST:").Append(attackingUnitInAttackFlow.IsRestState)
                .Append(" AtkFlg:").Append(attackingUnitInAttackFlow.AttackFlgState).Append(" owner:").Append(atkOwner).AppendLine();
        }
        else
        {
            sb.AppendLine("  AttackingUnit: (none)");
        }
    }

    private void AppendAttackBlockNowVsAttackNowCalcLines(
        System.Text.StringBuilder sb,
        CardController attackNow,
        CardController blockNow,
        List<VirtualBattleUnitSnap> virtualSnapsOrNull)
    {
        if (attackNow == null || attackNow.gameObject == null || attackNow.Data == null
            || blockNow == null || blockNow.gameObject == null || blockNow.Data == null)
        {
            return;
        }

        if (!attackNow.Data.IsUnitLike() || !blockNow.Data.IsUnitLike())
        {
            return;
        }

        int atkAp;
        int atkHp;
        int blkAp;
        int blkHp;
        if (virtualSnapsOrNull != null)
        {
            VirtualBattleUnitSnap a = FindBattleVirtualSnap(virtualSnapsOrNull, attackNow);
            VirtualBattleUnitSnap b = FindBattleVirtualSnap(virtualSnapsOrNull, blockNow);
            if (a == null || b == null)
            {
                return;
            }

            atkAp = a.Ap;
            atkHp = a.Hp;
            blkAp = b.Ap;
            blkHp = b.Hp;
        }
        else
        {
            atkAp = attackNow.CurrentPower;
            atkHp = attackNow.CurrentHp;
            blkAp = blockNow.CurrentPower;
            blkHp = blockNow.CurrentHp;
        }

        int blockHpMinusAttackAp = blkHp - atkAp;
        int attackHpMinusBlockAp = atkHp - blkAp;
        sb.AppendLine("  [BlockNowVsAttackNow] ブロックナウHP-アタックナウAP: " + blkHp + "-" + atkAp + "=" + blockHpMinusAttackAp);
        sb.AppendLine("  [BlockNowVsAttackNow] アタックナウHP-ブロックナウAP: " + atkHp + "-" + blkAp + "=" + attackHpMinusBlockAp);
    }

    private static void AppendCompactVirtualSideUnitsApHpLine(
        System.Text.StringBuilder sb,
        string sideLabel,
        List<CardController> zone,
        List<VirtualBattleUnitSnap> virtualSnaps,
        PlayerType fieldOwner,
        CardController attackHighlightUnit = null,
        CardController blockHighlightUnit = null)
    {
        sb.Append("  [").Append(sideLabel).Append("] ");
        if (zone == null || zone.Count == 0)
        {
            sb.AppendLine("(empty)");
            return;
        }

        bool any = false;
        for (int i = 0; i < zone.Count; i++)
        {
            CardController c = zone[i];
            if (c == null || c.Data == null)
            {
                continue;
            }

            if (any)
            {
                sb.Append("  |  ");
            }

            any = true;
            sb.Append('#').Append(i).Append(':');
            if (attackHighlightUnit != null && c == attackHighlightUnit && c.Data.IsUnitLike())
            {
                sb.Append("[ユニットナウ]");
            }

            if (blockHighlightUnit != null && c == blockHighlightUnit && c.Data.IsUnitLike())
            {
                sb.Append("[ブロックナウ]");
            }

            int ap = c.CurrentPower;
            int hp = c.CurrentHp;
            if (c.Data.IsUnitLike() && virtualSnaps != null)
            {
                VirtualBattleUnitSnap s = FindBattleVirtualSnap(virtualSnaps, c);
                if (s != null && s.FieldOwner == fieldOwner)
                {
                    ap = s.Ap;
                    hp = s.Hp;
                }
            }

            sb.Append(c.Data.cardName).Append(" AP=").Append(ap).Append(" HP=").Append(hp);
        }

        if (!any)
        {
            sb.Append("(empty)");
        }

        sb.AppendLine();
    }

    private static void AppendVirtualBattleZoneDetailSnapshotLines(
        System.Text.StringBuilder sb,
        string zoneLabel,
        List<CardController> zone,
        List<VirtualBattleUnitSnap> virtualSnaps,
        PlayerType fieldOwner)
    {
        sb.Append("  ").Append(zoneLabel).AppendLine(":");
        if (zone == null || zone.Count == 0)
        {
            sb.AppendLine("    (empty)");
            return;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            CardController c = zone[i];
            if (c == null || c.Data == null)
            {
                sb.Append("    [").Append(i).AppendLine("] (null)");
                continue;
            }

            int ap = c.CurrentPower;
            int hp = c.CurrentHp;
            if (c.Data.IsUnitLike() && virtualSnaps != null)
            {
                VirtualBattleUnitSnap s = FindBattleVirtualSnap(virtualSnaps, c);
                if (s != null && s.FieldOwner == fieldOwner)
                {
                    ap = s.Ap;
                    hp = s.Hp;
                }
            }

            sb.Append("    [").Append(i).Append("] ").Append(c.Data.type).Append(' ').Append(c.Data.cardName).Append("(id:").Append(c.Data.id)
                .Append(") AP=").Append(ap).Append(" HP=").Append(hp).Append(" REST:").Append(c.IsRestState).Append(" AtkFlg:")
                .Append(c.AttackFlgState).Append(" zoneOwner:").Append(fieldOwner).AppendLine();
        }
    }

    /// <summary>OnAction コマンド実行後など、パターン付きで盤面スナップショットを 1 本のログに残す。</summary>
    /// <param name="onActionResolvedUnitTargetsAfterApplyOrNull">
    /// 適用後に参照が残るユニット（敵単体選択の対象や ResolveEffectTargets の結果）。ブロック文脈の評価ログ用。
    /// </param>
    private void LogCommandUseResultWithBoard(
        string pattern,
        PlayerType ownerSide,
        CardController command,
        CardController attackingUnitInAttackFlow,
        int queueIndex,
        int queueCount,
        string detail,
        List<CardController> onActionResolvedUnitTargetsAfterApplyOrNull = null)
    {
        if (!EnableVerboseBattleDebugLogs)
        {
            return;
        }

        System.Text.StringBuilder sb = new System.Text.StringBuilder(1200);
        sb.Append("[CommandResult] pattern:").Append(pattern);
        if (command != null && command.Data != null)
        {
            sb.Append(" card:").Append(command.Data.cardName).Append("(id:").Append(command.Data.id).Append(')');
        }

        sb.Append(" ownerSide:").Append(ownerSide);
        if (queueIndex >= 0 && queueCount > 0)
        {
            sb.Append(" queue:").Append(queueIndex + 1).Append('/').Append(queueCount);
        }

        if (!string.IsNullOrEmpty(detail))
        {
            sb.Append(" | ").Append(detail);
        }

        sb.AppendLine();
        string boardCtx = "commandResult|" + pattern + "|side:" + ownerSide;
        AppendBoardStateSnapshotLines(sb, boardCtx, ownerSide, attackingUnitInAttackFlow);
        if (ShouldAppendMutualUnitsApHpAfterBlockedOnActionCommand(pattern))
        {
            AppendMutualZoneUnitsApHpAfterBlockedOnActionCommand(sb);
        }

        Debug.Log(sb.ToString());
        LogEvalBlockContextPostCommandBattleBoardIfApplicable(
            pattern,
            ownerSide,
            attackingUnitInAttackFlow,
            onActionResolvedUnitTargetsAfterApplyOrNull);
    }

    /// <summary>
    /// ユニット・ブロック中に OnAction が成功したあとの盤面を、評価関数向けに <c>[EvalBlockContextPostCommand]</c> で別ログする。
    /// </summary>
    private void LogEvalBlockContextPostCommandBattleBoardIfApplicable(
        string pattern,
        PlayerType commandOwnerSide,
        CardController attackingUnitInAttackFlow,
        List<CardController> onActionResolvedUnitTargetsAfterApplyOrNull)
    {
        if (!EnableVerboseBattleDebugLogs)
        {
            return;
        }

        if (!ShouldAppendMutualUnitsApHpAfterBlockedOnActionCommand(pattern))
        {
            return;
        }

        if (attackFlowStrikeKind == AttackFlowStrikeKind.None
            || attackFlowBlockRedirectUnit == null
            || attackFlowBlockRedirectUnit.Data == null)
        {
            return;
        }

        System.Text.StringBuilder sb = new System.Text.StringBuilder(4096);
        sb.Append("[EvalBlockContextPostCommand] pattern:").Append(pattern).Append(" commandOwnerSide:").Append(commandOwnerSide).Append(' ')
            .Append(FormatBlockRedirectProbeInline(commandOwnerSide)).AppendLine();
        sb.AppendLine(
            "  note:blockedAttackFlow + OnAction command applied; full board below is state AFTER command (for eval / value function).");

        CardController br = attackFlowBlockRedirectUnit;
        PlayerType bro = ResolveCardOwner(br.transform);
        sb.Append("  blockRedirectTargetAfterCommand: ").Append(br.Data.cardName).Append("(id:").Append(br.Data.id).Append(") AP=").Append(br.CurrentPower)
            .Append(" HP=").Append(br.CurrentHp).Append(" REST:").Append(br.IsRestState).Append(" owner:").Append(bro).Append(" zoneSlotIndex:#")
            .Append(TryGetUnitBattleZoneSlotIndex(br)).AppendLine();

        if (onActionResolvedUnitTargetsAfterApplyOrNull != null && onActionResolvedUnitTargetsAfterApplyOrNull.Count > 0)
        {
            sb.AppendLine("  onActionEffectUnitTargetsAfterCommand:");
            for (int i = 0; i < onActionResolvedUnitTargetsAfterApplyOrNull.Count; i++)
            {
                CardController t = onActionResolvedUnitTargetsAfterApplyOrNull[i];
                if (t == null || t.Data == null || !t.Data.IsUnitLike())
                {
                    continue;
                }

                PlayerType to = ResolveCardOwner(t.transform);
                bool sameAsBlock = t == attackFlowBlockRedirectUnit;
                sb.Append("    - ").Append(t.Data.cardName).Append("(id:").Append(t.Data.id).Append(") AP=").Append(t.CurrentPower).Append(" HP=")
                    .Append(t.CurrentHp).Append(" owner:").Append(to).Append(" zoneSlotIndex:#").Append(TryGetUnitBattleZoneSlotIndex(t));
                if (sameAsBlock)
                {
                    sb.Append(" [sameAsBlockRedirectTarget]");
                }

                sb.AppendLine();
            }
        }

        sb.AppendLine("  === fullBoardAfterCommand (eval snapshot) ===");
        AppendBoardStateSnapshotLines(
            sb,
            "evalBlockContextPostCommand|" + pattern + "|side:" + commandOwnerSide,
            commandOwnerSide,
            attackingUnitInAttackFlow);
        sb.AppendLine("  === allFieldUnitsAfterCommand (units only) ===");
        sb.Append("  PlayerUnits: ");
        AppendBattleZoneUnitApHpInline(sb, playerBattleZoneCards);
        sb.AppendLine();
        sb.Append("  EnemyUnits: ");
        AppendBattleZoneUnitApHpInline(sb, enemyBattleZoneCards);
        sb.AppendLine();
        Debug.Log(sb.ToString());
    }

    private static List<CardController> BuildOnActionUnitTargetListAfterApply(List<CardController> resolvedBeforeApply)
    {
        if (resolvedBeforeApply == null || resolvedBeforeApply.Count == 0)
        {
            return null;
        }

        List<CardController> list = new List<CardController>();
        for (int i = 0; i < resolvedBeforeApply.Count; i++)
        {
            CardController c = resolvedBeforeApply[i];
            if (c == null || c.Data == null || !c.Data.IsUnitLike())
            {
                continue;
            }

            list.Add(c);
        }

        return list.Count > 0 ? list : null;
    }

    private static bool ShouldAppendMutualUnitsApHpAfterBlockedOnActionCommand(string pattern)
    {
        if (string.IsNullOrEmpty(pattern))
        {
            return false;
        }

        return pattern == "OnAction_AfterApplyEnemyUnitTarget" || pattern == "OnAction_AfterApplyDirectEffect";
    }

    /// <summary>
    /// ユニット・ブロック／リダイレクトが有効な攻撃フローで OnAction コマンドを適用した直後、プレイヤー／エネミー双方のフィールド・ユニット AP/HP を 1 本にまとめて追記。
    /// </summary>
    private void AppendMutualZoneUnitsApHpAfterBlockedOnActionCommand(System.Text.StringBuilder sb)
    {
        if (attackFlowStrikeKind == AttackFlowStrikeKind.None
            || attackFlowBlockRedirectUnit == null
            || attackFlowBlockRedirectUnit.Data == null)
        {
            return;
        }

        sb.AppendLine("  === AfterBlock+OnActionCommand: mutual field units AP/HP (Player vs Enemy) ===");
        sb.Append("  PlayerUnits: ");
        AppendBattleZoneUnitApHpInline(sb, playerBattleZoneCards);
        sb.AppendLine();
        sb.Append("  EnemyUnits: ");
        AppendBattleZoneUnitApHpInline(sb, enemyBattleZoneCards);
        sb.AppendLine();

        CardController br = attackFlowBlockRedirectUnit;
        PlayerType bo = ResolveCardOwner(br.transform);
        int brSlot = TryGetUnitBattleZoneSlotIndex(br);
        sb.Append("  BlockRedirectUnit: ").Append(br.Data.cardName).Append("(id:").Append(br.Data.id).Append(") AP=").Append(br.CurrentPower)
            .Append(" HP=").Append(br.CurrentHp).Append(" REST:").Append(br.IsRestState).Append(" owner:").Append(bo).Append(" zoneSlotIndex:#")
            .Append(brSlot).AppendLine();
    }

    private static void AppendBattleZoneUnitApHpInline(System.Text.StringBuilder sb, List<CardController> zone)
    {
        if (zone == null || zone.Count == 0)
        {
            sb.Append("(empty)");
            return;
        }

        bool any = false;
        for (int i = 0; i < zone.Count; i++)
        {
            CardController c = zone[i];
            if (c == null || c.Data == null || !c.Data.IsUnitLike())
            {
                continue;
            }

            if (any)
            {
                sb.Append("  |  ");
            }

            any = true;
            sb.Append('#').Append(i).Append(':').Append(c.Data.cardName).Append("(id:").Append(c.Data.id).Append(") AP=").Append(c.CurrentPower)
                .Append(" HP=").Append(c.CurrentHp);
        }

        if (!any)
        {
            sb.Append("(no units)");
        }
    }

    private static void AppendBattleZoneUnitHpOnlyInline(System.Text.StringBuilder sb, List<CardController> zone)
    {
        if (zone == null || zone.Count == 0)
        {
            sb.Append("(empty)");
            return;
        }

        bool any = false;
        for (int i = 0; i < zone.Count; i++)
        {
            CardController c = zone[i];
            if (c == null || c.Data == null || !c.Data.IsUnitLike())
            {
                continue;
            }

            if (any)
            {
                sb.Append("  |  ");
            }

            any = true;
            sb.Append('#').Append(i).Append(':').Append(c.Data.cardName).Append("(id:").Append(c.Data.id).Append(") HP=").Append(c.CurrentHp);
        }

        if (!any)
        {
            sb.Append("(no units)");
        }
    }

    private struct UnitStatSnapForCommandLog
    {
        public int Id;
        public string Name;
        public PlayerType Owner;
        public int Slot;
        public int Ap;
        public int Hp;
    }

    private List<UnitStatSnapForCommandLog> SnapUnitStatsForOnActionCommandLog(List<CardController> targets)
    {
        if (targets == null || targets.Count == 0)
        {
            return null;
        }

        List<UnitStatSnapForCommandLog> list = new List<UnitStatSnapForCommandLog>();
        for (int i = 0; i < targets.Count; i++)
        {
            CardController c = targets[i];
            if (c == null || c.Data == null || !c.Data.IsUnitLike())
            {
                continue;
            }

            list.Add(new UnitStatSnapForCommandLog
            {
                Id = c.Data.id,
                Name = c.Data.cardName,
                Owner = ResolveCardOwner(c.transform),
                Slot = TryGetUnitBattleZoneSlotIndex(c),
                Ap = c.CurrentPower,
                Hp = c.CurrentHp,
            });
        }

        return list.Count > 0 ? list : null;
    }

    private CardController FindBattleZoneUnitByCardId(int cardId)
    {
        if (playerBattleZoneCards != null)
        {
            for (int i = 0; i < playerBattleZoneCards.Count; i++)
            {
                CardController c = playerBattleZoneCards[i];
                if (c != null && c.Data != null && c.Data.IsUnitLike() && c.Data.id == cardId)
                {
                    return c;
                }
            }
        }

        if (enemyBattleZoneCards != null)
        {
            for (int i = 0; i < enemyBattleZoneCards.Count; i++)
            {
                CardController c = enemyBattleZoneCards[i];
                if (c != null && c.Data != null && c.Data.IsUnitLike() && c.Data.id == cardId)
                {
                    return c;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// OnAction コマンドをユニットに適用した直後: 対象の適用前→適用後 AP/HP と、フィールド上の味方・敵ユニットの AP/HP（および HP のみ要約）。
    /// </summary>
    private void LogOnActionCommandAppliedToUnitsBattleOutcome(
        CardController command,
        PlayerType commandOwner,
        EffectData effect,
        string patternTag,
        List<UnitStatSnapForCommandLog> beforeSnaps)
    {
        if (!EnableVerboseBattleDebugLogs)
        {
            return;
        }

        if (command == null || command.Data == null)
        {
            return;
        }

        System.Text.StringBuilder sb = new System.Text.StringBuilder(1400);
        sb.Append("[OnActionCommandAppliedToUnits] patternTag:").Append(patternTag).Append(" commandOwner:").Append(commandOwner)
            .Append(" cmd:").Append(command.Data.cardName).Append("(id:").Append(command.Data.id).Append(')');
        if (effect != null)
        {
            sb.Append(" effect:").Append(effect.type).Append(" target:").Append(effect.target).Append(" value:").Append(effect.value);
        }

        sb.AppendLine();

        if (beforeSnaps != null && beforeSnaps.Count > 0)
        {
            sb.AppendLine("  affectedUnits before->after (AP/HP; missing from field = likely trashed):");
            for (int i = 0; i < beforeSnaps.Count; i++)
            {
                UnitStatSnapForCommandLog b = beforeSnaps[i];
                CardController aft = FindBattleZoneUnitByCardId(b.Id);
                sb.Append("    ").Append(b.Name).Append("(id:").Append(b.Id).Append(") owner:").Append(b.Owner).Append(" slotBefore:#").Append(b.Slot)
                    .Append(" before:AP=").Append(b.Ap).Append(" HP=").Append(b.Hp).Append(" -> ");
                if (aft == null || aft.Data == null || !aft.Data.IsUnitLike())
                {
                    sb.AppendLine("after:(not on field — trashed or invalid)");
                }
                else
                {
                    sb.Append("after:AP=").Append(aft.CurrentPower).Append(" HP=").Append(aft.CurrentHp).Append(" slotAfter:#")
                        .Append(TryGetUnitBattleZoneSlotIndex(aft)).AppendLine();
                }
            }
        }
        else
        {
            sb.AppendLine("  affectedUnits: (no unit targets in snapshot — e.g. Draw / non-unit target)");
        }

        sb.Append("  afterApply_allFieldUnits_Player_AP_HP: ");
        AppendBattleZoneUnitApHpInline(sb, playerBattleZoneCards);
        sb.AppendLine();
        sb.Append("  afterApply_allFieldUnits_Enemy_AP_HP: ");
        AppendBattleZoneUnitApHpInline(sb, enemyBattleZoneCards);
        sb.AppendLine();
        sb.Append("  afterApply_playerUnits_hpOnly: ");
        AppendBattleZoneUnitHpOnlyInline(sb, playerBattleZoneCards);
        sb.AppendLine();
        sb.Append("  afterApply_enemyUnits_hpOnly: ");
        AppendBattleZoneUnitHpOnlyInline(sb, enemyBattleZoneCards);
        Debug.Log(sb.ToString());
    }

    /// <summary>OnAction コマンド系 UI を出す直前の盤面スナップショット。アタック中に渡されたユニットも 1 行で出す。</summary>
    private void LogFullBoardSnapshotForCommandTiming(string context, PlayerType activeSide, CardController attackingUnitInAttackFlow)
    {
        if (!EnableVerboseBattleDebugLogs)
        {
            Debug.Log(
                $"[BoardCompact] ctx:{context} side:{activeSide} turn:{currentPlayerType} "
                + $"P:{CountAliveUnitsOnZone(playerBattleZoneCards)} E:{CountAliveUnitsOnZone(enemyBattleZoneCards)}");
            return;
        }

        System.Text.StringBuilder sb = new System.Text.StringBuilder(768);
        sb.AppendLine("[BoardSnapshot]");
        AppendBoardStateSnapshotLines(sb, context, activeSide, attackingUnitInAttackFlow);
        Debug.Log(sb.ToString());
    }

    private static int CountAliveUnitsOnZone(List<CardController> zone)
    {
        if (zone == null)
        {
            return 0;
        }

        int count = 0;
        for (int i = 0; i < zone.Count; i++)
        {
            CardController c = zone[i];
            if (c != null && c.Data != null && c.Data.IsUnitLike() && c.CurrentHp > 0)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>味方・敵それぞれ 1 行に、ゾーン内カードの AP/HP を並べて出す（同時比較用）。攻撃中に <c>[ユニットナウ]</c>、ブロック誘導ユニットに <c>[ブロックナウ]</c> を付与。</summary>
    private static void AppendCompactSideUnitsApHpLine(
        System.Text.StringBuilder sb,
        string sideLabel,
        List<CardController> zone,
        CardController attackHighlightUnit = null,
        CardController blockHighlightUnit = null)
    {
        sb.Append("  [").Append(sideLabel).Append("] ");
        if (zone == null || zone.Count == 0)
        {
            sb.AppendLine("(empty)");
            return;
        }

        bool any = false;
        for (int i = 0; i < zone.Count; i++)
        {
            CardController c = zone[i];
            if (c == null || c.Data == null)
            {
                continue;
            }

            if (any)
            {
                sb.Append("  |  ");
            }

            any = true;
            sb.Append('#').Append(i).Append(':');
            if (attackHighlightUnit != null && c == attackHighlightUnit && c.Data.IsUnitLike())
            {
                sb.Append("[ユニットナウ]");
            }

            if (blockHighlightUnit != null && c == blockHighlightUnit && c.Data.IsUnitLike())
            {
                sb.Append("[ブロックナウ]");
            }

            sb.Append(c.Data.cardName)
                .Append(" AP=").Append(c.CurrentPower).Append(" HP=").Append(c.CurrentHp);
        }

        if (!any)
        {
            sb.Append("(empty)");
        }

        sb.AppendLine();
    }

    private static void AppendBattleZoneDetailSnapshotLines(
        System.Text.StringBuilder sb,
        string zoneLabel,
        List<CardController> zone,
        PlayerType zoneOwner)
    {
        sb.Append("  ").Append(zoneLabel).AppendLine(":");
        if (zone == null || zone.Count == 0)
        {
            sb.AppendLine("    (empty)");
            return;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            CardController c = zone[i];
            if (c == null || c.Data == null)
            {
                sb.Append("    [").Append(i).AppendLine("] (null)");
                continue;
            }

            sb.Append("    [").Append(i).Append("] ").Append(c.Data.type).Append(' ').Append(c.Data.cardName).Append("(id:").Append(c.Data.id)
                .Append(") AP=").Append(c.CurrentPower).Append(" HP=").Append(c.CurrentHp).Append(" REST:").Append(c.IsRestState)
                .Append(" AtkFlg:").Append(c.AttackFlgState).Append(" zoneOwner:").Append(zoneOwner).AppendLine();
        }
    }

    // アクションステップ時に利用できるコマンドカードを一覧にUI表示するメソッド
    /// <summary>
    /// アクションステップで発動可能なソースを収集する。
    /// 場のユニット／搭乗パイロット／配備ベース／手札コマンドを含む。
    /// </summary>
    private List<CardController> CollectOnActionSelectableSources(PlayerType side)
    {
        SyncActionStepCombatPairToAttackFlow();
        AbsorbDeployedFieldUnitsIntoBattleZoneLists();

        List<CardController> sources = new List<CardController>();
        List<CardController> ownBattleZone = side == PlayerType.Player ? playerBattleZoneCards : enemyBattleZoneCards;
        if (ownBattleZone != null)
        {
            for (int fi = 0; fi < ownBattleZone.Count; fi++)
            {
                CardController uc = ownBattleZone[fi];
                if (uc == null || uc.Data == null || !uc.Data.IsUnitLike())
                {
                    continue;
                }

                if (uc.CurrentHp <= 0 || IsNestedUnderAnotherFieldUnit(uc))
                {
                    continue;
                }

                if (IsQubeleyOnActionFieldUnit(uc))
                {
                    TryAddQubeleyOnActionSource(side, sources, uc, null);
                    continue;
                }

                if (!IsUnitOnSideBattleField(uc, side))
                {
                    continue;
                }

                if (HasEffectTiming(uc.Data, EffectTiming.OnAction) && CanExecuteOnActionCardNow(side, uc))
                {
                    sources.Add(uc);
                }

                // 搭乗パイロットの【起動・アクション】
                CardController pilot = uc.MountedPilot;
                if (pilot != null
                    && pilot.Data != null
                    && pilot.Data.IsPilot()
                    && HasEffectTiming(pilot.Data, EffectTiming.OnAction)
                    && CanExecuteOnActionCardNow(side, pilot))
                {
                    sources.Add(pilot);
                    Debug.Log(
                        $"[OnAction] field pilot eligible: {pilot.Data.cardName}(id:{pilot.Data.id}) "
                        + $"host:{uc.Data.cardName} side:{side}");
                }
            }
        }

        // 配備ベースの【起動・アクション】（ガモフ等）
        CardController deployedBase = GetDeployedBaseForRuleSide(ToRuleSide(side));
        if (deployedBase != null
            && deployedBase.Data != null
            && deployedBase.Data.type == Type.Base
            && deployedBase.CurrentHp > 0
            && HasEffectTiming(deployedBase.Data, EffectTiming.OnAction)
            && CanExecuteOnActionCardNow(side, deployedBase))
        {
            sources.Add(deployedBase);
        }

        RectTransform hand = side == PlayerType.Player
            ? cardGameRule?.HandScrollContent
            : enemyCardGameRule?.HandScrollContent;
        if (hand != null)
        {
            for (int i = 0; i < hand.childCount; i++)
            {
                CardController cc = hand.GetChild(i).GetComponent<CardController>();
                if (cc == null || cc.Data == null)
                {
                    continue;
                }

                if (!IsOnActionCommandSelectable(side, cc))
                {
                    continue;
                }

                sources.Add(cc);
            }
        }

        AppendArmedInterventionFromAnyHand(side, sources);
        AppendOnActionFieldSourcesFromDeployPanel(side, sources);
        EnsureCombatPairOnActionSources(side, sources);
        AppendQubeleyOnActionSources(side, sources);
        InjectDefenderQubeleyOnActionSources(side, sources);
        DeduplicateOnActionQubeleySources(sources);

        return sources;
    }

    private const int Gd06018QubeleyMkIiCardId = 1000824;

    private static bool IsQubeleyOnActionFieldUnit(CardController unit)
    {
        if (unit == null || unit.Data == null)
        {
            return false;
        }

        // ST13-001 は【メイン】のみ。アクション起動は GD06-018 等。
        if (unit.Data.id == Gd06018QubeleyMkIiCardId)
        {
            return true;
        }

        string name = unit.Data.cardName;
        return !string.IsNullOrEmpty(name)
            && name.IndexOf("Qubeley", System.StringComparison.OrdinalIgnoreCase) >= 0
            && HasEffectTiming(unit.Data, EffectTiming.OnAction);
    }

    /// <summary>攻撃ユニットの反対側を防御側とする。親子付けや currentPlayerType に依存しない。</summary>
    private PlayerType ResolveAttackDefenderSide(
        CardController attacker,
        CardController defender,
        PlayerType attackerOwner)
    {
        List<CardController> playerZone = playerBattleZoneCards;
        List<CardController> enemyZone = enemyBattleZoneCards;
        if (defender != null)
        {
            if (playerZone != null && playerZone.Contains(defender))
            {
                return PlayerType.Player;
            }

            if (enemyZone != null && enemyZone.Contains(defender))
            {
                return PlayerType.Enemy;
            }
        }

        if (attacker != null)
        {
            if (playerZone != null && playerZone.Contains(attacker))
            {
                return PlayerType.Enemy;
            }

            if (enemyZone != null && enemyZone.Contains(attacker))
            {
                return PlayerType.Player;
            }

            if (IsUnitOnSideBattleField(attacker, PlayerType.Player))
            {
                return PlayerType.Enemy;
            }

            if (IsUnitOnSideBattleField(attacker, PlayerType.Enemy))
            {
                return PlayerType.Player;
            }
        }

        return attackerOwner == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
    }

    /// <summary>アクション時：自軍にトークンがあればキュベレイを選択 UI へ出す。</summary>
    private void InjectDefenderQubeleyOnActionSources(PlayerType side, List<CardController> sources)
    {
        if (sources == null
            || HasUsedQubeleyAttackActionThisTurn(side)
            || !OwnerHasBitFunnelOrUnitTokenNow(side))
        {
            return;
        }

        List<CardController> ownZone = side == PlayerType.Player ? playerBattleZoneCards : enemyBattleZoneCards;
        CardController attacker = attackFlowAttackerUnit != null
            ? attackFlowAttackerUnit
            : pendingUnitAttackAttacker;
        bool thisSideIsAttacker = attacker != null
            && ((ownZone != null && ownZone.Contains(attacker))
                || IsUnitOnSideBattleField(attacker, side));

        if (!thisSideIsAttacker)
        {
            TryAddQubeleyOnActionSourceIgnoringNest(side, sources, attackFlowDeclaredDefenderUnit);
            TryAddQubeleyOnActionSourceIgnoringNest(side, sources, attackFlowBlockRedirectUnit);
            if (_actionStepSession != null)
            {
                TryAddQubeleyOnActionSourceIgnoringNest(side, sources, _actionStepSession.DefendingUnit);
            }
        }

        if (ownZone != null)
        {
            for (int i = 0; i < ownZone.Count; i++)
            {
                TryAddQubeleyOnActionSourceIgnoringNest(side, sources, ownZone[i]);
            }
        }

        CardGameRule ownRule = side == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        if (ownRule != null && ownRule.PlayerDeployPanel != null)
        {
            CardController[] nested = ownRule.PlayerDeployPanel.GetComponentsInChildren<CardController>(true);
            for (int i = 0; nested != null && i < nested.Length; i++)
            {
                if (IsQubeleyOnActionFieldUnit(nested[i]))
                {
                    TryAddQubeleyOnActionSourceIgnoringNest(side, sources, nested[i]);
                }
            }
        }
    }

    private void TryAddQubeleyOnActionSourceIgnoringNest(
        PlayerType side,
        List<CardController> sources,
        CardController unit)
    {
        if (unit == null
            || !IsQubeleyOnActionFieldUnit(unit)
            || unit.CurrentHp <= 0
            || sources == null
            || sources.Contains(unit)
            || IsCardInAnyHandOrShield(unit)
            || HasUsedQubeleyAttackActionThisTurn(side))
        {
            return;
        }

        for (int i = 0; i < sources.Count; i++)
        {
            if (IsDuplicateQubeleyOnActionSource(sources[i], unit))
            {
                return;
            }
        }

        sources.Add(unit);
        Debug.Log(
            $"[OnAction] 防御側キュベレイを一覧へ追加 {unit.Data?.cardName}(id:{unit.Data?.id}) side:{side}");
    }

    /// <summary>
    /// 自軍盤面のキュベレイ系のみ載せる。相手一覧・使用済みは除外する。
    /// </summary>
    private void AppendQubeleyOnActionSources(PlayerType side, List<CardController> sources)
    {
        if (sources == null)
        {
            return;
        }

        AbsorbDeployedFieldUnitsIntoBattleZoneLists();
        HashSet<CardController> seen = new HashSet<CardController>();
        List<CardController> ownZone = side == PlayerType.Player ? playerBattleZoneCards : enemyBattleZoneCards;
        if (ownZone != null)
        {
            for (int i = 0; i < ownZone.Count; i++)
            {
                TryAddQubeleyOnActionSource(side, sources, ownZone[i], seen);
            }
        }

        CardGameRule ownRule = side == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        if (ownRule != null && ownRule.PlayerDeployPanel != null)
        {
            CardController[] nested = ownRule.PlayerDeployPanel.GetComponentsInChildren<CardController>(true);
            for (int i = 0; nested != null && i < nested.Length; i++)
            {
                if (IsNestedUnderAnotherFieldUnit(nested[i]))
                {
                    continue;
                }

                TryAddQubeleyOnActionSource(side, sources, nested[i], seen);
            }
        }

        TryAddQubeleyOnActionSource(side, sources, attackFlowDeclaredDefenderUnit, seen);
        TryAddQubeleyOnActionSource(side, sources, attackFlowBlockRedirectUnit, seen);
    }

    /// <summary>他ユニットの子にあるプレビュー／搭乗表示は場の実体ではない。</summary>
    private static bool IsNestedUnderAnotherFieldUnit(CardController unit)
    {
        if (unit == null || unit.transform == null || unit.transform.parent == null)
        {
            return false;
        }

        CardController ancestor = unit.transform.parent.GetComponentInParent<CardController>();
        return ancestor != null && ancestor != unit;
    }

    private void DeduplicateOnActionQubeleySources(List<CardController> sources)
    {
        if (sources == null)
        {
            return;
        }

        for (int i = sources.Count - 1; i >= 0; i--)
        {
            CardController later = sources[i];
            if (!IsQubeleyOnActionFieldUnit(later))
            {
                continue;
            }

            for (int j = 0; j < i; j++)
            {
                if (!IsDuplicateQubeleyOnActionSource(sources[j], later))
                {
                    continue;
                }

                // プレビュー子を残して実体を消さない。被攻撃中の実体を優先する。
                if (PreferQubeleyOnActionSource(later, sources[j]))
                {
                    sources[j] = later;
                }

                sources.RemoveAt(i);
                break;
            }
        }
    }

    private bool PreferQubeleyOnActionSource(CardController keep, CardController drop)
    {
        int keepScore = ScoreQubeleyOnActionSource(keep);
        int dropScore = ScoreQubeleyOnActionSource(drop);
        return keepScore > dropScore;
    }

    private int ScoreQubeleyOnActionSource(CardController unit)
    {
        if (unit == null)
        {
            return 0;
        }

        int score = 0;
        if (IsCombatDeclaredDefenderUnit(unit))
        {
            score += 8;
        }

        if (!IsNestedUnderAnotherFieldUnit(unit))
        {
            score += 4;
        }

        if (unit.BattleInstanceId > 0)
        {
            score += 2;
        }

        if (unit.CurrentHp > 0)
        {
            score += 1;
        }

        return score;
    }

    private static bool IsDuplicateQubeleyOnActionSource(CardController a, CardController b)
    {
        if (a == null || b == null || a.Data == null || b.Data == null)
        {
            return false;
        }

        if (ReferenceEquals(a, b) || IsSameBattleUnit(a, b))
        {
            return true;
        }

        return a.Data.id == b.Data.id
            && a.Data.id > 0
            && (a.BattleInstanceId <= 0 || b.BattleInstanceId <= 0 || a.BattleInstanceId == b.BattleInstanceId);
    }

    private bool IsCardInAnyHandOrShield(CardController unit)
    {
        if (unit == null || unit.transform == null)
        {
            return false;
        }

        return IsUnderRuleHandOrShield(cardGameRule, unit.transform)
            || IsUnderRuleHandOrShield(enemyCardGameRule, unit.transform);
    }

    private static bool IsUnderRuleHandOrShield(CardGameRule rule, Transform t)
    {
        if (rule == null || t == null)
        {
            return false;
        }

        return (rule.HandScrollContent != null && t.IsChildOf(rule.HandScrollContent))
            || (rule.ShieldCardsContent != null && t.IsChildOf(rule.ShieldCardsContent));
    }

    private bool IsUnitOnSideBattleField(CardController unit, PlayerType side)
    {
        if (unit == null || unit.transform == null)
        {
            return false;
        }

        if (IsNestedUnderAnotherFieldUnit(unit))
        {
            return false;
        }

        CardGameRule ownRule = side == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        CardGameRule otherRule = side == PlayerType.Player ? enemyCardGameRule : cardGameRule;
        bool underOwn = ownRule != null
            && ownRule.PlayerDeployPanel != null
            && unit.transform.IsChildOf(ownRule.PlayerDeployPanel);
        bool underOther = otherRule != null
            && otherRule.PlayerDeployPanel != null
            && unit.transform.IsChildOf(otherRule.PlayerDeployPanel);
        if (underOwn)
        {
            return true;
        }

        if (underOther)
        {
            return false;
        }

        List<CardController> ownZone = side == PlayerType.Player ? playerBattleZoneCards : enemyBattleZoneCards;
        return ownZone != null && ownZone.Contains(unit);
    }

    private bool IsAttackActionStepNow()
    {
        if (_actionStepSession != null && _actionStepSession.IsAttackContext)
        {
            return true;
        }

        if (attackFlowStrikeKind != AttackFlowStrikeKind.None
            || attackFlowAttackerUnit != null
            || pendingUnitAttackAttacker != null)
        {
            return true;
        }

        return IsRemoteOnActionAttackContext(_onlineOnActionActiveContext);
    }

    private PlayerType ResolveAttackerFieldSideForOnAction()
    {
        CardController attacker = attackFlowAttackerUnit != null
            ? attackFlowAttackerUnit
            : pendingUnitAttackAttacker;
        if (attacker == null && _actionStepSession != null)
        {
            attacker = _actionStepSession.AttackingUnit;
        }

        if (IsUnitOnSideBattleField(attacker, PlayerType.Player))
        {
            return PlayerType.Player;
        }

        if (IsUnitOnSideBattleField(attacker, PlayerType.Enemy))
        {
            return PlayerType.Enemy;
        }

        if (_actionStepSession != null && _actionStepSession.IsAttackContext)
        {
            return _actionStepSession.TurnPlayerSide;
        }

        return attackFlowAttackerOwner;
    }

    private bool IsCombatDeclaredDefenderUnit(CardController unit)
    {
        return IsSameBattleUnit(unit, attackFlowDeclaredDefenderUnit)
            || IsSameBattleUnit(unit, attackFlowBlockRedirectUnit)
            || (_actionStepSession != null && IsSameBattleUnit(unit, _actionStepSession.DefendingUnit));
    }

    private bool IsCombatDeclaredAttackerUnit(CardController unit)
    {
        return IsSameBattleUnit(unit, attackFlowAttackerUnit)
            || IsSameBattleUnit(unit, pendingUnitAttackAttacker)
            || (_actionStepSession != null && IsSameBattleUnit(unit, _actionStepSession.AttackingUnit));
    }

    /// <summary>盤面位置を優先。攻撃側ターン情報で自軍防御キュベレイを落とさない。</summary>
    private bool IsOwnSideQubeleyForOnAction(CardController unit, PlayerType side)
    {
        if (unit == null || !IsQubeleyOnActionFieldUnit(unit) || IsCardInAnyHandOrShield(unit))
        {
            return false;
        }

        if (IsNestedUnderAnotherFieldUnit(unit))
        {
            return false;
        }

        if (IsUnitOnSideBattleField(unit, side))
        {
            return true;
        }

        PlayerType other = OpponentSide(side);
        if (IsUnitOnSideBattleField(unit, other))
        {
            return false;
        }

        PlayerType attackerSide = ResolveAttackerFieldSideForOnAction();
        if (IsCombatDeclaredAttackerUnit(unit))
        {
            return side == attackerSide;
        }

        if (IsCombatDeclaredDefenderUnit(unit))
        {
            return side != attackerSide;
        }

        return false;
    }

    private void TryAddQubeleyOnActionSource(
        PlayerType side,
        List<CardController> sources,
        CardController unit,
        HashSet<CardController> seen)
    {
        if (unit == null
            || !IsQubeleyOnActionFieldUnit(unit)
            || unit.CurrentHp <= 0
            || (IsNestedUnderAnotherFieldUnit(unit) && !IsCombatDeclaredDefenderUnit(unit))
            || sources.Contains(unit)
            || (seen != null && !seen.Add(unit))
            || IsCardInAnyHandOrShield(unit)
            || !IsOwnSideQubeleyForOnAction(unit, side)
            || HasUsedQubeleyFieldActionThisTurn(side, unit)
            || HasUsedSt13001TokenBattleThisTurn(side, unit))
        {
            return;
        }

        for (int i = 0; i < sources.Count; i++)
        {
            if (IsDuplicateQubeleyOnActionSource(sources[i], unit))
            {
                return;
            }
        }

        sources.Add(unit);
    }

    /// <summary>被攻撃中のキュベレイ等がゾーン一覧から外れてもアクション候補へ戻す。</summary>
    private void EnsureCombatPairOnActionSources(PlayerType side, List<CardController> sources)
    {
        TryAddOnActionSourceIfEligible(side, sources, attackFlowDeclaredDefenderUnit);
        TryAddOnActionSourceIfEligible(side, sources, attackFlowBlockRedirectUnit);
        TryAddOnActionSourceIfEligible(side, sources, attackFlowAttackerUnit);
        TryAddOnActionSourceIfEligible(side, sources, pendingUnitAttackAttacker);
    }

    private void TryAddOnActionSourceIfEligible(
        PlayerType side,
        List<CardController> sources,
        CardController unit)
    {
        if (sources == null
            || unit == null
            || unit.Data == null
            || unit.CurrentHp <= 0
            || (IsQubeleyOnActionFieldUnit(unit)
                ? !IsOwnSideQubeleyForOnAction(unit, side)
                : !IsUnitOnSideBattleField(unit, side)))
        {
            return;
        }

        if (unit.Data.IsUnitLike()
            && HasEffectTiming(unit.Data, EffectTiming.OnAction)
            && CanExecuteOnActionCardNow(side, unit)
            && !sources.Contains(unit))
        {
            sources.Add(unit);
        }

        CardController pilot = unit.MountedPilot;
        if (pilot != null
            && pilot.Data != null
            && pilot.Data.IsPilot()
            && HasEffectTiming(pilot.Data, EffectTiming.OnAction)
            && CanExecuteOnActionCardNow(side, pilot)
            && !sources.Contains(pilot))
        {
            sources.Add(pilot);
        }
    }

    /// <summary>ゾーン一覧から漏れた枠上ユニット／搭乗パイロットの【起動・アクション】を拾う。</summary>
    private void AppendOnActionFieldSourcesFromDeployPanel(PlayerType side, List<CardController> sources)
    {
        if (sources == null)
        {
            return;
        }

        CardGameRule rule = side == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        if (rule == null || rule.PlayerDeployPanel == null)
        {
            return;
        }

        CardController[] nested = rule.PlayerDeployPanel.GetComponentsInChildren<CardController>(true);
        if (nested == null)
        {
            return;
        }

        for (int i = 0; i < nested.Length; i++)
        {
            CardController uc = nested[i];
            if (uc == null
                || uc.Data == null
                || !uc.Data.IsUnitLike()
                || uc.CurrentHp <= 0
                || IsNestedUnderAnotherFieldUnit(uc))
            {
                continue;
            }

            if (IsQubeleyOnActionFieldUnit(uc))
            {
                TryAddQubeleyOnActionSource(side, sources, uc, null);
                continue;
            }

            if (!IsUnitOnSideBattleField(uc, side))
            {
                continue;
            }

            if (HasEffectTiming(uc.Data, EffectTiming.OnAction)
                && CanExecuteOnActionCardNow(side, uc)
                && !sources.Contains(uc))
            {
                sources.Add(uc);
            }

            CardController pilot = uc.MountedPilot;
            if (pilot != null
                && pilot.Data != null
                && pilot.Data.IsPilot()
                && HasEffectTiming(pilot.Data, EffectTiming.OnAction)
                && CanExecuteOnActionCardNow(side, pilot)
                && !sources.Contains(pilot))
            {
                sources.Add(pilot);
            }
        }
    }

    /// <summary>
    /// バトル枠にいるユニット／トークンをゾーン一覧へ戻す。
    /// トークン配備直後やオンライン同期ずれで一覧から漏れると、アクション候補・対象選択から消える。
    /// </summary>
    private void AbsorbDeployedFieldUnitsIntoBattleZoneLists()
    {
        AbsorbDeployedFieldUnitsIntoBattleZoneList(PlayerType.Player);
        AbsorbDeployedFieldUnitsIntoBattleZoneList(PlayerType.Enemy);
    }

    private void AbsorbDeployedFieldUnitsIntoBattleZoneList(PlayerType owner)
    {
        List<CardController> zone = owner == PlayerType.Player
            ? playerBattleZoneCards
            : enemyBattleZoneCards;
        CardGameRule rule = owner == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        if (zone == null || rule == null || rule.PlayerDeployPanel == null)
        {
            return;
        }

        CardController[] nested = rule.PlayerDeployPanel.GetComponentsInChildren<CardController>(true);
        if (nested == null)
        {
            return;
        }

        for (int i = 0; i < nested.Length; i++)
        {
            CardController unit = nested[i];
            if (unit == null
                || unit.Data == null
                || !unit.Data.IsUnitLike()
                || unit.CurrentHp <= 0
                || IsNestedUnderAnotherFieldUnit(unit))
            {
                continue;
            }

            if (!zone.Contains(unit))
            {
                zone.Add(unit);
                Debug.Log(
                    $"[BattleZone] 枠上のユニットを一覧へ復帰 {unit.Data.cardName}(id:{unit.Data.id} "
                    + $"token:{unit.Data.IsUnitToken()}) owner:{owner}");
            }
        }
    }

    private bool TryOpenOnActionCommandSelection(
        PlayerType side,
        string context,
        System.Action onStepDone,
        CardController attackingUnitInAttackFlow = null)
    {
        if (CardImagePrefab == null)
        {
            return false;
        }

        // 候補収集より先にコンテキストを載せる（被攻撃側の攻撃ウィンドウ判定用）
        if (!string.IsNullOrWhiteSpace(context))
        {
            _onlineOnActionActiveContext = context;
        }

        // UI オープン直前に交戦ペアを確定（被攻撃側アクションでも他カードと同様に条件判定できるようにする）
        PrepareOnActionCombatContextForUi(attackingUnitInAttackFlow);

        List<CardController> onActionSelectableSources = CollectOnActionSelectableSources(side);
        InjectDefenderQubeleyOnActionSources(side, onActionSelectableSources);

        if (_isActionStepCommandResolving
            && !string.IsNullOrEmpty(context)
            && context.IndexOf("attack", System.StringComparison.OrdinalIgnoreCase) >= 0)
        {
            EndActionStepCommandResolve();
        }

        if (_isActionStepCommandResolving || _activeResourcePaymentOverlay != null)
        {
            Debug.Log("[ActionStep] Skip card-select UI — command resolve / resource pay is in progress.");
            return true;
        }

        if (onActionSelectableSources.Count == 0)
        {
            Debug.Log($"[OnActionCandidates] context:{context} side:{side} none");
        }

        Canvas canvas = ResolveBattleCanvas();
        if (canvas == null)
        {
            return false;
        }

        LogFullBoardSnapshotForCommandTiming(context, side, attackingUnitInAttackFlow);
        _onlineOnActionActiveContext = context;

        for (int vci = 0; vci < onActionSelectableSources.Count; vci++)
        {
            CardController source = onActionSelectableSources[vci];
            if (source?.Data == null || !source.Data.IsCommand())
            {
                continue;
            }

            LogVirtualOnActionCommandOutcomeForPlayerUnits(source, side, context);
            if (attackFlowBlockRedirectUnit != null)
            {
                LogVirtualOnActionCommandOutcomeForFocusBlockerUnit(source, side, attackFlowBlockRedirectUnit, context);
            }
        }

        DestroyActiveOnActionPopupIfAny();
        GameObject root = new GameObject("OnActionCommandSelect", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        activeOnActionPopupRoot = root;
        isOnActionPopupOpen = true;
        root.transform.SetParent(canvas.transform, false);
        root.transform.SetAsLastSibling();
        root.SetFullSize();
        EnsureOnActionPopupOverlayCanvas(root);
        Image dim = root.GetComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.55f);
        dim.raycastTarget = true;

        bool hasSelectableCards = onActionSelectableSources.Count > 0;
        bool hasPendingForced = HasPendingForcedOnAction(side);
        bool useAlternatingActionStepUi = IsActionStepSessionActive
            || IsOnlineBattle();
        string roleLabel = GetActionStepThinkSubtitle(side, context);
        TextMeshProUGUI title = root.CreateChildTextCustom("OnActionCommandTitle", UIAnchor.TopCenter, AttackFlowPopupContentWidth, 48);
        if (hasPendingForced)
        {
            title.text = hasSelectableCards
                ? $"Action Step — {roleLabel} (Forced)"
                : $"Action Step — {roleLabel} (Forced required)";
        }
        else
        {
        title.text = hasSelectableCards
            ? $"Action Step — {roleLabel}"
            : $"Action Step — {roleLabel} (no playable cards)";
        }
        title.color = Color.white;
        title.fontSize = 22;
        title.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -24f);

        HashSet<CardController> selectedSet = new HashSet<CardController>();
        List<CardController> selectedCommands = new List<CardController>();

        // 強制 OnAction は最初から選択済みにして、Confirm で発動できるようにする
        if (hasPendingForced)
        {
            List<CardController> pendingForced = CollectPendingForcedOnActionSources(side);
            for (int fi = 0; fi < pendingForced.Count; fi++)
            {
                if (pendingForced[fi] != null)
                {
                    selectedSet.Add(pendingForced[fi]);
                }
            }
        }

        if (hasSelectableCards)
        {
            bool showAttackHighlight = attackingUnitInAttackFlow != null
                && attackingUnitInAttackFlow.Data != null
                && !string.IsNullOrEmpty(context)
                && context.Contains("attack");

            CardController matchupAttacker = attackingUnitInAttackFlow != null
                ? attackingUnitInAttackFlow
                : attackFlowAttackerUnit;
            CardController matchupDefender = ResolveAttackFlowDefenderForPreview();
            bool showMatchup = showAttackHighlight
                && matchupAttacker != null
                && matchupAttacker.Data != null
                && (matchupDefender != null
                    || attackFlowStrikeKind == AttackFlowStrikeKind.Shield);

            // マッチアップ表示分、カード一覧を少し上寄せ・低めにする
            int scrollHeight = showMatchup ? 280 : 410;
            float scrollY = showMatchup ? -86f : (showAttackHighlight ? -98f : -86f);
            GameObject scrollGo = root.CreateGridScrollView(AttackFlowPopupContentWidth, scrollHeight, UIAnchor.TopCenter);
            RectTransform scrollRt = scrollGo.GetComponent<RectTransform>();
            scrollRt.anchoredPosition = new Vector2(0f, scrollY);
            scrollGo.ConfigureGridCellFromViewportHeight(0.78f, 56f);
            ScrollRect sr = scrollGo.GetComponent<ScrollRect>();
            RectTransform content = sr != null ? sr.content : null;

            for (int i = 0; i < onActionSelectableSources.Count; i++)
            {
                CardController command = onActionSelectableSources[i];
                if (content == null || command == null || command.Data == null)
                {
                    continue;
                }

                string typeLabel = CardTypeExtensions.GetDisplayName(command.Data.type);
                bool alreadyUsedInActionStep = useAlternatingActionStepUi
                    && IsActionStepCardUsedForSide(side, command);
                AppendSelectableCommandCardToGrid(
                    content,
                    command,
                    typeLabel,
                    selectedSet,
                    alreadyUsedInActionStep);
            }

            if (showMatchup)
            {
                // グリッド下・Confirm ボタン上に攻撃元 → 攻撃先
                float matchupY = -(86f + scrollHeight + 36f);
                AppendAttackMatchupPreview(
                    root,
                    matchupAttacker,
                    matchupDefender,
                    matchupY,
                    GameLocale.T("バトル予定", "Battle Preview"),
                    attackFlowStrikeKind == AttackFlowStrikeKind.Shield
                        ? GameLocale.T("シールド", "Shield")
                        : null);
            }
        }
        else if (attackingUnitInAttackFlow != null
            && attackingUnitInAttackFlow.Data != null
            && !string.IsNullOrEmpty(context)
            && context.Contains("attack"))
        {
            // 使えるカードが無くても攻撃対象は見せる
            AppendAttackMatchupPreview(
                root,
                attackingUnitInAttackFlow,
                ResolveAttackFlowDefenderForPreview(),
                -120f,
                GameLocale.T("バトル予定", "Battle Preview"),
                attackFlowStrikeKind == AttackFlowStrikeKind.Shield
                    ? GameLocale.T("シールド", "Shield")
                    : null);
        }

        void finishUi(ActionStepPassKind passKind)
        {
            if (ShouldBlockActionStepPassOrEnd(side, passKind, selectedCommands))
            {
                Debug.Log(
                    $"[ForcedOnAction] Block {passKind} — pending forced OnAction "
                    + $"count:{CollectPendingForcedOnActionSources(side).Count} side:{side}");
                    return;
                }

            if (!IsOnlineBattle())
            {
                LogAttackOnActionDecisionWithBoard(
                    passKind == ActionStepPassKind.ActionEnd ? "ActionEnd" : "Pass",
                    context,
                    side,
                    attackingUnitInAttackFlow);
            }

            if (useAlternatingActionStepUi)
            {
                if (IsActionStepSessionActive)
                {
                    if (passKind == ActionStepPassKind.Pass && selectedCommands.Count > 0)
                    {
                        BeginActionStepCommandResolve(root);
                ExecuteOnActionCommandQueue(
                    side,
                    selectedCommands,
                    0,
                    () =>
                    {
                                EndActionStepCommandResolve();
                                _actionStepHiddenSelectionRoot = null;
                                ResolveActionStepUi(side, passKind, root);
                            },
                            attackingUnitInAttackFlow);
                        return;
                    }

                    ResolveActionStepUi(side, passKind, root);
                    return;
                }

                int requestId = _pendingOnlineOnActionRequestId > 0
                    ? _pendingOnlineOnActionRequestId
                    : _onlineOnActionResponseRequestId;

                if (passKind == ActionStepPassKind.Pass && selectedCommands.Count > 0)
                {
                    BeginActionStepCommandResolve(root);
                    ExecuteOnActionCommandQueue(
                        side,
                        selectedCommands,
                        0,
                        () =>
                        {
                            EndActionStepCommandResolve();
                            _actionStepHiddenSelectionRoot = null;
                        _onlineOnActionActiveContext = null;
                        isOnActionPopupOpen = false;
                        activeOnActionPopupRoot = null;
                        Destroy(root);
                            SendOnlineActionStepResolution(requestId, side, passKind);
                        onStepDone?.Invoke();
                    },
                    attackingUnitInAttackFlow);
                    return;
                }

                _onlineOnActionActiveContext = null;
                isOnActionPopupOpen = false;
                activeOnActionPopupRoot = null;
                Destroy(root);
                SendOnlineActionStepResolution(requestId, side, passKind);
                onStepDone?.Invoke();
                return;
            }

            if (passKind == ActionStepPassKind.Pass && selectedCommands.Count > 0)
            {
                BeginActionStepCommandResolve(root);
                ExecuteOnActionCommandQueue(
                    side,
                    selectedCommands,
                    0,
                    () =>
                    {
                        EndActionStepCommandResolve();
                        _actionStepHiddenSelectionRoot = null;
                        _onlineOnActionActiveContext = null;
                        isOnActionPopupOpen = false;
                        activeOnActionPopupRoot = null;
                        Destroy(root);
                        onStepDone?.Invoke();
                    },
                    attackingUnitInAttackFlow);
                return;
            }

            _onlineOnActionActiveContext = null;
            isOnActionPopupOpen = false;
            activeOnActionPopupRoot = null;
            Destroy(root);
            onStepDone?.Invoke();
        }

        Button confirmBtn = root.CreateChildButton("Confirm");
        RectTransform confirmRt = confirmBtn.GetComponent<RectTransform>();
        confirmRt.sizeDelta = new Vector2(140f, 48f);
        confirmRt.anchorMin = new Vector2(0.5f, 0f);
        confirmRt.anchorMax = new Vector2(0.5f, 0f);
        confirmRt.pivot = new Vector2(0.5f, 0f);
        confirmRt.anchoredPosition = new Vector2(-150f, 36f);
        TextMeshProUGUI confirmLabel = confirmBtn.GetComponentInChildren<TextMeshProUGUI>();
        if (confirmLabel != null)
        {
            confirmLabel.text = hasPendingForced ? "OK" : "Confirm";
            confirmLabel.raycastTarget = false;
        }

        SetActionStepButtonInteractable(confirmBtn, hasSelectableCards || hasPendingForced);

        bool confirmStarted = false;
        void onConfirmPressed()
        {
            if (confirmStarted)
            {
                return;
            }

            selectedCommands.Clear();
            selectedCommands.AddRange(selectedSet);
            if (selectedCommands.Count == 0)
            {
                Debug.Log("OnAction: Select at least one card.");
                return;
            }

            if (hasPendingForced && !SelectedCommandsIncludeAllPendingForced(side, selectedCommands))
            {
                Debug.Log("OnAction: Forced action must be confirmed before OK.");
                return;
            }

            confirmStarted = true;
            finishUi(ActionStepPassKind.Pass);
        }

        confirmBtn.onClick.AddListener(onConfirmPressed);

        Button cancelBtn = root.CreateChildButton("Cancel");
        RectTransform cancelRt = cancelBtn.GetComponent<RectTransform>();
        cancelRt.sizeDelta = new Vector2(140f, 48f);
        cancelRt.anchorMin = new Vector2(0.5f, 0f);
        cancelRt.anchorMax = new Vector2(0.5f, 0f);
        cancelRt.pivot = new Vector2(0.5f, 0f);
        cancelRt.anchoredPosition = new Vector2(0f, 36f);
        TextMeshProUGUI cancelLabel = cancelBtn.GetComponentInChildren<TextMeshProUGUI>();
        if (cancelLabel != null)
        {
            cancelLabel.text = "Cancel";
            cancelLabel.raycastTarget = false;
        }

        // 強制アクション未消化時は Cancel / ActionEnd 不可（Confirm/OK のみ）
        SetActionStepButtonInteractable(cancelBtn, hasSelectableCards && !hasPendingForced);
        cancelBtn.onClick.AddListener(() =>
        {
            if (!hasSelectableCards || hasPendingForced)
            {
                return;
            }

            selectedCommands.Clear();
            finishUi(ActionStepPassKind.Pass);
        });

        Button actionEndBtn = root.CreateChildButton("ActionEnd");
        RectTransform actionEndRt = actionEndBtn.GetComponent<RectTransform>();
        actionEndRt.sizeDelta = new Vector2(140f, 48f);
        actionEndRt.anchorMin = new Vector2(0.5f, 0f);
        actionEndRt.anchorMax = new Vector2(0.5f, 0f);
        actionEndRt.pivot = new Vector2(0.5f, 0f);
        actionEndRt.anchoredPosition = new Vector2(150f, 36f);
        TextMeshProUGUI actionEndLabel = actionEndBtn.GetComponentInChildren<TextMeshProUGUI>();
        if (actionEndLabel != null)
        {
            actionEndLabel.text = "ActionEnd";
            actionEndLabel.raycastTarget = false;
        }

        SetActionStepButtonInteractable(actionEndBtn, !hasPendingForced);
        actionEndBtn.onClick.AddListener(() =>
        {
            if (hasPendingForced)
            {
                return;
            }

            selectedCommands.Clear();
            finishUi(ActionStepPassKind.ActionEnd);
        });

        cancelBtn.transform.SetAsLastSibling();
        actionEndBtn.transform.SetAsLastSibling();
        confirmBtn.transform.SetAsLastSibling();
        StartCoroutine(CoEnableActionStepUiAfterPointerRelease(root));

        return true;
    }

    private void ExecuteOnActionCommandQueue(
        PlayerType side,
        List<CardController> queue,
        int index,
        System.Action onAllDone,
        CardController attackingUnitInAttackFlow = null)
    {
        if (queue == null || index >= queue.Count)
        {
            onAllDone?.Invoke();
            return;
        }

        CardController command = queue[index];
        if (command == null || command.Data == null)
        {
            ExecuteOnActionCommandQueue(side, queue, index + 1, onAllDone, attackingUnitInAttackFlow);
            return;
        }

        TryExecuteOnActionCommand(
            side,
            command,
            () => ExecuteOnActionCommandQueue(side, queue, index + 1, onAllDone, attackingUnitInAttackFlow),
            attackingUnitInAttackFlow,
            index,
            queue != null ? queue.Count : 0);
    }

    private void TryExecuteOnActionCommand(
        PlayerType side,
        CardController command,
        System.Action onDone,
        CardController attackingUnitInAttackFlow = null,
        int commandQueueIndex = -1,
        int commandQueueCount = -1)
    {
        if (command == null || command.Data == null)
        {
            onDone?.Invoke();
            return;
        }

        if (IsGd06102AMiracle(command))
        {
            StartCoroutine(CoExecuteGd06102AMiracle(side, command, onDone));
            return;
        }

        List<EffectData> onActionEffects = GetEffectsByTiming(command.Data, EffectTiming.OnAction);
        if (IsMagicBulletOfDuskCard(command.Data))
        {
            OpenOnActionUnitTargetSelection(
                side,
                command,
                CreateMagicBulletOfDuskPickEffect(),
                onDone,
                attackingUnitInAttackFlow,
                commandQueueIndex,
                commandQueueCount);
            return;
        }

        if (IsTheBlueGiantCard(command.Data))
        {
            OpenOnActionUnitTargetSelection(
                side,
                command,
                CreateTheBlueGiantPickEffect(),
                onDone,
                attackingUnitInAttackFlow,
                commandQueueIndex,
                commandQueueCount);
            return;
        }

        if (IsOnActionAttackTargetRedirectCard(command.Data))
        {
            OpenOnActionUnitTargetSelection(
                side,
                command,
                ResolveOnActionAttackTargetRedirectEffect(command) ?? CreateArmedInterventionPickEffect(),
                onDone,
                attackingUnitInAttackFlow,
                commandQueueIndex,
                commandQueueCount);
            return;
        }

        if (onActionEffects.Count == 0)
        {
            LogCommandUseResultWithBoard(
                "OnAction_Skipped_NoOnActionEffects",
                side,
                command,
                attackingUnitInAttackFlow,
                commandQueueIndex,
                commandQueueCount,
                "reason:no OnAction timed effects on card");
            FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: false);
            return;
        }

        // トラッシュ除外／山札戻しが手動ユニット選択より先にある場合は完了まで待ってから続行する
        if (TryBeginOnActionExileFromTrashPrefixChain(
                side,
                command,
                onActionEffects,
                onDone,
                attackingUnitInAttackFlow,
                commandQueueIndex,
                commandQueueCount))
        {
            return;
        }

        EffectData manualTargetEffect = null;
        for (int i = 0; i < onActionEffects.Count; i++)
        {
            EffectData e = onActionEffects[i];
            if (e == null)
            {
                continue;
            }

            // ST12-011 は対象自動確定のため手動選択 UI を開かない
            if (IsMilliardoPeacecraftCard(command))
            {
                continue;
            }

            if (EffectRequiresManualUnitSelection(e))
            {
                manualTargetEffect = e;
                break;
            }
        }

        if (manualTargetEffect != null)
        {
            if (manualTargetEffect.selectionMode.IsMultipleUnitPickMode())
            {
                OpenOnActionMultiUnitTargetSelection(
                    side,
                    command,
                    manualTargetEffect,
                    onDone,
                    attackingUnitInAttackFlow,
                    commandQueueIndex,
                    commandQueueCount);
            }
            else
        {
            OpenOnActionUnitTargetSelection(
                side,
                command,
                manualTargetEffect,
                onDone,
                attackingUnitInAttackFlow,
                commandQueueIndex,
                commandQueueCount);
            }

            return;
        }

        EffectData applied = onActionEffects[0];
        List<CardController> resolvedBeforeApply = IsMilliardoPeacecraftCard(command)
            ? (ResolveMilliardoForcedDamageTarget(command) is CardController mt
                ? new List<CardController> { mt }
                : new List<CardController>())
            : ResolveEffectTargets(command, side, applied);
        if (IsMilliardoPeacecraftCard(command)
            && (resolvedBeforeApply == null || resolvedBeforeApply.Count == 0))
        {
            Debug.Log("[ST12-011] OnAction skip — no damaged battling enemy.");
            LogCommandUseResultWithBoard(
                "OnAction_Skipped_NoMilliardoTarget",
                side,
                command,
                attackingUnitInAttackFlow,
                commandQueueIndex,
                commandQueueCount,
                "reason:ST12-011 ResolveMilliardoForcedDamageTarget empty");
            FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: false);
            return;
        }

        if (applied != null
            && applied.selectionMode.IsAttackedTargetOnlyMode()
            && !IsMilliardoPeacecraftCard(command)
            && (resolvedBeforeApply == null || resolvedBeforeApply.Count == 0))
        {
            Debug.Log(
                $"[OnAction] AttackedTargetOnly 対象なし — skip "
                + $"{command.Data.cardName}(id:{command.Data.id})");
            LogCommandUseResultWithBoard(
                "OnAction_Skipped_NoAttackedTarget",
                side,
                command,
                attackingUnitInAttackFlow,
                commandQueueIndex,
                commandQueueCount,
                "reason:AttackedTargetOnly ResolveEffectTargets empty");
            FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: false);
            return;
        }

        StartCoroutine(ExecuteOnActionDirectEffectAfterPreview(
            side,
            command,
            applied,
            onActionEffects,
            resolvedBeforeApply,
            attackingUnitInAttackFlow,
            commandQueueIndex,
            commandQueueCount,
            onDone));
    }

    /// <summary>
    /// OnAction で ExileFromTrash / ReturnFromTrash が手動ユニット選択より先にあるとき true。
    /// </summary>
    private static bool IsOnActionTrashPickPrefixEffect(EffectData e)
    {
        return e != null
            && (e.type == EffectType.ExileFromTrash
                || e.type == EffectType.ReturnFromTrashToDeckAndShuffle);
    }

    /// <summary>
    /// OnAction で ExileFromTrash が手動ユニット選択より先にあるとき true（除外 UI 完了後にダメージ等へ進む）。
    /// </summary>
    private bool TryBeginOnActionExileFromTrashPrefixChain(
        PlayerType side,
        CardController command,
        List<EffectData> onActionEffects,
        System.Action onDone,
        CardController attackingUnitInAttackFlow,
        int commandQueueIndex,
        int commandQueueCount)
    {
        if (command == null || onActionEffects == null || onActionEffects.Count == 0)
        {
            return false;
        }

        int exileIndex = -1;
        int manualIndex = -1;
        for (int i = 0; i < onActionEffects.Count; i++)
        {
            EffectData e = onActionEffects[i];
            if (e == null)
            {
                continue;
            }

            if (exileIndex < 0 && IsOnActionTrashPickPrefixEffect(e))
            {
                exileIndex = i;
            }

            if (manualIndex < 0 && EffectRequiresManualUnitSelection(e))
            {
                manualIndex = i;
            }
        }

        if (exileIndex < 0)
        {
            return false;
        }

        // 手動選択が除外より先なら従来の選択 UI 経路へ任せる
        if (manualIndex >= 0 && manualIndex < exileIndex)
        {
            return false;
        }

        StartCoroutine(CoExecuteOnActionExileFromTrashPrefixChain(
            side,
            command,
            onActionEffects,
            exileIndex,
            attackingUnitInAttackFlow,
            commandQueueIndex,
            commandQueueCount,
            onDone));
        return true;
    }

    private IEnumerator CoExecuteOnActionExileFromTrashPrefixChain(
        PlayerType side,
        CardController command,
        List<EffectData> onActionEffects,
        int startIndex,
        CardController attackingUnitInAttackFlow,
        int commandQueueIndex,
        int commandQueueCount,
        System.Action onDone)
    {
        if (command == null || command.Data == null || onActionEffects == null)
        {
            FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: false);
            yield break;
        }

        BeginOnDestroyedLatencyHold();
        yield return ShowCommandUseAcknowledgementCoroutine(
            command,
            attackingUnitInAttackFlow,
            null,
            GameLocale.T("コマンド発動", "Command activated"));

        bool paymentOk = false;
        int exToUse = 0;
        int onActionCost = GetOnActionPlayCost(command, side);
        int onActionRequiredLevel = GetOnActionRequiredLevelForAfford(command, side);
        yield return WaitForResourcePaymentCoroutine(
            side,
            onActionCost,
            onActionRequiredLevel,
            (ok, chosenEx) =>
            {
                paymentOk = ok;
                exToUse = chosenEx;
            });
        if (!paymentOk || !TryConsumeResourceForCommandPlay(side, command, "OnAction", exToUse))
        {
            EndOnDestroyedLatencyHold();
            FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: false);
            yield break;
        }

        yield return WaitForOpponentCommandPlayRevealAcknowledgedCoroutine(
            command,
            "OnAction",
            null);

        if (TryApplyOnActionRestSelfCostIfPresent(command, side))
        {
            yield return CoNotifyUnitRestedByEffect(command, side);
        }

        for (int i = startIndex; i < onActionEffects.Count; i++)
        {
            EffectData effect = onActionEffects[i];
            if (effect == null)
            {
                continue;
            }

            if (effect.type == EffectType.ReturnFromTrashToDeckAndShuffle)
            {
                bool returnFinished = false;
                bool returnSucceeded = false;
                ApplyReturnFromTrashToDeckAndShuffleEffect(
                    command,
                    side,
                    effect,
                    onComplete: () =>
                    {
                        returnSucceeded = true;
                        returnFinished = true;
                    },
                    onSkipped: () => returnFinished = true);
                yield return new WaitUntil(() => returnFinished);

                if (!returnSucceeded && effect.abortRemainingChainOnSkip)
                {
                    Debug.Log(
                        "[OnAction] ReturnFromTrash skipped — abort remaining "
                        + $"(cardId:{command.Data.id})");
                    EndOnDestroyedLatencyHold();
                    FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: false);
                    yield break;
                }

                continue;
            }

            if (effect.type == EffectType.ExileFromTrash)
            {
                bool exileFinished = false;
                bool exileSucceeded = false;
                ApplyExileFromTrashEffect(
                    command,
                    side,
                    effect,
                    onComplete: () =>
                    {
                        exileSucceeded = true;
                        exileFinished = true;
                    },
                    onSkipped: () => exileFinished = true);
                yield return new WaitUntil(() => exileFinished);

                if (!exileSucceeded && effect.abortRemainingChainOnSkip)
                {
                    Debug.Log(
                        "[OnAction] ExileFromTrash skipped — abort remaining "
                        + $"(cardId:{command.Data.id})");
                    EndOnDestroyedLatencyHold();
                    // 支払い済みでも除外未成立ならコスト返却し、手札に残す
                    if (command.Data != null && gundamRule != null)
                    {
                        Gundam2024RuleScript.PlayerSide ruleSide = ToRuleSide(side);
                        if (gundamRule.TryRefundLastResourceUsageForCard(ruleSide, command.Data.id))
                        {
                            AfterLocalResourceChanged(ruleSide);
                        }
                    }

                    FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: false);
                    yield break;
                }

                continue;
            }

            if (EffectRequiresManualUnitSelection(effect))
            {
                EndOnDestroyedLatencyHold();
                // 除外は成立済み。以降の対象選択へ渡す前に使用済みを確定
                MarkActionStepCardUsed(side, command);
                MarkOnActionOncePerTurnUsedIfNeeded(side, command);
                OpenOnActionFollowUpUnitTargetSelection(
                    side,
                    command,
                    effect,
                    onDone,
                    attackingUnitInAttackFlow,
                    commandQueueIndex,
                    commandQueueCount);
                yield break;
            }

            if (EffectRequiresManualHandSelection(effect))
            {
                Debug.LogWarning(
                    $"[OnAction] Exile prefix chain stopped at hand selection ({effect.type}) "
                    + $"cardId:{command.Data.id}");
                break;
            }

            ApplyEffect(command, side, effect);
        }

        EndOnDestroyedLatencyHold();
        yield return WaitUntilBlockingChoiceOrTrashUiCleared(8f);
        yield return FlushPendingExResourceRemovedAndApReducedWatchesCoroutine();
        // 除外〜後続が成立してから使用済み／ターン1回を消費
        MarkActionStepCardUsed(side, command);
        MarkOnActionOncePerTurnUsedIfNeeded(side, command);
        yield return CoFinalizeOnActionSourceCardAndWaitSpecialMoveWatch(command, side);
        FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: true);
    }

    private IEnumerator ExecuteOnActionDirectEffectAfterPreview(
        PlayerType side,
        CardController command,
        EffectData applied,
        IReadOnlyList<EffectData> allOnActionEffects,
        List<CardController> resolvedBeforeApply,
        CardController attackingUnitInAttackFlow,
        int commandQueueIndex,
        int commandQueueCount,
        System.Action onDone)
    {
        // 了承表示〜効果適用まで破壊時効果を保留し、OK 後の適用直後に Look／回収をフラッシュ
        BeginOnDestroyedLatencyHold();
        bool showAckPreview = attackingUnitInAttackFlow != null
            || (resolvedBeforeApply != null && resolvedBeforeApply.Count > 0);
        if (showAckPreview)
        {
            yield return ShowCommandUseAcknowledgementCoroutine(
                command,
                attackingUnitInAttackFlow,
                resolvedBeforeApply,
                GameLocale.T("コマンド発動", "Command activated"));
        }

        bool paymentOk = false;
        int exToUse = 0;
        int onActionCost = GetOnActionPlayCost(command, side);
        int onActionRequiredLevel = GetOnActionRequiredLevelForAfford(command, side);
        yield return WaitForResourcePaymentCoroutine(
            side,
            onActionCost,
            onActionRequiredLevel,
            (ok, chosenEx) =>
            {
                paymentOk = ok;
                exToUse = chosenEx;
            });
        if (!paymentOk || !TryConsumeResourceForCommandPlay(side, command, "OnAction", exToUse))
        {
            EndOnDestroyedLatencyHold();
            LogCommandUseResultWithBoard(
                "OnAction_Failed_InsufficientResource",
                side,
                command,
                attackingUnitInAttackFlow,
                commandQueueIndex,
                commandQueueCount,
                "phase:before_apply_direct cost not consumed");
            FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: false);
            yield break;
        }

        yield return WaitForOpponentCommandPlayRevealAcknowledgedCoroutine(
            command,
            "OnAction",
            null);

        bool actionChainResolved = false;
        if (command.Data.id == 1000659)
        {
            EffectData exileEffect = null;
            EffectData suppressEffect = null;
            for (int i = 0; i < allOnActionEffects.Count; i++)
            {
                EffectData candidate = allOnActionEffects[i];
                if (candidate?.type == EffectType.ExileFromTrash && exileEffect == null)
                {
                    exileEffect = candidate;
                }
                else if (candidate?.type == EffectType.Suppress && suppressEffect == null)
                {
                    suppressEffect = candidate;
                }
            }

            bool exileSelectionFinished = false;
            bool exileSucceeded = false;
            if (exileEffect != null && suppressEffect != null)
            {
                ApplyExileFromTrashEffect(
                    command,
                    side,
                    exileEffect,
                    onComplete: () =>
                    {
                        exileSucceeded = true;
                        exileSelectionFinished = true;
                    },
                    onSkipped: () => exileSelectionFinished = true);
                yield return new WaitUntil(() => exileSelectionFinished);
            }

            if (!exileSucceeded)
            {
                EndOnDestroyedLatencyHold();
                FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: false);
                yield break;
            }

            ApplyEffect(command, side, suppressEffect);
            actionChainResolved = true;
        }
        else if (command.Data.id == 1000668)
        {
            EffectData chooseEffect = null;
            for (int i = 0; i < allOnActionEffects.Count; i++)
            {
                if (allOnActionEffects[i]?.type == EffectType.ChooseOne)
                {
                    chooseEffect = allOnActionEffects[i];
                    break;
                }
            }

            if (chooseEffect != null)
            {
                bool choiceResolved = false;
                ApplyChooseOneEffect(
                    command,
                    side,
                    chooseEffect,
                    () => choiceResolved = true);
                yield return new WaitUntil(() => choiceResolved);
                actionChainResolved = true;
            }
        }

        // ST12-011: 適用成功後にだけターン1回／使用済みを消費（失敗で消費しない）
        if (!actionChainResolved && IsMilliardoPeacecraftCard(command))
        {
            List<UnitStatSnapForCommandLog> milliardoBeforeSnaps =
                SnapUnitStatsForOnActionCommandLog(resolvedBeforeApply);
            if (!TryApplyMilliardoPeacecraftOnActionDamage(command, side, applied))
            {
                EndOnDestroyedLatencyHold();
                FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: false);
                yield break;
            }

            MarkActionStepCardUsed(side, command);
            MarkOnActionOncePerTurnUsedIfNeeded(side, command);
            TryApplyOnActionRestSelfCostIfPresent(command, side);
            actionChainResolved = true;
            EndOnDestroyedLatencyHold();
            yield return WaitUntilBlockingChoiceOrTrashUiCleared(8f);
            yield return FlushPendingExResourceRemovedAndApReducedWatchesCoroutine();
            LogOnActionCommandAppliedToUnitsBattleOutcome(
                command,
                side,
                applied,
                "OnAction_AfterApplyDirectEffect",
                milliardoBeforeSnaps);
            yield return CoFinalizeOnActionSourceCardAndWaitSpecialMoveWatch(command, side);
            FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: true);
            yield break;
        }

        MarkActionStepCardUsed(side, command);
        MarkOnActionOncePerTurnUsedIfNeeded(side, command);
        string consumedSummary = $"{command.Data.cardName}(id:{command.Data.id})";
        string effectDetail =
            $"consumed:{consumedSummary}|firstEffect:{applied.type} target:{applied.target} value:{applied.value}";
        List<UnitStatSnapForCommandLog> beforeSnaps = SnapUnitStatsForOnActionCommandLog(resolvedBeforeApply);
        TryApplyOnActionRestSelfCostIfPresent(command, side);

        // Kindhearted 等：OnAction の全効果を順に適用（先頭だけだと Destroy 防止後のドローが落ちる）
        IReadOnlyList<EffectData> chain = allOnActionEffects != null && allOnActionEffects.Count > 0
            ? allOnActionEffects
            : new[] { applied };
        for (int ei = 0; !actionChainResolved && ei < chain.Count; ei++)
        {
            EffectData effect = chain[ei];
            if (effect == null || EffectRequiresManualHandSelection(effect))
            {
                continue;
            }

            // 手動選択が必要な効果はここではスキップ（別 UI 経路）
            if (EffectRequiresManualUnitSelection(effect))
            {
                continue;
            }

            // トラッシュ送付後に解決する
            if (effect.type == EffectType.MountSelfFromTrashAsPilot)
            {
                continue;
            }

            if (effect.type == EffectType.ReturnFromTrashToDeckAndShuffle
                || effect.type == EffectType.ExileFromTrash)
            {
                continue;
            }

            ApplyEffect(command, side, effect);
        }

        // OK 後: 保留していた破壊時 Look／手札回収を実行
        EndOnDestroyedLatencyHold();
        yield return WaitUntilBlockingChoiceOrTrashUiCleared(8f);
        // EX 支払い後のキャリバーン等は、コマンド効果解決後に出す
        yield return FlushPendingExResourceRemovedAndApReducedWatchesCoroutine();
        LogOnActionCommandAppliedToUnitsBattleOutcome(command, side, applied, "OnAction_AfterApplyDirectEffect", beforeSnaps);
        yield return CoFinalizeOnActionSourceCardAndWaitSpecialMoveWatch(command, side);
        List<CardController> unitTargetsForEvalLog = BuildOnActionUnitTargetListAfterApply(resolvedBeforeApply);
        LogCommandUseResultWithBoard(
            "OnAction_AfterApplyDirectEffect",
            side,
            null,
            attackingUnitInAttackFlow,
            commandQueueIndex,
            commandQueueCount,
            effectDetail,
            unitTargetsForEvalLog);
        FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: true);
    }

    private void OpenOnActionMultiUnitTargetSelection(
        PlayerType side,
        CardController command,
        EffectData effect,
        System.Action onDone,
        CardController attackingUnitInAttackFlow = null,
        int commandQueueIndex = -1,
        int commandQueueCount = -1)
    {
        List<CardController> candidates = ResolveSelectableEffectTargets(command, side, effect);
        int selectMin = effect != null ? effect.GetSelectMinCount() : 1;
        if (candidates.Count < selectMin)
        {
            Debug.Log($"OnAction: 選択可能な対象ユニットが足りません ({effect?.FormatEffectSelectionSummary()}).");
            LogCommandUseResultWithBoard(
                "OnAction_Skipped_NoUnitTargets",
                side,
                command,
                attackingUnitInAttackFlow,
                commandQueueIndex,
                commandQueueCount,
                "reason:ResolveSelectableEffectTargets empty (multi)");
            FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: false);
            return;
        }

        OpenManualMultiUnitTargetSelectionUI(
            command,
            side,
            effect,
            candidates,
            attackingUnitInAttackFlow,
            selected =>
            {
                if (selected == null || selected.Count < selectMin)
                {
                    FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: false);
                    return;
                }

                StartCoroutine(CoApplyOnActionUnitTargetsAfterAcknowledgement(
                    side,
                    command,
                    effect,
                    selected,
                    attackingUnitInAttackFlow,
                    commandQueueIndex,
                    commandQueueCount,
                    onDone));
            });
    }

    private void OpenOnActionUnitTargetSelection(
        PlayerType side,
        CardController command,
        EffectData effect,
        System.Action onDone,
        CardController attackingUnitInAttackFlow = null,
        int commandQueueIndex = -1,
        int commandQueueCount = -1)
    {
        List<CardController> candidates = IsMagicBulletOfDuskCard(command != null ? command.Data : null)
            ? CollectMagicBulletOfDuskTargets(side)
            : (IsOnActionAttackTargetRedirectEffect(effect)
                ? CollectRestedAllyUnitsForAttackRedirect(side, effect)
                : ResolveSelectableEffectTargets(command, side, effect));
        if (candidates.Count == 0)
        {
            Debug.Log($"OnAction: 選択可能な対象ユニットがいません ({effect?.FormatEffectSelectionSummary()}).");
            LogCommandUseResultWithBoard(
                "OnAction_Skipped_NoUnitTargets",
                side,
                command,
                attackingUnitInAttackFlow,
                commandQueueIndex,
                commandQueueCount,
                "reason:ResolveSelectableEffectTargets empty");
            FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: false);
            return;
        }

        if (command != null && command.Data != null && effect != null)
        {
            System.Text.StringBuilder openPatternTable = new System.Text.StringBuilder(320);
            openPatternTable.Append("[OnActionHypotheticalBoard] phase:EnumerateHypotheticalPicks candidates:").Append(candidates.Count)
                .Append(" cmdId:").Append(command.Data.id).Append(" effect:").Append(effect.type).Append(" target:").Append(effect.target)
                .Append(' ').Append(FormatBlockRedirectProbeInline(side)).AppendLine();
            for (int pi = 0; pi < candidates.Count; pi++)
            {
                CardController eu = candidates[pi];
                if (eu?.Data == null)
                {
                    continue;
                }

                int es = TryGetUnitBattleZoneSlotIndex(eu);
                openPatternTable.Append("  patternRow:").Append(FormatHypothesisPatternLetterLabel(pi)).Append(" → target:")
                    .Append(eu.Data.cardName).Append("(id:").Append(eu.Data.id).Append(") zoneSlotIndex:#").Append(es).AppendLine();
            }

            Debug.Log(openPatternTable.ToString());
            for (int hi = 0; hi < candidates.Count; hi++)
            {
                LogOnActionHypotheticalBoardForEnemyPick(
                    command,
                    side,
                    effect,
                    candidates[hi],
                    hi,
                    attackingUnitInAttackFlow,
                    commandQueueIndex,
                    commandQueueCount);
            }
        }

        bool isAttackContext = attackingUnitInAttackFlow != null && attackingUnitInAttackFlow.Data != null;
        string title = FormatManualUnitSelectionTitle(effect, attackingUnitInAttackFlow);
        string effectSummary = effect != null ? effect.FormatEffectSelectionSummary() : string.Empty;
        CardController blockRedirectUnit = isAttackContext
            && attackFlowBlockRedirectEngaged
            && IsCardControllerInstanceValid(attackFlowBlockRedirectUnit)
            ? attackFlowBlockRedirectUnit
            : null;

        OpenCommandWithTargetsSelectionUI(
            title,
            effectSummary,
            command,
            candidates,
            attackingUnitInAttackFlow,
            picked =>
            {
                if (picked == null)
                {
                    FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: false);
                    return;
                }

                StartCoroutine(CoApplyOnActionUnitTargetAfterAcknowledgement(
                    side,
                    command,
                    effect,
                    picked,
                    attackingUnitInAttackFlow,
                    commandQueueIndex,
                    commandQueueCount,
                    onDone));
            },
            () => FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: false),
            blockRedirectUnit);
    }

    /// <summary>
    /// 対象選択後: コマンド確認 OK → 効果適用 → 破壊時 Look／回収（レイテンシー解除）→ UI 完了待ち。
    /// </summary>
    private IEnumerator CoApplyOnActionUnitTargetAfterAcknowledgement(
        PlayerType side,
        CardController command,
        EffectData effect,
        CardController picked,
        CardController attackingUnitInAttackFlow,
        int commandQueueIndex,
        int commandQueueCount,
        System.Action onDone)
    {
        if (picked == null)
        {
            FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: false);
            yield break;
        }

        yield return CoApplyOnActionUnitTargetsAfterAcknowledgement(
            side,
            command,
            effect,
            new List<CardController> { picked },
            attackingUnitInAttackFlow,
            commandQueueIndex,
            commandQueueCount,
            onDone);
    }

    private IEnumerator CoApplyOnActionUnitTargetsAfterAcknowledgement(
        PlayerType side,
        CardController command,
        EffectData effect,
        List<CardController> pickedTargets,
        CardController attackingUnitInAttackFlow,
        int commandQueueIndex,
        int commandQueueCount,
        System.Action onDone)
    {
        if (pickedTargets == null || pickedTargets.Count == 0 || command == null || command.Data == null || effect == null)
        {
            FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: false);
            yield break;
        }

        CardController revealTarget = pickedTargets[0];
        if (IsGd06018QubeleyMkII(command)
            || command.Data.id == Gd06018QubeleyMkIICardId
            || (effect != null && effect.type == EffectType.RedirectIncomingBattleDamage))
        {
            ForceBindIncomingBattleDamageRedirect(command, revealTarget, side);
        }

        // 了承表示〜効果適用まで破壊時効果を保留し、OK 後の適用直後に Look／回収をフラッシュ
        BeginOnDestroyedLatencyHold();
        yield return ShowCommandUseAcknowledgementCoroutine(
            command,
            attackingUnitInAttackFlow,
            pickedTargets,
            GameLocale.T("コマンド発動", "Command activated"));

        bool paymentOk = false;
        int exToUse = 0;
        int onActionCost = GetOnActionPlayCost(command, side);
        int onActionRequiredLevel = GetOnActionRequiredLevelForAfford(command, side);
        yield return WaitForResourcePaymentCoroutine(
            side,
            onActionCost,
            onActionRequiredLevel,
            (ok, chosenEx) =>
            {
                paymentOk = ok;
                exToUse = chosenEx;
            });
        if (!paymentOk || !TryConsumeResourceForCommandPlay(side, command, "OnAction", exToUse))
        {
            EndOnDestroyedLatencyHold();
                    LogCommandUseResultWithBoard(
                        "OnAction_Failed_InsufficientResource",
                        side,
                        command,
                        attackingUnitInAttackFlow,
                        commandQueueIndex,
                        commandQueueCount,
                        "phase:unit_target_ui cost not consumed");
            FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: false);
            yield break;
        }

        yield return WaitForOpponentCommandPlayRevealAcknowledgedCoroutine(
            command,
            "OnAction",
            revealTarget);
        if (IsGd06018QubeleyMkII(command)
            || (effect != null && effect.type == EffectType.RedirectIncomingBattleDamage))
        {
            CardController bindHost = MatchIncomingRedirectHostInAttackFlow(command.Data.id) ?? command;
            SendOnlineIncomingBattleDamageRedirectBind(bindHost, revealTarget, side);
        }

        MarkActionStepCardUsed(side, command);
        MarkOnActionOncePerTurnUsedIfNeeded(side, command);
        string consumedSummary = $"{command.Data.cardName}(id:{command.Data.id})";
        string pickedSummary = FormatOnActionPickedTargetsSummary(pickedTargets);
                string detail =
            $"consumed:{consumedSummary}|effect:{effect.type} target:{effect.target} value:{effect.value}|picked:{pickedSummary}";
        List<UnitStatSnapForCommandLog> beforeSnapsPick = SnapUnitStatsForOnActionCommandLog(pickedTargets);

                if (IsCloseCombatCard(command) && attackFlowBlockRedirectFromShieldStrike)
                {
                    LogArgamaShieldBlockCloseCombatDebug(
                        "CloseCombatOnActionPick",
                        $"side:{side} {detail} redirectBlocker:{FormatUnitDebugSnap(attackFlowBlockRedirectUnit)} "
                + $"pickedContainsBlocker:{pickedTargets.Contains(attackFlowBlockRedirectUnit)}",
                        attackFlowAttackerUnit,
                        attackFlowBlockRedirectUnit,
                        command);
                }

        TryApplyOnActionRestSelfCostIfPresent(command, side);
        if (IsMagicBulletOfDuskCard(command.Data))
        {
            System.Action applyMagicBullet = () =>
            {
                GrantMagicBulletOfDuskFirstStrikeToTargets(pickedTargets);
                SetEffectChainLastPickedTargets(pickedTargets);
                BeginOnlineEffectSyncBatch(side);
                FlushOnlineEffectSyncBatch();
                SyncAllResourceViewsFromRule();
            };

            if (side == PlayerType.Player)
            {
                InvokePlayerManualUnitSelectionCallback(applyMagicBullet);
            }
            else
            {
                applyMagicBullet();
            }
        }
        else if (IsTheBlueGiantCard(command.Data))
        {
            System.Action applyBlueGiant = () =>
            {
                GrantTheBlueGiantImmunityToTargets(pickedTargets);
                SetEffectChainLastPickedTargets(pickedTargets);
                BeginOnlineEffectSyncBatch(side);
                FlushOnlineEffectSyncBatch();
                SyncAllResourceViewsFromRule();
            };

            if (side == PlayerType.Player)
            {
                InvokePlayerManualUnitSelectionCallback(applyBlueGiant);
            }
            else
            {
                applyBlueGiant();
            }
        }
        else if (effect.type == EffectType.BattleDamageImmunityFromLowApEnemy)
        {
            System.Action applyImmunity = () =>
            {
                BeginOnlineEffectSyncBatch(side);
                bool applied = TryApplyBattleDamageImmunityFromLowApEnemyMarker(effect, pickedTargets, side);
                if (!applied)
                {
                    int maxAp = ResolveBattleDamageImmunityEnemyApThreshold(effect, side);
                    bool untilBattle = effect.duration != EffectDuration.UntilEndOfTurn;
                    for (int pi = 0; pi < pickedTargets.Count; pi++)
                    {
                        CardController unit = pickedTargets[pi];
                        if (unit != null && unit.Data != null && unit.Data.IsPilot())
                        {
                            unit = ResolveEffectSourceBattleHost(unit) ?? unit;
                        }

                        if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || unit.CurrentHp <= 0)
                        {
                            continue;
                        }

                        unit.GrantBattleDamageImmunityFromEnemyAp(maxAp, untilBattle);
                        applied = true;
                    }
                }

                if (applied)
                {
                    SetEffectChainLastPickedTargets(pickedTargets);
                }

                FlushOnlineEffectSyncBatch();
                SyncAllResourceViewsFromRule();
                    Debug.Log(
                    $"[OnAction] BattleDamageImmunity applied:{applied} "
                    + $"picked:{FormatOnActionPickedTargetsSummary(pickedTargets)} "
                    + $"value:{effect.value} duration:{effect.duration}");
            };

            if (side == PlayerType.Player)
            {
                InvokePlayerManualUnitSelectionCallback(applyImmunity);
            }
            else
            {
                applyImmunity();
            }
        }
        else if (effect.type == EffectType.RedirectIncomingBattleDamage)
        {
            System.Action applyIncomingRedirect = () =>
            {
                BeginOnlineEffectSyncBatch(side);
                TryApplyIncomingBattleDamageRedirectMarker(effect, command, pickedTargets, side);
                SetEffectChainLastPickedTargets(pickedTargets);
                FlushOnlineEffectSyncBatch();
                SyncAllResourceViewsFromRule();
            };

            if (side == PlayerType.Player)
            {
                InvokePlayerManualUnitSelectionCallback(applyIncomingRedirect);
            }
            else
            {
                applyIncomingRedirect();
            }
        }
        else if (IsOnActionAttackTargetRedirectEffect(effect))
        {
            System.Action applyRedirect = () =>
            {
                bool applied = TryApplyOnActionAttackTargetRedirect(side, pickedTargets, effect);
                if (applied)
                {
                    SetEffectChainLastPickedTargets(pickedTargets);
                }

                BeginOnlineEffectSyncBatch(side);
                FlushOnlineEffectSyncBatch();
                SyncAllResourceViewsFromRule();
                Debug.Log(
                    $"[OnAction] AttackTargetRedirect applied:{applied} "
                    + $"picked:{FormatOnActionPickedTargetsSummary(pickedTargets)} "
                    + $"attacker:{attackFlowAttackerUnit?.Data?.cardName}");
            };

            if (side == PlayerType.Player)
            {
                InvokePlayerManualUnitSelectionCallback(applyRedirect);
            }
            else
            {
                applyRedirect();
            }
        }
        else if (effect.type == EffectType.ForceEnemyAttackTarget
            && effect.duration == EffectDuration.UntilEndOfTurn
            && (effect.chosenUnitBecomesForcedAttackTarget || command?.Data?.id == 1000489))
        {
            System.Action applyForceTarget = () =>
            {
                if (pickedTargets != null)
                {
                    for (int pi = 0; pi < pickedTargets.Count; pi++)
                    {
                        RegisterDestinedBattleForcedTarget(pickedTargets[pi], side);
                    }
                }

                SetEffectChainLastPickedTargets(pickedTargets);
                PlayerType attackerSide = side == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
                Debug.Log(
                    $"[ForceAttack] GD04-107 OnAction 登録 side:{side} "
                    + $"picked:{FormatOnActionPickedTargetsSummary(pickedTargets)} "
                    + $"相手のシールド攻撃を隠す:{HasLivingDestinedBattleTargetAgainst(attackerSide)}");
            };

            if (side == PlayerType.Player)
            {
                InvokePlayerManualUnitSelectionCallback(applyForceTarget);
            }
            else
            {
                applyForceTarget();
            }
        }
        else if (effect.type == EffectType.CannotBeChosenAsAttackTarget)
        {
            // 手動選択結果を直接付与（ApplyEffectToSpecificTargets のブロック経路を避ける）
            System.Action applyProtect = () =>
            {
                BeginOnlineEffectSyncBatch(side);
                bool applied = TryApplyCannotBeChosenAsAttackTargetMarker(effect, pickedTargets);
                if (!applied)
                {
                    // duration 不一致等でも、選んだ対象には必ず付与する
                    for (int pi = 0; pi < pickedTargets.Count; pi++)
                    {
                        GrantCannotBeChosenAsAttackUntilEndOfTurn(pickedTargets[pi]);
                    }

                    applied = pickedTargets.Count > 0;
                }

                if (applied)
                {
                    SetEffectChainLastPickedTargets(pickedTargets);
                }

                FlushOnlineEffectSyncBatch();
                SyncAllResourceViewsFromRule();
                Debug.Log(
                    $"[OnAction] CannotBeChosenAsAttackTarget applied:{applied} "
                    + $"picked:{FormatOnActionPickedTargetsSummary(pickedTargets)}");
            };

            if (side == PlayerType.Player)
            {
                InvokePlayerManualUnitSelectionCallback(applyProtect);
            }
            else
            {
                applyProtect();
            }
        }
        else if (side == PlayerType.Player && ShouldBlockPlayerManualEffectWithoutSelectionUi(effect))
        {
            InvokePlayerManualUnitSelectionCallback(() =>
                ApplyEffectToSpecificTargets(command, side, effect, pickedTargets));
        }
        else
        {
            ApplyEffectToSpecificTargets(command, side, effect, pickedTargets);
        }
        if (attackingUnitInAttackFlow != null && pickedTargets.Contains(attackingUnitInAttackFlow))
        {
            Debug.Log(
                $"[OnActionUnitTarget] effect applied to attacking unit — strikeAP after command:{GetUnitStrikeDamagePower(attackingUnitInAttackFlow)} "
                + $"(card:{attackingUnitInAttackFlow.Data.cardName})");
        }

        // 手動選択効果の後続（例: Rest 味方 → Damage 敵 / Bounce → Draw）を同じ OnAction チェーンで解決する
        if (TryContinueOnActionManualEffectsAfterApply(
                command,
                side,
                effect,
                onDone,
                attackingUnitInAttackFlow,
                commandQueueIndex,
                commandQueueCount,
                paymentAndOnceAlreadyConsumed: true))
        {
            // 次の手動選択 UI を開いたので、ここでは Finish しない
            yield break;
        }

        // OK 後: 保留していた破壊時 Look／手札回収を実行し、完了まで待機
        EndOnDestroyedLatencyHold();
        // Action ステップ完了を無限待ちで止めない（Look 等が残っても攻撃／Action 進行を優先）
        yield return WaitUntilBlockingChoiceOrTrashUiCleared(8f);
        yield return FlushPendingExResourceRemovedAndApReducedWatchesCoroutine();

                LogOnActionCommandAppliedToUnitsBattleOutcome(command, side, effect, "OnAction_AfterApplyUnitTarget", beforeSnapsPick);
        yield return CoFinalizeOnActionSourceCardAndWaitSpecialMoveWatch(command, side);
        List<CardController> pickedForEval = BuildOnActionUnitTargetListAfterApply(pickedTargets);
                LogCommandUseResultWithBoard(
                    "OnAction_AfterApplyUnitTarget",
                    side,
                    null,
                    attackingUnitInAttackFlow,
                    commandQueueIndex,
                    commandQueueCount,
                    detail,
                    pickedForEval);
        FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: true);
    }
    private void ApplyRemainingOnActionEffectsAfterManualTarget(
        CardController command,
        PlayerType side,
        EffectData appliedManualEffect)
    {
        TryContinueOnActionManualEffectsAfterApply(
            command,
            side,
            appliedManualEffect,
            onDone: null,
            attackingUnitInAttackFlow: null,
            commandQueueIndex: -1,
            commandQueueCount: -1,
            paymentAndOnceAlreadyConsumed: false);
    }

    /// <summary>
    /// 手動選択効果の後続を解決する。次が手動ユニット選択なら UI を開き true を返す（呼び出し側は Finish しない）。
    /// </summary>
    private bool TryContinueOnActionManualEffectsAfterApply(
        CardController command,
        PlayerType side,
        EffectData appliedManualEffect,
        System.Action onDone,
        CardController attackingUnitInAttackFlow,
        int commandQueueIndex,
        int commandQueueCount,
        bool paymentAndOnceAlreadyConsumed)
    {
        if (command?.Data == null || appliedManualEffect == null)
        {
            return false;
        }

        List<EffectData> onActionEffects = GetEffectsByTiming(command.Data, EffectTiming.OnAction);
        int startIndex = -1;
        for (int i = 0; i < onActionEffects.Count; i++)
        {
            if (onActionEffects[i] == appliedManualEffect)
            {
                startIndex = i + 1;
                break;
            }
        }

        if (startIndex < 0)
        {
            // 参照一致しない場合は「最初の手動選択効果」の次から
            for (int i = 0; i < onActionEffects.Count; i++)
            {
                EffectData e = onActionEffects[i];
                if (e != null && EffectRequiresManualUnitSelection(e))
                {
                    startIndex = i + 1;
                    break;
                }
            }
        }

        if (startIndex < 0)
        {
            return false;
        }

        // 「そうしたなら」：Bounce が1体も戻せていなければ後続（Draw 等）を打ち切る
        if (ShouldAbortRemainingChainAfterManualUnitEffect(appliedManualEffect))
        {
            return false;
        }

        for (int i = startIndex; i < onActionEffects.Count; i++)
        {
            EffectData next = onActionEffects[i];
            if (next == null)
            {
                continue;
            }

            if (next.type == EffectType.MountSelfFromTrashAsPilot)
            {
                continue;
            }

            if (next.selectionMode.IsUsePriorChainPickedTargetMode())
            {
                if (ShouldSkipOnActionPriorChainEffect(command, side, next))
                {
                    Debug.Log(
                        $"[OnAction] Remaining skip (prior chain) → {next.type} cardId:{command.Data.id}");
                    continue;
                }

                TryExecutePriorChainPickedTargetEffect(command, side, next, () => { });
                continue;
            }

            if (EffectRequiresManualHandSelection(next))
            {
                Debug.LogWarning(
                    $"[OnAction] Remaining chain stopped at further manual hand effect ({next.type}) "
                    + $"cardId:{command.Data.id}");
                return false;
            }

            if (ShouldSkipOnActionEffectByActivationConditions(command, side, next))
            {
                Debug.Log(
                    $"[OnAction] Remaining skip (activation) → {next.type} cardId:{command.Data.id}");
                continue;
            }

            if (EffectRequiresManualUnitSelection(next))
            {
                if (!paymentAndOnceAlreadyConsumed || onDone == null)
                {
                    Debug.LogWarning(
                        $"[OnAction] Remaining chain stopped at further manual effect ({next.type}) "
                        + $"cardId:{command.Data.id}");
                    return false;
                }

                Debug.Log(
                    $"[OnAction] Continuing manual chain → {next.type} target:{next.target} "
                    + $"cardId:{command.Data.id}");
                OpenOnActionFollowUpUnitTargetSelection(
                    side,
                    command,
                    next,
            onDone,
                    attackingUnitInAttackFlow,
                    commandQueueIndex,
                    commandQueueCount);
                return true;
            }

            ApplyEffect(command, side, next);
        }

        return false;
    }

    /// <summary>
    /// OnAction チェーン内の 2 回目以降のユニット選択（Rest コスト後の Damage 等）。
    /// リソース消費・ターン1回マークは初回で済んでいる前提。
    /// </summary>
    /// <summary>
    /// トラッシュ枚数など、候補ユニット個別ではなく発動元／盤面で見る条件。
    /// 候補フィルタに使うとコマンド未送付の「能力の覚醒」が落ちる。
    /// </summary>
    private static bool AreEffectActivationConditionsSourceBoardChecks(
        EffectActivationCondition[] conditions)
    {
        if (conditions == null || conditions.Length == 0)
        {
            return false;
        }

        for (int i = 0; i < conditions.Length; i++)
        {
            EffectActivationCondition c = conditions[i];
            if (c == null)
            {
                continue;
            }

            if (c.checkKind == EffectActivationCheckKind.TrashHasCardNameContains
                || c.checkKind == EffectActivationCheckKind.TrashHasCardType
                || c.checkKind == EffectActivationCheckKind.TrashHasCardId
                || c.checkKind == EffectActivationCheckKind.TrashLacksCardId
                || c.checkKind == EffectActivationCheckKind.TrashHasFeature
                || c.checkKind == EffectActivationCheckKind.TrashHasColor)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>OnAction 後続効果の effectActivationConditions（発動元コンテキスト）。</summary>
    private bool ShouldSkipOnActionEffectByActivationConditions(
        CardController source,
        PlayerType side,
        EffectData effect)
    {
        if (effect == null || !effect.HasEffectActivationConditions())
        {
            return false;
        }

        EffectActivationContext ctx = BuildOnActionActivationContext(side, source);
        return !EffectActivationEvaluator.AreAllConditionsMet(effect.effectActivationConditions, ctx);
    }

    /// <summary>
    /// 直前に選んだユニットを使う後続効果。リンクや特徴の条件は、その選択対象で判定する。
    /// </summary>
    private bool ShouldSkipOnActionPriorChainEffect(
        CardController source,
        PlayerType side,
        EffectData effect)
    {
        if (effect == null || !effect.HasEffectActivationConditions())
        {
            return false;
        }

        EffectActivationContext ctx = BuildOnActionActivationContext(side, source)
            .WithPriorChainPickedUnits(GetAliveEffectChainLastPickedTargets());
        return !EffectActivationEvaluator.AreAllConditionsMet(effect.effectActivationConditions, ctx);
    }

    private void OpenOnActionFollowUpUnitTargetSelection(
        PlayerType side,
        CardController command,
        EffectData effect,
        System.Action onDone,
        CardController attackingUnitInAttackFlow,
        int commandQueueIndex,
        int commandQueueCount)
    {
        List<CardController> preview = ResolveSelectableEffectTargets(command, side, effect);
        if (preview.Count == 0)
        {
            Debug.Log($"OnAction follow-up: 選択可能な対象ユニットがいません ({effect?.FormatEffectSelectionSummary()}).");
            EndOnDestroyedLatencyHold();
            FinalizeOnActionSourceCard(
                command,
                side,
                () => FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: true));
            return;
        }

        if (effect != null
            && effect.optionalPlayerConfirm
            && side == PlayerType.Player)
        {
            TryBeginOptionalConfirmedEffect(
                command,
                side,
                effect,
                onAccepted: () => OpenOnActionFollowUpUnitTargetSelectionAfterConfirm(
                    side,
                    command,
                    effect,
                    onDone,
                    attackingUnitInAttackFlow,
                    commandQueueIndex,
                    commandQueueCount),
                onDeclined: () =>
                {
                    EndOnDestroyedLatencyHold();
                    FinalizeOnActionSourceCard(
                        command,
                        side,
                        () => FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: true));
                });
            return;
        }

        OpenOnActionFollowUpUnitTargetSelectionAfterConfirm(
            side,
            command,
            effect,
            onDone,
            attackingUnitInAttackFlow,
            commandQueueIndex,
            commandQueueCount);
    }

    private void OpenOnActionFollowUpUnitTargetSelectionAfterConfirm(
        PlayerType side,
        CardController command,
        EffectData effect,
        System.Action onDone,
        CardController attackingUnitInAttackFlow,
        int commandQueueIndex,
        int commandQueueCount)
    {
        List<CardController> candidates = ResolveSelectableEffectTargets(command, side, effect);
        if (candidates.Count == 0)
        {
            Debug.Log($"OnAction follow-up: 選択可能な対象ユニットがいません ({effect?.FormatEffectSelectionSummary()}).");
            EndOnDestroyedLatencyHold();
            FinalizeOnActionSourceCard(
                command,
                side,
                () => FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: true));
            return;
        }

        bool isAttackContext = attackingUnitInAttackFlow != null && attackingUnitInAttackFlow.Data != null;
        string title = FormatManualUnitSelectionTitle(effect, attackingUnitInAttackFlow);
        string effectSummary = effect != null ? effect.FormatEffectSelectionSummary() : string.Empty;
        CardController blockRedirectUnit = isAttackContext
            && attackFlowBlockRedirectEngaged
            && IsCardControllerInstanceValid(attackFlowBlockRedirectUnit)
            ? attackFlowBlockRedirectUnit
            : null;

        OpenCommandWithTargetsSelectionUI(
            title,
            effectSummary,
            command,
            candidates,
            attackingUnitInAttackFlow,
            picked =>
            {
                if (picked == null)
                {
                    EndOnDestroyedLatencyHold();
                    FinalizeOnActionSourceCard(
                        command,
                        side,
                        () => FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: true));
                    return;
                }

                StartCoroutine(CoApplyOnActionFollowUpUnitTarget(
                    side,
                    command,
                    effect,
                    picked,
                    attackingUnitInAttackFlow,
                    commandQueueIndex,
                    commandQueueCount,
                    onDone));
            },
            () =>
            {
                EndOnDestroyedLatencyHold();
                FinalizeOnActionSourceCard(
                    command,
                    side,
                    () => FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: true));
            },
            blockRedirectUnit);
    }

    private IEnumerator CoApplyOnActionFollowUpUnitTarget(
        PlayerType side,
        CardController command,
        EffectData effect,
        CardController picked,
        CardController attackingUnitInAttackFlow,
        int commandQueueIndex,
        int commandQueueCount,
        System.Action onDone)
    {
        if (picked == null || command == null || effect == null)
        {
            EndOnDestroyedLatencyHold();
            yield return CoFinalizeOnActionSourceCardAndWaitSpecialMoveWatch(command, side);
            FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: true);
            yield break;
        }

        List<CardController> pickedTargets = new List<CardController> { picked };
        List<UnitStatSnapForCommandLog> beforeSnapsPick = SnapUnitStatsForOnActionCommandLog(pickedTargets);

        if (side == PlayerType.Player && ShouldBlockPlayerManualEffectWithoutSelectionUi(effect))
        {
            InvokePlayerManualUnitSelectionCallback(() =>
                ApplyEffectToSpecificTargets(command, side, effect, pickedTargets));
        }
        else
        {
            ApplyEffectToSpecificTargets(command, side, effect, pickedTargets);
        }

        if (TryContinueOnActionManualEffectsAfterApply(
                command,
                side,
                effect,
                onDone,
                attackingUnitInAttackFlow,
                commandQueueIndex,
                commandQueueCount,
                paymentAndOnceAlreadyConsumed: true))
        {
            yield break;
        }

        EndOnDestroyedLatencyHold();
        yield return WaitUntilBlockingChoiceOrTrashUiCleared(8f);
        yield return FlushPendingExResourceRemovedAndApReducedWatchesCoroutine();

        LogOnActionCommandAppliedToUnitsBattleOutcome(
            command, side, effect, "OnAction_AfterApplyFollowUpUnitTarget", beforeSnapsPick);
        yield return CoFinalizeOnActionSourceCardAndWaitSpecialMoveWatch(command, side);
        FinishOnActionCommandAttempt(side, onDone, resolvedSuccessfully: true);
    }

    private static string FormatOnActionPickedTargetsSummary(List<CardController> pickedTargets)
    {
        if (pickedTargets == null || pickedTargets.Count == 0)
        {
            return string.Empty;
        }

        System.Text.StringBuilder sb = new System.Text.StringBuilder(128);
        for (int i = 0; i < pickedTargets.Count; i++)
        {
            CardController picked = pickedTargets[i];
            if (picked?.Data == null)
            {
                continue;
            }

            if (sb.Length > 0)
            {
                sb.Append(';');
            }

            sb.Append(picked.Data.cardName).Append("(id:").Append(picked.Data.id).Append(')');
        }

        return sb.ToString();
    }

    private bool TryAddOnMainEffectApplyButton(
        GameObject filterPanel,
        CardController cardController,
        PlayerType ownerType,
        float anchoredY)
    {
        if (filterPanel == null || cardController == null || cardController.Data == null)
        {
            return false;
        }

        if (!CanExecuteOnMainCardNow(ownerType, cardController))
        {
            return false;
        }

        string mainLabel = FormatOnMainActivationButtonLabel(cardController, ownerType);
        Button mainBtn = filterPanel.CreateChildButton(mainLabel);
        RectTransform mainRt = mainBtn.GetComponent<RectTransform>();
        mainRt.sizeDelta = new Vector2(280f, 50f);
        mainRt.anchoredPosition = new Vector2(0f, anchoredY);
        LayoutElement mainLayout = mainBtn.gameObject.GetComponent<LayoutElement>();
        if (mainLayout == null)
        {
            mainLayout = mainBtn.gameObject.AddComponent<LayoutElement>();
        }

        mainLayout.preferredWidth = 280f;
        mainLayout.preferredHeight = 50f;
        mainLayout.minHeight = 50f;
        CardController source = cardController;
        mainBtn.onClick.AddListener(() =>
        {
            DestroyCardFilterOverlay(filterPanel);
            TryExecuteOnMainCard(ownerType, source, null);
        });
        return true;
    }

    private bool TryAddOnRestSelfActivateButton(
        GameObject filterPanel,
        CardController cardController,
        PlayerType ownerType,
        float anchoredY)
    {
        if (filterPanel == null || cardController == null || cardController.Data == null)
        {
            return false;
        }

        if (!CanActivateOnRestBySelf(ownerType, cardController))
        {
            return false;
        }

        Button restBtn = filterPanel.CreateChildButton(
            GameLocale.T("レストして効果発動", "Rest to activate effect"));
        RectTransform restRt = restBtn.GetComponent<RectTransform>();
        restRt.sizeDelta = new Vector2(320f, 50f);
        restRt.anchoredPosition = new Vector2(0f, anchoredY);
        CardController source = cardController;
        restBtn.onClick.AddListener(() =>
        {
            TryActivateOnRestBySelf(ownerType, source);
            DestroyCardFilterOverlay(filterPanel);
        });
        return true;
    }

    private void TryExecuteOnMainCard(PlayerType side, CardController source, System.Action onDone)
    {
        if (source == null || source.Data == null)
        {
            onDone?.Invoke();
            return;
        }

        if (!CanExecuteOnMainCardNow(side, source))
        {
            Debug.Log("OnMain: 現在は発動できません（ターン/フェイズ/リソース/条件/使用回数）。");
            onDone?.Invoke();
            return;
        }

        List<OnMainExecutableBlock> blocks = CollectExecutableOnMainBlocks(side, source);
        if (blocks.Count == 0)
        {
            onDone?.Invoke();
            return;
        }

        // オンライン：自分がコマンドを出したとき相手へ公開し、OK まで待ってから効果解決
        if (IsOnlineBattle()
            && !_applyingRemoteBattleAction
            && side == PlayerType.Player
            && source.Data.IsCommand())
        {
            StartCoroutine(ExecuteOnMainCardWithOpponentRevealCoroutine(side, source, blocks, onDone));
            return;
        }

        TryExecuteOnMainBlocks(side, source, blocks, 0, onDone);
    }

    private IEnumerator ExecuteOnMainCardWithOpponentRevealCoroutine(
        PlayerType side,
        CardController source,
        List<OnMainExecutableBlock> blocks,
        System.Action onDone)
    {
        yield return ShowCommandUseAcknowledgementCoroutine(
            source,
            null,
            null,
            GameLocale.T("コマンド発動", "Command activated"));

        yield return WaitForOpponentCommandPlayRevealAcknowledgedCoroutine(
            source,
            "OnMain",
            null);

        TryExecuteOnMainBlocks(side, source, blocks, 0, onDone);
    }

    private void TryExecuteOnMainBlocks(
        PlayerType side,
        CardController source,
        List<OnMainExecutableBlock> blocks,
        int blockIndex,
        System.Action onDone)
    {
        StartCoroutine(CoTryExecuteOnMainBlocks(side, source, blocks, blockIndex, onDone));
    }

    private IEnumerator CoTryExecuteOnMainBlocks(
        PlayerType side,
        CardController source,
        List<OnMainExecutableBlock> blocks,
        int blockIndex,
        System.Action onDone)
    {
        if (blocks == null || blockIndex >= blocks.Count)
        {
            onDone?.Invoke();
            yield break;
        }

        OnMainExecutableBlock entry = blocks[blockIndex];
        TimedEffectData timed = entry.Timed;
        bool deferPayment = NeedsDeferredOnMainPayment(timed, side, source);
        if (!deferPayment)
        {
            bool finalized = false;
            yield return CoTryFinalizeOnMainPaidActivationWithUi(
                new PaidActivationBlockContext(side, source, timed, entry.BlockIndex),
                ok => finalized = ok);
            if (!finalized)
            {
                TryExecuteOnMainBlocks(side, source, blocks, blockIndex + 1, onDone);
                yield break;
            }
        }
        else
        {
            BeginOnMainPaidBlock(side, source, timed, entry.BlockIndex);
        }

        bool trashHandCardAfter = IsOnMainActivatedFromHand(source, side);
        bool costWasPaid = !deferPayment;
        _chooseOneCancelled = false;
        BeginEffectChainObservationScope();
        EffectActivationContext chainActivationContext = BuildOnMainChainActivationContext(side, source);
        if (TryApplyOnMainRestSelfCostIfPresent(source, side, timed))
        {
            yield return CoNotifyUnitRestedByEffect(source, side);
        }
        IReadOnlyList<EffectData> resolvedMainEffects = timed.GetResolvedEffects();
        int mainEffectStartIndex = TimedStartsWithRestSelf(timed) ? 1 : 0;
        TryExecuteOnMainEffectChain(
            side,
            source,
            resolvedMainEffects,
            mainEffectStartIndex,
            !deferPayment,
            chainActivationContext,
            () =>
            {
                EndEffectChainObservationScope();
                bool cancelled = _chooseOneCancelled;
                _chooseOneCancelled = false;
                ClearOnMainPaidBlock();

                if (cancelled)
                {
                    ClearPendingExResourceRemovedForSide(side);
                    if (costWasPaid && source?.Data != null && gundamRule != null)
                    {
                        Gundam2024RuleScript.PlayerSide ruleSide = ToRuleSide(side);
                        if (gundamRule.TryRefundLastResourceUsageForCard(ruleSide, source.Data.id))
                        {
                            AfterLocalResourceChanged(ruleSide);
                        }
                    }

                    if (timed != null && timed.oncePerTurn)
                    {
                        ClearPaidActivationUseThisTurn(side, source, entry.BlockIndex);
                    }

                    Debug.Log($"[OnMain] ChooseOne cancelled — card kept in hand (cardId:{source?.Data?.id})");
                    onDone?.Invoke();
                    return;
                }

                StartCoroutine(CoFinishOnMainBlockAfterExRemovedWatch(
                    side,
                    source,
                    blocks,
                    blockIndex,
                    trashHandCardAfter,
                    timed,
                    onDone));
            });
    }

    private IEnumerator CoFinishOnMainBlockAfterExRemovedWatch(
        PlayerType side,
        CardController source,
        List<OnMainExecutableBlock> blocks,
        int blockIndex,
        bool trashHandCardAfter,
        TimedEffectData timed,
        System.Action onDone)
    {
        yield return FlushPendingExResourceRemovedAndApReducedWatchesCoroutine();

                if (trashHandCardAfter)
                {
            int sourceCardId = source != null && source.Data != null ? source.Data.id : 0;
            CardData sourceData = source != null ? source.Data : null;
            List<EffectData> deferredMountEffects = CollectMountSelfFromTrashAsPilotEffects(
                timed != null ? timed.GetResolvedEffects() : null);
            // 必殺技監視 UI と搭乗 UI が同時に開くと DestroyActiveOnActionPopupIfAny で潰れる。
            yield return CoFinalizeOnMainSourceCardAndWaitSpecialMoveWatch(source, side);
            if (deferredMountEffects.Count > 0 && sourceCardId > 0)
            {
                TryExecuteDeferredMountSelfFromTrashChain(
                    side,
                    sourceCardId,
                    sourceData,
                    deferredMountEffects,
                    0,
                    () => TryExecutePendingPaidCommandMounts(
                        side,
                        sourceCardId,
                        sourceData,
                        () => TryExecuteOnMainBlocks(side, source, blocks, blockIndex + 1, onDone)));
                yield break;
            }

            TryExecutePendingPaidCommandMounts(
                side,
                sourceCardId,
                sourceData,
                () => TryExecuteOnMainBlocks(side, source, blocks, blockIndex + 1, onDone));
            yield break;
                }

                int skippedCardId = source != null && source.Data != null ? source.Data.id : 0;
                DiscardPendingPaidCommandMounts(side, skippedCardId);
                TryExecuteOnMainBlocks(side, source, blocks, blockIndex + 1, onDone);
    }

    private EffectActivationContext BuildOnMainChainActivationContext(PlayerType side, CardController source)
    {
        EffectActivationContext context = BuildActivationContext(side, source);
        IReadOnlyList<CardController> ownerZone = side == PlayerType.Player
            ? context.PlayerBattleZone
            : context.EnemyBattleZone;
        int ownerAliveUnits = EffectActivationEvaluator.CountAliveUnitsInZone(ownerZone);
        return context.WithFrozenOwnerBattleAliveUnitCount(ownerAliveUnits);
    }

    private void TryExecuteOnMainEffectChain(
        PlayerType side,
        CardController source,
        IReadOnlyList<EffectData> effects,
        int index,
        bool activationCostAlreadyPaid,
        EffectActivationContext chainActivationContext,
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
            TryExecuteOnMainEffectChain(
                side, source, effects, index + 1, activationCostAlreadyPaid, chainActivationContext, onDone);
            return;
        }

        EffectActivationContext activationContext = chainActivationContext ?? BuildActivationContext(side, source);
        if (ShouldSkipChainedEffectOncePerTurn(side, source, effect, index))
        {
            TryExecuteOnMainEffectChain(
                side, source, effects, index + 1, activationCostAlreadyPaid, chainActivationContext, onDone);
            return;
        }

        if (!ShouldApplyChainedEffect(effect, activationContext, "OnMain"))
        {
            TryExecuteOnMainEffectChain(
                side, source, effects, index + 1, activationCostAlreadyPaid, chainActivationContext, onDone);
            return;
        }

        // 条件を満たして実行する oncePerTurn 効果は、ここで消費（スキップ時は消費しない）
        TryMarkChainedEffectOncePerTurn(side, source, effect, index);

        // トラッシュ送付後に解決（コマンド自身が搭乗元になるため）。
        if (effect.type == EffectType.MountSelfFromTrashAsPilot)
        {
            TryExecuteOnMainEffectChain(
                side, source, effects, index + 1, activationCostAlreadyPaid, chainActivationContext, onDone);
            return;
        }

        if (TryExecutePriorChainPickedTargetEffect(
            source,
            side,
            effect,
            () => TryExecuteOnMainEffectChain(
                side, source, effects, index + 1, activationCostAlreadyPaid, chainActivationContext, onDone)))
        {
            return;
        }

        if (effect.type == EffectType.DeployUnit && effect.RequiresDeployUnitZoneSelection())
        {
            ApplyDeployUnitEffect(
                source,
                side,
                effect,
                () => TryExecuteOnMainEffectChain(
                    side, source, effects, index + 1, activationCostAlreadyPaid, chainActivationContext, onDone));
            return;
        }

        if (effect.type == EffectType.AddFromTrashToHand)
        {
            if (CollectAddFromTrashToHandCandidates(side, effect).Count == 0)
            {
                Debug.Log(
                    $"[OnMain] AddFromTrashToHand 候補なし。効果をスキップ "
                    + $"(cardId:{source?.Data?.id})");
                onDone?.Invoke();
                return;
            }

            ApplyAddFromTrashToHandEffect(
                source,
                side,
                effect,
                onComplete: () => TryExecuteOnMainEffectChain(
                    side, source, effects, index + 1, activationCostAlreadyPaid, chainActivationContext, onDone),
                onSkipped: () =>
                {
                    if (effect.abortRemainingChainOnSkip)
                    {
                        onDone?.Invoke();
                        return;
                    }

                    TryExecuteOnMainEffectChain(
                        side, source, effects, index + 1, activationCostAlreadyPaid, chainActivationContext, onDone);
                });
            return;
        }

        if (effect.type == EffectType.ReturnFromTrashToDeckAndShuffle)
        {
            bool abortRemainingOnSkip = effect.abortRemainingChainOnSkip;
            ApplyReturnFromTrashToDeckAndShuffleEffect(
                source,
                side,
                effect,
                onComplete: () => TryExecuteOnMainEffectChain(
                    side, source, effects, index + 1, true, chainActivationContext, onDone),
                onSkipped: () =>
                {
                    if (abortRemainingOnSkip)
                    {
                        Debug.Log(
                            "[OnMain] ReturnFromTrash skipped — abort remaining chain "
                            + $"(cardId:{source?.Data?.id})");
                        _chooseOneCancelled = true;
                        onDone?.Invoke();
                        return;
                    }

                    TryExecuteOnMainEffectChain(
                        side,
                        source,
                        effects,
                        index + 1,
                        activationCostAlreadyPaid,
                        chainActivationContext,
                        onDone);
                });
            return;
        }

        // トラッシュ除外（ソロモン迎撃等）：「そうしたなら」は abortRemainingChainOnSkip で後続を打ち切る
        // 〔超大国群〕1枚と〔国連〕1枚のように、特徴の違う除外が続くときは両方選んでからまとめて除外する。
        if (effect.type == EffectType.ExileFromTrash
            && TryGetFollowingPairedFeatureExile(effects, index, out EffectData pairedFeatureExile))
        {
            ApplyPairedFeatureExileFromTrash(
                source,
                side,
                effect,
                pairedFeatureExile,
                onComplete: () => TryExecuteOnMainEffectChain(
                    side, source, effects, index + 2, true, chainActivationContext, onDone),
                onSkipped: () =>
                {
                    Debug.Log(
                        "[OnMain] Paired ExileFromTrash skipped — abort remaining chain "
                        + $"(cardId:{source?.Data?.id})");
                    _chooseOneCancelled = true;
                    onDone?.Invoke();
                });
            return;
        }

        if (effect.type == EffectType.ExileFromTrash)
        {
            bool abortRemainingOnSkip = effect.abortRemainingChainOnSkip;
            ApplyExileFromTrashEffect(
                source,
                side,
                effect,
                // 除外 UI 内で支払い済み。後続ダメージ選択で再課金しない
                onComplete: () => TryExecuteOnMainEffectChain(
                    side, source, effects, index + 1, true, chainActivationContext, onDone),
                onSkipped: () =>
                {
                    if (abortRemainingOnSkip)
                    {
                        Debug.Log(
                            "[OnMain] ExileFromTrash skipped — abort remaining chain "
                            + $"(cardId:{source?.Data?.id})");
                        // 除外未成立＋コスト未払いのままトラッシュしない（手札に残す）
                        _chooseOneCancelled = true;
                        onDone?.Invoke();
                    }
                    else
                    {
                        TryExecuteOnMainEffectChain(
                            side,
                            source,
                            effects,
                            index + 1,
                            activationCostAlreadyPaid,
                            chainActivationContext,
                            onDone);
                    }
                });
            return;
        }

        if (EffectRequiresManualHandSelection(effect))
        {
            List<CardController> handCandidates = CollectSelectableHandCards(
                ResolveHandDiscardOwner(side, effect),
                excludeSource: source);
            FilterHandCandidatesByEffect(handCandidates, effect);
            if (handCandidates.Count == 0)
            {
                Debug.Log("OnMain: 捨てる手札がありません (DiscardFromHand)。");
                // 「そうしたなら」：捨てられなかったら後続（ドロー等）は打ち切り
                if (effect.abortRemainingChainOnSkip)
                {
                    onDone?.Invoke();
                    return;
                }

                TryExecuteOnMainEffectChain(
                    side, source, effects, index + 1, activationCostAlreadyPaid, chainActivationContext, onDone);
                return;
            }

            TryExecuteManualHandSelectionEffect(
                source,
                side,
                effect,
                succeeded =>
                {
                    if (!succeeded && effect.abortRemainingChainOnSkip)
                    {
                        Debug.Log(
                            "OnMain: DiscardFromHand 未完了（Skip または枚数不足）。"
                            + " abortRemainingChainOnSkip のため後続効果を打ち切り。");
                        onDone?.Invoke();
                        return;
                    }

                    TryExecuteOnMainEffectChain(
                        side, source, effects, index + 1, activationCostAlreadyPaid, chainActivationContext, onDone);
                });
            return;
        }

        if (effect.type == EffectType.ActivateObservedSpecialMoveCommandOnMain)
        {
            ApplyActivateObservedSpecialMoveCommandOnMain(
                source,
                side,
                effect,
                () => TryExecuteOnMainEffectChain(
                    side, source, effects, index + 1, activationCostAlreadyPaid, chainActivationContext, onDone));
            return;
        }

        if (source?.Data?.id == 1000666 && effect.type == EffectType.EffectBattle)
        {
            if (!activationCostAlreadyPaid && !TryFinalizeOnMainPaidActivation(_activeOnMainPaidBlock))
            {
                onDone?.Invoke();
                return;
            }

            TryResolveFinalVictorEffectBattle(
                source,
                side,
                effect,
                () => TryExecuteOnMainEffectChain(
                    side,
                    source,
                    effects,
                    index + 1,
                    true,
                    chainActivationContext,
                    onDone));
            return;
        }

        if (source?.Data?.id == 1000670 && effect.type == EffectType.EffectBattle)
        {
            if (!activationCostAlreadyPaid && !TryFinalizeOnMainPaidActivation(_activeOnMainPaidBlock))
            {
                onDone?.Invoke();
                return;
            }

            TryResolveQubeleyTokenEffectBattle(
                source,
                side,
                effect,
                () => TryExecuteOnMainEffectChain(
                    side,
                    source,
                    effects,
                    index + 1,
                    true,
                    chainActivationContext,
                    onDone));
            return;
        }

        // 置いた〔ミネルバ隊〕が0枚ならダメージ0。対象選択は出さない。
        if (effect.type == EffectType.Damage
            && effect.valueMode == EffectValueMode.MultiplyByBoardCount
            && ResolveEffectMagnitude(effect, side, source) == 0)
        {
            TryExecuteOnMainEffectChain(
                side, source, effects, index + 1, activationCostAlreadyPaid, chainActivationContext, onDone);
            return;
        }

        if (EffectRequiresManualUnitSelection(effect))
        {
            List<CardController> candidates = IsMagicBulletOfDuskCard(source != null ? source.Data : null)
                ? CollectMagicBulletOfDuskTargets(side)
                : ResolveSelectableEffectTargets(source, side, effect);
            int selectMin = effect.GetSelectMinCount();
            int selectMaxForGate = ResolveManualSelectMaxCount(source, side, effect, candidates.Count);
            if (candidates.Count < selectMin || selectMaxForGate <= 0)
            {
                Debug.Log(
                    $"OnMain: 選択可能な対象が足りません (target:{effect.target} need:{selectMin} have:{candidates.Count})。");
                // 「そうしたなら」：対象が無ければ後続（ドロー等）を打ち切る
                if (effect.abortRemainingChainOnSkip)
                {
                    onDone?.Invoke();
                    return;
                }

                // 「選んでもよい」は候補0でも後続へ進む（シャイニングフィンガーの先制付与等）
                if (effect.optionalPlayerConfirm)
                {
                    TryExecuteOnMainEffectChain(
                        side, source, effects, index + 1, activationCostAlreadyPaid, chainActivationContext, onDone);
                    return;
                }

                if (!activationCostAlreadyPaid)
                {
                    // 「選んで REST／破壊する」が発動条件。対象が無ければ以降は解決しない。
                    onDone?.Invoke();
                    return;
                }

                TryExecuteOnMainEffectChain(
                    side, source, effects, index + 1, activationCostAlreadyPaid, chainActivationContext, onDone);
                return;
            }

            if (effect.type == EffectType.MovePairedPilotToUnit)
            {
                BeginMovePairedPilotOnMain(
                    source,
                    side,
                    effect,
                    candidates,
                    () => TryExecuteOnMainEffectChain(
                        side,
                        source,
                        effects,
                        index + 1,
                        true,
                        chainActivationContext,
                        onDone),
                    () =>
                    {
                        _chooseOneCancelled = true;
                        onDone?.Invoke();
                    });
                return;
            }

            if (effect.opponentChoosesTarget)
            {
                System.Action continueChain = () => TryExecuteOnMainEffectChain(
                    side, source, effects, index + 1, true, chainActivationContext, onDone);
                if (TryResolveOpponentChoosesUnitSelection(
                        source,
                        side,
                        effect,
                        candidates,
                        onApplied: continueChain,
                        onSkipped: onDone))
                {
                    return;
                }
            }

            if (side == PlayerType.Enemy)
            {
                EnemyAiEffectPickContext pickCtx = BuildEnemyAiEffectPickContext(side, source, null, null);
                if (effect.selectionMode.IsMultipleUnitPickMode())
                {
                    List<CardController> aiPicks = PickEnemyAiEffectTargets(effect, pickCtx, candidates);
                    if (aiPicks != null && aiPicks.Count >= selectMin)
                    {
                        if (!activationCostAlreadyPaid && !TryFinalizeOnMainPaidActivation(_activeOnMainPaidBlock))
                        {
                            onDone?.Invoke();
                            return;
                        }

                        ApplyEffectToSpecificTargets(source, side, effect, aiPicks);
                        if (ShouldAbortRemainingChainAfterManualUnitEffect(effect))
                        {
                            onDone?.Invoke();
                            return;
                        }

                        TryExecuteOnMainEffectChain(
                            side, source, effects, index + 1, true, chainActivationContext, onDone);
                        return;
                    }

                    if (!activationCostAlreadyPaid)
                    {
                        onDone?.Invoke();
                        return;
                    }

                    TryExecuteOnMainEffectChain(
                        side, source, effects, index + 1, true, chainActivationContext, onDone);
                    return;
                }

                CardController picked = PickEnemyAiEffectTarget(effect, pickCtx, candidates);
                if (picked != null)
                {
                    if (!activationCostAlreadyPaid && !TryFinalizeOnMainPaidActivation(_activeOnMainPaidBlock))
                    {
                        onDone?.Invoke();
                        return;
                    }

                    ApplyEffectToSpecificTargets(source, side, effect, new List<CardController> { picked });
                    if (ShouldAbortRemainingChainAfterManualUnitEffect(effect))
                    {
                        onDone?.Invoke();
                        return;
                    }
                }
                else if (!activationCostAlreadyPaid)
                {
                    onDone?.Invoke();
                    return;
                }

                TryExecuteOnMainEffectChain(
                    side, source, effects, index + 1, true, chainActivationContext, onDone);
                return;
            }

            if (effect.selectionMode.IsMultipleUnitPickMode())
            {
                OpenManualMultiUnitTargetSelectionUI(
                    source,
                    side,
                    effect,
                    candidates,
                    null,
                    selected =>
                    {
                        if (selected == null || selected.Count < selectMin)
                        {
                            onDone?.Invoke();
                            return;
                        }

                        if (!activationCostAlreadyPaid)
                        {
                            StartCoroutine(CoDeferredOnMainPayThenApplyTargets(
                                source,
                                side,
                                effect,
                                selected,
                                effects,
                                index,
                                chainActivationContext,
                                onDone));
                            return;
                        }

                        ApplyEffectToSpecificTargets(source, side, effect, selected);
                        TryExecuteOnMainEffectChain(
                            side,
                            source,
                            effects,
                            index + 1,
                            true,
                            chainActivationContext,
                            onDone);
                    });
                return;
            }

            OpenOnMainTargetSelectionUI(
                side,
                source,
                effect,
                candidates,
                effects,
                index,
                activationCostAlreadyPaid,
                chainActivationContext,
                onDone);
            return;
        }

        ApplyEffectRespectingLookAsync(
            source,
            side,
            effect,
            () => TryExecuteOnMainEffectChain(
                side, source, effects, index + 1, activationCostAlreadyPaid, chainActivationContext, onDone));
    }

    private static bool IsEffectTargetRequiringUnitSelection(TargetType targetType)
    {
        return targetType == TargetType.EnemyUnit
            || targetType == TargetType.RestEnemyUnit
            || targetType == TargetType.AllyUnit
            || targetType == TargetType.AllyOtherUnit
            || targetType == TargetType.TokenUnit
            || targetType == TargetType.EnemyTokenUnit
            || targetType == TargetType.AnyUnit;
    }

    private List<CardController> ResolveSelectableEffectTargets(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect,
        CardController statCompareReference = null)
    {
        if (effect == null)
        {
            return new List<CardController>();
        }

        AbsorbDeployedFieldUnitsIntoBattleZoneLists();

        IReadOnlyList<CardFeatureData> requiredFeatures = effect.requireTargetBattlingFriendlyFeature
            || effect.requireTargetMountedPilotHasTargetFeature
            ? System.Array.Empty<CardFeatureData>()
            : effect.GetTargetFeatures();
        List<CardController> allies = ownerType == PlayerType.Player ? playerBattleZoneCards : enemyBattleZoneCards;
        List<CardController> result = new List<CardController>();

        // ST12-011 専用（他カードの selectionMode には一切干渉しない）
        if (IsMilliardoPeacecraftCard(sourceCard) && effect.type == EffectType.Damage)
        {
            CardController milliardoTarget = ResolveMilliardoForcedDamageTarget(sourceCard);
            if (milliardoTarget != null && milliardoTarget.CurrentHp > 0)
            {
                result.Add(milliardoTarget);
            }

            return result;
        }

        if (IsOnActionAttackTargetRedirectEffect(effect))
        {
            return CollectRestedAllyUnitsForAttackRedirect(ownerType, effect);
        }

        if (effect.type == EffectType.RedirectIncomingBattleDamage)
        {
            return CollectIncomingBattleDamageRedirectCandidates(sourceCard, ownerType, effect);
        }

        switch (effect.target)
        {
            case TargetType.Self:
                {
                    CardController selfUnit = ResolveEffectSourceBattleHost(sourceCard) ?? sourceCard;
                    if (selfUnit != null
                        && selfUnit.Data != null
                        && selfUnit.Data.IsUnitLike()
                        && selfUnit.CurrentHp > 0
                        && (IsCardOnBattleZone(selfUnit)
                            || ReferenceEquals(selfUnit, _pilotMountEffectHostUnit))
                        && MatchesRequiredFeatures(selfUnit.Data, requiredFeatures))
                    {
                        result.Add(selfUnit);
                    }
                }
                break;
            case TargetType.AllyUnit:
                AddAllAliveUnits(allies, result, null, requiredFeatures);
                EnsureAllyUnitSelfInCandidateList(sourceCard, result, requiredFeatures);
                EnsurePilotMountHostInAllyCandidateList(result, requiredFeatures);
                break;
            case TargetType.AllyOtherUnit:
                {
                    CardController excludeSelf = ResolveEffectSourceBattleHost(sourceCard) ?? sourceCard;
                    AddAllAliveUnits(allies, result, excludeSelf, requiredFeatures);
                }
                break;
            case TargetType.TokenUnit:
                AddAllAliveTokenUnits(allies, result, null, requiredFeatures);
                break;
            case TargetType.EnemyTokenUnit:
                AddAllAliveTokenUnits(GetAliveEnemyUnits(ownerType), result, null, requiredFeatures);
                break;
            case TargetType.EnemyUnit:
                AddAllAliveUnits(GetAliveEnemyUnits(ownerType), result, null, requiredFeatures);
                break;
            case TargetType.RestEnemyUnit:
                AddAllAliveUnits(GetAliveRestEnemyUnitsForOwner(ownerType), result, null, requiredFeatures);
                break;
            case TargetType.AnyUnit:
                AddAllAliveUnits(allies, result, null, requiredFeatures);
                AddAllAliveUnits(GetAliveEnemyUnits(ownerType), result, null, requiredFeatures);
                EnsureAllyUnitSelfInCandidateList(sourceCard, result, requiredFeatures);
                EnsurePilotMountHostInAllyCandidateList(result, requiredFeatures);
                break;
        }

        TryAddOwnerDeployedBaseForFriendlyRestOrHeal(ownerType, effect, result);
        TryAddEnemyDeployedBaseForUnitOrBaseDestroy(ownerType, effect, result);

        FilterSelectableEffectTargets(result, effect);
        if (effect.type == EffectType.MovePairedPilotToUnit)
        {
            for (int i = result.Count - 1; i >= 0; i--)
            {
                CardController unit = result[i];
                if (unit == null || !unit.CanMountPilot())
                {
                    result.RemoveAt(i);
                }
            }
        }

        // AttackActiveEnemyUnit のステータス条件は「攻撃できる敵」用。
        // 付与候補は Feature に加え、valueCountMinUnitLevel>0 なら Lv 下限で絞る。
        if (effect.type != EffectType.AttackActiveEnemyUnit)
        {
            FilterTargetsByUnitCondition(result, effect, sourceCard, ownerType, statCompareReference);
        }
        else if (effect.IsAttackActiveEnemyAllyGrant() && effect.valueCountMinUnitLevel > 0)
        {
            FilterAttackActiveEnemyGrantTargetsByMinLevel(result, effect.valueCountMinUnitLevel);
        }

        if (effect.type == EffectType.Rest && !effect.allowAlreadyRestedTargets)
        {
            FilterOutAlreadyRestedUnits(result);
        }

        // Self の ACTIVE 化は既に ACTIVE でも後続効果を解決するため、REST 絞り込みしない。
        // denyAttackThisTurn は既に ACTIVE の対象にも AttackFlg False を付けるため REST 限定しない。
        if (effect.type == EffectType.Activate
            && effect.target != TargetType.Self
            && !effect.denyAttackThisTurn)
        {
            FilterOutNonRestedUnits(result);
        }

        if (effect.type == EffectType.Activate)
        {
            FilterOutActivateBlockedByDuringPair(result, ownerType);
            FilterOutCannotBecomeActiveUnits(result);
        }

        if (effect.requireTargetIsRest)
        {
            FilterOutNonRestedUnits(result);
        }

        if (effect.requireTargetIsNotRest)
        {
            FilterOutRestedUnits(result);
        }

        if (effect.HasEffectActivationConditions()
            && !AreEffectActivationConditionsSourceBoardChecks(effect.effectActivationConditions))
        {
            for (int i = result.Count - 1; i >= 0; i--)
            {
                CardController candidate = result[i];
                if (candidate == null)
                {
                    result.RemoveAt(i);
                    continue;
                }

                EffectActivationContext candidateContext = BuildActivationContext(ownerType, candidate);
                if (!EffectActivationEvaluator.AreAllConditionsMet(
                        effect.effectActivationConditions,
                        candidateContext))
                {
                    result.RemoveAt(i);
                }
            }
        }

        if (sourceCard?.Data?.id == PoorlyPlannedOffensiveCardId
            && effect.type == EffectType.Bounce)
        {
            for (int i = result.Count - 1; i >= 0; i--)
            {
                if (!IsPoorlyPlannedOffensiveTarget(result[i], ownerType))
                {
                    result.RemoveAt(i);
                }
            }
        }

        FilterToLowestStatTiedUnitsIfNeeded(result, effect);
        FilterToHighestStatTiedUnitsIfNeeded(result, effect);

        return result;
    }

    /// <summary>
    /// GD02-075 / GD02-069 等：味方ユニット選択でも、配備ベース REST／回復の候補にベースを含める。
    /// </summary>
    private void TryAddOwnerDeployedBaseForFriendlyRestOrHeal(
        PlayerType ownerType,
        EffectData effect,
        List<CardController> result)
    {
        if (result == null
            || effect == null
            || (!effect.IsRestFriendlyDeployedBaseTarget()
                && !effect.IsActivateFriendlyDeployedBaseTarget()
                && !effect.AllowsFriendlyDeployedBaseAsBattleTarget()))
        {
            return;
        }

        TryAddOwnerBaseAsFriendlyRestOrHealTarget(
            result,
            GetDeployedBaseForRuleSide(ToRuleSide(ownerType)));

        CardGameRule rule = GetCardRuleForRuleSide(ToRuleSide(ownerType));
        if (rule?.BaseSlotContent == null)
        {
            return;
        }

        for (int i = 0; i < rule.BaseSlotContent.childCount; i++)
        {
            CardController occupant = rule.BaseSlotContent.GetChild(i).GetComponent<CardController>();
            TryAddOwnerBaseAsFriendlyRestOrHealTarget(result, occupant);
        }
    }

    /// <summary>GD04-049 等：相手ユニット／ベース破壊の候補に配備ベースを含める。</summary>
    private void TryAddEnemyDeployedBaseForUnitOrBaseDestroy(
        PlayerType ownerType,
        EffectData effect,
        List<CardController> result)
    {
        if (result == null
            || effect == null
            || !effect.AllowsEnemyUnitOrBaseAsBattleTarget())
        {
            return;
        }

        PlayerType enemy = ownerType == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
        TryAddOwnerBaseAsFriendlyRestOrHealTarget(
            result,
            GetDeployedBaseForRuleSide(ToRuleSide(enemy)));

        CardGameRule enemyRule = GetCardRuleForRuleSide(ToRuleSide(enemy));
        if (enemyRule?.BaseSlotContent == null)
        {
            return;
        }

        for (int i = 0; i < enemyRule.BaseSlotContent.childCount; i++)
        {
            CardController occupant = enemyRule.BaseSlotContent.GetChild(i).GetComponent<CardController>();
            TryAddOwnerBaseAsFriendlyRestOrHealTarget(result, occupant);
        }
    }

    private static void TryAddOwnerBaseAsFriendlyRestOrHealTarget(
        List<CardController> result,
        CardController baseCard)
    {
        if (result == null
            || baseCard == null
            || baseCard.Data == null
            || baseCard.Data.type != Type.Base
            || baseCard.CurrentHp <= 0)
        {
            return;
        }

        if (!result.Contains(baseCard))
        {
            result.Add(baseCard);
        }
    }

    private bool IsPoorlyPlannedOffensiveTarget(CardController target, PlayerType effectOwner)
    {
        return target != null
            && target.Data != null
            && target.Data.IsUnitLike()
            && target.CurrentHp > 0
            && target.CurrentHp <= 3
            && target.IsRestState
            && IsCardOnBattleZone(target)
            && ResolveCardOwner(target.transform) != effectOwner;
    }

    /// <summary>パイロット破壊など、セット中パイロットをユニット右下サムネで見せる。</summary>
    private static void TryAttachPairedPilotPickThumbnail(
        GameObject pickCard,
        CardController sourceUnit,
        EffectData effect)
    {
        if (pickCard == null
            || effect == null
            || !effect.requireTargetHasPilot
            || sourceUnit == null
            || sourceUnit.MountedPilot == null)
        {
            return;
        }

        Image sourceImg = sourceUnit.MountedPilot.GetComponent<Image>();
        Sprite sprite = sourceImg != null ? sourceImg.sprite : null;
        if (sprite == null)
        {
            return;
        }

        GameObject thumb = new GameObject(
            "PairedPilotThumb",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        RectTransform rt = thumb.GetComponent<RectTransform>();
        rt.SetParent(pickCard.transform, false);
        rt.anchorMin = new Vector2(0.58f, 0f);
        rt.anchorMax = new Vector2(1f, 0.42f);
        rt.pivot = new Vector2(1f, 0f);
        rt.offsetMin = new Vector2(2f, 2f);
        rt.offsetMax = new Vector2(-2f, -2f);
        rt.anchoredPosition = Vector2.zero;
        rt.localScale = Vector3.one;
        Image img = thumb.GetComponent<Image>();
        img.sprite = sprite;
        img.preserveAspect = true;
        img.raycastTarget = false;
        rt.SetAsLastSibling();
    }

    private static string FormatManualUnitSelectionTitle(EffectData effect, CardController attackingUnitInAttackFlow)
    {
        if (effect == null)
        {
            return GameLocale.T("対象を選択", "Select a target");
        }

        if (effect.type == EffectType.MovePairedPilotToUnit)
        {
            return GameLocale.T(
                "セット中のパイロットを付け替える〔AGEシステム〕ユニットを選ぶ",
                "Choose an (AGE System) Unit to pair this Pilot with");
        }

        if (effect.type == EffectType.RedirectIncomingBattleDamage)
        {
            string featureLabel = effect.FormatTargetFeaturesLabel("・");
            if (effect.redirectBattleDamageToSourceHost)
            {
                return string.IsNullOrEmpty(featureLabel)
                    ? GameLocale.T(
                        "このターン中、受けるバトルダメージをこのユニットが代わりに受けるユニットを選ぶ",
                        "Choose a Unit. This Unit takes its battle damage this turn")
                    : GameLocale.T(
                        $"このターン中、受けるバトルダメージをこのユニットが代わりに受ける〔{featureLabel}〕のユニットを選ぶ",
                        $"Choose a ({featureLabel}) Unit. This Unit takes its battle damage this turn");
            }

            if (string.IsNullOrEmpty(featureLabel))
            {
                return GameLocale.T(
                    "このバトル中、バトルダメージを代わりに受けるユニットを選ぶ",
                    "Choose a Unit to take this Unit's battle damage this battle");
            }

            return GameLocale.T(
                $"このバトル中、バトルダメージを代わりに受ける〔{featureLabel}〕のユニットを選ぶ",
                $"Choose a ({featureLabel}) Unit to take this Unit's battle damage this battle");
        }

        if (effect.requireTargetHasPilot && effect.type == EffectType.Destroy)
        {
            return GameLocale.T(
                "破壊する相手のパイロットを選択",
                "Choose an enemy Pilot to destroy");
        }

        if (effect.AllowsEnemyUnitOrBaseAsBattleTarget() && effect.type == EffectType.Destroy)
        {
            return GameLocale.T(
                "破壊する相手のユニット1つ／ベース1つを選ぶ",
                "Choose 1 enemy Unit or Base to destroy");
        }

        if (effect.type == EffectType.Destroy
            && effect.autoSelectLowestUnitStat
            && effect.GetTargetUnitFilterStat() == EffectTargetUnitFilterStat.HP)
        {
            return GameLocale.T(
                "最もHPが低い相手ユニットを破壊（同HPなら選択）",
                "Destroy an enemy Unit with the lowest HP (choose if tied)");
        }

        bool isAttackContext = attackingUnitInAttackFlow != null && attackingUnitInAttackFlow.Data != null;
        string attackName = isAttackContext ? attackingUnitInAttackFlow.Data.cardName : string.Empty;
        if (effect.type == EffectType.RecoverHp)
        {
            int recoverAmount = effect.value > 0 ? effect.value : 1;
            return isAttackContext
                ? GameLocale.T(
                    $"HPを{recoverAmount}回復する味方ユニットを選択（{attackName} 攻撃中）",
                    $"Choose an ally Unit to recover {recoverAmount} HP ({attackName} attacking)")
                : GameLocale.T(
                    $"HPを{recoverAmount}回復する味方ユニットを選択",
                    $"Choose an ally Unit to recover {recoverAmount} HP");
        }

        if (effect.type == EffectType.Bounce)
        {
            return isAttackContext
                ? GameLocale.T(
                    $"バウンス — 手札に戻すユニットを選択（{attackName} 攻撃中）",
                    $"Bounce — Choose a Unit to return to hand ({attackName} attacking)")
                : GameLocale.T(
                    "バウンス — 手札に戻すユニットを選択",
                    "Bounce — Choose a Unit to return to hand");
        }

        if (effect.type == EffectType.Rest)
        {
            if (effect.IsRestFriendlyDeployedBaseTarget())
            {
                return GameLocale.T(
                    "REST — 味方ベースを選択",
                    "REST — Choose an allied Base");
            }

            string statRaw = effect.HasTargetUnitStatFilter()
                ? effect.FormatTargetUnitFilterDescription()
                : string.Empty;
            string statHint = string.IsNullOrEmpty(statRaw) ? string.Empty : $"（{statRaw}）";
            return isAttackContext
                ? GameLocale.T(
                    $"REST — 対象ユニットを選択{statHint}（{attackName} 攻撃中）",
                    $"REST — Choose a Unit{statHint} ({attackName} attacking)")
                : GameLocale.T(
                    $"REST — 対象ユニットを選択{statHint}",
                    $"REST — Choose a Unit{statHint}");
        }

        if (effect.type == EffectType.PreventNextStartPhaseActive)
        {
            string lvHintJa = effect.HasTargetUnitStatFilter()
                ? effect.FormatTargetUnitFilterDescription()
                : string.Empty;
            string lvHintEn = effect.HasTargetUnitStatFilter()
                ? effect.FormatTargetUnitFilterDescription()
                : string.Empty;
            return GameLocale.T(
                $"次のスタートフェイズでアクティブにしない — レストの相手ユニットを選択{lvHintJa}",
                $"Does not become Active next Start Phase — Choose a rested enemy Unit{lvHintEn}");
        }

        if (effect.type == EffectType.Activate)
        {
            if (effect.IsActivateFriendlyDeployedBaseTarget())
            {
                return GameLocale.T(
                    "ACTIVE化 — レストの味方ベースを選択",
                    "Activate — Choose a rested allied Base");
            }

            string featureLabel = effect.FormatTargetFeaturesLabel("/");
            string featureHintJa = string.IsNullOrEmpty(featureLabel)
                ? string.Empty
                : $"〔{featureLabel}〕";
            string featureHintEn = string.IsNullOrEmpty(featureLabel)
                ? string.Empty
                : $" [{featureLabel}]";
            string blockerHintJa = effect.filterTargetIsBlocker
                ? "（ブロッカー・RESTのみ）"
                : "（RESTのみ）";
            string blockerHintEn = effect.filterTargetIsBlocker
                ? " (Blocker, REST only)"
                : " (REST only)";
            return isAttackContext
                ? GameLocale.T(
                    $"ACTIVE化 — 対象ユニットを選択{featureHintJa}{blockerHintJa}（{attackName} 攻撃中）",
                    $"Activate — Choose a Unit{featureHintEn}{blockerHintEn} ({attackName} attacking)")
                : GameLocale.T(
                    $"ACTIVE化 — 対象ユニットを選択{featureHintJa}{blockerHintJa}",
                    $"Activate — Choose a Unit{featureHintEn}{blockerHintEn}");
        }

        if (effect.type == EffectType.MarkObservedUnit)
        {
            return GameLocale.T(
                $"監視対象ユニットを選択{effect.FormatSelectCountRangeLabel()}",
                $"Choose unit(s) to observe{effect.FormatSelectCountRangeLabel()}");
        }

        if (effect.type == EffectType.EffectBattle)
        {
            if (effect.target == TargetType.TokenUnit)
            {
                return GameLocale.T(
                    "キュベレイ — バトルを行う味方ユニットトークンを選択",
                    "Qubeley — Choose an allied Unit Token for battle");
            }

            if (effect.target == TargetType.AllyUnit)
            {
                return GameLocale.T(
                    "最後の勝利者 — バトルを行う自分のユニットを選択",
                    "The Final Victor — Choose your Unit for battle");
            }

            return isAttackContext
                ? $"Effect Battle — Choose an enemy Unit ({attackName})"
                : "Effect Battle — Choose an enemy Unit (No Rest)";
        }

        if (effect.type == EffectType.BlockRedirect)
        {
            return isAttackContext
                ? GameLocale.T(
                    $"アタック先変更 — RESTの〔CB〕味方ユニットを選択（{attackName} 攻撃中）",
                    $"Change attack target — Choose a rested (CB) ally Unit ({attackName} attacking)")
                : GameLocale.T(
                    "アタック先変更 — RESTの〔CB〕味方ユニットを選択",
                    "Change attack target — Choose a rested (CB) ally Unit");
        }

        if (effect.type == EffectType.FirstStrike)
        {
            string nameHint = string.IsNullOrWhiteSpace(effect.targetCardNameContains)
                ? string.Empty
                : GameLocale.T(
                    $"（名前に「{effect.targetCardNameContains.Trim()}」）",
                    $" (name contains \"{effect.targetCardNameContains.Trim()}\")");
            return GameLocale.T(
                $"《先制攻撃》付与 — 味方ユニットを選択{nameHint}",
                $"Grant <First Strike> — Choose an ally Unit{nameHint}");
        }

        if (effect.type == EffectType.CannotBeChosenAsAttackTarget)
        {
            return GameLocale.T(
                "アタック先に選べなくする — 味方〔水中〕ユニットを選択",
                "Cannot be chosen as attack target — Choose a friendly (Marine) Unit");
        }

        if (effect.type == EffectType.GrantBlockerUntilEndOfTurn)
        {
            if (effect.target.IsOpponentUnitTarget())
            {
                return effect.requireTargetIsNotRest
                    ? GameLocale.T(
                        "《ブロッカー》付与 — アクティブな相手ユニットを選んでもよい（レストにすることでアタック先をこのユニットにする）",
                        "Grant <Blocker> — You may choose an active enemy Unit (by Resting, this Unit becomes the attack target)")
                    : GameLocale.T(
                        "《ブロッカー》付与 — 相手ユニットを選んでもよい（レストにすることでアタック先をこのユニットにする）",
                        "Grant <Blocker> — You may choose an enemy Unit (by Resting, this Unit becomes the attack target)");
            }

            return GameLocale.T(
                "《ブロッカー》付与 — 味方ユニットを選んでもよい（レストにすることでアタック先をこのユニットにする）",
                "Grant <Blocker> — You may choose an ally Unit (by Resting, this Unit becomes the attack target)");
        }

        if (effect.type == EffectType.GrantBreach)
        {
            int amount = effect.value > 0 ? effect.value : 0;
            string lackHint = effect.requireTargetLacksBreach
                ? GameLocale.T("（《突破》持ち不可）", " (cannot already have Breach)")
                : string.Empty;
            string linkedHint = effect.requireTargetIsLinked
                ? GameLocale.T("（リンクユニット）", " (Linked Unit)")
                : string.Empty;
            return GameLocale.T(
                $"《突破{amount}》付与 — 味方ユニットを選択{linkedHint}{lackHint}",
                $"Grant <Breach {amount}> — Choose an ally Unit{linkedHint}{lackHint}");
        }

        if (effect.type == EffectType.BattleDamageImmunityFromLowApEnemy)
        {
            int threshold = effect.value > 0 ? effect.value : 3;
            string statJa = effect.statTarget == EffectStatTarget.Level ? "Lv" : "AP";
            string statEn = effect.statTarget == EffectStatTarget.Level ? "Lv" : "AP";
            string whenJa = effect.duration == EffectDuration.UntilEndOfTurn
                ? "このターン中"
                : "このバトル中";
            string whenEn = effect.duration == EffectDuration.UntilEndOfTurn
                ? "This turn"
                : "This battle";
            return GameLocale.T(
                $"{whenJa}、{statJa}{threshold}以下の相手ユニットからのバトルダメージを受けない — 味方ユニットを選択",
                $"{whenEn}, no battle damage from enemy Units with {statEn} {threshold} or less — Choose an ally Unit");
        }

        if (effect.type == EffectType.GrantTurnEndRepair)
        {
            int amount = effect.value > 0 ? effect.value : 1;
            return GameLocale.T(
                $"ターン終了時《リペア{amount}》付与 — 味方ユニットを選択",
                $"Grant <Repair {amount}> at turn end — Choose an ally Unit");
        }

        if (effect.type == EffectType.GrantAttackFlag)
        {
            string featureLabel = effect.FormatTargetFeaturesLabel("/");
            string typeLabel = effect.filterByTargetCardType ? effect.targetCardType.ToString() : string.Empty;
            string filterHintJa;
            string filterHintEn;
            if (string.IsNullOrEmpty(featureLabel) && string.IsNullOrEmpty(typeLabel))
            {
                filterHintJa = "（AttackFlg=OFF のユニットのみ）";
                filterHintEn = " (AttackFlg=OFF units only)";
            }
            else
            {
                string mid = featureLabel;
            if (!string.IsNullOrEmpty(typeLabel))
            {
                    mid = string.IsNullOrEmpty(mid) ? typeLabel : $"{mid}・{typeLabel}";
                }

                filterHintJa = $"（{mid}・AttackFlg=OFF のみ）";
                filterHintEn = $" ({mid}, AttackFlg=OFF only)";
            }

            return isAttackContext
                ? GameLocale.T(
                    $"アタック可能にする味方ユニットを選択{filterHintJa}（{attackName} 攻撃中）",
                    $"Choose an ally Unit to enable Attack{filterHintEn} ({attackName} attacking)")
                : GameLocale.T(
                    $"アタック可能にする味方ユニットを選択{filterHintJa}",
                    $"Choose an ally Unit to enable Attack{filterHintEn}");
        }

        if (effect.IsAttackActiveEnemyAllyGrant())
        {
            string featureLabel = effect.FormatTargetFeaturesLabel("/");
            string attackFilterJa = effect.HasAttackActiveEnemyTargetStatFilter()
                ? effect.FormatAttackActiveEnemyTargetStatDescription()
                : "ACTIVE敵";
            string attackFilterEn = effect.HasAttackActiveEnemyTargetStatFilter()
                ? effect.FormatAttackActiveEnemyTargetStatDescription()
                : "ACTIVE enemy";
            string midJa = featureLabel ?? string.Empty;
            string midEn = featureLabel ?? string.Empty;
            if (effect.valueCountMinUnitLevel > 0)
            {
                string lvJa = $"Lv.{effect.valueCountMinUnitLevel}以上";
                string lvEn = $"Lv.{effect.valueCountMinUnitLevel}+";
                midJa = string.IsNullOrEmpty(midJa) ? lvJa : $"{midJa}・{lvJa}";
                midEn = string.IsNullOrEmpty(midEn) ? lvEn : $"{midEn}, {lvEn}";
            }

            string filterHintJa = string.IsNullOrEmpty(midJa) ? string.Empty : $"（{midJa}）";
            string filterHintEn = string.IsNullOrEmpty(midEn) ? string.Empty : $" ({midEn})";
            return isAttackContext
                ? GameLocale.T(
                    $"アクティブ攻撃（{attackFilterJa}）を付与する味方を選択{filterHintJa}（{attackName} 攻撃中）",
                    $"Choose an ally to grant Active Attack ({attackFilterEn}){filterHintEn} ({attackName} attacking)")
                : GameLocale.T(
                    $"アクティブ攻撃（{attackFilterJa}）を付与する味方を選択{filterHintJa}",
                    $"Choose an ally to grant Active Attack ({attackFilterEn}){filterHintEn}");
        }

        if (effect.type == EffectType.Damage && effect.selectionMode.IsMultipleUnitPickMode())
        {
            if (effect.target.IsOpponentUnitTarget())
            {
                return GameLocale.T("相手ユニットを選択（1ダメージ）", "Choose an opponent Unit (1 damage)");
            }

            if (effect.target.IsAllyUnitPickTarget())
            {
                return GameLocale.T("自分のユニットを選択（1ダメージ）", "Choose one of your Units (1 damage)");
            }
        }

        if (effect.target == TargetType.AllyUnit)
        {
            if (isAttackContext
                && effect.type == EffectType.Destroy)
            {
                return GameLocale.T(
                    $"味方ユニット1体を破壊（攻撃中の {attackName} は選択不可）",
                    $"Destroy 1 ally Unit ({attackName} attacking — unavailable)");
            }

            return isAttackContext
                ? GameLocale.T(
                    $"味方ユニット1体を選択（自身または他ユニット・{attackName} 攻撃中）",
                    $"Choose 1 ally Unit (self or another · {attackName} attacking)")
                : GameLocale.T(
                    "味方ユニット1体を選択（自身または他ユニット）",
                    "Choose 1 ally Unit (self or another)");
        }

        if (effect.target == TargetType.AllyOtherUnit)
        {
            if (effect.type == EffectType.Rest)
            {
                return GameLocale.T(
                    $"このユニット以外のアクティブの味方をレスト{effect.FormatSelectCountRangeLabel()}（キャンセル可）",
                    $"Rest other Active ally Unit(s){effect.FormatSelectCountRangeLabel()} (Cancel to skip)");
            }

            return isAttackContext
                ? GameLocale.T(
                    $"味方ユニット1体を選択（自身以外・{attackName} 攻撃中）",
                    $"Choose 1 ally Unit (not self · {attackName} attacking)")
                : GameLocale.T(
                    "味方ユニット1体を選択（自身以外）",
                    "Choose 1 ally Unit (not self)");
        }

        if (effect.target == TargetType.TokenUnit)
        {
            if (effect.type == EffectType.Destroy)
            {
                return GameLocale.T(
                    "破壊する味方ユニットトークンを選択",
                    "Choose an allied Unit Token to destroy");
            }

            return GameLocale.T(
                "味方ユニットトークンを選択",
                "Choose an allied Unit Token");
        }

        if (effect.target == TargetType.AnyUnit)
        {
            return GameLocale.T(
                "ユニット1体を選択（味方または相手）",
                "Choose 1 Unit (friendly or enemy)");
        }

        if (effect.type == EffectType.Damage)
        {
            return GameLocale.T("ダメージを与えるユニットを選択", "Choose a Unit to damage");
        }

        return isAttackContext
            ? GameLocale.T(
                $"OnAction — 対象を選択（攻撃中: {attackName}）",
                $"OnAction — Select a target (attacking: {attackName})")
            : GameLocale.T("OnAction — 対象を選択", "OnAction — Select a target");
    }

    private static bool IsValidAllyUnitSelfTarget(
        CardController sourceCard,
        IReadOnlyList<CardFeatureData> requiredFeatures)
    {
        return sourceCard != null
            && sourceCard.Data != null
            && sourceCard.Data.IsUnitLike()
            && sourceCard.CurrentHp > 0
            && MatchesRequiredFeatures(sourceCard.Data, requiredFeatures);
    }

    private void EnsureAllyUnitSelfInCandidateList(
        CardController sourceCard,
        List<CardController> result,
        IReadOnlyList<CardFeatureData> requiredFeatures)
    {
        // パイロット効果は搭乗ユニットを「自身」として扱う
        CardController selfUnit = ResolveEffectSourceBattleHost(sourceCard) ?? sourceCard;
        if (result == null
            || selfUnit == null
            || result.Contains(selfUnit)
            || !IsValidAllyUnitSelfTarget(selfUnit, requiredFeatures))
        {
            return;
        }

        // セット時は搭乗先が一時的に盤面リスト外でも候補に含める
        bool onZoneOrMounting =
            IsCardOnBattleZone(selfUnit)
            || ReferenceEquals(selfUnit, _pilotMountEffectHostUnit);
        if (!onZoneOrMounting)
        {
            return;
        }

        result.Insert(0, selfUnit);
    }

    /// <summary>
    /// パイロット【セット時】解決中、搭乗先が一時的に盤面リストから外れる場合がある。
    /// AllyUnit / AnyUnit の選択候補へ搭乗先を戻す（ST14-012 バナージ等）。
    /// </summary>
    private void EnsurePilotMountHostInAllyCandidateList(
        List<CardController> result,
        IReadOnlyList<CardFeatureData> requiredFeatures)
    {
        if (result == null
            || _pilotMountEffectHostUnit == null
            || _pilotMountEffectHostUnit.Data == null
            || !_pilotMountEffectHostUnit.Data.IsUnitLike()
            || _pilotMountEffectHostUnit.CurrentHp <= 0
            || result.Contains(_pilotMountEffectHostUnit)
            || !MatchesRequiredFeatures(_pilotMountEffectHostUnit.Data, requiredFeatures))
        {
            return;
        }

        result.Insert(0, _pilotMountEffectHostUnit);
    }

    private bool IsCardOnBattleZone(CardController card)
    {
        if (card == null)
        {
            return false;
        }

        List<CardController> allies = playerBattleZoneCards;
        for (int i = 0; i < allies.Count; i++)
        {
            if (allies[i] == card)
            {
                return true;
            }
        }

        for (int i = 0; i < enemyBattleZoneCards.Count; i++)
        {
            if (enemyBattleZoneCards[i] == card)
            {
                return true;
            }
        }

        return false;
    }

    private void OpenOnPlayedTargetSelectionUI(
        CardController source,
        PlayerType ownerType,
        EffectData effect,
        List<CardController> candidates,
        IReadOnlyList<EffectData> allEffects,
        int effectIndex,
        System.Action onDone)
    {
        OpenManualUnitTargetSelectionUI(
            source,
            ownerType,
            effect,
            candidates,
            null,
            picked =>
            {
                if (picked != null)
                {
                    ApplyEffectToSpecificTargets(source, ownerType, effect, new List<CardController> { picked });
                }

                TryExecuteOnPlayedEffectChain(source, ownerType, allEffects, effectIndex + 1, onDone);
            });
    }

    private void OpenOnMainTargetSelectionUI(
        PlayerType side,
        CardController source,
        EffectData effect,
        List<CardController> candidates,
        IReadOnlyList<EffectData> allEffects,
        int effectIndex,
        bool activationCostAlreadyPaid,
        EffectActivationContext chainActivationContext,
        System.Action onDone)
    {
        int thinkWaitId = BeginOnlineEffectThinkWaitForLocalChoice();
        string effectSummary = effect != null
            ? $"OnMain {effect.type} / {effect.target} / 値:{effect.value}"
            : "OnMain";
        OpenCommandWithTargetsSelectionUI(
            FormatManualUnitSelectionTitle(effect, null),
            effectSummary,
            source,
            candidates,
            null,
            picked =>
            {
                EndOnlineEffectThinkWaitForLocalChoice(thinkWaitId);
                if (picked == null)
                {
                    _chooseOneCancelled = true;
                    onDone?.Invoke();
                    return;
                }

                if (!activationCostAlreadyPaid)
                {
                    StartCoroutine(CoDeferredOnMainPayThenApplyTargets(
                        source,
                        side,
                        effect,
                        new List<CardController> { picked },
                        allEffects,
                        effectIndex,
                        chainActivationContext,
                        onDone));
                    return;
                }

                System.Action applyPick = () =>
                ApplyEffectToSpecificTargets(source, side, effect, new List<CardController> { picked });
                if (side == PlayerType.Player)
                {
                    InvokePlayerManualUnitSelectionCallback(applyPick);
                }
                else
                {
                    applyPick();
                }

                if (ShouldAbortRemainingChainAfterManualUnitEffect(effect))
                {
                    onDone?.Invoke();
                    return;
                }

                StartCoroutine(CoWaitUntilDestroyAndChoiceUiSettled(() =>
                    TryExecuteOnMainEffectChain(
                        side,
                        source,
                        allEffects,
                        effectIndex + 1,
                        true,
                        chainActivationContext,
                        onDone)));
            },
            () =>
            {
                EndOnlineEffectThinkWaitForLocalChoice(thinkWaitId);
                _chooseOneCancelled = true;
                onDone?.Invoke();
            });
    }

    /// <summary>
    /// 手動ユニット効果の直後に「そうしたなら」で後続を打ち切るか。
    /// Bounce 未成功 + abortRemainingChainOnSkip など。
    /// </summary>
    private bool ShouldAbortRemainingChainAfterManualUnitEffect(EffectData effect)
    {
        if (effect == null || !effect.abortRemainingChainOnSkip)
        {
            return false;
        }

        if (effect.type == EffectType.Bounce && _lastBounceAppliedCount <= 0)
        {
            Debug.Log(
                $"[EffectChain] Bounce 未成功のため後続を打ち切り (abortRemainingChainOnSkip) type:{effect.type}");
            return true;
        }

        if (effect.type == EffectType.Rest && _lastRestAppliedCount <= 0)
        {
            Debug.Log(
                $"[EffectChain] Rest 未成功のため後続を打ち切り (abortRemainingChainOnSkip) type:{effect.type}");
            return true;
        }

        if (effect.type == EffectType.Activate && _lastActivateAppliedCount <= 0)
        {
            Debug.Log(
                $"[EffectChain] Activate 未成功のため後続を打ち切り (abortRemainingChainOnSkip) type:{effect.type}");
            return true;
        }

        return false;
    }

    private IEnumerator CoDeferredOnMainPayThenApplyTargets(
        CardController source,
        PlayerType side,
        EffectData effect,
        List<CardController> targets,
        IReadOnlyList<EffectData> allEffects,
        int effectIndex,
        EffectActivationContext chainActivationContext,
        System.Action onDone)
    {
        bool finalized = false;
        yield return CoTryFinalizeOnMainPaidActivationWithUi(
            _activeOnMainPaidBlock,
            ok => finalized = ok);
        if (!finalized)
        {
            onDone?.Invoke();
            yield break;
        }

        if (side == PlayerType.Player && ShouldBlockPlayerManualEffectWithoutSelectionUi(effect))
        {
            InvokePlayerManualUnitSelectionCallback(() =>
                ApplyEffectToSpecificTargets(source, side, effect, targets));
        }
        else
        {
            ApplyEffectToSpecificTargets(source, side, effect, targets);
        }

        if (ShouldAbortRemainingChainAfterManualUnitEffect(effect))
        {
            onDone?.Invoke();
            yield break;
        }

        yield return CoWaitUntilDestroyAndChoiceUiSettled(null);
        TryExecuteOnMainEffectChain(
            side,
            source,
            allEffects,
            effectIndex + 1,
            true,
            chainActivationContext,
            onDone);
    }

    private void CloseOnMainTargetSelectionRoot(GameObject root)
    {
        if (root != null)
        {
            Destroy(root);
        }

        if (activeOnActionPopupRoot == root)
        {
            activeOnActionPopupRoot = null;
        }

        isOnActionPopupOpen = false;
    }

    private void FinalizeOnMainSourceCard(CardController source, PlayerType side)
    {
        FinalizeOnActionSourceCard(source, side);
    }

    private bool CanExecuteOnMainCardNow(PlayerType ownerType, CardController card)
    {
        if (card == null || card.Data == null || !IsActingSideForUi(ownerType) || currentPhase != BattlePhase.MainPhase)
        {
            return false;
        }

        return CollectExecutableOnMainBlocks(ownerType, card).Count > 0;
    }

    private static List<EffectData> GetEffectsByTiming(CardData data, EffectTiming timing)
    {
        return TimedEffectResolver.CollectEffectsByTiming(data, timing);
    }

    private void SendUsedCommandToTrash(CardController command, PlayerType ownerType)
    {
        if (command == null || command.Data == null)
        {
            return;
        }

        CardGameRule ownerRule = ownerType == PlayerType.Player ? cardGameRule : enemyCardGameRule;
        ownerRule.AddCardToTrash(command.Data.id);
        playerHandCards.Remove(command.Data);
        enemyHandCards.Remove(command.Data);
        Destroy(command.gameObject);
        ownerRule.RefreshHandCountDisplay();
        if (ownerType == PlayerType.Player)
        {
            NotifyLocalPlayerHandDeckSnapshotAfterHandListChange();
        }
    }

    private void FinalizeOnActionSourceCard(CardController source, PlayerType side, System.Action onComplete = null)
    {
        if (source == null || source.Data == null)
        {
            onComplete?.Invoke();
            return;
        }

        if (source.Data.IsCommand())
        {
            CardData commandData = source.Data;
            if (side == PlayerType.Player)
            {
                string playKind = HasEffectTiming(commandData, EffectTiming.OnMain) ? "CommandOnMain" : "CommandOnAction";
                RecordEnemyAiObservedPlayerCardPlay(source, playKind);
            }

            // 必殺技監視（敵1体選択など）が終わるまでトラッシュしない。
            // Finish 直後に Action ポップアップを壊すと GD06-071 等が適用されない。
            List<EffectData> deferredMountEffects = CollectMountSelfFromTrashAsPilotEffects(
                GetEffectsByTiming(commandData, EffectTiming.OnAction));
            int sourceCardId = commandData.id;
            NotifyOwnerSpecialMoveCommandActivated(side, commandData, () =>
            {
            SendUsedCommandToTrash(source, side);
                if (deferredMountEffects.Count > 0 && sourceCardId > 0)
                {
                    TryExecuteDeferredMountSelfFromTrashChain(
                        side,
                        sourceCardId,
                        commandData,
                        deferredMountEffects,
                        0,
                        () => TryExecutePendingPaidCommandMounts(
                            side,
                            sourceCardId,
                            commandData,
                            onComplete));
                    return;
                }

                TryExecutePendingPaidCommandMounts(side, sourceCardId, commandData, onComplete);
            });
            return;
        }

        onComplete?.Invoke();
    }

    private IEnumerator CoFinalizeOnActionSourceCardAndWaitSpecialMoveWatch(
        CardController source,
        PlayerType side)
    {
        bool done = false;
        FinalizeOnActionSourceCard(source, side, () => done = true);
        yield return new WaitUntil(() => done);
    }

    /// <summary>
    /// OnAction 先頭が「自身を REST」のコストなら、本効果適用前にソースをレストする（ガモフ等）。
    /// </summary>
    /// <summary>
    /// OnMain 先頭が「自身を REST」のコストなら、本効果適用前にソースをレストする（サイド7等）。
    /// </summary>
    private bool TryApplyOnMainRestSelfCostIfPresent(
        CardController source,
        PlayerType side,
        TimedEffectData timed)
    {
        if (source == null || timed == null)
        {
            return false;
        }

        CardController restTarget = ResolveEffectSourceBattleHost(source) ?? source;
        if (!TimedStartsWithRestSelf(timed) || restTarget == null || restTarget.IsRestState)
        {
            return false;
        }

        if (!TryApplyRestToUnit(restTarget))
        {
            return false;
        }

        bool ownedBatch = !_onlineEffectSyncActive;
        QueueOnlineUnitRest(restTarget);
        if (ownedBatch)
        {
            FlushOnlineEffectSyncBatch();
        }

        if (restTarget.Data?.id == 1000669)
        {
            ArmLibraAfterRest(restTarget, side);
        }

        Debug.Log(
            $"[OnMain] Rest Self cost: {restTarget.Data?.cardName}(id:{restTarget.Data?.id}) side:{side}");
        return true;
    }

    private bool TryApplyOnActionRestSelfCostIfPresent(CardController source, PlayerType side)
    {
        if (source == null)
        {
            return false;
        }

        TimedEffectData timed = FindFirstOnActionTimedBlock(source, out _);
        if (!TimedStartsWithRestSelf(timed) || source.IsRestState)
        {
            return false;
        }

        if (!TryApplyRestToUnit(source))
        {
            return false;
        }

        bool ownedBatch = !_onlineEffectSyncActive;
        QueueOnlineUnitRest(source);
        if (ownedBatch)
        {
            FlushOnlineEffectSyncBatch();
        }

        Debug.Log(
            $"[OnAction] Rest Self cost: {source.Data?.cardName}(id:{source.Data?.id}) side:{side}");
        return true;
    }

    /// <summary>
    /// 【アクション】で「バトルしている相手ユニットのアタック先」を味方1体へ変える効果か。
    /// ブロッカー確定（ACTIVE＋Blocker）とは別経路。
    /// </summary>
    private static bool IsOnActionAttackTargetRedirectEffect(EffectData effect)
    {
        return effect != null
            && effect.type == EffectType.BlockRedirect
            && effect.target.IsAllyUnitPickTarget();
    }

    private CardController ResolveBattlingOpponentAttackerForRedirect(PlayerType side)
    {
        if (!IsArmedInterventionAttackActionWindow())
        {
            return null;
        }

        return ResolveCurrentAttackFlowAttackerUnit();
    }

    private bool IsShieldOrBaseAttackRedirectContext()
    {
        if (attackFlowStrikeKind == AttackFlowStrikeKind.Shield
            || isShieldAttackResolving
            || blockShieldFlowDuringShieldAttack)
        {
            return true;
        }

        return _actionStepSession != null
            && _actionStepSession.IsAttackContext
            && _actionStepSession.DefendingUnit == null
            && attackFlowDeclaredDefenderUnit == null
            && !attackFlowBlockRedirectEngaged;
    }

    /// <summary>
    /// 選んだ REST 味方を、バトル中の相手ユニットのアタック先にする。
    /// CommitBlockRedirectSelection（ACTIVE ブロッカー）は使わない。
    /// </summary>
    private bool TryApplyOnActionAttackTargetRedirect(
        PlayerType side,
        List<CardController> pickedTargets,
        EffectData effect = null)
    {
        if (pickedTargets == null || pickedTargets.Count == 0
            || !IsArmedInterventionAttackActionWindow())
        {
            return false;
        }

        CardController picked = pickedTargets[0];
        if (picked == null
            || picked.Data == null
            || !picked.Data.IsUnitLike()
            || picked.CurrentHp <= 0
            || !UnitLooksRested(picked)
            || !UnitMatchesAttackRedirectPick(picked, effect)
            || (!IsOnDeployPanel(picked, side) && !IsUnitInSideBattleZoneList(picked, side)))
        {
            return false;
        }

        if (!IsUnitAvailableForAttackExchange(picked))
        {
            return false;
        }

        return TryResolveArmedInterventionChosenUnitBattle(picked, requireAttackWindow: true);
    }

    private bool CanExecuteOnActionCardNow(PlayerType ownerType, CardController card)
    {
        if (card == null || card.Data == null)
        {
            return false;
        }

        if (ShouldSuppressMountedCommandPilotOnAction(card))
        {
            return false;
        }

        if (CardRequiresOpponentUnitsHaveNotAttackedThisTurn(card.Data)
            && (IsAttackOnActionUiContext() || HasOpponentUnitsAttackedThisTurn(ownerType)))
        {
            return false;
        }

        return FindFirstAvailableOnActionTimedBlock(ownerType, card, out _) != null;
    }

    private static bool HasEffectTiming(CardData data, EffectTiming timing)
    {
        return TimedEffectResolver.HasEffectTiming(data, timing);
    }

    private void ShowOnActionHandCandidatesPopup(PlayerType ownerType, string context, List<CardData> cards, System.Action onClose = null)
    {
        if (cards == null || cards.Count == 0 || CardImagePrefab == null)
        {
            return;
        }

        Canvas canvas = ResolveBattleCanvas();
        if (canvas == null)
        {
            return;
        }

        DestroyActiveOnActionPopupIfAny();
        GameObject root = new GameObject("OnActionCandidatesPopup", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        activeOnActionPopupRoot = root;
        isOnActionPopupOpen = true;
        root.transform.SetParent(canvas.transform, false);
        root.transform.SetAsLastSibling();
        root.SetFullSize();
        Image dim = root.GetComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.55f);
        dim.raycastTarget = true;

        TextMeshProUGUI title = root.CreateChildTextCustom("OnActionTitle", UIAnchor.TopCenter, 640, 48);
        title.text = $"OnAction candidates ({ownerType}) [{context}]";
        title.fontSize = 24;
        title.color = Color.white;
        title.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -24f);

        GameObject scrollGo = root.CreateGridScrollView(640, 400, UIAnchor.TopCenter);
        RectTransform scrollRt = scrollGo.GetComponent<RectTransform>();
        scrollRt.anchoredPosition = new Vector2(0f, -88f);
        scrollGo.ConfigureGridCellFromViewportHeight(0.78f, 56f);

        ScrollRect sr = scrollGo.GetComponent<ScrollRect>();
        RectTransform content = sr != null ? sr.content : null;
        if (content != null)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                CardData data = cards[i];
                if (data == null)
                {
                    continue;
                }

                GameObject go = Instantiate(CardImagePrefab, content);
                CardController cc = go.GetComponent<CardController>();
                if (cc != null)
                {
                    cc.SetUp(data, _ => { });
                }

                TextMeshProUGUI info = go.CreateChildTextCustom("OnActionCardInfo", UIAnchor.BottomCenter, 120, 24);
                info.text = $"ID:{data.id}";
                info.fontSize = 14;
                info.color = Color.white;
                info.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, 2f);
            }
        }

        Button closeBtn = root.CreateChildButton("Close");
        RectTransform closeRt = closeBtn.GetComponent<RectTransform>();
        closeRt.sizeDelta = new Vector2(180f, 48f);
        closeRt.anchorMin = new Vector2(0.5f, 0f);
        closeRt.anchorMax = new Vector2(0.5f, 0f);
        closeRt.pivot = new Vector2(0.5f, 0f);
        closeRt.anchoredPosition = new Vector2(0f, 36f);
        closeBtn.onClick.AddListener(() =>
        {
            LogAttackOnActionDecisionWithBoard("NoCommandUsed_CloseEnemyHandPreview", context, ownerType, null);
            isOnActionPopupOpen = false;
            activeOnActionPopupRoot = null;
            Destroy(root);
            onClose?.Invoke();
        });
    }

    /// <summary>
    /// 支払い overlay より前面に出し、クリックが奥の Canvas に吸われないようにする。
    /// 親が Screen Space Camera のときは子も同じモード／カメラに合わせる（Overlay 入れ子はレイキャストが死ぬ）。
    /// </summary>
    private static void EnsureOnActionPopupOverlayCanvas(GameObject root, int sortingOrder = 530)
    {
        if (root == null)
        {
            return;
        }

        Canvas overlayCanvas = root.GetComponent<Canvas>();
        if (overlayCanvas == null)
        {
            overlayCanvas = root.AddComponent<Canvas>();
        }

        // GetComponentInParent は自分の Canvas を返すので、親を辿る。
        Canvas parentCanvas = null;
        Transform parentTransform = root.transform.parent;
        while (parentTransform != null)
        {
            parentCanvas = parentTransform.GetComponent<Canvas>();
            if (parentCanvas != null)
            {
                break;
            }

            parentTransform = parentTransform.parent;
        }

        if (parentCanvas != null)
        {
            overlayCanvas.renderMode = parentCanvas.renderMode;
            overlayCanvas.worldCamera = parentCanvas.worldCamera;
            overlayCanvas.planeDistance = parentCanvas.planeDistance;
            overlayCanvas.sortingLayerID = parentCanvas.sortingLayerID;
        }

        overlayCanvas.overrideSorting = true;
        overlayCanvas.sortingOrder = sortingOrder;
        overlayCanvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1
            | AdditionalCanvasShaderChannels.Normal
            | AdditionalCanvasShaderChannels.Tangent;

        GraphicRaycaster raycaster = root.GetComponent<GraphicRaycaster>();
        if (raycaster == null)
        {
            raycaster = root.AddComponent<GraphicRaycaster>();
        }

        raycaster.ignoreReversedGraphics = true;
        raycaster.blockingObjects = GraphicRaycaster.BlockingObjects.None;
    }

    private void DestroyActiveOnActionPopupIfAny()
    {
        if (activeOnActionPopupRoot != null)
        {
            // ActionStep Confirm 後に隠している一覧は、対象選択 UI を開くときに壊さない
            if (_actionStepHiddenSelectionRoot != null
                && activeOnActionPopupRoot == _actionStepHiddenSelectionRoot)
            {
                activeOnActionPopupRoot = null;
                isOnActionPopupOpen = _activeLookDeckPopupRoot != null
                    || _isActionStepCommandResolving
                    || _activeResourcePaymentOverlay != null;
                return;
            }

            // シールド破壊パネル構築時など、攻撃フロー（ブロック）パネルが巻き込まれたとき残フラグを落とす。
            if (activeOnActionPopupRoot == activeAttackFlowDebugPanelRoot)
            {
                activeAttackFlowDebugPanelRoot = null;
                isAttackedSidePanelOpen = false;
            }

            Destroy(activeOnActionPopupRoot);
            activeOnActionPopupRoot = null;
        }

        _unitPilotEffectOrderUiOpen = false;
        _effectChoiceUiOpen = false;
        isOnActionPopupOpen = activeOnActionPopupRoot != null
            || _activeLookDeckPopupRoot != null
            || _isActionStepCommandResolving
            || _activeResourcePaymentOverlay != null;
    }

    private void ShowResultOverlay(string resultText)
    {
        // TestPlay は開発用のため広告を出さない
        if (!IsTestPlayBattle())
        {
            AdMobAdsService.TryShowOnMatchEnd();
        }

        ShowGoHomeConfirmDialog(resultText);
    }

    private void ConfigureEndTurnButtonInHandPanel()
    {
        if (EndTurnButton == null)
        {
            return;
        }

        RectTransform handPanel = cardGameRule.PlayerHandPanel;
        if (handPanel == null)
        {
            return;
        }

        RectTransform btnRect = EndTurnButton.GetComponent<RectTransform>();
        if (btnRect == null)
        {
            return;
        }

        EndTurnButton.transform.SetParent(handPanel, false);
        EndTurnButton.transform.SetAsLastSibling();

        Canvas.ForceUpdateCanvases();
        float handWidth = handPanel.rect.width;
        float minWidthForFiveCards = cardGameRule.GetHandMinimumWidthForVisibleCards(5);
        float extraWidth = Mathf.Max(0f, handWidth - minWidthForFiveCards);
        float endTurnAreaWidth = Mathf.Clamp(extraWidth, MinEndTurnAreaWidth, MaxEndTurnAreaWidth);
        if (extraWidth < MinEndTurnAreaWidth)
        {
            endTurnAreaWidth = Mathf.Max(70f, extraWidth);
        }

        btnRect.anchorMin = new Vector2(1f, 0f);
        btnRect.anchorMax = new Vector2(1f, 0f);
        btnRect.pivot = new Vector2(1f, 0f);
        btnRect.anchoredPosition = new Vector2(-10f, 10f);
        btnRect.sizeDelta = new Vector2(Mathf.Max(68f, endTurnAreaWidth - 16f), 44f);

        // 5枚が最低並ぶ幅を優先し、余剰幅ぶんだけ右側をボタン領域として確保する。
        cardGameRule.SetHandScrollRightMargin(endTurnAreaWidth);
    }

    private void UpdateEndTurnButtonVisibility()
    {
        if (EndTurnButton == null)
        {
            return;
        }

        bool isMyTurn = IsTestPlayBattle()
            || currentPlayerType == PlayerType.Player;
        EndTurnButton.gameObject.SetActive(true);
        EndTurnButton.enabled = true;
        EndTurnButton.interactable = isMyTurn;

        if (IsTestPlayBattle())
        {
            RefreshTestPlayDeckDrawButtonStates();
        }

        Graphic[] endTurnGraphics = EndTurnButton.GetComponentsInChildren<Graphic>(true);
        for (int gi = 0; gi < endTurnGraphics.Length; gi++)
        {
            Graphic g = endTurnGraphics[gi];
            if (g == null || g is TextMeshProUGUI)
            {
                continue;
            }

            g.raycastTarget = true;
        }

        Image buttonImage = EndTurnButton.GetComponent<Image>();
        if (buttonImage != null)
        {
            buttonImage.color = isMyTurn
                ? new Color32(255, 255, 255, 255)
                : new Color32(150, 150, 150, 255);
        }

        TextMeshProUGUI label = EndTurnButton.GetComponentInChildren<TextMeshProUGUI>();
        if (label != null)
        {
            label.color = isMyTurn
                ? new Color32(20, 20, 20, 255)
                : new Color32(90, 90, 90, 255);
        }
    }
}
