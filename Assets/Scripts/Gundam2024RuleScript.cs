using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ガンダムカードゲーム(2024)向けの基本ルール進行クラス。
/// 既存の BattleGameMain / CardGameRule から呼び出して使うことを想定。
/// </summary>
public class Gundam2024RuleScript
{
    [Serializable]
    public struct ResourceUsageLog
    {
        public int turnIndex;
        public PlayerSide side;
        public int cardId;
        public int resourceUsed;
        public int exUsed;
    }

    public enum TurnPhase
    {
        Start,
        Resource,
        Main,
        Battle,
        End
    }

    public enum PlayerSide
    {
        Player,
        Enemy
    }

    [Serializable]
    public class RuleConfig
    {
        public int maxLevel = 10;
        /// <summary>EXリソースの上限枚数（ルール上 5）。</summary>
        public int maxExResource = 5;
        /// <summary>ゲーム開始時レベル（0。ターン開始で +1 される）。</summary>
        public int startingLevel = 0;
        /// <summary>ゲーム開始時リソース（0。ターン開始でレベルに同期して増える）。</summary>
        public int startingResource = 0;
        /// <summary>初期シールド枚数は山札から5枚をシールドエリアに置く処理で上書きする。</summary>
        public int startingShield = 0;
        /// <summary>初期手札は BattleGameMain で物理ドローするため 0。オープニング後に SyncOpeningHandState で同期。</summary>
        public int startingHand = 0;
        public int drawPerTurn = 1;
        /// <summary>先攻・後攻に関わらずターン開始時にレベルへ加算（リソースはレベルに合わせてリフレッシュ）。</summary>
        public int levelGainPerTurn = 1;
    }

    [Serializable]
    public class PlayerState
    {
        public int level;
        public int resource;
        /// <summary>支払いに使えるアクティブな EX リソース。</summary>
        public int exResource;
        /// <summary>レスト状態の EX リソース。レベルには含むが、自分のターン開始まで支払いに使えない。</summary>
        public int restedExResource;
        /// <summary>シールド枚数（山札からシールドエリアに置いたカード数と同期させる想定）。</summary>
        public int shield;
        /// <summary>EXベース（ルール上のカウンター。初期値はマリガン後のセットアップで設定）。</summary>
        public int exBase;
        public int handCount;
        public int deckCount;
        /// <summary>アクティブ＋レストの EX 枚数。</summary>
        public int TotalExResource => exResource + restedExResource;

        public int TotalLevel => level + TotalExResource;

        public void ResetForGameStart(RuleConfig config, int initialDeckCount)
        {
            level = Mathf.Max(0, config.startingLevel);
            resource = Mathf.Max(0, config.startingResource);
            exResource = 0;
            restedExResource = 0;
            shield = 0;
            exBase = 0;
            handCount = config.startingHand;
            deckCount = initialDeckCount;
        }
    }

    public RuleConfig Config { get; } = new RuleConfig();
    public TurnPhase CurrentPhase { get; private set; } = TurnPhase.Start;
    public PlayerSide CurrentTurnPlayer { get; private set; } = PlayerSide.Player;

    public PlayerState Player { get; } = new PlayerState();
    public PlayerState Enemy { get; } = new PlayerState();
    public int TurnIndex { get; private set; }

    private readonly List<ResourceUsageLog> playerCurrentTurnResourceUsageLogs = new List<ResourceUsageLog>();
    private readonly List<ResourceUsageLog> enemyCurrentTurnResourceUsageLogs = new List<ResourceUsageLog>();

    public event Action<PlayerSide, TurnPhase> OnPhaseChanged;
    public event Action<PlayerSide> OnTurnChanged;
    /// <summary>第2引数: 減少前のシールド枚数、第3引数: 減少後。</summary>
    public event Action<PlayerSide, int, int, bool> OnShieldDamaged;

    /// <summary>配備ベースが HP&gt;0 でシールドゾーンを守っているか（BattleGameMain が設定）。</summary>
    public Func<PlayerSide, bool> HasActiveDeployedBase;

    public void InitializeGame(int playerDeckCount, int enemyDeckCount, PlayerSide firstPlayer)
    {
        CurrentTurnPlayer = firstPlayer;
        CurrentPhase = TurnPhase.Start;
        TurnIndex = 0;
        Player.ResetForGameStart(Config, playerDeckCount);
        Enemy.ResetForGameStart(Config, enemyDeckCount);
        playerCurrentTurnResourceUsageLogs.Clear();
        enemyCurrentTurnResourceUsageLogs.Clear();
    }

    /// <summary>現在のターンプレイヤーをバトル側と一致させる（BeginTurn の対象判定用）。</summary>
    public void SetCurrentTurnPlayer(PlayerSide side)
    {
        CurrentTurnPlayer = side;
    }

    /// <summary>初期5枚ドロー後に、手札枚数・残り山札を実物に合わせる。</summary>
    public void SyncOpeningHandState(int playerHandCount, int playerDeckRemain, int enemyHandCount, int enemyDeckRemain)
    {
        Player.handCount = Mathf.Max(0, playerHandCount);
        Player.deckCount = Mathf.Max(0, playerDeckRemain);
        Enemy.handCount = Mathf.Max(0, enemyHandCount);
        Enemy.deckCount = Mathf.Max(0, enemyDeckRemain);
    }

    /// <summary>
    /// マリガン後：EXベースを設定し、山札からシールド用に引いた枚数分デッキを減らしシールド枚数を設定する。
    /// </summary>
    public void ApplyExBaseAndShieldAfterMulligan(PlayerSide side, int exBasePoints, int shieldCardCount, int deckRemainAfterShieldDraw)
    {
        PlayerState state = GetState(side);
        state.exBase = Mathf.Max(0, exBasePoints);
        state.shield = Mathf.Max(0, shieldCardCount);
        state.deckCount = Mathf.Max(0, deckRemainAfterShieldDraw);
    }

    /// <param name="drawCards">
    /// false のときレベル／リソースのみ更新（オンラインで相手ドローを UI 同期に任せる場合）。
    /// </param>
    public void BeginTurn(bool drawCards = true)
    {
        CurrentPhase = TurnPhase.Start;
        TurnIndex++;
        PlayerState state = GetState(CurrentTurnPlayer);
        GetCurrentTurnUsageLogs(CurrentTurnPlayer).Clear();
        GainLevelAndRefreshResource(state);
        if (drawCards)
        {
            DrawCards(state, Config.drawPerTurn);
        }

        OnPhaseChanged?.Invoke(CurrentTurnPlayer, CurrentPhase);
    }

    public void AdvancePhase()
    {
        CurrentPhase = CurrentPhase switch
        {
            TurnPhase.Start => TurnPhase.Resource,
            TurnPhase.Resource => TurnPhase.Main,
            TurnPhase.Main => TurnPhase.Battle,
            TurnPhase.Battle => TurnPhase.End,
            TurnPhase.End => TurnPhase.Start,
            _ => TurnPhase.Start
        };

        OnPhaseChanged?.Invoke(CurrentTurnPlayer, CurrentPhase);

        if (CurrentPhase == TurnPhase.Start)
        {
            // End -> Start に来たらターンプレイヤーを交代する。
            SwitchTurnPlayer();
        }
    }

    public bool CanPlayCard(PlayerSide side, CardData card)
    {
        return CanPlayCard(side, card, 0);
    }

    public bool CanPlayCard(PlayerSide side, CardData card, int exToUse)
    {
        if (card == null)
        {
            return false;
        }

        return CanPlayCard(side, card.level, card.cost, exToUse);
    }

    public bool CanPlayCard(PlayerSide side, int requiredLevel, int cardCost, int exToUse = 0)
    {
        PlayerState state = GetState(side);
        int useEx = Mathf.Max(0, exToUse);
        if (useEx > state.exResource)
        {
            return false;
        }

        int resourceFromNormal = cardCost - useEx;
        if (resourceFromNormal < 0)
        {
            resourceFromNormal = 0;
        }

        // レベル要件は支払い前の TotalLevel で判定する（EX はコスト支払いにのみ使い、
        // そのターンにカードを出せるかのレベル判定から先に差し引かない）。
        if (requiredLevel > 0 && state.TotalLevel < requiredLevel)
        {
            return false;
        }

        return state.resource >= resourceFromNormal;
    }

    /// <summary>通常リソース不足分を EX で補うときに必要な EX 枚数。</summary>
    public static int GetExNeededForCost(PlayerState state, int cardCost)
    {
        if (state == null || cardCost <= 0)
        {
            return 0;
        }

        return Mathf.Max(0, cardCost - state.resource);
    }

    /// <summary>EX の使い方を 0〜不足分まで試し、いずれかでプレイ可能なら true。</summary>
    public bool CanPlayCardWithAnyEx(PlayerSide side, int requiredLevel, int cardCost)
    {
        PlayerState state = GetState(side);
        int exNeeded = GetExNeededForCost(state, cardCost);
        int maxEx = Mathf.Min(state.exResource, cardCost);
        for (int useEx = exNeeded; useEx <= maxEx; useEx++)
        {
            if (CanPlayCard(side, requiredLevel, cardCost, useEx))
            {
                return true;
            }
        }

        return false;
    }

    public bool CanPlayCardWithAnyEx(PlayerSide side, CardData card)
    {
        if (card == null)
        {
            return false;
        }

        return CanPlayCardWithAnyEx(side, card.level, card.cost);
    }

    public bool TryConsumeResource(PlayerSide side, int cost)
    {
        return TryConsumeResource(side, cost, 0, -1);
    }

    public bool TryConsumeResource(PlayerSide side, int cost, int exToUse)
    {
        return TryConsumeResource(side, cost, exToUse, -1);
    }

    public bool TryConsumeResource(PlayerSide side, int cost, int exToUse, int cardId)
    {
        return TryConsumeResource(side, cost, exToUse, cardId, -1);
    }

    /// <param name="requiredLevel">1以上のとき、支払い前の TotalLevel がこの値以上であることを要求する。-1 はレベル要件なし。</param>
    public bool TryConsumeResource(PlayerSide side, int cost, int exToUse, int cardId, int requiredLevel)
    {
        if (cost < 0)
        {
            return false;
        }

        PlayerState state = GetState(side);
        int useEx = Mathf.Max(0, exToUse);
        if (useEx > state.exResource)
        {
            return false;
        }

        if (requiredLevel > 0 && state.TotalLevel < requiredLevel)
        {
            return false;
        }

        int resourceFromNormal = cost - useEx;
        if (resourceFromNormal < 0)
        {
            resourceFromNormal = 0;
        }

        if (state.resource < resourceFromNormal)
        {
            return false;
        }

        state.resource -= resourceFromNormal;
        if (useEx > 0)
        {
            state.exResource -= useEx;
            state.level = Mathf.Max(0, state.level);
            state.resource = Mathf.Min(state.resource, state.TotalLevel);
        }

        int normalUsed = resourceFromNormal;
        if (normalUsed > 0 || useEx > 0)
        {
            ResourceUsageLog log = new ResourceUsageLog
            {
                turnIndex = TurnIndex,
                side = side,
                cardId = cardId,
                resourceUsed = normalUsed,
                exUsed = useEx
            };
            GetCurrentTurnUsageLogs(side).Add(log);
            Debug.Log($"[ResourceUsage] turn:{log.turnIndex} side:{log.side} cardId:{log.cardId} resourceUsed:{log.resourceUsed} exUsed:{log.exUsed}");
        }

        return true;
    }

    public IReadOnlyList<ResourceUsageLog> GetCurrentTurnResourceUsageLogs(PlayerSide side)
    {
        return GetCurrentTurnUsageLogs(side);
    }

    /// <summary>
    /// 今ターンに cardId で最後に消費したリソース／EX を戻す（効果キャンセル用）。
    /// </summary>
    public bool TryRefundLastResourceUsageForCard(PlayerSide side, int cardId)
    {
        List<ResourceUsageLog> logs = GetCurrentTurnUsageLogs(side);
        for (int i = logs.Count - 1; i >= 0; i--)
        {
            ResourceUsageLog log = logs[i];
            if (log.cardId != cardId)
            {
                continue;
            }

            PlayerState state = GetState(side);
            if (log.resourceUsed > 0)
            {
                state.resource += log.resourceUsed;
            }

            if (log.exUsed > 0)
            {
                state.exResource = Mathf.Min(MaxExResource, state.exResource + log.exUsed);
            }

            state.resource = Mathf.Min(state.resource, state.TotalLevel);
            logs.RemoveAt(i);
            Debug.Log(
                $"[ResourceRefund] side:{side} cardId:{cardId} "
                + $"resource:{log.resourceUsed} ex:{log.exUsed}");
            return true;
        }

        return false;
    }

    /// <summary>通常リソース（レベル）の上限（Config.maxLevel）。</summary>
    public int MaxLevel => Mathf.Max(0, Config.maxLevel);

    /// <summary>EXリソースの上限（Config.maxExResource）。</summary>
    public int MaxExResource => Mathf.Max(0, Config.maxExResource);

    public void AddExResource(PlayerSide side, int amount)
    {
        if (amount == 0)
        {
            return;
        }

        PlayerState state = GetState(side);
        int before = state.exResource;
        int next = before + amount;
        if (amount > 0)
        {
            next = Mathf.Min(next, MaxExResource);
        }

        state.exResource = Mathf.Max(0, next);
        state.resource = Mathf.Min(state.resource, state.TotalLevel);

        if (amount > 0 && state.exResource < before + amount)
        {
            Debug.Log(
                $"[Resource] AddExResource capped side:{side} "
                + $"requested:+{amount} before:{before} after:{state.exResource} max:{MaxExResource}");
        }
    }

    /// <summary>
    /// リソースを amount 個レストで置く（Place rested Resource）。
    /// level を増やし、追加分はレストのため当ターンの resource（利用可能数）には加えない。
    /// <see cref="MaxLevel"/> を超える分は置かず、置けない場合は false。
    /// </summary>
    public bool TryPlaceRestedResource(PlayerSide side, int amount)
    {
        PlayerState state = GetState(side);
        int requested = Mathf.Max(1, amount);
        int room = Mathf.Max(0, MaxLevel - state.level);
        if (room <= 0)
        {
            Debug.Log(
                $"[Resource] PlaceRestedResource failed at maxLevel:{MaxLevel} "
                + $"side:{side} level:{state.level} requested:{requested}");
            return false;
        }

        int placeCount = Mathf.Min(requested, room);
        state.level += placeCount;
        // レスト配置のため resource は増やさない（次ターン GainLevelAndRefreshResource で同期）
        Debug.Log(
            $"[Resource] PlaceRestedResource x{placeCount} side:{side} "
            + $"level:{state.level} activeResource:{state.resource} max:{MaxLevel}");
        return true;
    }

    /// <summary>
    /// EXリソースを amount 個レストで置く（GD04-085 等）。
    /// アクティブな EX には加えず、自分のターン開始でアクティブになる。
    /// アクティブ＋レストの合計が <see cref="MaxExResource"/> を超える分は置かない。
    /// </summary>
    public bool TryPlaceRestedExResource(PlayerSide side, int amount)
    {
        PlayerState state = GetState(side);
        int requested = Mathf.Max(1, amount);
        int room = Mathf.Max(0, MaxExResource - state.TotalExResource);
        if (room <= 0)
        {
            Debug.Log(
                $"[Resource] PlaceRestedExResource failed at maxEx:{MaxExResource} "
                + $"side:{side} active:{state.exResource} rested:{state.restedExResource}");
            return false;
        }

        int placeCount = Mathf.Min(requested, room);
        state.restedExResource += placeCount;
        Debug.Log(
            $"[Resource] PlaceRestedExResource x{placeCount} side:{side} "
            + $"active:{state.exResource} rested:{state.restedExResource} TotalLevel:{state.TotalLevel}");
        return true;
    }

    /// <summary>旧名互換。挙動は <see cref="TryPlaceRestedResource"/> と同じ。</summary>
    public bool TryRestResource(PlayerSide side, int amount)
    {
        return TryPlaceRestedResource(side, amount);
    }

    /// <summary>
    /// レストのリソースを amount 個アクティブにする（利用可能 resource を増やす）。
    /// TotalLevel - resource がレスト相当枚数。
    /// </summary>
    public bool TryActivateRestedResource(PlayerSide side, int amount)
    {
        PlayerState state = GetState(side);
        int need = Mathf.Max(1, amount);
        int rested = Mathf.Max(0, state.TotalLevel - state.resource);
        if (rested < need)
        {
            Debug.Log(
                $"[Resource] ActivateRestedResource failed need:{need} rested:{rested} side:{side} "
                + $"level:{state.level} resource:{state.resource} TotalLevel:{state.TotalLevel}");
            return false;
        }

        state.resource += need;
        Debug.Log(
            $"[Resource] ActivateRestedResource x{need} side:{side} "
            + $"level:{state.level} resource:{state.resource} TotalLevel:{state.TotalLevel}");
        return true;
    }

    /// <summary>
    /// EXを消費して通常リソースへ変換する（任意起動用）。
    /// EXが減るため、同時に TotalLevel も下がる。
    /// </summary>
    public bool TryConvertExToResource(PlayerSide side, int amount = 1)
    {
        PlayerState state = GetState(side);
        int convert = Mathf.Max(0, amount);
        if (convert <= 0 || state.exResource < convert)
        {
            return false;
        }

        state.exResource -= convert;
        state.resource += convert;
        return true;
    }

    /// <summary>
    /// 誤操作の戻し用に、通常リソースをEXへ戻す。
    /// </summary>
    public bool TryConvertResourceToEx(PlayerSide side, int amount = 1)
    {
        PlayerState state = GetState(side);
        int convert = Mathf.Max(0, amount);
        if (convert <= 0 || state.resource < convert)
        {
            return false;
        }

        state.resource -= convert;
        state.exResource = Mathf.Min(MaxExResource, state.exResource + convert);
        return true;
    }

    /// <summary>シールドを手札へ移す用。破壊イベント・バースト UI は発火しない。</summary>
    public bool TryReduceShieldCountForHandMove(PlayerSide side, int amount = 1)
    {
        if (amount <= 0)
        {
            return false;
        }

        PlayerState state = GetState(side);
        if (state.shield < amount)
        {
            return false;
        }

        state.shield -= amount;
        return true;
    }

    public void DamageShield(PlayerSide targetSide, int amount = 1, bool simultaneousReveal = false)
    {
        if (amount <= 0)
        {
            return;
        }

        PlayerState target = GetState(targetSide);
        int before = target.shield;
        target.shield = Mathf.Max(0, target.shield - amount);
        OnShieldDamaged?.Invoke(targetSide, before, target.shield, simultaneousReveal);
    }

    /// <summary>シールドゾーンへカードを配備したとき等。破壊イベントは発火しない。</summary>
    public void AddShieldCount(PlayerSide targetSide, int amount = 1)
    {
        if (amount <= 0)
        {
            return;
        }

        GetState(targetSide).shield += amount;
    }

    /// <summary>ルール上のシールド枚数をゾーン実体と揃える（破壊フロー外でのみ呼ぶこと）。</summary>
    public void SyncShieldCountFromZone(PlayerSide side, int zoneCardCount)
    {
        GetState(side).shield = Mathf.Max(0, zoneCardCount);
    }

    /// <summary>
    /// ユニットのシールド攻撃。AP（攻撃力）が 1 未満のときは失敗し、シールドも EX ベースも変化しない。
    /// EXベースが1以上なら power 分を EX ベースに与える（シールド枚数は減らない）。
    /// EXベースが無い（0以下）なら、power が 1 以上のときのみシールドを 1 枚破壊する。
    /// </summary>
    /// <param name="hadExBaseLayerAtShieldAttackStart">
    /// このシールド攻撃の解決開始時点で EX ベースが存在していた場合 true。
    /// OnAction 等で EX が 0 になった後にここへ来たとき、シールド破壊に落とさない（攻撃は成立扱いで消費のみ）。
    /// </param>
    public bool TryApplyUnitShieldAttack(PlayerSide defenderSide, int attackerPower, bool hadExBaseLayerAtShieldAttackStart = false)
    {
        PlayerState defender = GetState(defenderSide);
        if (defender.shield <= 0)
        {
            return false;
        }

        int p = Mathf.Max(0, attackerPower);
        if (p <= 0)
        {
            return false;
        }

        if (defender.exBase > 0)
        {
            defender.exBase = Mathf.Max(0, defender.exBase - p);
            return true;
        }

        if (hadExBaseLayerAtShieldAttackStart)
        {
            // EX レイヤーがあったターン内シールド攻撃では、EX が先に 0 になった場合でもシールドは割らない。
            return true;
        }

        DamageShield(defenderSide, 1);
        return true;
    }

    /// <summary>
    /// プレイヤー領域へのダメージを適用する（戦闘のシールド攻撃等）。
    /// EXベースが残っている間はEXベースのみ減少し、シールドは減らさない。
    /// 効果ダメージ（EffectType.Damage → EnemyPlayer 等）は <see cref="BattleGameMain.ApplyEffectDamageToPlayerArea"/> を使用（配備ベース優先）。
    /// </summary>
    public void DamagePlayerArea(PlayerSide targetSide, int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        PlayerState target = GetState(targetSide);
        if (target.exBase > 0)
        {
            target.exBase = Mathf.Max(0, target.exBase - amount);
            return;
        }

        DamageShield(targetSide, amount);
    }

    /// <summary>
    /// EXベースにのみダメージを与える。シールドには流さない。
    /// </summary>
    public void DamageExBaseOnly(PlayerSide targetSide, int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        PlayerState target = GetState(targetSide);
        if (target.exBase <= 0)
        {
            return;
        }

        target.exBase = Mathf.Max(0, target.exBase - amount);
    }

    /// <summary>
    /// 制圧（シールドのみ）。EX ベースが 0 のときだけ実シールドを破壊する。呼び出し側で EX 有無を確認すること。
    /// </summary>
    public int ApplySuppressShieldBreaks(PlayerSide targetSide, int breakCount)
    {
        if (breakCount <= 0)
        {
            return 0;
        }

        PlayerState target = GetState(targetSide);
        if (target.shield <= 0 || target.exBase > 0)
        {
            return 0;
        }

        int maxToBreak = Mathf.Min(breakCount, target.shield);
        if (maxToBreak <= 0)
        {
            return 0;
        }

        DamageShield(targetSide, maxToBreak, simultaneousReveal: maxToBreak > 1);
        return maxToBreak;
    }

    public void SetExBasePoints(PlayerSide side, int points)
    {
        GetState(side).exBase = Mathf.Max(0, points);
    }

    /// <summary>シールド枚数・EX ベース・配備ベースのいずれかで守られているか。</summary>
    public bool HasShieldZoneProtection(PlayerSide side)
    {
        PlayerState state = GetState(side);
        if (state.shield > 0 || state.exBase > 0)
        {
            return true;
        }

        return HasActiveDeployedBase != null && HasActiveDeployedBase(side);
    }

    /// <summary>シールド攻撃ボタンを出すか（相手にシールドエリアの守りがあること。AP0 でも宣言できる）。</summary>
    public bool CanShowUnitShieldAttackOption(PlayerState defender, int attackerPower)
    {
        if (defender == null)
        {
            return false;
        }

        return defender.shield > 0
            || defender.exBase > 0
            || (HasActiveDeployedBase != null && HasActiveDeployedBase(
                defender == Player ? PlayerSide.Player : PlayerSide.Enemy));
    }

    public bool IsDefeated(PlayerSide side)
    {
        return !HasShieldZoneProtection(side);
    }

    public bool IsGameOver(out PlayerSide winner)
    {
        if (IsDefeated(PlayerSide.Player))
        {
            winner = PlayerSide.Enemy;
            return true;
        }

        if (IsDefeated(PlayerSide.Enemy))
        {
            winner = PlayerSide.Player;
            return true;
        }

        winner = PlayerSide.Player;
        return false;
    }

    private void SwitchTurnPlayer()
    {
        CurrentTurnPlayer = CurrentTurnPlayer == PlayerSide.Player ? PlayerSide.Enemy : PlayerSide.Player;
        OnTurnChanged?.Invoke(CurrentTurnPlayer);
    }

    private void GainLevelAndRefreshResource(PlayerState state)
    {
        // 通常は maxLevel までしか上がらない。既に超過している場合は上限へ戻す。
        if (state.level < Config.maxLevel)
        {
            state.level = Mathf.Min(Config.maxLevel, state.level + Config.levelGainPerTurn);
        }
        else if (state.level > Config.maxLevel)
        {
            state.level = Config.maxLevel;
        }

        // EXは自動でResourceに加算しない。レストの EX だけアクティブに戻す。
        if (state.restedExResource > 0)
        {
            int room = Mathf.Max(0, MaxExResource - state.exResource);
            int activate = Mathf.Min(state.restedExResource, room);
            state.exResource += activate;
            state.restedExResource = 0;
        }

        state.resource = state.level;
    }

    private void DrawCards(PlayerState state, int amount)
    {
        int drawAmount = Mathf.Max(0, amount);
        int actualDraw = Mathf.Min(drawAmount, state.deckCount);
        state.handCount += actualDraw;
        state.deckCount -= actualDraw;
    }

    private PlayerState GetState(PlayerSide side)
    {
        return side == PlayerSide.Player ? Player : Enemy;
    }

    private List<ResourceUsageLog> GetCurrentTurnUsageLogs(PlayerSide side)
    {
        return side == PlayerSide.Player
            ? playerCurrentTurnResourceUsageLogs
            : enemyCurrentTurnResourceUsageLogs;
    }
}
