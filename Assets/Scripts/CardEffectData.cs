using System;
using System.Collections.Generic;
using UnityEngine;

public enum EffectTiming
{
    OnPlayed,       // 手札から出した時（召喚時）
    OnTurnStart,    // 自分のターン開始時
    OnTurnEnd,      // 自分のターン終了時
    OnAttack,       // 攻撃する時（ユニット戦など。シールド攻撃の制圧は OnShieldAttack）
    OnShieldAttack, // シールド攻撃のダメージ解決時のみ
    OnBurst,        // シールド破壊公開時。DeployBase で自身をベースゾーンへ配備、Draw 等も可
    OnBaseDeployed, // ベース配備時。AddShieldToHand でゾーン先頭を手札へ
    OnShieldDeployed, // 手札のシールドカードをシールドゾーンに配備したとき
    OnAction,       // 任意アクション（攻撃時/ターン終了時に手札から実行可能）
    OnDestroyed,    // ユニット／カード破壊時（OnUnitDestroyed と同一）
    OnEndOfGame,    // ゲーム終了時
    OnEnemyAttack,  // 敵が攻撃してきた時（防御リアクション用）
    OnMain,         // メインフェイズ中・自分のターンでいつでも実行可能
    OnHandAuto,     // 手札に入った時に自動発動（操作不要）
    OnRest,         // ユニットが REST になった時
    OnPilotMounted, // パイロットをユニットに搭乗した時（ユニット・パイロット双方の timedEffects が対象）
    /// <summary>OnDestroyed の別名（ユニット破壊時）。Inspector / JSON どちらでも指定可。</summary>
    OnUnitDestroyed = OnDestroyed,
    /// <summary>このカードが敵ユニットを破壊した時（キル元ユニット本体＋搭乗パイロットの timedEffects）。</summary>
    OnEnemyUnitDestroyed = 16,
    /// <summary>Look 効果で山札を見た直後（見た枚の中から手札へ加える等の誘発効果用）。</summary>
    OnLook = 17,
    /// <summary>Link 条件を満たすパイロットがユニットに搭乗した時（OnPilotMounted とは別。任意搭乗では発動しない）。</summary>
    OnLink = 18,
    /// <summary>MarkObservedUnit で登録したユニットが監視イベントを起こした時（効果源カードの timedEffects）。</summary>
    OnObservedUnitTrigger = 19,
    /// <summary>
    /// 自分のユニットがカード効果で破壊された時。EffectType.Destroy と効果ダメージ破壊の両方を含む。
    /// 破壊した効果は自分・相手どちらのものでもよいが、破壊されたユニットは自分のものに限る。
    /// 戦闘（攻撃）ダメージ破壊は含まない。盤面にいるこの効果持ちが監視する（破壊された自身も含む）。
    /// </summary>
    OnUnitDestroyedByOwnerEffect = 20,
    /// <summary>
    /// このユニットがダメージで相手のシールドエリアのカード（配備ベース／実シールド／EXベース撃破）を破壊した時。
    /// </summary>
    OnOpponentShieldAreaCardDestroyed = 21,
    /// <summary>
    /// 自分の〔必殺技〕コマンドの【メイン】／【アクション】を発動したとき（場のユニットが監視）。
    /// </summary>
    OnOwnerSpecialMoveCommandActivated = 22,
    /// <summary>
    /// 自分のユニットがバトルゾーンへ配備されたとき（場のユニットが監視）。
    /// 配備されたカードは ObservedCards に載る（例: ObservedCardHasFeature で〔オーブ〕判定）。
    /// </summary>
    OnAllyUnitDeployed = 23,
    /// <summary>
    /// 自分の EX リソースがゲームから除外されたとき（コスト支払いで EX を消費したとき等。場のユニットが監視）。
    /// メイン／アクションいずれの支払いでも誘発する。
    /// </summary>
    OnExResourceRemoved = 24,
    /// <summary>
    /// 自分のユニット（または白の味方ユニット）にパイロットがセットされたとき、場の監視ユニットが効果を解決する。
    /// </summary>
    OnAllyPilotMounted = 25,
    /// <summary>
    /// 自分の他ユニットが攻撃宣言したとき、場の監視ユニット（例: The-O）が効果を解決する。
    /// MountHostUnit に攻撃ユニット、SourceCard に監視ユニットを載せる。
    /// </summary>
    OnAllyUnitAttack = 26,
    /// <summary>
    /// 相手のターン開始時（場のユニットが監視）。
    /// 例: ST11-006 シャンブロの「相手のターン開始時…このターン中シールドエリアの効果ダメージを軽減」。
    /// </summary>
    OnOpponentTurnStart = 27,
    /// <summary>
    /// 自分のユニットが Link 条件を満たしてリンクしたとき、場の監視カード（配備ベース等）が効果を解決する。
    /// 例: ST14-016 グリプス2「味方のユニットがリンクしたとき…相手ユニット AP-1」。
    /// MountHostUnit にリンクしたユニット、MountedPilot に搭乗パイロットを載せる。
    /// </summary>
    OnAllyUnitLinked = 28,
    /// <summary>
    /// ユニットが実際に HP を回復したとき（搭乗パイロット含む）。
    /// 例: GD02-085 フォウ・ムラサメ「このユニットが回復したとき…ドロー」。
    /// MountHostUnit に回復したユニット、SourceCard に効果源（ユニットまたはパイロット）を載せる。
    /// </summary>
    OnUnitRepaired = 29,
    /// <summary>
    /// 自分のユニットが相手のユニットを破壊したとき、場の監視ユニットが効果を解決する。
    /// 破壊したユニットは監視ユニット自身でも他の味方でもよい。
    /// MountHostUnit / DestroyingCard にキル元、SourceCard に監視ユニットを載せる。
    /// 例: GD02-002 ガンダムエピオン「自分のユニットがバトルダメージで相手を破壊したとき…アクティブにする」。
    /// </summary>
    OnAllyEnemyUnitDestroyed = 30,
    /// <summary>
    /// このユニットの AP が相手の効果で減少したとき。
    /// OnAction ではなく、デバフ適用直後に割り込んで解決する（GD02-009 等）。
    /// ターン1回は timed.oncePerTurn。
    /// </summary>
    OnApReducedByOpponentEffect = 31,
    /// <summary>
    /// このユニットが相手の効果ダメージを受けたとき（実 HP 減少時）。
    /// 戦闘ダメージ・自軍効果・無効化された 0 ダメージでは発火しない。ターン1回は timed.oncePerTurn。
    /// </summary>
    OnEffectDamageTakenFromOpponent = 32,
    /// <summary>
    /// 自分の EX リソースが置かれたとき（効果で追加したとき等。場のユニットが監視）。
    /// 返金による戻しは含まない。ターン1回は timed.oncePerTurn。
    /// </summary>
    OnExResourcePlaced = 33,
    /// <summary>
    /// この配備ベースが戦闘ダメージを受けたとき（実 HP 減少時）。
    /// 効果ダメージでは発火しない。ターン1回は timed.oncePerTurn。
    /// </summary>
    OnThisBaseReceivedBattleDamage = 34,
    /// <summary>
    /// このユニットが《ブロッカー》を起動してレストしたとき（搭乗パイロット含む）。
    /// ターン1回は timed.oncePerTurn。
    /// </summary>
    OnBlockerActivated = 35,
    /// <summary>
    /// 相手のターン中、自分のユニットが相手の効果（コマンド／ユニット効果）でレストになったとき。
    /// 配備ベース等の場の監視カードが解決する（GD03-128 ドリテア）。ターン1回は timed.oncePerTurn。
    /// </summary>
    OnAllyUnitRestedByOpponentEffect = 36,
    /// <summary>
    /// 自分のターン中、〔鉄華団〕／〔テイワズ〕の自分のユニットが効果ダメージを受けたとき。
    /// 場の監視カードが解決する（GD03-053 グシオンリベイクフルシティ、GD03-129 ホタルビ）。自軍効果も含む。
    /// ターン1回は timed.oncePerTurn。
    /// </summary>
    OnAllyUnitTookEffectDamage = 37,
    /// <summary>
    /// 自分のターン中、このユニットが効果ダメージを受けたとき（実 HP 減少時）。
    /// 相手・自軍の効果ダメージの両方を含む。戦闘ダメージでは発火しない。
    /// ターン1回は timed.oncePerTurn（GD03-060 CGSモビルワーカー指揮官機）。
    /// </summary>
    OnThisUnitTookEffectDamage = 38,
    /// <summary>
    /// レストのこのユニットが効果でアクティブになったとき（スタートフェイズの立て直しは含まない）。
    /// ユニット本体と搭乗パイロットの timedEffects を解決する（GD03-098 グラハム・エーカー）。
    /// </summary>
    OnThisUnitActivatedByEffect = 39,
    /// <summary>
    /// 自分のターン中、自分のユニットが相手のユニットにバトルダメージを与えたとき。
    /// 場の監視ユニットが解決する（GD03-076 フリーダムガンダム（ミーティア））。
    /// ターン1回は timed.oncePerTurn。与えた相手ユニットを対象にする。
    /// </summary>
    OnAllyDealtBattleDamageToEnemyUnit = 40,
    /// <summary>
    /// 自分のユニットが相手からダメージを受けたとき（戦闘・効果のどちらも。HP が実際に減ったとき）。
    /// ダメージを受けたユニットは MountHostUnit。特徴と「このユニット以外」は発動条件で見る。
    /// GD04-018 ガンダム・ファラクト。
    /// </summary>
    OnAllyUnitDamagedByOpponent = 41,
    /// <summary>
    /// このユニットが相手からダメージを受けるとき（戦闘・効果のどちらも。適用直前）。
    /// そのダメージ量をその場で減らす。持続バフにはしない。自分の効果ダメージでは発火しない。
    /// ターン1回は timed.oncePerTurn。ターンの主は問わない。
    /// GD04-029 ガンダムデュナメス（GNフルシールド）。
    /// </summary>
    OnThisUnitReceivesDamageFromOpponent = 42,
    /// <summary>
    /// このユニットの攻撃が相手ユニットにブロックされたとき、交換ダメージの直前に解決する。
    /// 搭乗パイロットの timedEffects も見る。BattlingEnemyUnit はブロッカー。
    /// GD04-088 トクワン「Lv.4以下の相手にブロックされたとき、このバトル中バトルダメージを受けない」。
    /// </summary>
    OnBlockedByEnemyUnit = 43,
    /// <summary>
    /// 自分のコマンドの【メイン】または【アクション】を発動したとき（場のユニットが監視）。
    /// 〔必殺技〕限定の OnOwnerSpecialMoveCommandActivated とは別。
    /// GD04-066 ユニコーンガンダム（覚醒）。
    /// </summary>
    OnOwnerCommandMainOrActionActivated = 44,
    /// <summary>
    /// 自分のユニット（またはその搭乗パイロット）の効果に①以上支払ったとき。
    /// 搭乗中のパイロットが「このユニット」を参照する。コマンドのコストは含まない。
    /// GD04-100 はユニットを出すコストを含まない。GD04-129 は、ユニット効果でユニットを出すために払ったコストも含む。
    /// ターン1回は timed.oncePerTurn。GD04-100 は辞退しても回数は消費しない。
    /// </summary>
    OnOwnerPaidUnitEffectCost = 45,
}

public enum EffectType
{
    Damage,
    Draw,
    Buff,
    Debuff,
    BlockRedirect,
    /// <summary>制圧。シールド攻撃時のみ。EXあり→通常シールド攻撃に任せる。シールドのみ→実シールドを value 枚破壊。</summary>
    Suppress,
    /// <summary>手札へ移す（value=枚数）。ベース配備時はシールドゾーン先頭＋枚数減算。</summary>
    AddShieldToHand,
    /// <summary>手札のシールドをシールドゾーンへ配備（value=枚数）。</summary>
    DeployShieldFromHand,
    /// <summary>
    /// ベースゾーンへ配備（value=枚数）。
    /// OnBurst 時は破壊された Base カード自身を配備。
    /// deployUnitSource=Trash のときはトラッシュから Base を選んで配備（targetFeature / filterByTargetCardType で絞り込み可）。
    /// </summary>
    DeployBase,
    /// <summary>バトルゾーンのユニットを手札に戻す（バウンス）。value=適用体数上限（0 で対象リスト全員）。</summary>
    Bounce,
    /// <summary>対象ユニットを REST にする。value=適用体数上限（0 で対象リスト全員）。</summary>
    Rest,
    /// <summary>高機動。攻撃時に敵ブロッカーを無視し、ブロックフェイズをスキップして OnAction へ進む。</summary>
    HighMobility,
    /// <summary>
    /// アクティブ攻撃。通常は REST の敵ユニットのみ攻撃可能だが、この効果を持つ攻撃者は ACTIVE な敵ユニットも攻撃できる。
    /// Permanent=カード常時。UntilEndOfTurn/UntilEndOfBattle は解決時に付与。
    /// target=AllyUnit/AllyOtherUnit のときは味方を手動選択して付与（targetFeature で候補絞り込み）。
    /// targetUnitFilterStat 等は「攻撃できる敵」の条件（例: AP≤4）。付与候補の絞り込みには使わない。
    /// </summary>
    AttackActiveEnemyUnit,
    /// <summary>山札の上から value 枚を見る（山札からは取り出さない）。target で自分／相手の山札を指定。</summary>
    Look,
    /// <summary>直前の Look で見た山札の中から value 枚を手札に加える。OnLook 専用。targetFeature / targetFeatureId 必須。</summary>
    AddToHandFromLooked,
    /// <summary>OnLook 専用。手札に加えなかった見た枚を、見た順のまま山札の上に戻す。</summary>
    ReturnLookedRemainderToDeckTop,
    /// <summary>OnLook 専用。手札に加えなかった見た枚をランダムな順で山札の下に送る。</summary>
    ShuffleLookedRemainderToDeckBottom,
    /// <summary>OnLook 専用。残りの見た枚を「山札の上に戻す」か「ランダムで下に送る」かプレイヤーが選ぶ。</summary>
    ChooseLookedRemainderDisposition,
    /// <summary>対象ユニットを破壊する（トラッシュへ）。value=適用体数上限（0 で対象リスト全員）。</summary>
    Destroy,
    /// <summary>山札の上から value 枚をトラッシュに置く。target で自分／相手の山札（SelfPlayer / EnemyPlayer）。観測カードはチェーンコンテキストに追加。</summary>
    MillTopToTrash,
    /// <summary>山札の上から value 枚を除外（EXILE）ゾーンに置く。target は MillTopToTrash と同様。観測カードはチェーンコンテキストに追加。</summary>
    ExileFromDeck,
    /// <summary>トラッシュから value 枚を除外（EXILE）ゾーンに置く。target で自分／相手のトラッシュ（SelfPlayer / EnemyPlayer）。filterByTargetCardType で種類絞り込み可。</summary>
    ExileFromTrash,
    /// <summary>
    /// バトルゾーンへユニットを配備する。deployUnitSource で出所（Token/Hand/Trash）を指定。
    /// value=配備体数（0 以下は 1 体扱い）。target で配備先プレイヤー（SelfPlayer / EnemyPlayer）。
    /// </summary>
    DeployUnit,
    /// <summary>
    /// 味方ユニットに AttackFlg=True を付与する（手動選択可）。
    /// target / targetFeature(s) / filterByTargetCardType で候補を絞り込み。
    /// grantAttackFlagOnlyIfOff=true のとき AttackFlg=False のユニットのみ UI 表示・対象。
    /// value=付与体数上限（0 以下は 1）。
    /// </summary>
    GrantAttackFlag,
    /// <summary>
    /// 手札から value 枚をトラッシュへ捨てる（SelfPlayer / オーナー手札）。
    /// revealDiscardedToOpponent=true で相手に公開。1枚以上は手札選択 UI。
    /// </summary>
    DiscardFromHand,
    /// <summary>REST のユニットを ACTIVE にする（レスト解除）。value=体数上限（0 で対象全員）。</summary>
    Activate,
    /// <summary>対象ユニットがそのターン（UntilEndOfTurn）相手プレイヤー／シールドへ直接攻撃できない。</summary>
    NotDirectAttack,
    /// <summary>OnBurst 時は破壊公開されたカード自身をオーナーの手札へ加える。OnDestroyed 時はトラッシュ経由で自身を手札へ戻す。</summary>
    AddSelfToHand,
    /// <summary>
    /// 手動選択した味方ユニットを監視登録する。observedUnitTriggerKind で監視する行動を指定。
    /// 報酬効果は同一カードの OnObservedUnitTrigger ブロックに記述する。
    /// </summary>
    MarkObservedUnit,
    /// <summary>対象ユニットをオーナーの山札の一番下へ戻す。トークンは消滅。value=体数上限（0 で対象全員）。</summary>
    ReturnUnitToDeckBottom,
    /// <summary>
    /// エフェクトバトル。発動元ユニットが選択した敵ユニットとダメージ交換する。
    /// 攻撃宣言・レスト・攻撃権消費・ブロックは行わない（ダメージステップ相当）。
    /// </summary>
    EffectBattle,
    /// <summary>
    /// 突破（Breach）。敵ユニットを破壊したとき、相手シールドエリアの先頭カードへ value ダメージ
    /// （配備ベース優先、無ければシールド1枚。余剰は溢れない）。
    /// </summary>
    Breach,
    /// <summary>
    /// 対象ユニットの HP を value 回復する（ダメージカウンタ除去。上限超過分は切り捨て）。
    /// 敵ユニット撃破時（戦闘／エフェクトバトル等）の回復にも使用する。
    /// </summary>
    RecoverHp,
    /// <summary>
    /// EXリソースを value 枚追加する（0 以下は 1 枚扱い）。
    /// target で SelfPlayer / EnemyPlayer を指定（未指定・ユニット対象は効果オーナー側）。
    /// 条件付き発動は timed / effect の activationConditions（例: TrashHasFeature）と組み合わせる。
    /// </summary>
    AddExResource,
    /// <summary>
    /// 同一チェーン中に山札からトラッシュへ送ったカード一覧から、条件に合うカードを選んで手札へ加える。
    /// 直前の MillTopToTrash と組み合わせて使う。対象は「その効果で送ったカード」のみ。
    /// </summary>
    AddObservedToHandFromTrash,
    /// <summary>
    /// 敵ユニットが攻撃するとき、可能ならこのユニットを攻撃対象に強制する（挑発）。
    /// Permanent。搭乗パイロット定義ならホストへ適用。
    /// timed.activationConditions でホスト側条件（例: リンク中・REST）、
    /// effectActivationConditions で攻撃者側条件（例: 非リンクユニット）を指定する。
    /// </summary>
    ForceEnemyAttackTarget,
    /// <summary>OnBurst 時は破壊公開されたカード自身をオーナーのシールドゾーンへ配備する。</summary>
    DeploySelfToShield,
    /// <summary>
    /// 効果破壊監視フラグをソースカードに立てる（Axis 等）。
    /// OnUnitDestroyedByOwnerEffect と組み合わせ、以降の OnMain 条件に使う。
    /// </summary>
    ArmOwnerEffectDestroyFlag,
    /// <summary>
    /// 複数の効果枝から1つを選んで発動する（XOR）。
    /// choiceBranches に日本語／英語ラベルと各枝の effects / effectsName を定義する。
    /// </summary>
    ChooseOne,
    /// <summary>
    /// リソースを value 個「レストで置く」（Place rested Resource）。
    /// level を増やし、追加分はレストのため当ターンの利用可能 resource には加えない。
    /// maxLevel を超える分は置けない。次ターン開始のリフレッシュで resource = level となる。0 以下は 1 扱い。
    /// </summary>
    RestResource,
    /// <summary>
    /// トラッシュから value 枚を手札へ加える。
    /// filterByTargetCardType / targetFeature / targetUnitFilterStat（CardData 基準）で候補を絞る。
    /// </summary>
    AddFromTrashToHand,
    /// <summary>
    /// 【メイン】／【アクション】解決後。トラッシュに置かれた発動元カード自身を、
    /// targetFeature 等で絞った味方ユニットへパイロットとしてセットしてもよい（optionalPlayerConfirm）。
    /// OnMain / OnAction チェーン中はスキップし、コマンドがトラッシュへ送られたあとに解決する。
    /// </summary>
    MountSelfFromTrashAsPilot,
    /// <summary>
    /// 搭乗中のカード（パイロット／コマンドパイロット）の【メイン】(OnMain) を、
    /// コスト支払いなし・セット維持のまま発動する。【リンク中】【アタック時】等で使用。
    /// MountSelfFromTrashAsPilot はスキップする。
    /// </summary>
    ActivateMountedCardOnMain,
    /// <summary>
    /// レスト状態の自分のリソースを value 個アクティブにする（利用可能 resource を増やす）。
    /// 0 以下は 1 扱い。アクティブ化可能な枚数（TotalLevel - resource）が足りなければ何もしない。
    /// </summary>
    ActivateResource,
    /// <summary>
    /// バースト元カード自身をバトルゾーンへユニットとして配備する。
    /// deployUnitOverrideAp / deployUnitOverrideHp が 1 以上ならその値でランタイム複製する（印刷値がパイロット用のまま残る）。
    /// 複製後 type=Unit。パイロットとしては扱わない。
    /// </summary>
    DeploySelfAsBattleUnit,
    /// <summary>
    /// 同一チェーンで観測した（直前の DiscardFromHand 等で捨てた）〔必殺技〕コマンドの
    /// 【メイン】をコストなしで発動してよい（optionalPlayerConfirm）。
    /// カードはトラッシュに残したまま解決する。
    /// </summary>
    ActivateObservedSpecialMoveCommandOnMain,
    /// <summary>
    /// 発動元カード自身の【メイン】をコストなしで発動する（バースト「このカードの【メイン】を発動する」等）。
    /// 手札からのコスト支払い・トラッシュ送付は行わない。
    /// </summary>
    ActivateSelfOnMain,
    /// <summary>
    /// 対象ユニットに《先制攻撃》を付与する（UntilEndOfTurn 等）。
    /// 攻撃中はそのユニットが相手より先にダメージを与える。
    /// </summary>
    FirstStrike,
    /// <summary>
    /// 対象ユニットに《突破》value を付与する（UntilEndOfTurn 等）。
    /// 既に突破を持つユニットは requireTargetLacksBreach で除外できる。
    /// </summary>
    GrantBreach,
    /// <summary>
    /// Self のターン終了リペアボーナスを、盤上の〔特徴〕ユニットトークン数×value に再設定する。
    /// filterByTargetCardType=UnitToken / valueCountFeatureId 必須。
    /// </summary>
    SyncTurnEndRepairBonus,
    /// <summary>
    /// OnLook 専用。見たカードから value 枚を選び山札の上に戻す（選んだ順・先頭が一番上）。
    /// 選ばなかった見た枚はオーナーのトラッシュへ置く。
    /// </summary>
    ChooseLookedToDeckTopThenTrashRemainder,
    /// <summary>
    /// OnLook 専用。見た山札から条件に合うユニットを value 体までバトルゾーンへ配備する（コストなし）。
    /// targetFeature / filterByTargetCardType / targetUnitFilterStat で候補を絞る。
    /// deployUnitTriggerOnPlayed で配備時効果を発動できる。Skip 可（してもよい）。
    /// </summary>
    DeployUnitFromLooked,
    /// <summary>
    /// ユニット本体／搭乗パイロットの常時パッシブ（戦闘ダメージ判定）。
    /// または UntilEndOfTurn / UntilEndOfBattle で対象ユニットへ解決時付与（ST03-014 等）。
    /// statTarget=AP（既定）: AP が value 以下の敵からの戦闘ダメージを無効。
    /// statTarget=Level: Lv が value 以下の敵からの戦闘ダメージを無効。
    /// value&lt;0: 閾値なし（相手ユニットからのバトルダメージをすべて無効。GD02-105 等）。
    /// compareTargetStatToSource=true のとき閾値は効果源ユニットの実効 AP（「これの AP 以下」）。
    /// timed.activationConditions に MountedPilot（セット中）等を指定する。
    /// timed.oncePerTurn でターン1回に制限できる（印刷パッシブのみ）。
    /// </summary>
    BattleDamageImmunityFromLowApEnemy,
    /// <summary>
    /// トラッシュから value 枚を選び持ち主の山札に戻してシャッフルする（SelfPlayer / EnemyPlayer）。
    /// filterByTargetCardType 等で候補を絞れる。requireExactExileCount で枚数不足時はスキップ可。
    /// returnFromTrashToDeckBottom=true のときはシャッフルせず山札の一番下へ置く（G007-125 等）。
    /// </summary>
    ReturnFromTrashToDeckAndShuffle,
    /// <summary>
    /// 破壊されたユニットに搭乗していたパイロットをオーナーの手札へ戻す（ユニット本体は破壊のまま）。
    /// OnDestroyed 専用。SendCardToTrash で切り離したパイロットを対象とする。
    /// </summary>
    ReturnMountedPilotToHand,
    /// <summary>
    /// 対象ユニットにターン終了《リペア》value を付与する（UntilEndOfTurn）。
    /// ターン終了時に <see cref="CardController.AddTurnEndRepairBonus"/> 分だけ回復する。
    /// </summary>
    GrantTurnEndRepair,
    /// <summary>
    /// 対象ユニットへ Feature（value=featureId）をランタイム付与する。
    /// 【リンク中】常時パッシブは timed + SourceUnitIsLinked 条件と RefreshDuringLinkFeatureGrants / RefreshDuringLinkSelfStatPassives で維持する。
    /// </summary>
    GrantFeature,
    /// <summary>
    /// このターン、発動者の味方ユニットは相手の効果破壊（EffectType.Destroy）では破壊されない（Kindhearted 等）。
    /// Player / Enemy は独立にシールドを持つ。効果ダメージ・戦闘ダメージによる破壊は対象外。
    /// duration=UntilEndOfTurn。target は SelfPlayer。
    /// </summary>
    PreventAllyDestroyByEnemyEffect,
    /// <summary>
    /// トラッシュ（自分／相手切替 UI）からキーワード持ちユニット1枚を選び、
    /// 発動元ユニットへ AP+1 とそのカードのキーワードをターン終了まで付与する（∀ Gundam 等）。
    /// target=Self。oncePerTurn と組み合わせる。
    /// </summary>
    CopyKeywordsFromTrashUnit,
    /// <summary>
    /// 自分のシールドエリアに EXベースを1つ配備する（出資者等）。
    /// 既存のベース（カード／EX）がある場合は先に除去してから配備する（ベース枠は1つまで）。
    /// value≤0 なら <see cref="ExBaseData.startingPoints"/>（既定3）を上限とし、
    /// その値まで満たす。target=SelfPlayer。
    /// </summary>
    DeployExBase,
    /// <summary>
    /// 配備ベースの常時パッシブ（効果ダメージ判定）。
    /// 味方ユニットが受ける「敵からの効果ダメージ」が value 以下なら無効化する。
    /// targetFeature / targetFeatureId で保護対象ユニットを絞る（例: 〔オーブ〕）。
    /// timed.activationConditions に turnCheck:NotOwnerTurn 等を指定する（Archangel 等）。
    /// ApplyEffect では何もしない（マーカー）。
    /// </summary>
    EffectDamageImmunityFromAmountOrLess,
    /// <summary>
    /// 敵ユニットがこのユニットをアタック先に選べない（ST11-001 / ST11-014 等）。
    /// Permanent=カード常時（timed.activationConditions でホスト側条件）。
    /// UntilEndOfTurn=解決時に対象ユニットへ付与（Action で味方〔Marine〕を選ぶ等）。
    /// </summary>
    CannotBeChosenAsAttackTarget,
    /// <summary>
    /// このターン中、味方シールドエリアのカードが相手から受ける効果ダメージを value 軽減する（ST11-006 等）。
    /// duration=UntilEndOfTurn。target=SelfPlayer。
    /// 相手ターン開始時に条件付きで付与し、そのターン終了時に解除する。
    /// </summary>
    GrantShieldAreaEnemyEffectDamageReduction,
    /// <summary>
    /// 場のユニット常時パッシブ（効果ダメージ判定）。
    /// 条件を満たす味方ユニットが受ける「敵からの効果ダメージ」を無効化する（ST11-002 アッガイ等）。
    /// targetFeature / targetUnitFilterStat（例: HP≤2）で保護対象を絞る。
    /// target=Self かつ対象フィルタなしなら発動元自身のみ（GD02-064 レオパルド等）。
    /// requireDamageSourceIsCommand なら相手コマンド由来の効果ダメージに限る。
    /// timed.activationConditions に turnCheck:NotOwnerTurn + SourceUnitIsRest 等を指定する。
    /// ApplyEffect では何もしない（マーカー）。
    /// </summary>
    AllyEnemyEffectDamageImmunity,
    /// <summary>
    /// 場のユニット常時パッシブ（スタートフェイズのアクティブステップ判定）。
    /// 各相手プレイヤーの、レストの最も Lv が低いユニット（複数可・UnitToken 含む）は、
    /// 相手ターンのスタートフェイズでアクティブにならない（ST14-001 ジ・O 等）。
    /// スタートフェイズの通常アクティブ化のみ阻害。効果による Activate は有効。
    /// Permanent。ApplyEffect では何もしない（マーカー）。
    /// </summary>
    PreventOpponentStartPhaseActiveLowestRestUnits,
    /// <summary>
    /// このバトル中、味方シールドエリアのカード（実シールド／配備ベース／EXベース）が
    /// Lv.value 以下の相手ユニットからダメージを受けない（ST02-013 穏やかな音色等）。
    /// duration=UntilEndOfBattle。シールド攻撃・効果ダメージ双方。
    /// </summary>
    GrantShieldAreaImmunityFromEnemyUnitLevelOrLess,
    /// <summary>
    /// OnLook 専用。見たカードから value 枚を選び山札の上に戻す（選んだ順・先頭が一番上）。
    /// 選ばなかった見た枚は山札の下へ戻す（ST02-015 聖ガブリエル学園等）。
    /// </summary>
    ChooseLookedToDeckTopThenBottomRemainder,
    /// <summary>
    /// 配備ベース常時パッシブ（ダメージ判定のみ。ApplyEffect では何もしない）。
    /// レストかつ targetFeature（例: 〔CB〕）の味方ユニットがいる間、
    /// このベースはユニットトークン以外の Lv.value 以下の相手ユニットからダメージを受けない
    /// （ST07-015 プトレマイオス等）。実シールド／EXベースは対象外。
    /// deployedBaseImmunityIncludesUnitTokens でトークンも含め、
    /// deployedBaseImmunityBattleDamageOnly でバトルダメージだけにする（GD04-123 ア・バオア・クー）。
    /// </summary>
    ThisDeployedBaseImmunityFromEnemyNonTokenUnitLevelOrLess,
    /// <summary>
    /// 手札から value 枚を選び相手に公開して山札の一番下へ戻す（ST08-006 ペーネロペー等）。
    /// targetFeature / filterByTargetCardType で候補を絞る。
    /// abortRemainingChainOnSkip で「そうしたなら」後続（ドロー等）を打ち切る。
    /// </summary>
    ReturnFromHandToDeckBottom,
    /// <summary>
    /// 選んだユニットは、次のそのユニットのオーナースタートフェイズでアクティブにならない（ST08-009 等）。
    /// 【配備時】等で RestEnemyUnit + Lv 条件と組み合わせる。スタートフェイズの通常アクティブ化のみ阻害。
    /// 効果による Activate は有効。UntilEndOfTurn では消さない（次の相手スタートまで残す）。
    /// </summary>
    PreventNextStartPhaseActive,
    /// <summary>
    /// 手動選択した味方ユニット／配備ベースへ、このユニットが受ける戦闘ダメージをこのバトル中リダイレクトする
    /// （GD06-018 等）。duration=UntilEndOfBattle。効果ダメージは対象外。
    /// </summary>
    RedirectIncomingBattleDamage,
    /// <summary>
    /// フィールド上にある限り、味方の指定特徴カードが敵ユニットへ与えるダメージを value 増加する
    /// （GD06-033 〔エゥーゴ〕+1 等）。targetFeatureId で特徴を指定。ApplyEffect はマーカーのみ。
    /// </summary>
    IncreaseAllyFeatureDamageToEnemyUnits,
    /// <summary>
    /// 【リンク中】かつレストの間、味方配備ベースは、このユニット以下の Lv の相手ユニットからダメージを受けない
    /// （GD06-098 デュオ・マックスウェル等）。ApplyEffect はマーカーのみ。ダメージ判定で参照する。
    /// </summary>
    FriendlyBasesImmunityFromEnemyUnitsLevelOrLessThanThisUnit,
    /// <summary>
    /// OnLook 専用。見た山札から条件に合うパイロットを value 枚まで、発動元ユニットへセットしてもよい。
    /// 残りは後続の ShuffleLookedRemainderToDeckBottom 等で処理する。
    /// </summary>
    MountPilotFromLooked,
    /// <summary>
    /// 発動元ユニットに「ターン終了時、自分のリソースを value 個アクティブにする」を付与する。
    /// duration=UntilEndOfTurn。そのターン終了処理で解決し、付与分は解除する。
    /// </summary>
    GrantTurnEndActivateResource,
    /// <summary>
    /// OnLook 専用。見た残りをトラッシュへ置く。
    /// AddToHandFromLooked 等で手札に加えた枚は対象外。
    /// </summary>
    TrashLookedRemainder,
    /// <summary>
    /// 相手プレイヤーの配備ベース（および EX ベース層）を破壊する。
    /// 対象選択は不要。1v1 では相手1人のベースを破壊する。
    /// </summary>
    DestroyEnemyDeployedBase,
    /// <summary>
    /// 搭乗中のカード（パイロット／コマンドパイロット）の【アクション】(OnAction) を、
    /// コスト支払いなし・セット維持のまま発動する。【リンク中】【アタック時】等で使用。
    /// MountSelfFromTrashAsPilot はスキップする。
    /// </summary>
    ActivateMountedCardOnAction,
    /// <summary>
    /// このバトル中、味方シールドエリアのカードが AP.value 以下の相手ユニットからダメージを受けない
    /// （GD06-106 Presence Detected 等）。duration=UntilEndOfBattle。
    /// </summary>
    GrantShieldAreaImmunityFromEnemyUnitApOrLess,
    /// <summary>
    /// 【リンク中】パッシブ。相手は、相手の効果（EffectType.Activate）で相手ユニットをアクティブにできない
    /// （GD06-037 レギンレイズ・ジュリア等）。ApplyEffect はマーカーのみ。
    /// </summary>
    PreventEnemyActivateByEnemyEffectsDuringPair,
    /// <summary>
    /// トラッシュにあるこのカードの印刷 Lv / Cost を value 下げる（GD06-050 レジェンド等）。
    /// statTarget=Cost ならコストのみ（GD03-058 ファルシア）。Level なら Lv のみ。
    /// 未指定 / Both は Lv と Cost の両方。timed.activationConditions を満たすときのみ。
    /// コスト支払い配備の判定・消費で参照する。ApplyEffect はマーカーのみ。
    /// </summary>
    ModifyTrashPrintedCostAndLevel,
    /// <summary>
    /// 【配備時】等。手札のパイロットを value 枚まで発動元ユニットへセットしてもよい。
    /// filterByTargetCardType / targetFeature で絞り込み。キャンセル可（してもよい）。
    /// 搭乗コストは支払わない。
    /// </summary>
    MountPilotFromHand,
    /// <summary>
    /// 常時。相手のターン中、このユニットとバトルしている相手ユニットは《先制攻撃》を得る
    /// （GD02-073 等）。ApplyEffect はマーカーのみ。戦闘時に再評価する。
    /// </summary>
    GrantFirstStrikeToBattlingEnemyDuringOpponentTurn,
    /// <summary>
    /// このユニットがレストの間、味方のシールドカードは相手ユニットからのバトルダメージを受けない
    /// （GD03-070 フリーダムガンダム）。配備ベース／EXベースは対象外。ApplyEffect はマーカーのみ。
    /// </summary>
    AllyShieldsImmunityFromEnemyUnitBattleDamageWhileRested,
    /// <summary>
    /// 【常時】自分のユニットの効果で自分のベースをレストにするとき、かわりにこのユニットをレストにしてもよい
    /// （GD03-079 Gディフェンサー）。ApplyEffect はマーカーのみ。Rest 解決時に割り込む。
    /// </summary>
    ReplaceFriendlyBaseRestWithSelf,
    /// <summary>
    /// 【常時】このユニットは、targetFeatures のいずれかを持つ自分のユニットが配備されたターン中しかアタックできない
    /// （GD03-081 AEUイナクト（デモカラー）：〔超大国群〕／〔国連〕）。ApplyEffect はマーカーのみ。
    /// </summary>
    CanOnlyAttackIfOwnerDeployedTargetFeatureUnitThisTurn,
    /// <summary>
    /// 対象ユニットにこのターン中《ブロッカー》を付与する（GD03-118 能力の覚醒等）。
    /// duration=UntilEndOfTurn。ランタイムは <see cref="CardController.GrantBlockerUntilEndOfTurn"/>。
    /// </summary>
    GrantBlockerUntilEndOfTurn,
    /// <summary>
    /// いま解決中の相手ダメージを value 減らす（0 以下は 1）。
    /// OnThisUnitReceivesDamageFromOpponent の適用直前だけ使う。バフは残さない。
    /// </summary>
    ReduceResolvingDamage,
    /// <summary>
    /// このユニットが次に受けるバトルダメージを value 軽減する（このターン中、1回だけ）。
    /// 効果ダメージには使わない。ターン終了で未使用分は消える。
    /// GD07-020 ガンダムAGE-3ノーマル。
    /// </summary>
    GrantNextBattleDamageReduction,
    /// <summary>
    /// このユニットにセットされているパイロットを、選んだ味方ユニットへ付け替える。
    /// targetFeature / targetCardNameExcludes / パイロット未セットで候補を絞る。
    /// 移動先の【セット時】【リンク】は解決する。カードのプレイ扱いにはしない。
    /// </summary>
    MovePairedPilotToUnit,
    /// <summary>
    /// 【アタック時】トラッシュの〔必殺技〕コマンド1枚を選んで【メイン】（無ければ【アクション】）を発動し、
    /// その後そのカードをトラッシュから除外する（GD07-074 バーニングガンダム）。キャンセル可。
    /// </summary>
    ActivateTrashSpecialMoveThenExile,
    /// <summary>
    /// 【リンク中】常時。ユニットトークン以外で、現在Lvが value 以下のユニットはレストで配備される。
    /// 味方・相手のどちらが配備しても適用する。ApplyEffect はマーカーのみ。
    /// GD04-022 キケロガ（MS形態）（GQ）。
    /// </summary>
    ForceNonTokenLowLevelUnitsDeployRested,
    /// <summary>
    /// 対象ユニットが次に受けるダメージを value 軽減する（このターン中、1回だけ）。
    /// 戦闘ダメージと効果ダメージの両方に使う。ターン終了で未使用分は消える。
    /// GD04-093 レイ・ザ・バレル。
    /// </summary>
    GrantNextIncomingDamageReduction,
    /// <summary>
    /// 対象ユニットに、このターン中【アタック時】相手ユニット1体へ1ダメージを付与する。
    /// GD07-098 刹那・F・セイエイの【セット時】。
    /// </summary>
    GrantAttackDeal1UntilEndOfTurn,
    /// <summary>
    /// 対象ユニットに、このターン中「このユニットがアタックしている間、ダメージを受けている相手ユニットは《ブロッカー》を発動できない」を付与する。
    /// GD07-039 ダブルオーガンダムの【リンク時】。
    /// </summary>
    GrantDamagedEnemyBlockerLockUntilEndOfTurn
}

/// <summary><see cref="EffectType.ChooseOne"/> の選択肢1本。</summary>
[Serializable]
public class EffectChoiceBranch
{
    [Tooltip("選択肢の日本語文言（UI 表示）。")]
    public string labelJa;

    [Tooltip("選択肢の英語文言（UI 表示）。")]
    public string labelEn;

    [Tooltip("設定時は named_effect_master.json のプリセット。空なら effects を使用。")]
    public string effectsName;

    [Tooltip("effectsName が空のときのインライン効果。")]
    public EffectData[] effects = Array.Empty<EffectData>();
}

/// <summary><see cref="EffectChoiceBranch"/> の解決ヘルパー。</summary>
public static class EffectChoiceBranchExtensions
{
    public static IReadOnlyList<EffectData> GetResolvedEffects(this EffectChoiceBranch branch)
    {
        if (branch == null)
        {
            return Array.Empty<EffectData>();
        }

        if (!string.IsNullOrWhiteSpace(branch.effectsName))
        {
            IReadOnlyList<EffectData> named = NamedEffectSetRegistry.GetEffects(branch.effectsName.Trim());
            if (named != null && named.Count > 0)
            {
                return named;
            }
        }

        if (branch.effects == null || branch.effects.Length == 0)
        {
            return Array.Empty<EffectData>();
        }

        List<EffectData> list = new List<EffectData>(branch.effects.Length);
        for (int i = 0; i < branch.effects.Length; i++)
        {
            if (branch.effects[i] != null)
            {
                list.Add(branch.effects[i]);
            }
        }

        return list;
    }

    public static string GetDisplayLabelJa(this EffectChoiceBranch branch)
    {
        if (branch == null)
        {
            return string.Empty;
        }

        return string.IsNullOrWhiteSpace(branch.labelJa) ? branch.labelEn : branch.labelJa;
    }

    public static string GetDisplayLabelEn(this EffectChoiceBranch branch)
    {
        if (branch == null)
        {
            return string.Empty;
        }

        return string.IsNullOrWhiteSpace(branch.labelEn) ? branch.labelJa : branch.labelEn;
    }
}

/// <summary><see cref="EffectType.DeployUnit"/> の配備元ゾーン。</summary>
public enum DeployUnitSource
{
    /// <summary>カード ID から新規生成（ユニットトークン等）。deployCardId 必須。</summary>
    Token = 0,
    /// <summary>手札のユニットをバトルゾーンへ配備（リソース支払いなし）。</summary>
    Hand = 1,
    /// <summary>トラッシュのユニットをバトルゾーンへ配備（トラッシュから除去）。</summary>
    Trash = 2,
}

public enum TargetType
{
    Self,
    /// <summary>味方バトルゾーンの生存ユニット1体（自身または他味方のいずれか。手動選択で1体のみ）。</summary>
    AllyUnit,
    EnemyUnit,
    AllyAllUnits,
    EnemyAllUnits,
    SelfPlayer,
    EnemyPlayer,
    /// <summary>相手バトルゾーンの REST ユニットのみ（ACTIVE は対象外）。既存 target 数値互換のため末尾に追加。</summary>
    RestEnemyUnit,
    /// <summary>味方バトルゾーンの生存ユニット（効果の発動元カード自身は対象外）。</summary>
    AllyOtherUnit,
    /// <summary>味方バトルゾーンの生存ユニットトークン。</summary>
    TokenUnit,
    /// <summary>相手バトルゾーンの生存ユニットトークン。</summary>
    EnemyTokenUnit,
    /// <summary>味方・相手どちらでもよい生存ユニット1体（手動選択）。</summary>
    AnyUnit
}

/// <summary><see cref="EffectType"/> のヘルパー。</summary>
public static class EffectTypeExtensions
{
    /// <summary>value が適用体数上限として使われ、効果量 0 でも解決するタイプ。</summary>
    public static bool UsesTargetCountValue(this EffectType type)
    {
        return type == EffectType.Bounce
            || type == EffectType.Rest
            || type == EffectType.Activate
            || type == EffectType.Destroy
            || type == EffectType.ReturnUnitToDeckBottom;
    }

    /// <summary>対象ユニットの手動選択 UI が必要なタイプ。</summary>
    public static bool RequiresManualUnitSelection(this EffectType type)
    {
        return type == EffectType.Bounce
            || type == EffectType.Rest
            || type == EffectType.Activate
            || type == EffectType.Destroy
            || type == EffectType.GrantAttackFlag
            || type == EffectType.MarkObservedUnit
            || type == EffectType.EffectBattle
            || type == EffectType.FirstStrike
            || type == EffectType.HighMobility
            || type == EffectType.GrantBreach
            || type == EffectType.GrantTurnEndRepair
            || type == EffectType.BattleDamageImmunityFromLowApEnemy
            || type == EffectType.Debuff
            || type == EffectType.Buff
            || type == EffectType.Damage
            || type == EffectType.RecoverHp
            || type == EffectType.CannotBeChosenAsAttackTarget
            || type == EffectType.PreventNextStartPhaseActive
            || type == EffectType.RedirectIncomingBattleDamage
            || type == EffectType.GrantBlockerUntilEndOfTurn
            || type == EffectType.MovePairedPilotToUnit;
    }

    /// <summary>手札から対象を選ぶ UI が必要なタイプ。</summary>
    public static bool RequiresManualHandSelection(this EffectType type)
    {
        return type == EffectType.DiscardFromHand
            || type == EffectType.ReturnFromHandToDeckBottom
            || type == EffectType.MountPilotFromHand;
    }
}

/// <summary><see cref="TargetType"/> の判定ヘルパー。</summary>
public static class EffectTargetTypeExtensions
{
    public static bool IsOpponentUnitTarget(this TargetType targetType)
    {
        return targetType == TargetType.EnemyUnit
            || targetType == TargetType.EnemyAllUnits
            || targetType == TargetType.RestEnemyUnit
            || targetType == TargetType.EnemyTokenUnit;
    }

    /// <summary>1体選択 UI が必要な相手ユニット対象（REST 限定含む）。</summary>
    public static bool IsSingleOpponentUnitPickTarget(this TargetType targetType)
    {
        return targetType == TargetType.EnemyUnit
            || targetType == TargetType.RestEnemyUnit;
    }

    /// <summary>味方ユニット1体を選ぶ対象（自身を含む／含まない）。</summary>
    public static bool IsAllyUnitPickTarget(this TargetType targetType)
    {
        return targetType == TargetType.AllyUnit
            || targetType == TargetType.AllyOtherUnit;
    }

    /// <summary>味方・敵を問わずユニット1体を選ぶ対象。</summary>
    public static bool IsAnyUnitPickTarget(this TargetType targetType)
    {
        return targetType == TargetType.AnyUnit;
    }
}

/// <summary>MarkObservedUnit で監視するユニットの行動種別。報酬は OnObservedUnitTrigger と observedUnitTriggerKind で対応付ける。</summary>
public enum ObservedUnitTriggerKind
{
    /// <summary>未指定（Mark 時は EnemyUnitDestroyed 扱い）。</summary>
    Unset = -1,
    /// <summary>監視ユニットが敵ユニットを破壊した時。</summary>
    EnemyUnitDestroyed = 0,
    /// <summary>監視ユニットがシールドを破壊した時。</summary>
    ShieldDestroyed = 1,
    /// <summary>監視ユニットが配備ベースを破壊した時。</summary>
    BaseDestroyed = 2,
    /// <summary>監視ユニットが EX ベースを 0 にした時。</summary>
    ExBaseDestroyed = 3,
    /// <summary>監視ユニットが敵ユニットへバトルダメージを与えた時（撃破は不要）。</summary>
    DealtBattleDamageToEnemyUnit = 4,
}

public enum EffectSelectionMode
{
    /// <summary>未指定。target の定義どおり自動解決（選択 UI なし）。</summary>
    Unset = -1,
    AttackedTargetOnly,
    /// <summary>対象候補から1体を選択する（味方/敵どちらにも使用）。</summary>
    SelectSingle = 1,
    /// <summary>旧名称互換。挙動は SelectSingle と同一。</summary>
    SelectSingleEnemyUnit,
    SelectMultipleEnemyUnits,
    /// <summary>直前の手動選択で選んだユニットに効果を適用（チェーン2段目以降用）。</summary>
    UsePriorChainPickedTarget = 4,
    /// <summary>対象候補から複数体を選択する（味方/敵どちらにも使用）。</summary>
    SelectMultipleUnits = 5
}

/// <summary><see cref="EffectSelectionMode"/> の選択 UI ヘルパー。</summary>
public static class EffectSelectionModeExtensions
{
    /// <summary>1体選んだら即確定するモード（SelectSingle / SelectSingleEnemyUnit）。</summary>
    public static bool IsImmediateSinglePick(this EffectSelectionMode mode)
    {
        return mode == EffectSelectionMode.SelectSingle
            || mode == EffectSelectionMode.SelectSingleEnemyUnit;
    }

    /// <summary>プレイヤーがユニットを選ぶ UI が必要なモード。</summary>
    public static bool RequiresManualUnitPick(this EffectSelectionMode mode)
    {
        return mode == EffectSelectionMode.SelectSingle
            || mode == EffectSelectionMode.SelectSingleEnemyUnit
            || mode == EffectSelectionMode.SelectMultipleEnemyUnits
            || mode == EffectSelectionMode.SelectMultipleUnits;
    }

    /// <summary>複数体を選んで OK で確定するモード。</summary>
    public static bool IsMultipleUnitPickMode(this EffectSelectionMode mode)
    {
        return mode == EffectSelectionMode.SelectMultipleEnemyUnits
            || mode == EffectSelectionMode.SelectMultipleUnits;
    }

    /// <summary>攻撃対象ユニットにだけ効果を当てるモード。</summary>
    public static bool IsAttackedTargetOnlyMode(this EffectSelectionMode mode)
    {
        return mode == EffectSelectionMode.AttackedTargetOnly;
    }

    public static bool IsUsePriorChainPickedTargetMode(this EffectSelectionMode mode)
    {
        return mode == EffectSelectionMode.UsePriorChainPickedTarget;
    }
}

public enum EffectStatTarget
{
    AP,
    HP,
    Cost,
    Level,
    Both,
    /// <summary>
    /// 戦闘ダメージ以外の効果ダメージ量への補正（Buff/Debuff で付与。対象カード自身が受ける効果ダメージのみ）。
    /// 負値（軽減）は「相手から」の効果ダメージにのみ適用する（シルヴァ・バレト / リディ・マーセナス等）。
    /// </summary>
    EffectDamage,
    /// <summary>効果ダメージを完全無効化（Buff で付与。対象カード自身が受ける効果ダメージのみ0）。</summary>
    EffectDamageImmunity,
    /// <summary>
    /// 受けるダメージ軽減（Buff で付与。value=軽減量）。
    /// 戦闘ダメージ・効果ダメージの両方に適用（ApplyDamage 時）。UntilEndOfTurn 等と組み合わせる。
    /// </summary>
    IncomingDamageReduction,
    /// <summary>
    /// 相手ユニットからのバトルダメージ軽減（Buff。value=軽減量）。
    /// 効果ダメージには適用しない（ST11-012 ロニ・ガーベイ等）。
    /// </summary>
    BattleDamageFromEnemyUnitReduction,
    /// <summary>
    /// 次に受けるダメージの軽減予約。戦闘・効果のどちらも1回だけ減らす。
    /// GD04-093 レイ・ザ・バレル。オンライン同期でも使う。
    /// </summary>
    NextIncomingDamageReduction
}

/// <summary>バウンス等の対象ユニット絞り込みに使うステータス（実効値で比較）。</summary>
public enum EffectTargetUnitFilterStat
{
    /// <summary>未指定（ステータス条件なし）。</summary>
    Unset = -1,
    AP = 0,
    HP = 1,
    Cost = 2,
    Level = 3
}

public enum EffectDuration
{
    Permanent,
    UntilEndOfTurn,
    UntilEndOfBattle
}

/// <summary>発動条件で参照する盤面・手札の領域。</summary>
public enum EffectBoardSide
{
    /// <summary>未指定（判定をスキップ）。</summary>
    Unset = -1,
    OwnerBattleZone,
    OpponentBattleZone,
    OwnerHand,
    OpponentHand,
    /// <summary>ソースオーナーのトラッシュ。</summary>
    OwnerTrash,
    /// <summary>相手側のトラッシュ。</summary>
    OpponentTrash
}

public enum EffectActivationCheckKind
{
    /// <summary>未指定（判定をスキップ）。</summary>
    Unset = -1,
    /// <summary>Feature を持つカードが minimumCount 枚以上いる（主にユニット想定）。</summary>
    HasFeature,
    /// <summary>生存ユニットが minimumCount 体以上いる。</summary>
    UnitCountAtLeast,
    /// <summary>指定ゾーンのユニットのレベル（CardData.level）を集計して compareValue と比較。</summary>
    UnitLevelOnField,
    /// <summary>
    /// CardData.level が compareValue と一致する生存ユニットの体数を数え、
    /// unitCountCompareOp で unitCountThreshold と比較（例: LV6が0体 → Equal + threshold 0）。
    /// </summary>
    CountUnitsAtExactLevel,
    /// <summary>
    /// 搭乗先ユニットに載っているパイロットを参照（OnPilotMounted 推奨）。
    /// boardSide 未指定時は MountHostUnit（搭乗イベントのホスト）のパイロットのみ。
    /// boardSide 指定時はそのゾーン内で条件を満たす搭乗ユニットが minimumCount 体以上。
    /// feature / pilotCardId で絞り込み。
    /// compareValue + compareOp で搭乗パイロットの実効レベル（CurrentLevel）を比較（例: 4 以上 → compareValue=4, GreaterOrEqual）。
    /// </summary>
    MountedPilot,
    /// <summary>効果の発動元カード（SourceCard）の実効 AP/HP/Lv/Cost を compareOp + compareValue と比較。boardSide は不要。</summary>
    SourceUnitStat,
    /// <summary>指定ゾーン内の生存ユニットのいずれか1体が、実効 AP/HP/Lv/Cost 条件を満たす。</summary>
    UnitStatOnField,
    /// <summary>
    /// 直前チェーンで観測したカード（MillTopToTrash 等）のうち、
    /// features / featureIds のいずれか（OR）を持つ枚数が minimumCount 以上。
    /// </summary>
    ObservedCardHasFeature,
    /// <summary>
    /// 直前チェーンで観測したカードのうち、observedCardType と一致する枚数が minimumCount 以上。
    /// 例: 除外したカードがパイロットならダメージ、など。
    /// </summary>
    ObservedCardIsType,
    /// <summary>
    /// 指定トラッシュ（boardSide 未指定時はオーナーのトラッシュ）に、
    /// observedCardType と一致するカードが minimumCount 枚以上ある。
    /// </summary>
    TrashHasCardType,
    /// <summary>
    /// 指定トラッシュに trashCardId（未設定時は pilotCardId）のカードが minimumCount 枚以上ある。
    /// </summary>
    TrashHasCardId,
    /// <summary>
    /// 指定トラッシュに trashCardId のカードが minimumCount 枚未満（0 枚＝未存在）。
    /// </summary>
    TrashLacksCardId,
    /// <summary>
    /// 指定ゾーン（OwnerBattleZone 等）の生存ユニット体数を unitCountThreshold と unitCountCompareOp で比較。
    /// 例: 0 体 → Equal + threshold 0、2 体以上 → GreaterOrEqual + threshold 2。
    /// </summary>
    CompareFieldUnitCount,
    /// <summary>
    /// 攻撃ユニット（OnAttack 時は搭乗ホスト優先）がダメージを受けている（現在 HP &lt; 最大 HP）。
    /// </summary>
    SourceUnitDamaged,
    /// <summary>
    /// 同一チェーン内の直前のダメージ効果で、少なくとも1体をダメージ対象として解決した。
    /// 実ダメージ量は問わない（無効化・軽減で0でも可）。相手選択後の条件付き自傷などに使用。
    /// </summary>
    PriorChainDealtDamage,
    /// <summary>
    /// 指定トラッシュに、features / featureIds のいずれか（OR）を持つカードが minimumCount 枚以上ある。
    /// </summary>
    TrashHasFeature,
    /// <summary>
    /// このカードを破壊したカード（DestroyedBy）が、features / featureIds のいずれか（OR）を持つ。
    /// 破壊元ユニットに搭乗パイロットがいる場合、パイロット側の Feature でも可。
    /// destroyedByOwnerRelation で味方のみ / 敵のみ / 両方を指定可能。
    /// </summary>
    DestroyedByHasFeature,
    /// <summary>
    /// ソースユニットがリンク中（搭乗パイロットが Link 条件を満たす）。
    /// SourceCard がパイロットなら MountedUnit / MountHostUnit を参照。
    /// </summary>
    SourceUnitIsLinked,
    /// <summary>
    /// ソースユニットがリンクしていない（搭乗なし、または Link 条件を満たさない）。
    /// 攻撃者フィルタ（例: 「リンクユニット以外」）に再利用する。
    /// </summary>
    SourceUnitIsNotLinked,
    /// <summary>ソースユニットが REST 状態。</summary>
    SourceUnitIsRest,
    /// <summary>
    /// ソースカードに「自分のユニットが自分の効果で破壊された」監視フラグが立っている。
    /// Axis 等: 配備前の同種破壊も対戦履歴経由でアームされ、この条件を満たす。
    /// </summary>
    SourceHasOwnerEffectDestroyArmed,
    /// <summary>ソース（ユニットまたは Base）が ACTIVE（非 REST）。</summary>
    SourceUnitIsNotRest,
    /// <summary>
    /// 破壊した効果のオーナーがソース（監視カード）と同じ陣営（自分の効果で破壊）。
    /// EffectActivationContext.DestroyingCardOwner を参照。
    /// </summary>
    DestroyingOwnerIsAlly,
    /// <summary>
    /// ソースカード（ユニット等）が features / featureIds のいずれか（OR）を持つ。
    /// パイロットの「このユニットが〔特徴〕の間」条件（搭乗ホストを Source にして評価）に使用。
    /// </summary>
    SourceHasFeature,
    /// <summary>
    /// ユニット戦闘ダメージ（ユニット対ユニット／ブロック戦闘）で破壊したときのみ。
    /// EffectActivationContext.DestroyedByBattleDamage を参照。
    /// </summary>
    DestroyedByBattleDamage,
    /// <summary>
    /// このターン中に、自分が〔必殺技〕コマンドの【メイン】／【アクション】を発動済み。
    /// </summary>
    OwnerActivatedSpecialMoveCommandThisTurn,
    /// <summary>
    /// オーナーのバトルゾーンに、cardNameContains（部分一致・大小無視）をカード名に含む
    /// 生存ユニットが minimumCount 体以上いる。
    /// </summary>
    OwnerBattleUnitNameContains,
    /// <summary>
    /// オーナーのバトルゾーンに、リンク中かつ features / featureIds のいずれか（OR）を持つ
    /// 生存ユニットが minimumCount 体以上いる。
    /// </summary>
    OwnerHasLinkedUnitWithFeature,
    /// <summary>
    /// 指定トラッシュ（boardSide 未指定時はオーナー）に、compareValue の色（CardColor）のカードが
    /// minimumCount 枚以上ある。
    /// </summary>
    TrashHasColor,
    /// <summary>
    /// オーナーのシールドエリアにベースがある（配備ベースカード、または EX ベース）。
    /// compareOp が Equal のとき compareValue を CardColor として配備ベースカードの色を限定する（白ベースなら White=5。EX は色なしのため対象外）。
    /// </summary>
    OwnerHasDeployedBase,
    /// <summary>発動元ユニットが今回トラッシュから配備された。</summary>
    SourceDeployedFromTrash,
    /// <summary>
    /// OnAttack 時、このユニットが敵ユニット（シールド攻撃ではない）を攻撃対象にしている。
    /// ブロックで対象が変わっても、最終的な対戦相手が敵ユニットなら真。
    /// </summary>
    SourceAttackingEnemyUnit,
    /// <summary>
    /// OnEnemyUnitDestroyed 時、破壊されたユニットがリンク中だった（搭乗パイロットが Link 条件を満たす）。
    /// EffectActivationContext.DestroyedUnitWasLinked を参照。
    /// </summary>
    DestroyedUnitIsLinked,
    /// <summary>
    /// OnAttack 時、このユニットが相手プレイヤー（シールド／プレイヤー攻撃）を攻撃対象にしている。
    /// 宣言時点でシールド攻撃なら真（その後ブロックされても、宣言時評価の効果は既に付与済み）。
    /// </summary>
    SourceAttackingEnemyPlayer,
    /// <summary>
    /// 現在バトル中の相手ユニットの実効 AP/HP/Lv/Cost を compareOp + compareValue と比較。
    /// EffectActivationContext.BattlingEnemyUnit を参照（ブロック後の最終対戦相手）。
    /// </summary>
    BattlingEnemyUnitStat,
    /// <summary>ソースユニット（搭乗ホスト）が《突破》1以上を持つ。</summary>
    SourceHasBreach,
    /// <summary>
    /// 搭乗ホスト（パイロット効果時）またはソースユニットが《リペア》を持つ。
    /// MountHostUnit / SourceCard の isRepair・付与リペア・リンク中リペア・搭乗パイロット付与を含む。
    /// </summary>
    SourceMountHostHasRepair,
    /// <summary>
    /// ソースユニット（搭乗ホスト）の色が compareValue の CardColor と一致する。
    /// パイロットの「このユニットが〔色〕の間」条件（搭乗ホストを Source にして評価）に使用。
    /// </summary>
    SourceUnitIsColor,
    /// <summary>
    /// OnAllyPilotMounted 時、MountHostUnit が SourceCard（監視ユニット）自身、
    /// または白の味方ユニットである。
    /// </summary>
    MountHostIsSelfOrOwnerWhiteUnit,
    /// <summary>
    /// 相手の手札枚数を unitCountThreshold と unitCountCompareOp で比較（例: 8 枚以上）。
    /// boardSide は不要（常に OpponentHand）。
    /// </summary>
    OpponentHandCountAtLeast,
    /// <summary>
    /// オーナーのバトルゾーンにリンク中の生存ユニットが minimumCount 体以上いる。
    /// Feature 指定は不要（任意のリンクユニット）。
    /// </summary>
    OwnerHasLinkedUnit,
    /// <summary>
    /// オーナーの TotalLevel（level + exResource）を compareOp + compareValue と比較。
    /// 「あなたが Lv.7 以上」等のプレイヤーレベル条件用。
    /// </summary>
    OwnerTotalLevel,
    /// <summary>
    /// ユニット戦闘ダメージ以外（効果ダメージ等）で敵ユニットを破壊したとき。
    /// EffectActivationContext.DestroyedByEffectDamage を参照。
    /// </summary>
    DestroyedByEffectDamage,
    /// <summary>
    /// 指定トラッシュに cardNameContains（部分一致）を含むカードが minimumCount 枚以上ある。
    /// </summary>
    TrashHasCardNameContains,
    /// <summary>
    /// 直前チェーンで選択したユニットが features / featureIds のいずれか（OR）を持つ。
    /// </summary>
    PriorChainPickedHasFeature,
    /// <summary>
    /// オーナーの EX リソース枚数を compareOp + compareValue と比較。
    /// 例: EX が 0 → Equal + compareValue 0（スレッタ等）。
    /// </summary>
    OwnerExResource,
    /// <summary>
    /// 指定ゾーンの REST 状態の生存ユニットが minimumCount 体以上いる。
    /// 例: 相手に REST ユニットがいる間、制圧を得る。
    /// </summary>
    RestedUnitCountAtLeast,
    /// <summary>
    /// 指定ゾーンの生存ユニットトークン体数を unitCountThreshold と unitCountCompareOp で比較。
    /// feature / featureId / features / featureIds 指定時は、その Feature を持つトークンのみ数える。
    /// 例: 〔地球連合〕ユニットトークンが 0 体 → Equal + threshold 0。
    /// </summary>
    CompareFieldUnitTokenCount,
    /// <summary>
    /// 戦闘ダメージまたは効果ダメージで敵ユニットを破壊したとき（Destroy 効果による非ダメージ破壊は含まない）。
    /// </summary>
    DestroyedByDamage,
    /// <summary>
    /// ソースユニットが現在アタック中（敵ユニット攻撃／相手プレイヤー攻撃のいずれか）。
    /// SourceAttackingEnemyUnit と SourceAttackingEnemyPlayer の OR。
    /// </summary>
    SourceIsAttacking,
    /// <summary>
    /// 指定トラッシュの総枚数を unitCountThreshold と unitCountCompareOp で比較。
    /// 例: 自分のトラッシュが 7 枚以上 → OwnerTrash + GreaterOrEqual + threshold 7（GファルコンDX 等）。
    /// observedCardType が Command / CommandPilot のときはコマンド枚数のみ数える（ジェスタ・キャノン等）。
    /// </summary>
    CompareTrashCardCount,
    /// <summary>
    /// このターン中、オーナーが効果（ActivateResource）で自分のリソースをアクティブにしていない。
    /// ターン開始のリフレッシュやコスト支払いは含まない。ST14-015 等。
    /// </summary>
    OwnerHasNotActivatedResourceByEffectThisTurn,
    /// <summary>
    /// オーナーの手札枚数を unitCountThreshold と unitCountCompareOp で比較。
    /// 例: 手札4枚以下 → threshold 4 + LessOrEqual（フォウ・ムラサメ等）。
    /// </summary>
    OwnerHandCount,
    /// <summary>
    /// オーナーのバトルゾーンに、発動元以外のリンク中生存ユニットが minimumCount 体以上いる。
    /// ST04-009 等「このユニット以外の、自分のリンクユニット」。
    /// </summary>
    OwnerHasOtherLinkedUnit,
    /// <summary>
    /// オーナーのバトルゾーンに、発動元以外の、指定 Feature を持つ生存ユニットが minimumCount 体以上いる。
    /// ST06-001 等「このユニット以外の、〔クラン〕の味方ユニットがいるなら」。
    /// </summary>
    OwnerHasOtherUnitWithFeature,
    /// <summary>
    /// ソースユニットが相手プレイヤー領域（ベース／シールド）とバトル中。
    /// シールド攻撃宣言かつ、ブロックで敵ユニットと交戦していないときのみ真。
    /// GD02-011 等「このユニットとバトルしている相手のベース／シールド」。
    /// </summary>
    SourceBattlingEnemyPlayerArea,
    /// <summary>
    /// 搭乗パイロットの色が compareValue の CardColor と一致する。
    /// 例: 【セット中・赤のパイロット】→ compareValue 0（Red）。
    /// </summary>
    MountedPilotIsColor,
    /// <summary>
    /// このターン中、オーナーがユニット（トークン含む）／搭乗パイロットの効果に支払った
    /// コスト合計を compareOp + compareValue と比較。
    /// 例: ユニット効果に合計3以上支払っている → GreaterOrEqual + 3。
    /// </summary>
    OwnerPaidUnitEffectCostThisTurn,
    /// <summary>
    /// このターン中、オーナーが効果（Draw）で1枚以上山札から手札へ加えている。
    /// ターン開始の通常ドローは含まない（GD06-080 コウ・ウラキ等）。
    /// </summary>
    OwnerDrewWithEffectThisTurn,
    /// <summary>発動元ユニットが今回トラッシュから配備されていない（手札配備など）。</summary>
    SourceNotDeployedFromTrash,
    /// <summary>
    /// OnAttack 時の対戦相手ユニットがダメージを受けている（現在 HP &lt; 最大 HP）。
    /// </summary>
    BattlingEnemyUnitDamaged,
    /// <summary>
    /// オーナーのバトルゾーンに、指定 Feature を持つ生存ユニットのうち、
    /// 搭乗パイロットの実効レベルが compareOp + pilotLevelThreshold（または compareValue）を満たすものが
    /// minimumCount 体以上いる（GD06-123 〔ネオジオン〕かつパイロット Lv3 以下等）。
    /// Feature はホストユニット側。パイロット側の特徴は見ない。
    /// </summary>
    OwnerHasFeaturedUnitWithMountedPilotLevel,
    /// <summary>
    /// 直前チェーンで手動選択したユニットのうち、リンク中（Link 条件を満たすパイロット搭乗中）が1体以上。
    /// GD06-023 ガルスJ 等「リンクユニットの AP を増やしたなら自身をアクティブ」。
    /// </summary>
    PriorChainPickedIsLinked,
    /// <summary>
    /// このターン中、相手ユニットが1度もアタックしていない（GD06-102 A Miracle 等）。
    /// </summary>
    EnemyUnitsHaveNotAttackedThisTurn,
    /// <summary>
    /// オーナーのバトルゾーンに、指定 Feature を持つ搭乗パイロットが minimumCount 体以上いる。
    /// GD02-104 「〔ニュータイプ〕の自分のパイロットがいるなら」。
    /// compareOp が Equal のとき、compareValue を CardColor としてパイロット色も一致させる
    /// （GD04-037 「赤の〔超兵〕の自分のパイロット」→ Super_Soldier + Equal + Red=0）。
    /// </summary>
    OwnerHasMountedPilotWithFeature,
    /// <summary>
    /// 相手のシールド枚数を unitCountThreshold と unitCountCompareOp で比較。
    /// シールドエリアのベース／EX は含まない。
    /// GD02-037 「相手のシールドが3つ以下なら」→ threshold 3 + LessOrEqual。
    /// </summary>
    OpponentShieldCount,
    /// <summary>
    /// OnEnemyUnitDestroyed 時、破壊されたユニットに指定 Feature のパイロットがセットされていた。
    /// EffectActivationContext.DestroyedUnitMountedPilotData を参照（切り離し前の CardData）。
    /// GD02-093 「〔ニュータイプ〕のパイロットがセットされている相手のユニット」→ featureId 19。
    /// </summary>
    DestroyedUnitHasMountedPilotWithFeature,
    /// <summary>
    /// 相手のシールドエリアに配備ベースカードがない。EXベースは対象外。
    /// GD03-093 キャリス・ノーティラス「相手のベースがいない間、AP+1」。
    /// </summary>
    OpponentHasNoBase,
    /// <summary>
    /// 相手の EX リソース枚数を compareOp + compareValue と比較。
    /// 例: EX が 1 以上 → GreaterOrEqual + compareValue 1（GD07-058 ガーベラ・テトラ等）。
    /// </summary>
    OpponentExResource,
    /// <summary>
    /// このターン中、発動元ユニットにパイロットがセットされた。
    /// GD03-069「パイロットがセットされたターンの終了時」用。搭乗ホストを参照する。
    /// </summary>
    SourcePilotMountedThisTurn,
    /// <summary>
    /// このターン中、指定 Feature のいずれかを持つ味方ユニットが、
    /// バトルダメージで相手ユニットを破壊している。
    /// GD03-120「〔超大国群〕／〔国連〕の味方ユニットがバトルダメージで相手ユニットを破壊しているなら」。
    /// featureIds は OR。boardSide は参照しない。
    /// </summary>
    OwnerAllyFeatureUnitDestroyedEnemyByBattleDamageThisTurn,
    /// <summary>
    /// OnAllyPilotMounted 等のコンテキスト搭乗パイロットが、features / featureId のいずれかを持つ。
    /// 監視ユニット自身の搭乗ではなく、いまセットされたパイロットを見る。
    /// </summary>
    ContextMountedPilotHasFeature,
    /// <summary>
    /// MountHostUnit の色が compareValue の CardColor と一致する。
    /// 例: 青の味方ユニットへパイロットをセットしたとき → compareValue 2（Blue）。
    /// </summary>
    MountHostUnitIsColor,
    /// <summary>
    /// MountHostUnit が features / featureId のいずれかを持つ。
    /// OnAllyEnemyUnitDestroyed 等でキル元ユニットの Feature を見る。
    /// </summary>
    MountHostHasFeature,
    /// <summary>
    /// MountHostUnit が効果源（SourceCard）と異なる。
    /// 自ユニット配備は OnPlayed、他の味方配備は OnAllyUnitDeployed に分ける（GD04-033）。
    /// </summary>
    MountHostIsNotSource,
    /// <summary>
    /// 相手のバトルゾーンに、ダメージを受けている生存ユニットが1体以上いる。
    /// GD07-064 ケルディム・ガンダム「ダメージを受けている敵ユニットがいるなら」。
    /// </summary>
    OpponentHasDamagedUnit,
    /// <summary>
    /// いま発動したコマンドが features / featureIds のいずれか（OR）を持つ。
    /// EffectActivationContext.ActivatedCommand を参照（GD07-074 の〔シャッフル同盟〕コマンド）。
    /// </summary>
    ActivatedCommandHasFeature,
    /// <summary>
    /// 攻撃中の自分のユニットが、features と cardNameContains を満たす。
    /// EffectActivationContext.CurrentAttackingUnit を参照（GD07-122）。
    /// </summary>
    OwnerHasAttackingUnitWithFeatureAndName,
    /// <summary>
    /// このターン、効果源以外の〔ミリシャ〕または〔ディアナ・カウンター〕ユニットの効果に①以上支払った。
    /// 搭乗パイロットの効果は、そのユニットの効果として数える。ユニットをプレイするコストは含まない。
    /// GD04-069。
    /// </summary>
    OwnerPaidOtherMilitiaOrDianaCounterUnitEffectThisTurn
}

public enum EffectTurnCheckKind
{
    /// <summary>未指定（ターン判定をスキップ）。</summary>
    Unset = -1,
    /// <summary>現在がソースカードのオーナー側のターン。</summary>
    OwnerTurn = 0,
    /// <summary>現在が相手側のターン。</summary>
    NotOwnerTurn = 1
}

/// <summary>
/// <see cref="EffectActivationCheckKind.DestroyedByHasFeature"/> で、
/// 破壊者カードがソース（破壊された側）から見て味方か敵か。
/// </summary>
public enum EffectDestroyedByOwnerRelation
{
    /// <summary>味方・敵どちらでも可。</summary>
    Either = 0,
    /// <summary>破壊されたカードと同じオーナーのカードに破壊されたときのみ（味方効果など）。</summary>
    Ally = 1,
    /// <summary>相手オーナーのカードに破壊されたときのみ（敵効果など）。</summary>
    Enemy = 2
}

public enum EffectLevelAggregate
{
    MaxLevel,
    MinLevel,
    SumLevel,
    /// <summary>Data.level が compareValue 以上のユニットが minimumCount 体以上。</summary>
    CountUnitsWithLevelAtLeast,
    /// <summary>いずれか1体の Data.level が compareValue と compareOp で一致。</summary>
    AnyUnitLevelCompare
}

public enum EffectCompareOperator
{
    GreaterOrEqual,
    Greater,
    Equal,
    LessOrEqual,
    Less
}

/// <summary>効果量の決め方。Fixed は従来どおり value がそのまま効く。</summary>
public enum EffectValueMode
{
    /// <summary>SerializeField の value をそのまま使用（既存カード互換）。</summary>
    Fixed,
    /// <summary>value × 盤面カウント（1体あたり value）。相手ユニット数などに連動。</summary>
    MultiplyByBoardCount,
    /// <summary>
    /// 相手プレイヤー人数（1v1 では常に 1）。
    /// value は無視。ST14-006 等の「相手プレイヤーの人数と同じ数」用。
    /// </summary>
    OpponentPlayerCount,
    /// <summary>
    /// 基本量は value。オーナーに指定 Feature のリンク中ユニットがいれば valueScaleMaximum
    /// （未設定時は value+1）。valueCountFeature / valueCountFeatureId で Feature 指定。
    /// 例: ST08-013 幸運の女神（1 → 〔マフティー〕リンクがいれば 2）。
    /// </summary>
    FixedOrIfOwnerHasLinkedFeature
}

/// <summary>MultiplyByBoardCount 時に何を数えるか。</summary>
public enum EffectValueCountKind
{
    /// <summary>指定ゾーンの生存ユニット体数。</summary>
    AliveUnits,
    /// <summary>指定 Feature を持つカード枚数（ユニット以外も含む）。</summary>
    CardsWithFeature,
    /// <summary>Data.level が valueCountMinUnitLevel 以上の生存ユニット体数。</summary>
    UnitsWithLevelAtLeast,
    /// <summary>
    /// 効果源ユニットの AP ÷ valueCountMinUnitLevel（切り捨て）。
    /// MultiplyByBoardCount と組み合わせ、value が 1 体あたり量（例: Providence AP/4 ダメージ）。
    /// </summary>
    SourceUnitApPerEvery,
    /// <summary>
    /// 指定ゾーンの REST 状態の生存ユニット体数（ST14-011 シロッコ等）。
    /// 明示指定したカードのみ参照するため、既存の AliveUnits 挙動は変えない。
    /// </summary>
    RestedAliveUnits,
    /// <summary>指定ゾーン（主に OwnerHand）のカード枚数。GGumega の「手札の枚数だけ AP を上げる」用。</summary>
    HandCards,
    /// <summary>白かつ《ブロッカー》の生存ユニット体数（GD06-118 Infinite Variations）。</summary>
    AliveWhiteBlockerUnits,
    /// <summary>
    /// 指定トラッシュ（valueCountBoardSide、未指定はオーナー）の
    /// パイロット／コマンドのうち、valueCountFeature を持ちカード名が異なる枚数。
    /// バーナード・ワイズマン等。
    /// </summary>
    DistinctTrashPilotOrCommandNamesWithFeature,
    /// <summary>
    /// 指定トラッシュのユニットカード（Unit / UnitToken）のうち、valueCountFeature を持つ枚数。
    /// GD03-071 Ζガンダム（バイオセンサー起動時）等。
    /// </summary>
    TrashUnitCardsWithFeature,
    /// <summary>
    /// トラッシュの指定 Feature ユニット枚数 ÷ valueCountMinUnitLevel（切り捨て）。
    /// GD07-117「〔MF〕ユニットカード4枚につき1ダメージ」等。
    /// </summary>
    TrashUnitCardsWithFeaturePerEvery,
    /// <summary>
    /// 直前の Rest で実際にレストした体数（スローネアイン GD04-036 等）。
    /// </summary>
    LastRestAppliedCount,
    /// <summary>
    /// プレイヤーのレベル（TotalLevel）÷ valueCountMinUnitLevel（切り捨て）。
    /// GD07-096 キオ・アスノ。「自分のLv.4につき」。Lv.4〜7 なら 1、Lv.8 なら 2。
    /// </summary>
    OwnerTotalLevelPerEvery,
    /// <summary>
    /// 指定トラッシュ（未指定はオーナー）のコマンドカードのうち、
    /// valueCountFeature / valueCountFeatureIds のいずれかを持つ枚数。
    /// 同名でも1枚ずつ数える。パイロット単体は含めない。CommandPilot はコマンドとして数える。
    /// GD04-075 ジンクス。
    /// </summary>
    TrashCommandCardsWithFeature,
    /// <summary>
    /// 指定トラッシュのユニットカードのうち、カード名が valueCountCardNameContains を含む枚数。
    /// GD04-057 ガンダムナドレ。「ガンダムヴァーチェ」を含むユニットカード。
    /// </summary>
    TrashUnitCardsWithNameContains,
    /// <summary>
    /// 直前チェーンで観測したカード（MillTopToTrash 等）のうち、
    /// valueCountFeature / valueCountFeatureId を持つ枚数。
    /// GD04-116 頼れる兄貴分。「この効果で置いた〔ミネルバ隊〕のカードと同じ数」。
    /// </summary>
    ObservedCardsWithFeature
}

[Serializable]
public class EffectActivationCondition
{
    public EffectBoardSide boardSide = EffectBoardSide.OwnerBattleZone;
    public EffectActivationCheckKind checkKind = EffectActivationCheckKind.HasFeature;

    [Tooltip("Unset ならターン判定しない。OwnerTurn/NotOwnerTurn を指定した場合のみ判定する。")]
    public EffectTurnCheckKind turnCheck = EffectTurnCheckKind.Unset;

    [Tooltip(
        "HasFeature / ObservedCardHasFeature / TrashHasFeature / DestroyedByHasFeature / "
        + "OwnerHasLinkedUnitWithFeature 時に参照。未設定なら featureId / features で解決。")]
    public CardFeatureData feature;

    [Tooltip("JSON 用。feature 未設定時に ID で解決（0=未指定）。")]
    public int featureId;

    [Tooltip("HasFeature / ObservedCardHasFeature: 複数 Feature のいずれか（OR）。Inspector 用。")]
    public CardFeatureData[] features;

    [Tooltip("HasFeature / ObservedCardHasFeature: 複数 Feature のいずれか（OR）。JSON 用 ID 配列。")]
    public int[] featureIds;

    [Tooltip("HasFeature / OwnerHasLinkedUnitWithFeature: その Feature を持つカードの最低枚数。UnitCountAtLeast / RestedUnitCountAtLeast: 生存（REST）ユニット最低体数。CountUnitsWithLevelAtLeast: レベル条件を満たすユニットの最低体数。ObservedCardHasFeature: 観測カードのうち条件を満たす最低枚数。")]
    public int minimumCount = 1;

    public EffectLevelAggregate levelAggregate = EffectLevelAggregate.MaxLevel;
    public EffectCompareOperator compareOp = EffectCompareOperator.GreaterOrEqual;

    [Tooltip("レベル閾値、または Sum と比較する値など。CountUnitsAtExactLevel では「この Lv のユニットを数える」対象 Lv。")]
    public int compareValue;

    [Tooltip("CountUnitsAtExactLevel のみ: 体数を unitCountThreshold と比較するときの演算子。")]
    public EffectCompareOperator unitCountCompareOp = EffectCompareOperator.Equal;

    [Tooltip(
        "CountUnitsAtExactLevel / CompareFieldUnitCount / CompareFieldUnitTokenCount: "
        + "数えた体数と比較する閾値（例: LV6 が 0 体なら 0、〔地球連合〕ユニットトークン 0 体なら 0）。")]
    public int unitCountThreshold;

    [Tooltip("MountedPilot のみ: パイロットカード ID（0 なら ID 条件なし）。")]
    public int pilotCardId;

    [Tooltip("TrashHasCardId / TrashLacksCardId: トラッシュ内で探すカード ID（0 かつ pilotCardId も 0 なら発動元カード ID）。")]
    public int trashCardId;

    [Tooltip("MountedPilot のみ: 搭乗パイロットの実効レベルと compareOp で比較。compareValue=0 かつ pilotCardId/feature も無い場合はレベル判定なし。")]
    public int pilotLevelThreshold;

    [Tooltip("SourceUnitStat / UnitStatOnField: 参照する実効ステータス（AP/HP/Cost/Lv）。未指定時は AP。")]
    public EffectTargetUnitFilterStat activationStatTarget = EffectTargetUnitFilterStat.Unset;

    [Tooltip("ObservedCardIsType: 観測カードの種類（Unit/Pilot/Command 等）。")]
    public Type observedCardType = Type.Unit;

    [Tooltip(
        "DestroyedByHasFeature 専用。"
        + "Ally=味方（同一オーナー）のカードに破壊されたときのみ / "
        + "Enemy=敵のカードに破壊されたときのみ / "
        + "Either=どちらでも可。")]
    public EffectDestroyedByOwnerRelation destroyedByOwnerRelation = EffectDestroyedByOwnerRelation.Either;

    [Tooltip("OwnerBattleUnitNameContains: カード名に含む文字列（部分一致・大小無視）。")]
    public string cardNameContains;

    [Tooltip("HasFeature: true なら効果源ユニット自身を枚数に含めない（「このユニット以外」）。")]
    public bool excludeSourceCard;

    [Tooltip("TrashHasFeature: true なら observedCardType で種類を絞る（ジオンのユニットカード等）。")]
    public bool filterTrashByCardType;
}

/// <summary>カード名部分一致（英日別名の相互許容付き）。</summary>
public static class CardNameContainsMatcher
{
    public static bool Matches(string unitName, string needle)
    {
        if (string.IsNullOrEmpty(unitName) || string.IsNullOrWhiteSpace(needle))
        {
            return false;
        }

        if (unitName.IndexOf(needle, System.StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return true;
        }

        if (IsGundamLfrithNeedle(needle))
        {
            return unitName.IndexOf("Gundam Lfrith", System.StringComparison.OrdinalIgnoreCase) >= 0
                || unitName.IndexOf("ガンダム・ルブリス", System.StringComparison.Ordinal) >= 0
                || unitName.IndexOf("ガンダムルブリス", System.StringComparison.Ordinal) >= 0;
        }

        if (IsMasterGundamNeedle(needle))
        {
            return unitName.IndexOf("Master Gundam", System.StringComparison.OrdinalIgnoreCase) >= 0
                || unitName.IndexOf("マスターガンダム", System.StringComparison.Ordinal) >= 0;
        }

        if (IsShiningGundamNeedle(needle))
        {
            return unitName.IndexOf("Shining Gundam", System.StringComparison.OrdinalIgnoreCase) >= 0
                || unitName.IndexOf("シャイニングガンダム", System.StringComparison.Ordinal) >= 0;
        }

        if (IsImpulseGundamNeedle(needle) && !IsForceImpulseGundamNeedle(needle))
        {
            return unitName.IndexOf("Impulse Gundam", System.StringComparison.OrdinalIgnoreCase) >= 0
                || unitName.IndexOf("インパルスガンダム", System.StringComparison.Ordinal) >= 0;
        }

        if (IsShinAsukaNeedle(needle))
        {
            return IsShinAsukaCardName(unitName);
        }

        if (IsDaughtressNeedle(needle))
        {
            return unitName.IndexOf("Daughtress", System.StringComparison.OrdinalIgnoreCase) >= 0
                || unitName.IndexOf("ドートレス", System.StringComparison.Ordinal) >= 0;
        }

        if (IsAdBalloonNeedle(needle))
        {
            return unitName.IndexOf("Ad Balloon", System.StringComparison.OrdinalIgnoreCase) >= 0
                || unitName.IndexOf("AdBalloon", System.StringComparison.OrdinalIgnoreCase) >= 0
                || unitName.IndexOf("アドバルーン", System.StringComparison.Ordinal) >= 0;
        }

        if (IsGundamVirtueNeedle(needle))
        {
            return unitName.IndexOf("Gundam Virtue", System.StringComparison.OrdinalIgnoreCase) >= 0
                || unitName.IndexOf("ガンダムヴァーチェ", System.StringComparison.Ordinal) >= 0;
        }

        if (IsAwakenedPotentialNeedle(needle))
        {
            return unitName.IndexOf("Awakened Potential", System.StringComparison.OrdinalIgnoreCase) >= 0
                || unitName.IndexOf("能力の覚醒", System.StringComparison.Ordinal) >= 0;
        }

        return false;
    }

    /// <summary>
    /// 除外用の名前一致。Impulse 別名展開は使わず、フォースインパルスのみ英日相互許容する。
    /// </summary>
    public static bool MatchesExcludeNeedle(string unitName, string needle)
    {
        if (string.IsNullOrEmpty(unitName) || string.IsNullOrWhiteSpace(needle))
        {
            return false;
        }

        string trimmed = needle.Trim();
        if (IsGundamAge3NormalNeedle(trimmed))
        {
            return unitName.IndexOf("Gundam AGE-3 Normal", System.StringComparison.OrdinalIgnoreCase) >= 0
                || unitName.IndexOf("ガンダムAGE-3ノーマル", System.StringComparison.Ordinal) >= 0
                || unitName.IndexOf("ガンダムAGE-3 ノーマル", System.StringComparison.Ordinal) >= 0;
        }

        if (IsForceImpulseGundamNeedle(trimmed))
        {
            return unitName.IndexOf("Force Impulse Gundam", System.StringComparison.OrdinalIgnoreCase) >= 0
                || unitName.IndexOf("フォースインパルスガンダム", System.StringComparison.Ordinal) >= 0;
        }

        return unitName.IndexOf(trimmed, System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool IsGundamAge3NormalNeedle(string needle)
    {
        if (string.IsNullOrWhiteSpace(needle))
        {
            return false;
        }

        string trimmed = needle.Trim();
        return trimmed.IndexOf("Gundam AGE-3 Normal", System.StringComparison.OrdinalIgnoreCase) >= 0
            || trimmed.IndexOf("ガンダムAGE-3ノーマル", System.StringComparison.Ordinal) >= 0
            || trimmed.IndexOf("ガンダムAGE-3 ノーマル", System.StringComparison.Ordinal) >= 0;
    }

    private static bool IsGundamLfrithNeedle(string needle)
    {
        if (string.IsNullOrWhiteSpace(needle))
        {
            return false;
        }

        string trimmed = needle.Trim();
        return trimmed.IndexOf("Gundam Lfrith", System.StringComparison.OrdinalIgnoreCase) >= 0
            || trimmed.IndexOf("ガンダム・ルブリス", System.StringComparison.Ordinal) >= 0
            || trimmed.IndexOf("ガンダムルブリス", System.StringComparison.Ordinal) >= 0;
    }

    private static bool IsGundamVirtueNeedle(string needle)
    {
        return needle.IndexOf("Gundam Virtue", System.StringComparison.OrdinalIgnoreCase) >= 0
            || needle.IndexOf("ガンダムヴァーチェ", System.StringComparison.Ordinal) >= 0;
    }

    private static bool IsMasterGundamNeedle(string needle)
    {
        return needle.IndexOf("Master Gundam", System.StringComparison.OrdinalIgnoreCase) >= 0
            || needle.IndexOf("マスターガンダム", System.StringComparison.Ordinal) >= 0;
    }

    private static bool IsShiningGundamNeedle(string needle)
    {
        return needle.IndexOf("Shining Gundam", System.StringComparison.OrdinalIgnoreCase) >= 0
            || needle.IndexOf("シャイニングガンダム", System.StringComparison.Ordinal) >= 0;
    }

    private static bool IsImpulseGundamNeedle(string needle)
    {
        return needle.IndexOf("Impulse Gundam", System.StringComparison.OrdinalIgnoreCase) >= 0
            || needle.IndexOf("インパルスガンダム", System.StringComparison.Ordinal) >= 0;
    }

    private static bool IsForceImpulseGundamNeedle(string needle)
    {
        return needle.IndexOf("Force Impulse Gundam", System.StringComparison.OrdinalIgnoreCase) >= 0
            || needle.IndexOf("フォースインパルスガンダム", System.StringComparison.Ordinal) >= 0;
    }

    private static bool IsDaughtressNeedle(string needle)
    {
        return needle.IndexOf("Daughtress", System.StringComparison.OrdinalIgnoreCase) >= 0
            || needle.IndexOf("ドートレス", System.StringComparison.Ordinal) >= 0;
    }

    private static bool IsAdBalloonNeedle(string needle)
    {
        return needle.IndexOf("Ad Balloon", System.StringComparison.OrdinalIgnoreCase) >= 0
            || needle.IndexOf("AdBalloon", System.StringComparison.OrdinalIgnoreCase) >= 0
            || needle.IndexOf("アドバルーン", System.StringComparison.Ordinal) >= 0;
    }

    private static bool IsAwakenedPotentialNeedle(string needle)
    {
        return needle.IndexOf("Awakened Potential", System.StringComparison.OrdinalIgnoreCase) >= 0
            || needle.IndexOf("能力の覚醒", System.StringComparison.Ordinal) >= 0;
    }

    private static bool IsShinAsukaNeedle(string needle)
    {
        return needle.IndexOf("Shin Asuka", System.StringComparison.OrdinalIgnoreCase) >= 0
            || needle.IndexOf("Shinn Asuka", System.StringComparison.OrdinalIgnoreCase) >= 0
            || needle.IndexOf("シン・アスカ", System.StringComparison.Ordinal) >= 0
            || needle.IndexOf("シンアスカ", System.StringComparison.Ordinal) >= 0
            || needle.IndexOf("sinaska", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>14シンアスカ等の表記ゆれ（sinaska / シンアスカ）を含む。</summary>
    private static bool IsShinAsukaCardName(string unitName)
    {
        if (string.IsNullOrEmpty(unitName))
        {
            return false;
        }

        return unitName.IndexOf("Shin Asuka", System.StringComparison.OrdinalIgnoreCase) >= 0
            || unitName.IndexOf("Shinn Asuka", System.StringComparison.OrdinalIgnoreCase) >= 0
            || unitName.IndexOf("シン・アスカ", System.StringComparison.Ordinal) >= 0
            || unitName.IndexOf("シンアスカ", System.StringComparison.Ordinal) >= 0
            || unitName.IndexOf("sinaska", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }
}

/// <summary><see cref="EffectActivationCondition"/> の Feature 解決（複数は OR）。</summary>
public static class EffectActivationConditionExtensions
{
    public static IReadOnlyList<CardFeatureData> GetActivationFeatures(this EffectActivationCondition condition)
    {
        List<CardFeatureData> result = new List<CardFeatureData>();
        if (condition == null)
        {
            return result;
        }

        HashSet<int> seenIds = new HashSet<int>();
        void TryAdd(CardFeatureData featureData)
        {
            if (featureData == null || !seenIds.Add(featureData.id))
            {
                return;
            }

            result.Add(featureData);
        }

        TryAdd(condition.feature);
        if (condition.features != null)
        {
            for (int i = 0; i < condition.features.Length; i++)
            {
                TryAdd(condition.features[i]);
            }
        }

        if (condition.featureId > 0)
        {
            CardFeatureRegistry.EnsureLoaded();
            TryAdd(CardFeatureRegistry.GetById(condition.featureId));
        }

        if (condition.featureIds != null)
        {
            CardFeatureRegistry.EnsureLoaded();
            for (int i = 0; i < condition.featureIds.Length; i++)
            {
                int id = condition.featureIds[i];
                if (id > 0)
                {
                    TryAdd(CardFeatureRegistry.GetById(id));
                }
            }
        }

        return result;
    }

    public static bool HasActivationFeatureFilter(this EffectActivationCondition condition)
    {
        return condition != null && condition.GetActivationFeatures().Count > 0;
    }
}

[Serializable]
public class EffectData
{
    public EffectType type;

    [Tooltip("Fixed: 効果量そのもの。MultiplyByBoardCount: 1体あたりの量（合計 = value × カウント）。")]
    public int value;

    public TargetType target;
    [Tooltip("Unset(-1)=target どおり自動解決。AttackedTargetOnly=戦闘相手1体（EnemyUnit 等のみ）。")]
    public EffectSelectionMode selectionMode = EffectSelectionMode.Unset;
    public EffectStatTarget statTarget = EffectStatTarget.Both;
    public EffectDuration duration = EffectDuration.Permanent;

    [Tooltip("RestResource: true なら通常リソースではなく EX リソースをレストで置く（GD04-085）。")]
    public bool placeRestedExResource;

    [Tooltip("Fixed=従来どおり。MultiplyByBoardCount=盤面の数に応じて value を倍率。FixedOrIfOwnerHasLinkedFeature=リンク特徴で value / valueScaleMaximum を切替。")]
    public EffectValueMode valueMode = EffectValueMode.Fixed;

    [Tooltip("MultiplyByBoardCount: 数えるゾーン（例: 相手バトルゾーン）。")]
    public EffectBoardSide valueCountBoardSide = EffectBoardSide.OpponentBattleZone;

    [Tooltip("MultiplyByBoardCount: カウントの種類。")]
    public EffectValueCountKind valueCountKind = EffectValueCountKind.AliveUnits;

    [Tooltip("CardsWithFeature のとき参照する Feature。")]
    public CardFeatureData valueCountFeature;

    [Tooltip("JSON 用。valueCountFeature 未設定時に ID で解決（0=未指定）。")]
    public int valueCountFeatureId;

    [Tooltip("MultiplyByBoardCount で複数 Feature のいずれか（OR）を数える。JSON 用 ID 配列。")]
    public int[] valueCountFeatureIds;

    [Tooltip("UnitsWithLevelAtLeast の最低 Lv。AttackActiveEnemyUnit の味方付与では付与先の最低 Lv にも流用。")]
    public int valueCountMinUnitLevel;

    [Tooltip("MultiplyByBoardCount の上限（0 で上限なし）。")]
    public int valueScaleMaximum;

    [Tooltip("TrashUnitCardsWithNameContains: トラッシュのユニットカード名に含む文字列。空なら0枚。")]
    public string valueCountCardNameContains;

    [Tooltip("（未使用）AddShieldToHand はシールドゾーン先頭の実カードを手札へ移す。")]
    public int shieldTokenCardId;

    [Tooltip("カウント対象ゾーンに source がいる場合、source を数から除外。")]
    public bool valueCountExcludeSource;

    [Tooltip("Buff/Debuff 等の対象を、この Feature を持つユニットに限定。未設定なら target のみで解決。")]
    public CardFeatureData targetFeature;

    [Tooltip("JSON 用。targetFeature 未設定時に ID で解決（0=未指定）。")]
    public int targetFeatureId;

    [Tooltip("複数 Feature のいずれか（OR）。Inspector 用。")]
    public CardFeatureData[] targetFeatures;

    [Tooltip("複数 Feature のいずれか（OR）。JSON 用 ID 配列。targetFeatureId とも併用可。")]
    public int[] targetFeatureIds;

    [Tooltip("true のとき GetTargetFeatures をすべて持つカードのみ対象（AND）。未指定は従来どおり OR。")]
    public bool requireAllTargetFeatures;

    [Tooltip("Bounce / Rest 等：対象ユニットをこのステータス（実効値）で絞り込む。Unset=条件なし。")]
    public EffectTargetUnitFilterStat targetUnitFilterStat = EffectTargetUnitFilterStat.Unset;

    [Tooltip("targetUnitFilterStat 時の比較（例: LessOrEqual + 4 で Lv4以下）。")]
    public EffectCompareOperator targetUnitStatCompareOp = EffectCompareOperator.LessOrEqual;

    [Tooltip("targetUnitFilterStat 時の比較値。compareTargetStatToSource が true のときは無視し発動元の実効値を使う。")]
    public int targetUnitStatCompareValue;

    [Tooltip(
        "true のとき targetUnitFilterStat（未指定時は AP）を発動元カードの実効値と比較する（例: 敵AP ≤ 自AP）。"
        + "発動元がパイロットのときは搭乗先ユニット（このユニット）の実効値を使う。")]
    public bool compareTargetStatToSource;

    [Tooltip(
        "true のとき targetUnitFilterStat の比較値に MountHostUnit（OnAllyUnitAttack の攻撃ユニット等）の実効値を使う。"
        + "compareTargetStatToSource より優先。")]
    public bool compareTargetStatToMountHostUnit;

    [Tooltip(
        "true のとき targetUnitFilterStat をチェーン直前に選択したユニットの実効値と比較する。"
        + "compareTargetStatToSource より優先。prior が空なら対象なし。")]
    public bool compareTargetStatToPriorChainPicked;

    [Tooltip(
        "true のとき、この効果を Cancel／候補0 でスキップしたら同一チェーンの後続効果を打ち切る（「そうしたなら」）。")]
    public bool abortRemainingChainOnSkip;

    [Tooltip("true のとき effectActivationConditions はチェーン観測カードを参照。観測が空ならこの効果をスキップ。")]
    public bool requireChainObservationContext;

    [Tooltip(
        "この効果のみの発動条件（空なら常に実行）。ObservedCardHasFeature はチェーン観測を参照。"
        + " named_effect_master.json は JsonUtility のため配列のみ読める（List 不可）。")]
    public EffectActivationCondition[] effectActivationConditions = Array.Empty<EffectActivationCondition>();

    [HideInInspector]
    [Tooltip("旧フィールド。targetUnitFilterStat が Unset のとき Level 条件として読み替え。")]
    public bool filterTargetUnitLevel;

    [Tooltip("ExileFromTrash / バトルゾーン対象選択: true のとき targetCardType に一致するカードのみ対象。")]
    public bool filterByTargetCardType;

    [Tooltip("filterByTargetCardType: 対象とするカード種類（例: Pilot / UnitToken）。")]
    public Type targetCardType = Type.Pilot;

    [Tooltip(
        "true のときユニット系（Unit/UnitToken）またはパイロット系（Pilot/CommandPilot）のみ対象。"
        + " filterByTargetCardType より優先（勝敗を分ける道など「ユニット/パイロット」表記用）。")]
    public bool filterTargetAsUnitOrPilot;

    [Tooltip(
        "true のとき味方の配備ベースもバトルゾーン対象に含める（ユニット1つ／ベース1つ。GD02-120 等）。"
        + " Feature 条件があればベースにも適用する。")]
    public bool allowFriendlyDeployedBaseTarget;

    [Tooltip(
        "true のとき相手のユニットに加え、配備ベースと EX ベースも選べる"
        + "（ユニット1つ／ベース1つ。GD04-049 等）。Lv 条件はベースにも適用する。")]
    public bool allowEnemyUnitOrBaseTarget;

    [Tooltip(
        "true のとき AttackActiveEnemyUnit の攻撃先は、keyword_effect_master.json のいずれかの"
        + "キーワード効果を持つ ACTIVE 敵に限る（GD04-051 等）。")]
    public bool requireTargetHasKeywordEffect;

    [Tooltip("true のとき双方の配備ベースと EX ベースにダメージ（GD03-041 パトゥーリア等）。シールドには波及しない。")]
    public bool damageAllDeployedBases;

    [Tooltip("DeployUnit / DeployBase: 配備するカードの出所（Token=トークン生成 / Hand / Trash）。DeployBase は Trash 時にトラッシュから Base を配備。")]
    public DeployUnitSource deployUnitSource = DeployUnitSource.Token;

    [Tooltip("DeployUnit + Token: 配備するカード ID。Hand/Trash で特定 ID に限定する場合も使用。")]
    public int deployCardId;

    [Tooltip("DeployUnit + Hand/Trash: deployCardId で候補を絞る。false ならユニット系なら何でも可。")]
    public bool filterByDeployCardId;

    [Tooltip("DeployUnit + Hand/Trash: targetFeature(s) で候補を絞る（OR）。未設定なら種類のみ。")]
    public bool filterDeployCandidateByFeature;

    [Tooltip("DeployUnit: 配備したユニットの OnPlayed を発動するか（トークンは通常 false）。")]
    public bool deployUnitTriggerOnPlayed;

    [Tooltip("DeployUnit: true のとき配備直後に REST 状態にする（ジオング破壊時ヘッド等）。")]
    public bool deployUnitAsRested;

    [Tooltip(
        "DeployUnit（Hand/Trash）: true のとき配備前にそのカードの Lv/Cost を支払う"
        + "（目覚める力／デスティニー等の「コストを支払って配備」）。")]
    public bool deployUnitPayCost;

    [Tooltip("DeploySelfAsBattleUnit: 1以上ならランタイム複製時の AP。0 なら印刷値。")]
    public int deployUnitOverrideAp;

    [Tooltip("DeploySelfAsBattleUnit: 1以上ならランタイム複製時の HP。0 なら印刷値。")]
    public int deployUnitOverrideHp;

    [Tooltip("GrantAttackFlag: true のとき AttackFlg=False のユニットのみ候補・UI 表示（既に ON のユニットは選べない）。")]
    public bool grantAttackFlagOnlyIfOff = true;

    [Tooltip(
        "DiscardFromHand / AddToHandFromLooked / MillTopToTrash: true のとき対象カードを相手に公開"
        + "（オンラインは OK まで進行停止）。Mill は自分側にもトラッシュ公開 UI を出す。")]
    public bool revealDiscardedToOpponent;

    [Tooltip(
        "AddToHandFromLooked: true のとき Feature／種類フィルタなしで見たカードすべてを候補にする"
        + "（ST14-006 等の「その中のカード」）。")]
    public bool allowAnyLookedCard;

    [Tooltip(
        "ChooseLookedRemainderDisposition: true のとき「山札の下」の代わりに「トラッシュへ置く」を出す。"
        + "GD04-026 等「上に戻すかトラッシュへ置くか」。JsonUtility 既定 false。")]
    public bool lookedRemainderTrashInsteadOfBottom;

    [Tooltip(
        "Rest: true のとき既に REST のユニットも選択可。"
        + "レスト処理は失敗しても選択は記録され、後続の UsePriorChainPickedTarget に渡る（GファルコンDX FAQ）。")]
    public bool allowAlreadyRestedTargets;

    [Tooltip(
        "DiscardFromHand: true のとき手札選択 UI のキャンセル（Skip）を出さない。"
        + "手札がある限り必ず1枚選んで捨てる。JsonUtility 既定 false のため未指定カードは従来どおり Skip 可。")]
    public bool forbidSkipHandDiscard;

    [Tooltip(
        "ユニット選択 UI: true のとき Cancel を出さず、最低体数を選ぶまで OK を無効化する。"
        + "候補がいる限りスキップ不可（ST05-010 搭乗時ダメージ等）。JsonUtility 既定 false。")]
    public bool forbidSkipUnitPick;

    [Tooltip(
        "true のとき、この効果だけ1ターンに1回（例: 《援護》後の自身アクティブ化）。"
        + "TimedEffectData.oncePerTurn（ブロック全体）とは独立。")]
    public bool oncePerTurn;

    [Tooltip("Draw: true のとき引いたカードをプレイヤーに公開してから次の効果へ進む。")]
    public bool revealDrawnToPlayer;

    [Tooltip("Activate 等: true のとき isBlocker の味方ユニットのみ候補。")]
    public bool filterTargetIsBlocker;

    [Tooltip("Activate: true のとき REST→ACTIVE にしても AttackFlg を True にしない（このターン攻撃不可）。")]
    public bool activateWithoutGrantingAttack;

    [Tooltip("Activate: true のとき対象ユニット（既に ACTIVE 含む）の AttackFlg を False にする。")]
    public bool denyAttackThisTurn;

    [Tooltip("true のとき CardData.color が filterTargetUnitColorValue（CardColor 整数）と一致するユニットのみ候補。")]
    public bool filterTargetUnitColor;

    [Tooltip("filterTargetUnitColor 時の色（CardColor: 0=Red … 5=White 等）。")]
    public int filterTargetUnitColorValue;

    [Tooltip(
        "true のとき、オーナーのバトルゾーンにリンクユニットがいると "
        + "targetUnitStatCompareValue の代わりに relaxedTargetUnitStatCompareValue で HP/AP 等を比較する。")]
    public bool relaxTargetUnitStatFilterWhenOwnerHasLinkedUnit;

    [Tooltip("relaxTargetUnitStatFilterWhenOwnerHasLinkedUnit 時の緩和後 compare 値（0 以下は通常値のまま）。")]
    public int relaxedTargetUnitStatCompareValue;

    [Tooltip("SelectMultipleUnits 等: 最低選択体数（0 なら複数選択時は 1）。")]
    public int selectMinCount;

    [Tooltip("SelectMultipleUnits 等: 最大選択体数（0 なら上限なし）。")]
    public int selectMaxCount;

    [Tooltip(
        "0 より大きいとき、オーナーが valueCountFeature / valueCountFeatureId のリンクユニットを持つと "
        + "selectMaxCount の代わりにこの値を最大選択数にする（GD03-104 レコアの気配「かわりに1～2」等）。")]
    public int selectMaxCountIfOwnerHasLinkedFeature;

    [Tooltip(
        "0 より大きいとき、このカードのプレイで EX リソースを1つ以上支払っていたら "
        + "selectMaxCount の代わりにこの値を最大選択数にする（GD04-106 無差別な暴力「かわりに1～2」）。")]
    public int selectMaxCountIfPlayedWithEx;

    [Tooltip("true のとき選択上限を valueCountKind の盤面カウントにする（AP 量は value のまま）。")]
    public bool scaleSelectMaxByBoardCount;

    [Tooltip("複数選択時、選んだカード名がすべて異なること（ネオ・コア・ファイター等）。")]
    public bool requireDistinctCardNames;

    [Tooltip("MarkObservedUnit: 監視する行動種別。Unset なら EnemyUnitDestroyed（シールド／配備ベース／EXベース破壊でも同報酬が発動）。")]
    public ObservedUnitTriggerKind observedUnitTriggerKind = ObservedUnitTriggerKind.Unset;

    [Tooltip("true のとき対象候補から targetUnitFilterStat（未指定時は Lv）が最も低いユニット1体を自動選択。")]
    public bool autoSelectLowestUnitStat;

    [Tooltip("true のとき対象候補から targetUnitFilterStat（未指定時は Lv）が最も高いユニット1体を自動選択（同値は候補残し）。")]
    public bool autoSelectHighestUnitStat;

    [Tooltip(
        "true のとき、オーナー墓地に発動元と同 ID のカードが trashRelaxFilterMinCopies 枚以上あると、"
        + "対象ユニットのステータス絞り込み（Lv 等）を無効化する。")]
    public bool relaxTargetUnitStatFilterWhenTrashHasSourceCopies;

    [Tooltip(
        "true のとき、オーナー墓地のコマンド（Command / CommandPilot）が "
        + "trashRelaxFilterMinCopies 枚以上あると、対象ユニットのステータス絞り込み（Lv 等）を無効化する。"
        + "発動中のこのカードはトラッシュ前のため件数に含まれない。")]
    public bool relaxTargetUnitStatFilterWhenTrashHasCommands;

    [Tooltip(
        "true のとき、オーナー墓地の枚数が trashRelaxFilterMinCopies 以上なら "
        + "targetUnitStatCompareValue の代わりに relaxedTargetUnitStatCompareValue で比較する。"
        + "絞り込み自体は外さない（GD03-114：通常 Lv.2 以下、トラッシュ10枚以上なら Lv.4 以下）。")]
    public bool relaxTargetUnitStatCompareWhenOwnerTrashCount;

    [Tooltip(
        "true のとき、オーナー墓地に trashRelaxFeature / trashRelaxFeatureId を持つカードが "
        + "trashRelaxFilterMinCopies 枚以上あると、対象ユニットのステータス絞り込み（Lv 等）を無効化する。"
        + "GD06-048 ヘルムヴィーゲ・リンカー：〔ギャラルホルン〕4枚以上なら敵ユニットなら誰でも可。")]
    public bool relaxTargetUnitStatFilterWhenTrashHasFeature;

    [Tooltip("relaxTargetUnitStatFilterWhenTrashHasFeature 時の Feature（Inspector）。")]
    public CardFeatureData trashRelaxFeature;

    [Tooltip("JSON 用。trashRelaxFeature 未設定時に ID で解決（0=未指定）。43=Gjallarhorn。")]
    public int trashRelaxFeatureId;

    [Tooltip(
        "relaxTargetUnitStatFilterWhenTrashHasSourceCopies 時は同 ID 必要枚数（0 以下は 2）。"
        + "relaxTargetUnitStatFilterWhenTrashHasCommands 時はコマンド必要枚数（0 以下は 4）。"
        + "relaxTargetUnitStatFilterWhenTrashHasFeature 時は Feature 必要枚数（0 以下は 4）。")]
    public int trashRelaxFilterMinCopies = 2;

    [Tooltip(
        "ExileFromTrash: true のとき候補が value 枚未満なら除外を行わない（部分除外しない）。"
        + "Nu Gundam のロンド・ベル3枚除外などに使用。")]
    public bool requireExactExileCount;

    [Tooltip(
        "ReturnFromTrashToDeckAndShuffle: true のときシャッフルせず持ち主の山札の一番下へ置く。"
        + "G007-125 Anti Federation Group 等。")]
    public bool returnFromTrashToDeckBottom;

    [Tooltip(
        "対象ユニットのカード名に含む文字列（部分一致・大小無視）。"
        + "Shining Gundam / シャイニングガンダム 等は相互許容。空なら名前条件なし。")]
    public string targetCardNameContains;

    [Tooltip(
        "true のとき、発動元自身ではなく、EX支払いでプレイした観測カード（コマンド）を"
        + "トラッシュからセットする（GD04-021 ガンダム・ルブリス・ソーン）。")]
    public bool mountPaidCardFromTrash;

    [Tooltip(
        "対象カード名に含むと候補から除外する文字列（部分一致・大小無視）。"
        + "Force Impulse Gundam / フォースインパルスガンダム は相互許容。空なら除外なし。")]
    public string targetCardNameExcludes;

    [Tooltip(
        "0 より大きいとき、pilot_master の PilotId（CardData.pilotIds）がその ID を持つカードのみ対象。"
        + "例: 4 = シン・アスカ。AddFromTrashToHand / ExileFromTrash 等のトラッシュ候補で使用。")]
    public int targetPilotId;

    [Tooltip("true のとき《突破》を持たないユニットのみ対象（印刷＋付与の合算が 0）。")]
    public bool requireTargetLacksBreach;

    [Tooltip("true のときパイロットがセットされていないユニットのみ対象。")]
    public bool requireTargetHasNoPilot;

    [Tooltip("true のときパイロットがセットされているユニットのみ対象（セット中パイロット破壊など）。")]
    public bool requireTargetHasPilot;

    [Tooltip(
        "true のとき、搭乗パイロットが targetFeature を持つユニットのみ対象。"
        + "ユニット本体の Feature は見ない（GD03-115：〔Xラウンダー〕パイロットがセットされている味方）。")]
    public bool requireTargetMountedPilotHasTargetFeature;

    [Tooltip(
        "0 より大きいとき、オーナー TotalLevel がこの値以上なら "
        + "BattleDamageImmunity 等の value の代わりに alternateValueIfOwnerTotalLevelAtLeast を使う。"
        + "解決時にスナップショットする（GD03-115：Lv.7以上なら AP5 以下）。")]
    public int ownerTotalLevelForAlternateValue;

    [Tooltip("ownerTotalLevelForAlternateValue 達成時の代替 value。")]
    public int alternateValueIfOwnerTotalLevelAtLeast;

    [Tooltip(
        "0 より大きいとき、このカードのプレイで EX リソースを1つ以上支払っていたら "
        + "value の代わりにこの値を使う（GD04-108 地球の魔女：軽減2、EX支払いなら4）。")]
    public int alternateValueIfPlayedWithEx;

    [Tooltip("true のときダメージを受けている（現在 HP < 最大 HP）ユニットのみ対象。")]
    public bool requireTargetDamaged;

    [Tooltip("true のときリンク中（Link 条件を満たすパイロット搭乗中）のユニットのみ対象。")]
    public bool requireTargetIsLinked;

    [Tooltip(
        "RedirectIncomingBattleDamage: true のとき、選んだ味方ユニットが受けるバトルダメージを"
        + "効果源ユニットが代わりに受ける（GD04-095 ルナマリア・ホーク）。"
        + "未指定は従来どおり、効果源が受けるバトルダメージを選んだカードへ移す。")]
    public bool redirectBattleDamageToSourceHost;

    [Tooltip("true のときリンクユニット以外のみ対象（GD02-107 オールレンジ攻撃等）。")]
    public bool requireTargetIsNotLinked;

    [Tooltip(
        "Damage: true のときこのダメージはキャンセルできない。"
        + "効果ダメージ無効化・味方プロテクト・配備ベースの無効化を無視する（GD02-058 流星号等）。軽減は通す。")]
    public bool cannotCancelDamage;

    [Tooltip(
        "AllyEnemyEffectDamageImmunity: true のとき、相手のコマンド（Command / CommandPilot）から受けた"
        + "効果ダメージのみ無効化する（GD02-064 レオパルド等）。ユニット効果・戦闘ダメージは通す。")]
    public bool requireDamageSourceIsCommand;

    [Tooltip("true のとき REST 状態のユニットのみ対象（武力介入等）。ACTIVE は候補にしない。")]
    public bool requireTargetIsRest;

    [Tooltip("UntilEndOfTurn の ForceEnemyAttackTarget で、選んだユニット自身をこのターンの強制アタック先にする（GD04-107）。")]
    public bool chosenUnitBecomesForcedAttackTarget;

    [Tooltip("配備ベースの低Lv無効にユニットトークンを含める（GD04-123）。未指定はトークン以外のみ（プトレマイオス）。")]
    public bool deployedBaseImmunityIncludesUnitTokens;

    [Tooltip("配備ベースの低Lv無効をバトルダメージだけにする（GD04-123）。未指定は効果ダメージも止める。")]
    public bool deployedBaseImmunityBattleDamageOnly;

    [Tooltip("true のとき ACTIVE のユニットのみ対象（REST は候補にしない）。")]
    public bool requireTargetIsNotRest;

    [Tooltip("true のとき《高機動》を持つユニットのみ対象（印刷＋付与）。")]
    public bool requireTargetHasHighMobility;

    [Tooltip("true のとき《高機動》を持たないユニットのみ対象。")]
    public bool requireTargetLacksHighMobility;

    [Tooltip(
        "true のとき、味方の targetFeature（未指定時は targetFeatureId）ユニットと"
        + "現在バトル中の相手ユニットのみ対象（GD06-112 等）。")]
    public bool requireTargetBattlingFriendlyFeature;

    [Tooltip(
        "true のとき、《ブロッカー》を持つ味方ユニットと現在バトル中の相手ユニットのみ対象"
        + "（GD02-118 等）。")]
    public bool requireTargetBattlingFriendlyBlocker;

    [Tooltip(
        "true のとき、現在相手ユニットとバトル中のユニットのみ対象"
        + "（GD03-102 特権階級等。シールド／ベース攻撃は含まない）。")]
    public bool requireTargetBattlingEnemyUnit;

    [Tooltip(
        "true のとき、現在バトル中の相手ユニットが《ブロッカー》を持つ味方ユニットのみ対象"
        + "（GD07-111 等。シールド／ベース攻撃は含まない）。")]
    public bool requireTargetBattlingEnemyHasBlocker;

    [Tooltip(
        "true のとき、効果源ユニット自身と現在バトル中の相手ユニットのみ対象"
        + "（GD03-073 グレイズ・アイン等。シールド／ベース攻撃は含まない）。")]
    public bool requireTargetBattlingSourceUnit;

    [Tooltip(
        "true のとき OnAttack の攻撃対象限定効果を戦闘前ではなく、"
        + "その攻撃で相手ユニットへバトルダメージを与えたあとに解決する（Exia Repair 等）。")]
    public bool resolveAfterDealtBattleDamage;

    [Tooltip(
        "true のとき対象選択の前にプレイヤーへ実行可否を確認する。"
        + "OnAttack の Destroy 等では Cancel で効果全体をスキップし攻撃／アクションステップへ続行。"
        + "通常チェーンでは Cancel なら後続を含まずその効果のみスキップ。")]
    public bool optionalPlayerConfirm;

    [Tooltip(
        "BattleDamageFromEnemyUnitReduction 付与時: true なら軽減は、攻撃元ユニットの実効 Lv が"
        + "受けるユニット以下のときだけ適用する（GD06-093 ガトー等）。")]
    public bool requireBattleDamageSourceLevelAtMostTarget;

    [Tooltip(
        "手動選択系: true のとき効果オーナーではなく相手プレイヤーが対象を選ぶ。"
        + "Destroy(EnemyUnit) のほか、ExileFromTrash(EnemyPlayer) ではトラッシュ所有者自身が選ぶ"
        + "（ファラクト等。スキップ不可）。")]
    public bool opponentChoosesTarget;

    [Tooltip("ChooseOne: 選択肢一覧。各枝から1つだけ発動する。")]
    public EffectChoiceBranch[] choiceBranches = Array.Empty<EffectChoiceBranch>();

    [Tooltip("ChooseOne: UI タイトル直下の日本語プロンプト。")]
    public string choicePromptJa;

    [Tooltip("ChooseOne: UI タイトル直下の英語プロンプト。")]
    public string choicePromptEn;
}

/// <summary><see cref="EffectData"/> のチェーン条件ヘルパー。</summary>
public static class EffectDataChainExtensions
{
    public static bool HasEffectActivationConditions(this EffectData effect)
    {
        return effect != null
            && effect.effectActivationConditions != null
            && effect.effectActivationConditions.Length > 0;
    }

    public static bool ShouldDeferEffectActivationToRunTime(this EffectData effect)
    {
        if (effect == null)
        {
            return false;
        }

        if (effect.requireChainObservationContext)
        {
            return true;
        }

        return EffectActivationEvaluator.ContainsObservedCardCondition(effect.effectActivationConditions);
    }
}

/// <summary><see cref="EffectData"/> の対象 Feature 解決。</summary>
public static class EffectDataExtensions
{
    public static CardFeatureData GetTargetFeature(this EffectData effect)
    {
        IReadOnlyList<CardFeatureData> features = effect.GetTargetFeatures();
        return features.Count > 0 ? features[0] : null;
    }

    public static IReadOnlyList<CardFeatureData> GetTargetFeatures(this EffectData effect)
    {
        List<CardFeatureData> result = new List<CardFeatureData>();
        if (effect == null)
        {
            return result;
        }

        HashSet<int> seenIds = new HashSet<int>();
        void TryAdd(CardFeatureData feature)
        {
            if (feature == null || !seenIds.Add(feature.id))
            {
                return;
            }

            result.Add(feature);
        }

        TryAdd(effect.targetFeature);
        if (effect.targetFeatures != null)
        {
            for (int i = 0; i < effect.targetFeatures.Length; i++)
            {
                TryAdd(effect.targetFeatures[i]);
            }
        }

        if (effect.targetFeatureId > 0)
        {
            CardFeatureRegistry.EnsureLoaded();
            TryAdd(CardFeatureRegistry.GetById(effect.targetFeatureId));
        }

        if (effect.targetFeatureIds != null)
        {
            CardFeatureRegistry.EnsureLoaded();
            for (int i = 0; i < effect.targetFeatureIds.Length; i++)
            {
                int featureId = effect.targetFeatureIds[i];
                if (featureId > 0)
                {
                    TryAdd(CardFeatureRegistry.GetById(featureId));
                }
            }
        }

        return result;
    }

    /// <summary>墓地 Feature 枚数で対象 Lv 制限を外すときの Feature（OR）。</summary>
    public static IReadOnlyList<CardFeatureData> GetTrashRelaxFeatures(this EffectData effect)
    {
        List<CardFeatureData> result = new List<CardFeatureData>();
        if (effect == null)
        {
            return result;
        }

        HashSet<int> seenIds = new HashSet<int>();
        void TryAdd(CardFeatureData feature)
        {
            if (feature == null || !seenIds.Add(feature.id))
            {
                return;
            }

            result.Add(feature);
        }

        TryAdd(effect.trashRelaxFeature);
        if (effect.trashRelaxFeatureId > 0)
        {
            CardFeatureRegistry.EnsureLoaded();
            TryAdd(CardFeatureRegistry.GetById(effect.trashRelaxFeatureId));
        }

        return result;
    }

    public static bool HasTargetFeatureFilter(this EffectData effect)
    {
        return effect != null && effect.GetTargetFeatures().Count > 0;
    }

    /// <summary>
    /// 相手ユニットからのバトルダメージを閾値なしで無効化する付与（value&lt;0）。
    /// </summary>
    public static bool GrantsBattleDamageImmunityFromAnyEnemyUnit(this EffectData effect)
    {
        return effect != null
            && effect.type == EffectType.BattleDamageImmunityFromLowApEnemy
            && effect.value < 0;
    }

    public static bool MatchesTargetFeatureFilter(this EffectData effect, CardData card)
    {
        if (effect == null || !effect.HasTargetFeatureFilter())
        {
            return true;
        }

        IReadOnlyList<CardFeatureData> required = effect.GetTargetFeatures();
        if (effect.requireAllTargetFeatures)
        {
            return card != null && card.HasAllFeatures(required);
        }

        return card != null && card.HasAnyFeature(required);
    }
    public static bool MatchesTargetCardTypeFilter(this EffectData effect, CardData card)
    {
        if (effect == null)
        {
            return true;
        }

        if (card == null)
        {
            return false;
        }

        // ユニット系 OR パイロット系（filterByTargetCardType より優先）
        if (effect.filterTargetAsUnitOrPilot)
        {
            return card.IsUnitOrPilot();
        }

        if (!effect.filterByTargetCardType)
        {
            return true;
        }

        return CardTypeExtensions.MatchesTypeFilter(effect.targetCardType, card.type);
    }

    /// <summary>味方の配備ベース1枚を REST する効果（GD02-069 等）。</summary>
    public static bool IsRestFriendlyDeployedBaseTarget(this EffectData effect)
    {
        return effect != null
            && effect.type == EffectType.Rest
            && effect.filterByTargetCardType
            && effect.targetCardType == Type.Base;
    }

    /// <summary>レストの味方配備ベース1枚を ACTIVE にする効果（GD03-119 等）。</summary>
    public static bool IsActivateFriendlyDeployedBaseTarget(this EffectData effect)
    {
        return effect != null
            && effect.type == EffectType.Activate
            && effect.filterByTargetCardType
            && effect.targetCardType == Type.Base;
    }

    /// <summary>味方ユニットに加え配備ベースも選べる（回復など）。</summary>
    public static bool AllowsFriendlyDeployedBaseAsBattleTarget(this EffectData effect)
    {
        return effect != null && effect.allowFriendlyDeployedBaseTarget;
    }

    /// <summary>相手ユニットに加え、配備ベースと EX ベースも選べる（GD04-049 等）。</summary>
    public static bool AllowsEnemyUnitOrBaseAsBattleTarget(this EffectData effect)
    {
        return effect != null && effect.allowEnemyUnitOrBaseTarget;
    }

    /// <summary>UI 用。Unit/Pilot OR・単一種・未指定の表示ラベル。</summary>
    public static string FormatTargetCardTypeFilterLabel(this EffectData effect)
    {
        if (effect == null)
        {
            return string.Empty;
        }

        if (effect.filterTargetAsUnitOrPilot)
        {
            return GameLocale.T("ユニット/パイロット", "Unit/Pilot");
        }

        if (effect.filterByTargetCardType)
        {
            return CardTypeExtensions.GetDisplayName(effect.targetCardType);
        }

        return string.Empty;
    }

    /// <summary>targetPilotId &gt; 0 のとき、カードがその PilotId を持つか。</summary>
    public static bool HasTargetPilotIdFilter(this EffectData effect)
    {
        return effect != null && effect.targetPilotId > 0;
    }

    public static bool MatchesTargetPilotIdFilter(this EffectData effect, CardData card)
    {
        if (effect == null || !effect.HasTargetPilotIdFilter())
        {
            return true;
        }

        return card != null && card.HasPilotIdValue(effect.targetPilotId);
    }

    /// <summary>
    /// トラッシュ等・カード実体がない候補向け。targetUnitFilterStat を CardData の印刷値で判定する。
    /// compareTargetStatToMountHostUnit 時は mountHostUnit の実効ステータスと比較する（Look の「ホストLv以下」等）。
    /// </summary>
    public static bool MatchesCardDataStatFilter(
        this EffectData effect,
        CardData card,
        CardController mountHostUnit = null)
    {
        if (effect == null)
        {
            return true;
        }

        bool compareToMountHost = effect.compareTargetStatToMountHostUnit;
        if (!effect.HasTargetUnitStatFilter() && !compareToMountHost)
        {
            return true;
        }

        if (card == null)
        {
            return false;
        }

        EffectTargetUnitFilterStat statFilter = effect.GetTargetUnitFilterStat();
        if (statFilter == EffectTargetUnitFilterStat.Unset)
        {
            if (!compareToMountHost)
            {
                return true;
            }

            // 搭乗ホスト比較でステータス未指定ならレベル比較とみなす
            statFilter = EffectTargetUnitFilterStat.Level;
        }

        int compareValue = effect.targetUnitStatCompareValue;
        if (compareToMountHost)
        {
            if (mountHostUnit == null)
            {
                return false;
            }

            compareValue = GetTargetUnitFilterStatValue(mountHostUnit, statFilter);
        }

        return EffectCompareHelper.Compare(
            GetCardDataFilterStatValue(card, statFilter),
            compareValue,
            effect.targetUnitStatCompareOp);
    }

    public static int GetCardDataFilterStatValue(CardData card, EffectTargetUnitFilterStat stat)
    {
        if (card == null)
        {
            return 0;
        }

        switch (stat)
        {
            case EffectTargetUnitFilterStat.AP:
                return card.power;
            case EffectTargetUnitFilterStat.HP:
                return card.hp;
            case EffectTargetUnitFilterStat.Cost:
                return card.cost;
            case EffectTargetUnitFilterStat.Level:
                return card.IsUnitToken() ? 0 : card.level;
            default:
                return 0;
        }
    }

    public static bool IsChooseOneEffect(this EffectData effect)
    {
        return effect != null
            && effect.type == EffectType.ChooseOne
            && effect.choiceBranches != null
            && effect.choiceBranches.Length > 0;
    }

    public static string FormatTargetFeaturesLabel(this EffectData effect, string separator = "・")
    {
        if (effect == null)
        {
            return string.Empty;
        }

        IReadOnlyList<CardFeatureData> features = effect.GetTargetFeatures();
        if (features.Count == 0)
        {
            return string.Empty;
        }

        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        for (int i = 0; i < features.Count; i++)
        {
            CardFeatureData feature = features[i];
            if (feature == null || string.IsNullOrEmpty(feature.displayName))
            {
                continue;
            }

            if (sb.Length > 0)
            {
                sb.Append(separator);
            }

            sb.Append(feature.displayName);
        }

        return sb.ToString();
    }

    public static bool MatchesTargetFeatureOnCard(this EffectData effect, CardData card)
    {
        if (effect == null || card == null || !effect.HasTargetFeatureFilter())
        {
            return false;
        }

        IReadOnlyList<CardFeatureData> required = effect.GetTargetFeatures();
        if (effect.requireAllTargetFeatures)
        {
            return card.HasAllFeatures(required);
        }

        return card.HasAnyFeature(required);
    }

    public static EffectTargetUnitFilterStat GetTargetUnitFilterStat(this EffectData effect)
    {
        if (effect == null)
        {
            return EffectTargetUnitFilterStat.Unset;
        }

        if (effect.targetUnitFilterStat != EffectTargetUnitFilterStat.Unset)
        {
            return effect.targetUnitFilterStat;
        }

        if (effect.filterTargetUnitLevel)
        {
            return EffectTargetUnitFilterStat.Level;
        }

        return EffectTargetUnitFilterStat.Unset;
    }

    public static bool HasTargetUnitStatFilter(this EffectData effect)
    {
        return effect != null && effect.GetTargetUnitFilterStat() != EffectTargetUnitFilterStat.Unset;
    }

    public static bool HasTargetUnitFilter(this EffectData effect)
    {
        return effect != null
            && (effect.HasTargetFeatureFilter()
                || effect.HasTargetUnitStatFilter()
                || effect.compareTargetStatToSource
                || effect.compareTargetStatToMountHostUnit
                || effect.compareTargetStatToPriorChainPicked
                || !string.IsNullOrWhiteSpace(effect.targetCardNameContains)
                || !string.IsNullOrWhiteSpace(effect.targetCardNameExcludes)
                || effect.requireTargetLacksBreach
                || effect.requireTargetHasNoPilot
                || effect.requireTargetHasPilot
                || effect.requireTargetMountedPilotHasTargetFeature
                || effect.requireTargetDamaged
                || effect.requireTargetIsLinked
                || effect.requireTargetIsNotLinked
                || effect.requireTargetIsRest
                || effect.requireTargetIsNotRest
                || effect.requireTargetHasHighMobility
                || effect.requireTargetLacksHighMobility
                || effect.requireTargetBattlingFriendlyBlocker
                || effect.requireTargetBattlingEnemyHasBlocker
                || effect.requireTargetBattlingSourceUnit);
    }

    /// <summary>
    /// AttackActiveEnemyUnit の「攻撃できる ACTIVE 敵」条件に使うステータス絞り込みがあるか。
    /// Feature 絞り込みは付与先候補用のため、ここでは含めない。
    /// </summary>
    public static bool HasAttackActiveEnemyTargetStatFilter(this EffectData effect)
    {
        return effect != null
            && (effect.HasTargetUnitStatFilter()
                || effect.compareTargetStatToSource
                || effect.requireTargetDamaged);
    }

    /// <summary>
    /// AttackActiveEnemyUnit 用。敵ユニットがステータス条件を満たすか（Feature は見ない）。
    /// 条件未設定なら true。
    /// </summary>
    public static bool MatchesAttackActiveEnemyTargetFilter(
        this EffectData effect,
        CardController targetUnit,
        CardController attacker)
    {
        if (effect == null || targetUnit == null || targetUnit.Data == null || !targetUnit.Data.IsUnitLike())
        {
            return false;
        }

        if (effect.requireTargetHasKeywordEffect && !targetUnit.HasAnyRegisteredKeywordEffect())
        {
            return false;
        }

        if (!effect.HasAttackActiveEnemyTargetStatFilter())
        {
            return true;
        }

        if (effect.requireTargetDamaged && !targetUnit.IsDamagedForWhileDamagedEffects())
        {
            return false;
        }

        if (!effect.HasTargetUnitStatFilter() && !effect.compareTargetStatToSource)
        {
            return true;
        }

        EffectTargetUnitFilterStat statFilter = effect.GetTargetUnitFilterStat();
        if (statFilter == EffectTargetUnitFilterStat.Unset && effect.compareTargetStatToSource)
        {
            statFilter = EffectTargetUnitFilterStat.AP;
        }

        if (statFilter == EffectTargetUnitFilterStat.Unset)
        {
            return true;
        }

        int compareValue = effect.targetUnitStatCompareValue;
        if (effect.compareTargetStatToSource)
        {
            if (attacker == null)
            {
                return false;
            }

            compareValue = GetTargetUnitFilterStatValue(attacker, statFilter);
        }

        return EffectCompareHelper.Compare(
            GetTargetUnitFilterStatValue(targetUnit, statFilter),
            compareValue,
            effect.targetUnitStatCompareOp);
    }

    /// <summary>AttackActiveEnemyUnit を味方ユニットへ手動選択付与するか。</summary>
    public static bool IsAttackActiveEnemyAllyGrant(this EffectData effect)
    {
        return effect != null
            && effect.type == EffectType.AttackActiveEnemyUnit
            && effect.target.IsAllyUnitPickTarget();
    }

    public static int GetTargetUnitFilterStatValue(CardController unit, EffectTargetUnitFilterStat stat)
    {
        if (unit == null)
        {
            return 0;
        }

        switch (stat)
        {
            case EffectTargetUnitFilterStat.AP:
                return unit.CurrentPower;
            case EffectTargetUnitFilterStat.HP:
                return unit.CurrentHp;
            case EffectTargetUnitFilterStat.Cost:
                return unit.CurrentCost;
            case EffectTargetUnitFilterStat.Level:
                // ユニットトークンはレベル 0 として扱う（最低 Lv 選択など）
                if (unit.Data != null && unit.Data.IsUnitToken())
                {
                    return 0;
                }

                return unit.CurrentLevel;
            default:
                return 0;
        }
    }

    /// <summary>
    /// compareTargetStatToSource 用。パイロット効果の「このユニット」は搭乗先の実効値を参照する。
    /// </summary>
    public static CardController ResolveCompareTargetStatSourceCard(
        CardController sourceCard,
        CardController mountHostFallback = null)
    {
        if (sourceCard == null)
        {
            return null;
        }

        if (sourceCard.Data != null && sourceCard.Data.IsUnitLike())
        {
            return sourceCard;
        }

        if (sourceCard.Data != null && sourceCard.Data.IsPilot())
        {
            if (sourceCard.MountedUnit != null
                && sourceCard.MountedUnit.Data != null
                && sourceCard.MountedUnit.Data.IsUnitLike())
            {
                return sourceCard.MountedUnit;
            }

            if (mountHostFallback != null
                && mountHostFallback.Data != null
                && mountHostFallback.Data.IsUnitLike())
            {
                return mountHostFallback;
            }
        }

        return sourceCard;
    }

    /// <summary>
    /// オーナー墓地条件（同 ID 枚数／コマンド枚数）を満たすとき、対象ステータス絞り込みを緩和するか。
    /// </summary>
    public static bool ShouldRelaxTargetUnitStatFilter(
        this EffectData effect,
        CardController sourceCard,
        IReadOnlyList<int> ownerTrashCardIds)
    {
        if (effect == null)
        {
            return false;
        }

        if (effect.relaxTargetUnitStatFilterWhenTrashHasSourceCopies)
        {
            int cardId = sourceCard != null && sourceCard.Data != null ? sourceCard.Data.id : 0;
            if (cardId > 0)
            {
                int needCopies = effect.trashRelaxFilterMinCopies > 0
                    ? effect.trashRelaxFilterMinCopies
                    : 2;
                if (TrashCardQuery.HasAtLeast(ownerTrashCardIds, cardId, needCopies))
                {
                    return true;
                }
            }
        }

        if (effect.relaxTargetUnitStatFilterWhenTrashHasFeature)
        {
            IReadOnlyList<CardFeatureData> relaxFeatures = effect.GetTrashRelaxFeatures();
            if (relaxFeatures.Count > 0)
            {
                int needFeature = effect.trashRelaxFilterMinCopies > 0
                    ? effect.trashRelaxFilterMinCopies
                    : 4;
                if (TrashCardQuery.CountByAnyFeature(ownerTrashCardIds, relaxFeatures) >= needFeature)
                {
                    return true;
                }
            }
        }

        // ST14-014 はアセット側フラグ欠落時もカード ID でコマンド枚数緩和を適用する
        bool relaxByCommands = effect.relaxTargetUnitStatFilterWhenTrashHasCommands
            || IsBlazingMobileSuitRiderDebuff(sourceCard, effect);
        if (relaxByCommands)
        {
            int needCommands = effect.trashRelaxFilterMinCopies > 0
                ? effect.trashRelaxFilterMinCopies
                : 4;
            if (IsBlazingMobileSuitRiderDebuff(sourceCard, effect) && needCommands < 4)
            {
                needCommands = 4;
            }

            if (TrashCardQuery.CountCommands(ownerTrashCardIds) >= needCommands)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// オーナー墓地枚数が閾値以上なら、対象ステータス比較値を緩和後の値にするか。
    /// </summary>
    public static bool ShouldUseRelaxedTargetUnitStatCompareForOwnerTrashCount(
        this EffectData effect,
        CardController sourceCard,
        IReadOnlyList<int> ownerTrashCardIds)
    {
        if (effect == null || !effect.relaxTargetUnitStatCompareWhenOwnerTrashCount)
        {
            return false;
        }

        int need = effect.trashRelaxFilterMinCopies > 0
            ? effect.trashRelaxFilterMinCopies
            : 10;
        int trashCount = ownerTrashCardIds != null ? ownerTrashCardIds.Count : 0;
        // コマンド解決中はまだ墓地に置かれていないことがあるので、発動中のコマンド自身を1枚として数える
        if (sourceCard != null
            && sourceCard.Data != null
            && sourceCard.Data.IsCommand()
            && sourceCard.gameObject != null
            && sourceCard.gameObject.activeInHierarchy)
        {
            trashCount++;
        }

        return trashCount >= need;
    }

    private static bool IsBlazingMobileSuitRiderDebuff(CardController sourceCard, EffectData effect)
    {
        if (sourceCard?.Data == null || effect == null || effect.type != EffectType.Debuff)
        {
            return false;
        }

        if (sourceCard.Data.id == 1000699)
        {
            return true;
        }

        return !string.IsNullOrEmpty(sourceCard.Data.gcgOfficialId)
            && string.Equals(sourceCard.Data.gcgOfficialId, "ST14-014", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// バトルゾーンのユニットが対象フィルタ（Feature / ステータス）を満たすか。
    /// compareTargetStatToPriorChainPicked 時は priorChainStatCompareValue 必須（未指定なら不一致）。
    /// </summary>
    public static bool MatchesTargetUnitFilter(
        this EffectData effect,
        CardController unit,
        CardController sourceCard = null,
        IReadOnlyList<int> ownerTrashCardIds = null,
        int? priorChainStatCompareValue = null,
        bool ownerHasLinkedUnit = false,
        CardController statCompareReference = null)
    {
        if (effect == null || unit == null || unit.Data == null)
        {
            return false;
        }

        if ((effect.AllowsFriendlyDeployedBaseAsBattleTarget()
                || effect.IsRestFriendlyDeployedBaseTarget()
                || effect.IsActivateFriendlyDeployedBaseTarget())
            && unit.Data.type == Type.Base)
        {
            if (unit.CurrentHp <= 0)
            {
                return false;
            }

            if (effect.requireTargetIsRest && !unit.IsRestState)
            {
                return false;
            }

            if ((effect.requireTargetIsNotRest || (effect.type == EffectType.Rest && !effect.allowAlreadyRestedTargets))
                && unit.IsRestState)
            {
                return false;
            }

            if (effect.HasTargetFeatureFilter() && !unit.HasAnyFeature(effect.GetTargetFeatures()))
            {
                return false;
            }

            return true;
        }

        // GD04-049 等: 相手配備ベースはユニット扱いにせず、以降の Lv 条件だけ適用する。
        bool allowEnemyDeployedBase = effect.AllowsEnemyUnitOrBaseAsBattleTarget()
            && unit.Data.type == Type.Base;
        if (allowEnemyDeployedBase)
        {
            if (unit.CurrentHp <= 0)
            {
                return false;
            }
        }
        else if (!unit.Data.IsUnitLike())
        {
            return false;
        }

        if (effect.HasTargetFeatureFilter()
            && !effect.requireTargetMountedPilotHasTargetFeature
            && !unit.HasAnyFeature(effect.GetTargetFeatures()))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(effect.targetCardNameContains)
            && !CardNameContainsMatcher.Matches(unit.Data.cardName, effect.targetCardNameContains.Trim()))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(effect.targetCardNameExcludes)
            && CardNameContainsMatcher.MatchesExcludeNeedle(
                unit.Data.cardName,
                effect.targetCardNameExcludes.Trim()))
        {
            return false;
        }

        if (effect.requireTargetLacksBreach && unit.GetBreachAmount() > 0)
        {
            return false;
        }

        if (effect.requireTargetHasNoPilot && unit.MountedPilot != null)
        {
            return false;
        }

        if (effect.requireTargetHasPilot && (unit.MountedPilot == null || unit.MountedPilot.Data == null
            || !unit.MountedPilot.Data.IsPilot()))
        {
            return false;
        }

        if (effect.requireTargetMountedPilotHasTargetFeature)
        {
            CardController mountedPilot = unit.MountedPilot;
            if (mountedPilot == null || mountedPilot.Data == null || !mountedPilot.Data.IsPilot())
            {
                return false;
            }

            if (effect.HasTargetFeatureFilter()
                && !mountedPilot.HasAnyFeature(effect.GetTargetFeatures()))
            {
                return false;
            }
        }

        // AttackActiveEnemy の味方付与では、ダメージ中は「攻撃できる敵」の条件。付与先には使わない。
        if (effect.requireTargetDamaged
            && !effect.IsAttackActiveEnemyAllyGrant()
            && !unit.IsDamagedForWhileDamagedEffects())
        {
            return false;
        }

        if (effect.requireTargetIsLinked
            && !UnitLinkExtensions.HasValidLinkPilot(unit.Data, unit.MountedPilot))
        {
            return false;
        }

        if (effect.requireTargetIsNotLinked
            && UnitLinkExtensions.HasValidLinkPilot(unit.Data, unit.MountedPilot))
        {
            return false;
        }

        if (effect.requireTargetIsRest && !unit.IsRestState)
        {
            return false;
        }

        if (effect.requireTargetIsNotRest && unit.IsRestState)
        {
            return false;
        }

        if (effect.requireTargetHasHighMobility && !unit.HasHighMobilityAbility())
        {
            return false;
        }

        if (effect.requireTargetLacksHighMobility && unit.HasHighMobilityAbility())
        {
            return false;
        }

        EffectTargetUnitFilterStat statFilter = effect.GetTargetUnitFilterStat();
        if (statFilter == EffectTargetUnitFilterStat.Unset
            && (effect.compareTargetStatToSource || effect.compareTargetStatToPriorChainPicked))
        {
            statFilter = EffectTargetUnitFilterStat.AP;
        }

        if (statFilter != EffectTargetUnitFilterStat.Unset
            && !effect.autoSelectHighestUnitStat
            && !effect.autoSelectLowestUnitStat)
        {
            if (effect.ShouldRelaxTargetUnitStatFilter(sourceCard, ownerTrashCardIds))
            {
                return true;
            }

            int compareValue = effect.targetUnitStatCompareValue;
            if (effect.relaxTargetUnitStatFilterWhenOwnerHasLinkedUnit && ownerHasLinkedUnit)
            {
                compareValue = effect.relaxedTargetUnitStatCompareValue > 0
                    ? effect.relaxedTargetUnitStatCompareValue
                    : compareValue;
            }

            if (effect.ShouldUseRelaxedTargetUnitStatCompareForOwnerTrashCount(sourceCard, ownerTrashCardIds))
            {
                compareValue = effect.relaxedTargetUnitStatCompareValue > 0
                    ? effect.relaxedTargetUnitStatCompareValue
                    : compareValue;
            }

            if (effect.compareTargetStatToPriorChainPicked)
            {
                if (!priorChainStatCompareValue.HasValue)
                {
                    return false;
                }

                compareValue = priorChainStatCompareValue.Value;
            }
            else if (effect.compareTargetStatToMountHostUnit)
            {
                if (statCompareReference == null)
                {
                    return false;
                }

                compareValue = GetTargetUnitFilterStatValue(statCompareReference, statFilter);
            }
            else if (effect.compareTargetStatToSource)
            {
                CardController compareSource = ResolveCompareTargetStatSourceCard(
                    sourceCard,
                    statCompareReference);
                if (compareSource == null)
                {
                    return false;
                }

                compareValue = GetTargetUnitFilterStatValue(compareSource, statFilter);
            }

            if (!EffectCompareHelper.Compare(
                GetTargetUnitFilterStatValue(unit, statFilter),
                compareValue,
                effect.targetUnitStatCompareOp))
            {
                return false;
            }
        }

        return true;
    }

    public static string FormatTargetUnitFilterStatLabel(EffectTargetUnitFilterStat stat)
    {
        switch (stat)
        {
            case EffectTargetUnitFilterStat.AP:
                return "AP";
            case EffectTargetUnitFilterStat.HP:
                return "HP";
            case EffectTargetUnitFilterStat.Cost:
                return "Cost";
            case EffectTargetUnitFilterStat.Level:
                return "Lv";
            default:
                return string.Empty;
        }
    }

    public static string FormatTargetUnitFilterDescription(this EffectData effect)
    {
        if (effect == null || !effect.HasTargetUnitFilter())
        {
            return string.Empty;
        }

        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        string featureLabel = effect.FormatTargetFeaturesLabel("/");
        if (!string.IsNullOrEmpty(featureLabel))
        {
            sb.Append(featureLabel);
        }

        EffectTargetUnitFilterStat statFilter = effect.GetTargetUnitFilterStat();
        if (statFilter == EffectTargetUnitFilterStat.Unset
            && (effect.compareTargetStatToSource || effect.compareTargetStatToPriorChainPicked))
        {
            statFilter = EffectTargetUnitFilterStat.AP;
        }

        if (statFilter != EffectTargetUnitFilterStat.Unset)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(FormatTargetUnitFilterStatLabel(statFilter));
            if (effect.compareTargetStatToPriorChainPicked)
            {
                sb.Append(FormatCompareOpSymbol(effect.targetUnitStatCompareOp))
                    .Append(GameLocale.T("直前選択", "prior pick"))
                    .Append(FormatTargetUnitFilterStatLabel(statFilter));
            }
            else if (effect.compareTargetStatToSource)
            {
                sb.Append(FormatCompareOpSymbol(effect.targetUnitStatCompareOp))
                    .Append(GameLocale.T("自", "self"))
                    .Append(FormatTargetUnitFilterStatLabel(statFilter));
            }
            else
            {
                sb.Append(FormatCompareOpSymbol(effect.targetUnitStatCompareOp))
                    .Append(effect.targetUnitStatCompareValue);
            }
        }

        if (effect.requireTargetHasNoPilot)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(GameLocale.T("パイロット未セット", "no pilot"));
        }

        if (effect.requireTargetHasPilot)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(GameLocale.T("パイロットセット中", "paired pilot"));
        }

        if (effect.requireTargetMountedPilotHasTargetFeature)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(GameLocale.T("指定特徴のパイロットセット中", "paired pilot with trait"));
        }

        if (effect.requireTargetLacksBreach)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(GameLocale.T("突破なし", "no Breach"));
        }

        if (effect.requireTargetDamaged)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(GameLocale.T("ダメージ受け", "damaged"));
        }

        if (effect.requireTargetIsLinked)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(GameLocale.T("リンク中", "Linked"));
        }

        if (effect.requireTargetBattlingEnemyUnit)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(GameLocale.T("相手ユニットとバトル中", "battling an enemy Unit"));
        }

        if (effect.requireTargetBattlingEnemyHasBlocker)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(GameLocale.T(
                "《ブロッカー》の相手とバトル中",
                "battling an enemy Unit with Blocker"));
        }

        if (effect.requireTargetBattlingFriendlyBlocker)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(GameLocale.T("味方ブロッカーとバトル中", "battling a friendly Blocker"));
        }

        if (effect.requireTargetBattlingSourceUnit)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(GameLocale.T("このユニットとバトル中", "battling this Unit"));
        }

        if (effect.requireTargetIsNotLinked)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(GameLocale.T("リンクユニット以外", "non-Linked"));
        }

        if (effect.requireTargetIsRest)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(GameLocale.T("REST", "REST"));
        }

        if (effect.requireTargetIsNotRest)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(GameLocale.T("ACTIVE", "ACTIVE"));
        }

        if (effect.requireTargetHasHighMobility)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(GameLocale.T("高機動", "High Maneuver"));
        }

        if (effect.requireTargetLacksHighMobility)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(GameLocale.T("高機動なし", "no High Maneuver"));
        }

        return sb.ToString();
    }
    public static string FormatAttackActiveEnemyTargetStatDescription(this EffectData effect)
    {
        if (effect == null || !effect.HasAttackActiveEnemyTargetStatFilter())
        {
            return string.Empty;
        }

        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        if (effect.requireTargetDamaged)
        {
            sb.Append(GameLocale.T("ダメージ中", "damaged"));
        }

        EffectTargetUnitFilterStat statFilter = effect.GetTargetUnitFilterStat();
        if (statFilter == EffectTargetUnitFilterStat.Unset && effect.compareTargetStatToSource)
        {
            statFilter = EffectTargetUnitFilterStat.AP;
        }

        if (statFilter != EffectTargetUnitFilterStat.Unset)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(FormatTargetUnitFilterStatLabel(statFilter));
            if (effect.compareTargetStatToSource)
            {
                sb.Append(FormatCompareOpSymbol(effect.targetUnitStatCompareOp))
                    .Append(GameLocale.T("自", "self"))
                    .Append(FormatTargetUnitFilterStatLabel(statFilter));
            }
            else
            {
                sb.Append(FormatCompareOpSymbol(effect.targetUnitStatCompareOp))
                    .Append(effect.targetUnitStatCompareValue);
            }
        }

        return sb.ToString();
    }

    private static string FormatCompareOpSymbol(EffectCompareOperator op)
    {
        switch (op)
        {
            case EffectCompareOperator.GreaterOrEqual:
                return "≥";
            case EffectCompareOperator.Greater:
                return ">";
            case EffectCompareOperator.Equal:
                return "=";
            case EffectCompareOperator.LessOrEqual:
                return "≤";
            case EffectCompareOperator.Less:
                return "<";
            default:
                return "?";
        }
    }

    public static string FormatEffectSelectionSummary(this EffectData effect)
    {
        if (effect == null)
        {
            return string.Empty;
        }

        if (effect.type == EffectType.RedirectIncomingBattleDamage)
        {
            string redirectFilter = effect.FormatTargetUnitFilterDescription();
            return string.IsNullOrEmpty(redirectFilter)
                ? GameLocale.T(
                    "代わりにダメージを受けるカードを選択",
                    "Choose a card to take the damage instead")
                : GameLocale.T(
                    $"代わりにダメージを受けるカードを選択（〔ネオジオン〕／〔遠隔兵器〕ユニット、または〔ネオジオン〕ベース）",
                    $"Choose a card to take the damage instead (Neo Zeon / Remote Weapon Unit, or Neo Zeon Base)");
        }

        string filter = effect.FormatTargetUnitFilterDescription();
        string statNote = effect.statTarget == EffectStatTarget.IncomingDamageReduction
            || effect.statTarget == EffectStatTarget.BattleDamageFromEnemyUnitReduction
            ? GameLocale.T(" / ダメージ軽減", " / Damage reduction")
            : string.Empty;
        if (string.IsNullOrEmpty(filter))
        {
            return GameLocale.T(
                $"{effect.type} / {effect.target} / 値:{effect.value}{statNote}",
                $"{effect.type} / {effect.target} / Value:{effect.value}{statNote}");
        }

        return GameLocale.T(
            $"{effect.type} / {effect.target} / 値:{effect.value}{statNote} / 条件:{filter}",
            $"{effect.type} / {effect.target} / Value:{effect.value}{statNote} / Filter:{filter}");
    }
    // 味方ユニットが敵ユニットからダメージを受ける効果を適用する
    public static bool WillmyunittakedamagefromtheopponentFilter(this EffectData effect, CardController unit)
    {
        if (effect == null || unit == null || unit.Data == null || !unit.Data.IsUnitLike())
        {
            return false;
        }
        return effect.MatchesTargetUnitFilter(unit);
    }

    /// <summary>Look 直後に見た山札カードが effect の Feature／カード種類／ステータスフィルタに合うか。</summary>
    public static bool MatchesLookedCardDataFeatureFilter(
        this EffectData effect,
        CardData card,
        CardController mountHostUnit = null)
    {
        if (effect == null || card == null)
        {
            return false;
        }

        if (!effect.MatchesTargetCardTypeFilter(card))
        {
            return false;
        }

        // Feature 未指定でも種類フィルタ（例: パイロットのみ）があれば通す。
        // allowAnyLookedCard なら見たカードすべて可（ST14-006 等）。
        if (!effect.HasTargetFeatureFilter())
        {
            if (!effect.filterByTargetCardType && !effect.filterTargetAsUnitOrPilot)
            {
                if (!effect.allowAnyLookedCard)
                {
                    return false;
                }
            }
        }
        else if (!effect.MatchesTargetFeatureOnCard(card))
        {
            return false;
        }

        if (effect.filterTargetUnitColor && card.color != (CardColor)effect.filterTargetUnitColorValue)
        {
            return false;
        }

        return effect.MatchesCardDataStatFilter(card, mountHostUnit);
    }

    /// <summary>
    /// Look 直後の配備候補フィルタ（種類＋Feature＋印刷ステータス）。
    /// Feature 必須の AddToHandFromLooked とは別に、DeployUnitFromLooked 用。
    /// </summary>
    public static bool MatchesLookedCardDataDeployFilter(this EffectData effect, CardData card)
    {
        if (effect == null || card == null || !card.IsUnitLike())
        {
            return false;
        }

        if (!effect.MatchesTargetCardTypeFilter(card))
        {
            return false;
        }

        if (effect.HasTargetFeatureFilter() && !effect.MatchesTargetFeatureOnCard(card))
        {
            return false;
        }

        return effect.MatchesCardDataStatFilter(card);
    }

    /// <summary>DeployUnit の配備体数（value≤0 は 1）。</summary>
    public static int GetDeployUnitCount(this EffectData effect, int resolvedMagnitude)
    {
        if (effect == null || effect.type != EffectType.DeployUnit)
        {
            return 0;
        }

        return resolvedMagnitude > 0 ? resolvedMagnitude : 1;
    }

    /// <summary>GrantAttackFlag の付与体数（value≤0 は 1）。</summary>
    public static int GetGrantAttackFlagCount(this EffectData effect, int resolvedMagnitude)
    {
        if (effect == null || effect.type != EffectType.GrantAttackFlag)
        {
            return 0;
        }

        return resolvedMagnitude > 0 ? resolvedMagnitude : 1;
    }

    /// <summary>手動ユニット選択の最低体数。</summary>
    public static int GetSelectMinCount(this EffectData effect)
    {
        if (effect == null)
        {
            return 1;
        }

        if (effect.selectMinCount > 0)
        {
            return effect.selectMinCount;
        }

        return effect.selectionMode.IsMultipleUnitPickMode() ? 1 : 1;
    }

    /// <summary>手動ユニット選択の最大体数（候補数で上限クリップ）。</summary>
    public static int GetSelectMaxCount(this EffectData effect, int candidateCount = int.MaxValue)
    {
        if (effect == null)
        {
            return 1;
        }

        if (effect.selectionMode.IsImmediateSinglePick())
        {
            return 1;
        }

        int configuredMax = effect.selectMaxCount > 0 ? effect.selectMaxCount : int.MaxValue;
        if (candidateCount <= 0 || candidateCount == int.MaxValue)
        {
            return configuredMax;
        }

        return Mathf.Min(configuredMax, candidateCount);
    }

    public static ObservedUnitTriggerKind ResolveObservedUnitTriggerKind(this EffectData effect)
    {
        if (effect == null || effect.observedUnitTriggerKind == ObservedUnitTriggerKind.Unset)
        {
            return ObservedUnitTriggerKind.EnemyUnitDestroyed;
        }

        return effect.observedUnitTriggerKind;
    }

    public static string FormatSelectCountRangeLabel(this EffectData effect)
    {
        if (effect == null)
        {
            return string.Empty;
        }

        int min = effect.GetSelectMinCount();
        int max = effect.GetSelectMaxCount();
        if (min == max)
        {
            return GameLocale.T($"（{min}体）", $" ({min})");
        }

        if (max >= 9999)
        {
            return GameLocale.T($"（{min}体以上）", $" ({min}+)");
        }

        return GameLocale.T($"（{min}〜{max}体）", $" ({min}–{max})");
    }

    /// <summary>バトルゾーンの手動選択候補がカード種類・AttackFlg 条件を満たすか。</summary>
    public static bool MatchesSelectableBattleZoneTarget(this EffectData effect, CardController unit)
    {
        if (effect == null || unit == null || unit.Data == null)
        {
            return false;
        }

        // GD06-018 等: 戦闘ダメージの受け替え先は味方ユニットに加え、配備ベースも可。
        if (effect.type == EffectType.RedirectIncomingBattleDamage
            && unit.Data.type == Type.Base
            && unit.CurrentHp > 0)
        {
            if (effect.HasTargetFeatureFilter() && !unit.HasAnyFeature(effect.GetTargetFeatures()))
            {
                return false;
            }

            return true;
        }

        // GD04-129 等: Damage の「自身」は配備ベースでも可（ユニット限定フィルタを通さない）。
        if (effect.type == EffectType.Damage
            && effect.target == TargetType.Self
            && unit.Data.type == Type.Base
            && unit.CurrentHp > 0)
        {
            return true;
        }

        // ホタルビ等: Rest の「自身」は配備ベースでも可（ユニット限定フィルタを通さない）。
        if (effect.type == EffectType.Rest
            && effect.target == TargetType.Self
            && unit.Data.type == Type.Base
            && unit.CurrentHp > 0)
        {
            if (effect.requireTargetIsRest && !unit.IsRestState)
            {
                return false;
            }

            if ((effect.requireTargetIsNotRest || !effect.allowAlreadyRestedTargets) && unit.IsRestState)
            {
                return false;
            }

            return true;
        }

        // GD04-049 等: 相手ユニット／ベース破壊。Lv 条件は FilterTargetsByUnitCondition で適用する。
        if (effect.AllowsEnemyUnitOrBaseAsBattleTarget()
            && unit.Data.type == Type.Base
            && unit.CurrentHp > 0)
        {
            return true;
        }

        // GD02-069 等: アクティブの味方配備ベースを REST する。
        // GD02-120 等: 味方ユニット／ベースの回復。
        if ((effect.IsRestFriendlyDeployedBaseTarget()
                || effect.IsActivateFriendlyDeployedBaseTarget()
                || effect.AllowsFriendlyDeployedBaseAsBattleTarget())
            && unit.Data.type == Type.Base
            && unit.CurrentHp > 0)
        {
            if (effect.requireTargetIsRest && !unit.IsRestState)
            {
                return false;
            }

            if (effect.requireTargetIsNotRest && unit.IsRestState)
            {
                return false;
            }

            if (effect.filterTargetUnitColor
                && unit.Data.color != (CardColor)effect.filterTargetUnitColorValue)
            {
                return false;
            }

            if (effect.HasTargetFeatureFilter() && !unit.HasAnyFeature(effect.GetTargetFeatures()))
            {
                return false;
            }

            return true;
        }

        if (!unit.Data.IsUnitLike())
        {
            return false;
        }

        if (effect.filterByTargetCardType && !effect.MatchesTargetCardTypeFilter(unit.Data))
        {
            return false;
        }

        if (effect.filterTargetIsBlocker && !unit.HasBlockerKeywordForEffectTarget())
        {
            return false;
        }

        if (effect.filterTargetUnitColor
            && unit.Data.color != (CardColor)effect.filterTargetUnitColorValue)
        {
            return false;
        }

        // AttackActiveEnemy の味方付与では、ダメージ中は「攻撃できる敵」の条件。付与先には使わない。
        if (effect.requireTargetDamaged
            && !effect.IsAttackActiveEnemyAllyGrant()
            && !unit.IsDamagedForWhileDamagedEffects())
        {
            return false;
        }

        if (effect.requireTargetIsLinked
            && !UnitLinkExtensions.HasValidLinkPilot(unit.Data, unit.MountedPilot))
        {
            return false;
        }

        if (effect.requireTargetIsNotLinked
            && UnitLinkExtensions.HasValidLinkPilot(unit.Data, unit.MountedPilot))
        {
            return false;
        }

        if (effect.requireTargetIsRest && !unit.IsRestState)
        {
            return false;
        }

        if (effect.requireTargetIsNotRest && unit.IsRestState)
        {
            return false;
        }

        if (effect.requireTargetHasPilot && (unit.MountedPilot == null || unit.MountedPilot.Data == null
            || !unit.MountedPilot.Data.IsPilot()))
        {
            return false;
        }

        if (effect.requireTargetMountedPilotHasTargetFeature)
        {
            CardController mountedPilot = unit.MountedPilot;
            if (mountedPilot == null || mountedPilot.Data == null || !mountedPilot.Data.IsPilot())
            {
                return false;
            }

            if (effect.HasTargetFeatureFilter()
                && !mountedPilot.HasAnyFeature(effect.GetTargetFeatures()))
            {
                return false;
            }
        }

        if (effect.requireTargetHasHighMobility && !unit.HasHighMobilityAbility())
        {
            return false;
        }

        if (effect.requireTargetLacksHighMobility && unit.HasHighMobilityAbility())
        {
            return false;
        }

        if (effect.type == EffectType.GrantAttackFlag
            && effect.grantAttackFlagOnlyIfOff
            && unit.AttackFlgState != AttackFlg.False)
        {
            return false;
        }

        return true;
    }

    /// <summary>DiscardFromHand の手札候補が種類・色・Feature フィルタを満たすか。</summary>
    public static bool MatchesHandDiscardCandidate(this EffectData effect, CardData card)
    {
        if (effect == null || card == null)
        {
            return false;
        }

        if (effect.type == EffectType.MountPilotFromHand && !card.IsPilot())
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(effect.targetCardNameContains)
            && !CardNameContainsMatcher.Matches(card.cardName, effect.targetCardNameContains.Trim()))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(effect.targetCardNameExcludes)
            && CardNameContainsMatcher.MatchesExcludeNeedle(card.cardName, effect.targetCardNameExcludes.Trim()))
        {
            return false;
        }

        if (effect.filterByTargetCardType && !effect.MatchesTargetCardTypeFilter(card))
        {
            return false;
        }

        if (effect.filterTargetUnitColor && card.color != (CardColor)effect.filterTargetUnitColorValue)
        {
            return false;
        }

        if (effect.HasTargetFeatureFilter() && !effect.MatchesTargetFeatureOnCard(card))
        {
            return false;
        }

        if (!effect.MatchesCardDataStatFilter(card))
        {
            return false;
        }

        return true;
    }

    /// <summary>Hand/Trash 配備候補が deployCardId / Feature フィルタを満たすか。</summary>
    public static bool MatchesDeployCandidateFilter(this EffectData effect, CardData card)
    {
        if (effect == null || card == null || !card.IsUnitLike())
        {
            return false;
        }

        if (effect.filterByDeployCardId && effect.deployCardId > 0 && card.id != effect.deployCardId)
        {
            return false;
        }

        if (effect.filterDeployCandidateByFeature && effect.HasTargetFeatureFilter()
            && !effect.MatchesTargetFeatureOnCard(card))
        {
            return false;
        }

        if (effect.filterByTargetCardType && !effect.MatchesTargetCardTypeFilter(card))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(effect.targetCardNameContains)
            && !CardNameContainsMatcher.Matches(card.cardName, effect.targetCardNameContains.Trim()))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(effect.targetCardNameExcludes)
            && CardNameContainsMatcher.MatchesExcludeNeedle(card.cardName, effect.targetCardNameExcludes.Trim()))
        {
            return false;
        }

        if (!effect.MatchesCardDataStatFilter(card))
        {
            return false;
        }

        return true;
    }

    /// <summary>トラッシュからの Base 配備候補が種類・Feature・ID フィルタを満たすか。</summary>
    public static bool MatchesDeployBaseCandidateFilter(this EffectData effect, CardData card)
    {
        if (effect == null || card == null || card.type != Type.Base)
        {
            return false;
        }

        if (effect.filterByDeployCardId && effect.deployCardId > 0 && card.id != effect.deployCardId)
        {
            return false;
        }

        if (effect.filterByTargetCardType && !effect.MatchesTargetCardTypeFilter(card))
        {
            return false;
        }

        if (!effect.MatchesTargetFeatureFilter(card))
        {
            return false;
        }

        return true;
    }

    /// <summary>DeployUnit が手札／トラッシュからの選択 UI を要するか。</summary>
    public static bool RequiresDeployUnitZoneSelection(this EffectData effect)
    {
        if (effect == null || effect.type != EffectType.DeployUnit)
        {
            return false;
        }

        if (effect.deployUnitSource == DeployUnitSource.Hand)
        {
            return effect.selectionMode.RequiresManualUnitPick();
        }

        // 味方トークンを選んで同種を配備（GD06-021 Turn X (Top) 等）
        if (effect.IsCopySelectedAllyTokenDeploy())
        {
            return true;
        }

        return effect.deployUnitSource == DeployUnitSource.Trash;
    }

    /// <summary>味方ユニットトークン1体を選び、同じ種類のトークンを配備する。</summary>
    public static bool IsCopySelectedAllyTokenDeploy(this EffectData effect)
    {
        return effect != null
            && effect.type == EffectType.DeployUnit
            && effect.deployUnitSource == DeployUnitSource.Token
            && effect.deployCardId <= 0
            && effect.target == TargetType.TokenUnit
            && effect.selectionMode.RequiresManualUnitPick();
    }

    /// <summary>DeployBase がトラッシュからの選択 UI を要するか。</summary>
    public static bool RequiresDeployBaseFromTrashSelection(this EffectData effect)
    {
        return effect != null
            && effect.type == EffectType.DeployBase
            && effect.deployUnitSource == DeployUnitSource.Trash;
    }
}

[Serializable]
public class TimedEffectData
{
    public EffectTiming timing;

    [Tooltip("空なら条件なし（常に発動）。1件以上はすべて満たすと発動（AND）。")]
    public List<EffectActivationCondition> activationConditions = new List<EffectActivationCondition>();

    [Tooltip("true のとき activationConditions はチェーン観測カードを参照。観測が空ならブロック全体をスキップ。")]
    public bool requireChainObservationContext;

    [Tooltip("設定時は named_effect_master.json のプリセットを使用。空なら effects を使用。")]
    public string effectsName;

    [Tooltip("effectsName が空のときのインライン効果。effectsName 設定時は参照されない。")]
    public List<EffectData> effects = new List<EffectData>();

    [Tooltip("能動発動（OnMain 等）時に支払うリソース。0 のとき手札コマンドはカードのコスト、場のユニットは無料。")]
    public int activationCost;

    [Tooltip("true のときこの timed ブロックは1ターンに1回まで（能動発動 / OnUnitDestroyedByOwnerEffect 等の受動トリガー）。")]
    public bool oncePerTurn;

    [Tooltip(
        "OnAction 専用。true のときアクションステップで必須発動。"
        + "未使用のあいだ ActionEnd / Cancel を押せない（他カードでも再利用可）。")]
    public bool forcedAction;

    [Tooltip("OnObservedUnitTrigger: 応答する監視イベント種別。Unset なら全種別に応答。")]
    public ObservedUnitTriggerKind observedUnitTriggerKind = ObservedUnitTriggerKind.Unset;
}

public static class TimedEffectDataExtensions
{
    public static bool HasActivationConditions(this TimedEffectData timed)
    {
        return timed != null
            && timed.activationConditions != null
            && timed.activationConditions.Count > 0;
    }

    /// <summary>
    /// 【ターン1回】効果でレストになったとき、強制で自身をアクティブにする（GD04-041 スローネドライ）。
    /// 能動レスト起動（レストして効果発動）にはしない。
    /// </summary>
    public static bool IsOnRestByEffectForcedActivateBlock(this TimedEffectData timed)
    {
        if (timed == null || timed.timing != EffectTiming.OnRest || !timed.HasResolvedEffects())
        {
            return false;
        }

        if (string.Equals(
                timed.effectsName,
                "ActivateSelf_OnRestByEffect",
                StringComparison.Ordinal))
        {
            return true;
        }

        IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
        bool any = false;
        for (int i = 0; i < resolved.Count; i++)
        {
            EffectData effect = resolved[i];
            if (effect == null)
            {
                continue;
            }

            if (effect.type != EffectType.Activate || effect.target != TargetType.Self)
            {
                return false;
            }

            any = true;
        }

        return any;
    }

    public static bool ShouldDeferActivationToRunTime(this TimedEffectData timed)
    {
        if (timed == null)
        {
            return false;
        }

        if (timed.requireChainObservationContext)
        {
            return true;
        }

        if (timed.IsFieldOwnerTurnStatPassiveBlock()
            || timed.IsFieldNotOwnerTurnStatPassiveBlock())
        {
            return true;
        }

        return EffectActivationEvaluator.ContainsObservedCardCondition(timed.activationConditions);
    }

    /// <summary>Self 向けの Buff/Debuff（コスト・レベル等）だけのブロックか。</summary>
    public static bool ContainsOnlySelfStatBuffDebuffEffects(this TimedEffectData timed)
    {
        IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
        if (resolved.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < resolved.Count; i++)
        {
            EffectData e = resolved[i];
            if (e == null)
            {
                continue;
            }

            if (e.type != EffectType.Buff && e.type != EffectType.Debuff)
            {
                return false;
            }

            if (e.target != TargetType.Self)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>activationConditions に「自ターンのみ」(OwnerTurn) が含まれるか。</summary>
    public static bool HasOwnerTurnActivationRequirement(this TimedEffectData timed)
    {
        if (timed?.activationConditions == null)
        {
            return false;
        }

        for (int i = 0; i < timed.activationConditions.Count; i++)
        {
            EffectActivationCondition c = timed.activationConditions[i];
            if (c != null && c.turnCheck == EffectTurnCheckKind.OwnerTurn)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>activationConditions に「相手ターンのみ」(NotOwnerTurn) が含まれるか。</summary>
    public static bool HasNotOwnerTurnActivationRequirement(this TimedEffectData timed)
    {
        if (timed?.activationConditions == null)
        {
            return false;
        }

        for (int i = 0; i < timed.activationConditions.Count; i++)
        {
            EffectActivationCondition c = timed.activationConditions[i];
            if (c != null && c.turnCheck == EffectTurnCheckKind.NotOwnerTurn)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// OnPilotMounted + 自ターン + 味方全体等の盤面 Buff/Debuff。
    /// <see cref="IsFieldOwnerTurnStatPassiveBlock"/> と同等だが、分類漏れ時のフォールバックにも使う。
    /// </summary>
    public static bool MatchesOwnerTurnMountFieldPassivePattern(this TimedEffectData timed)
    {
        if (timed == null || timed.timing != EffectTiming.OnPilotMounted)
        {
            return false;
        }

        if (!timed.HasOwnerTurnActivationRequirement() || !timed.HasResolvedEffects())
        {
            return false;
        }

        IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
        for (int i = 0; i < resolved.Count; i++)
        {
            EffectData effect = resolved[i];
            if (effect == null)
            {
                continue;
            }

            if (effect.type != EffectType.Buff && effect.type != EffectType.Debuff)
            {
                continue;
            }

            if (effect.target == TargetType.Self)
            {
                continue;
            }

            return true;
        }

        return false;
    }

    /// <summary>盤面ユニットへ掛ける自ターン限定 Buff/Debuff（手札パッシブ以外）。</summary>
    public static bool IsFieldOwnerTurnStatPassiveBlock(this TimedEffectData timed)
    {
        if (timed == null || !timed.HasOwnerTurnActivationRequirement() || timed.IsHandConditionalPassiveBlock())
        {
            return false;
        }

        IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
        for (int i = 0; i < resolved.Count; i++)
        {
            EffectData effect = resolved[i];
            if (effect == null)
            {
                continue;
            }

            if (effect.type != EffectType.Buff && effect.type != EffectType.Debuff)
            {
                continue;
            }

            if (effect.target == TargetType.Self)
            {
                continue;
            }

            return true;
        }

        return false;
    }

    /// <summary>盤面ユニットへ掛ける相手ターン限定 Buff/Debuff（GD06-085 ギンガム等）。</summary>
    public static bool IsFieldNotOwnerTurnStatPassiveBlock(this TimedEffectData timed)
    {
        if (timed == null || !timed.HasNotOwnerTurnActivationRequirement() || timed.IsHandConditionalPassiveBlock())
        {
            return false;
        }

        IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
        for (int i = 0; i < resolved.Count; i++)
        {
            EffectData effect = resolved[i];
            if (effect == null)
            {
                continue;
            }

            if (effect.type != EffectType.Buff && effect.type != EffectType.Debuff)
            {
                continue;
            }

            if (effect.target == TargetType.Self)
            {
                continue;
            }

            return true;
        }

        return false;
    }

    /// <summary>
    /// 盤面ユニット自身の自ターン Self Buff/Debuff（キュリオス等）。
    /// MountedPilot 条件を含むものだけ。Trigger では解決せず RefreshConditionalFieldSelfStatPassives で維持する。
    /// </summary>
    public static bool IsFieldOwnerTurnSelfStatPassiveBlock(this TimedEffectData timed)
    {
        if (timed == null
            || !timed.HasOwnerTurnActivationRequirement()
            || !timed.HasMountedPilotActivationRequirement()
            || !timed.ContainsOnlySelfStatBuffDebuffEffects()
            || timed.IsHandConditionalPassiveBlock())
        {
            return false;
        }

        return true;
    }

    /// <summary>手札枚数 × value の Self Buff/Debuff（GGumega 等）。条件なしでも Refresh で維持する。</summary>
    public static bool HasOwnerHandCountSelfStatValueScale(this TimedEffectData timed)
    {
        if (timed == null || !timed.ContainsOnlySelfStatBuffDebuffEffects())
        {
            return false;
        }

        IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
        for (int i = 0; i < resolved.Count; i++)
        {
            EffectData effect = resolved[i];
            if (effect == null)
            {
                continue;
            }

            if (effect.valueMode == EffectValueMode.MultiplyByBoardCount
                && effect.valueCountKind == EffectValueCountKind.HandCards)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// トラッシュのカード名が異なる〔特徴〕パイロット／コマンド数 × value の Self Buff。
    /// 条件なしでも RefreshConditionalFieldSelfStatPassives で維持する。
    /// </summary>
    public static bool HasDistinctTrashPilotOrCommandNameValueScale(this TimedEffectData timed)
    {
        if (timed == null || !timed.ContainsOnlySelfStatBuffDebuffEffects())
        {
            return false;
        }

        IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
        for (int i = 0; i < resolved.Count; i++)
        {
            EffectData effect = resolved[i];
            if (effect == null)
            {
                continue;
            }

            if (effect.valueMode == EffectValueMode.MultiplyByBoardCount
                && effect.valueCountKind == EffectValueCountKind.DistinctTrashPilotOrCommandNamesWithFeature)
            {
                return true;
            }
        }

        return false;
    }

    public static bool HasTrashHasFeatureActivationRequirement(this TimedEffectData timed)
    {
        return timed.HasTrashZoneActivationRequirement();
    }

    /// <summary>
    /// トラッシュ枚数・中身を参照する条件（CompareTrashCardCount / TrashHasFeature 等）。
    /// 枚数が変わるたびに Refresh で張り直す。
    /// </summary>
    public static bool HasTrashZoneActivationRequirement(this TimedEffectData timed)
    {
        if (timed?.activationConditions == null)
        {
            return false;
        }

        for (int i = 0; i < timed.activationConditions.Count; i++)
        {
            EffectActivationCondition c = timed.activationConditions[i];
            if (c == null)
            {
                continue;
            }

            if (c.checkKind == EffectActivationCheckKind.TrashHasFeature
                || c.checkKind == EffectActivationCheckKind.TrashHasCardId
                || c.checkKind == EffectActivationCheckKind.TrashLacksCardId
                || c.checkKind == EffectActivationCheckKind.TrashHasCardType
                || c.checkKind == EffectActivationCheckKind.TrashHasColor
                || c.checkKind == EffectActivationCheckKind.CompareTrashCardCount)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>相手のベースがいない間の Self パッシブ（キャリス・ノーティラス等）。</summary>
    public static bool HasOpponentHasNoBaseActivationRequirement(this TimedEffectData timed)
    {
        if (timed?.activationConditions == null)
        {
            return false;
        }

        for (int i = 0; i < timed.activationConditions.Count; i++)
        {
            EffectActivationCondition c = timed.activationConditions[i];
            if (c != null && c.checkKind == EffectActivationCheckKind.OpponentHasNoBase)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>味方配備ベースが場にいる間の Self パッシブ（カミユ／メッサー等）。</summary>
    public static bool HasOwnerHasDeployedBaseActivationRequirement(this TimedEffectData timed)
    {
        if (timed?.activationConditions == null)
        {
            return false;
        }

        for (int i = 0; i < timed.activationConditions.Count; i++)
        {
            EffectActivationCondition c = timed.activationConditions[i];
            if (c != null && c.checkKind == EffectActivationCheckKind.OwnerHasDeployedBase)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 発動元以外の指定 Feature ユニットがいる間（GD03-013 ハイザック等）。
    /// 盤面の増減のたびに RefreshConditionalFieldSelfStatPassives で張り直す。
    /// </summary>
    public static bool HasOwnerHasOtherUnitWithFeatureActivationRequirement(this TimedEffectData timed)
    {
        if (timed?.activationConditions == null)
        {
            return false;
        }

        for (int i = 0; i < timed.activationConditions.Count; i++)
        {
            EffectActivationCondition c = timed.activationConditions[i];
            if (c != null && c.checkKind == EffectActivationCheckKind.OwnerHasOtherUnitWithFeature)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 自分のユニットトークン体数条件（GD03-045 バリエント等）。
    /// トークン増減のたびに RefreshConditionalFieldSelfStatPassives で張り直す。
    /// </summary>
    public static bool HasCompareFieldUnitTokenCountActivationRequirement(this TimedEffectData timed)
    {
        if (timed?.activationConditions == null)
        {
            return false;
        }

        for (int i = 0; i < timed.activationConditions.Count; i++)
        {
            EffectActivationCondition c = timed.activationConditions[i];
            if (c != null && c.checkKind == EffectActivationCheckKind.CompareFieldUnitTokenCount)
            {
                return true;
            }
        }

        return false;
    }

    public static bool HasUnitStatOnFieldActivationRequirement(this TimedEffectData timed)
    {
        if (timed?.activationConditions == null)
        {
            return false;
        }

        for (int i = 0; i < timed.activationConditions.Count; i++)
        {
            EffectActivationCondition c = timed.activationConditions[i];
            if (c != null && c.checkKind == EffectActivationCheckKind.UnitStatOnField)
            {
                return true;
            }
        }

        return false;
    }

    public static bool HasOwnerTotalLevelActivationRequirement(this TimedEffectData timed)
    {
        if (timed?.activationConditions == null)
        {
            return false;
        }

        for (int i = 0; i < timed.activationConditions.Count; i++)
        {
            EffectActivationCondition c = timed.activationConditions[i];
            if (c != null && c.checkKind == EffectActivationCheckKind.OwnerTotalLevel)
            {
                return true;
            }
        }

        return false;
    }

    public static bool HasMountedPilotActivationRequirement(this TimedEffectData timed)
    {
        if (timed?.activationConditions == null)
        {
            return false;
        }

        for (int i = 0; i < timed.activationConditions.Count; i++)
        {
            EffectActivationCondition c = timed.activationConditions[i];
            if (c != null
                && (c.checkKind == EffectActivationCheckKind.MountedPilot
                    || c.checkKind == EffectActivationCheckKind.MountedPilotIsColor))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>手札にいる間、場の状態で ON/OFF する条件付きパッシブ（OnHandAuto または OnPlayed+Self stat のみ）。</summary>
    public static bool IsHandConditionalPassiveBlock(this TimedEffectData timed)
    {
        if (timed == null || !timed.HasActivationConditions() || !timed.ContainsOnlySelfStatBuffDebuffEffects())
        {
            return false;
        }

        if (timed.HasSourceUnitIsLinkedActivationRequirement()
            || timed.HasOwnerTotalLevelActivationRequirement()
            || timed.HasMountedPilotActivationRequirement())
        {
            return false;
        }

        return timed.timing == EffectTiming.OnHandAuto || timed.timing == EffectTiming.OnPlayed;
    }

    /// <summary>配備時（OnPlayed）に解決するブロック。手札条件付きパッシブ専用は除外。</summary>
    public static bool IsOnFieldPlayedResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null || timed.timing != EffectTiming.OnPlayed || !timed.HasResolvedEffects())
        {
            return false;
        }

        if (timed.IsHandConditionalPassiveBlock())
        {
            return false;
        }

        // 自ターン／相手ターン盤面オーラは RefreshFieldOwnerTurnPassives で維持する（配備時ワンショットにしない）
        if (timed.IsFieldOwnerTurnStatPassiveBlock()
            || timed.IsFieldNotOwnerTurnStatPassiveBlock()
            || timed.IsDuringLinkAllyFieldStatPassiveBlock()
            || timed.IsDuringLinkFeatureGrantBlock())
        {
            return false;
        }

        // 手札枚数連動 Self AP（GGumega 等）は RefreshConditionalFieldSelfStatPassives で維持する
        if (timed.HasOwnerHandCountSelfStatValueScale()
            || timed.HasDistinctTrashPilotOrCommandNameValueScale())
        {
            return false;
        }

        // 【リンク中】／Lv 条件／セット中の Self パッシブは Refresh で維持し、配備時ワンショットにしない
        if (timed.ContainsOnlySelfStatBuffDebuffEffects()
            && timed.HasActivationConditions()
            && (timed.HasSourceUnitIsLinkedActivationRequirement()
                || timed.HasOwnerTotalLevelActivationRequirement()
                || timed.HasMountedPilotActivationRequirement()
                || timed.HasTrashZoneActivationRequirement()
                || timed.HasUnitStatOnFieldActivationRequirement()
                || timed.HasCompareFieldUnitTokenCountActivationRequirement()
                || timed.HasOwnerHasOtherUnitWithFeatureActivationRequirement()
                || timed.HasOwnerHasDeployedBaseActivationRequirement()
                || timed.HasOpponentHasNoBaseActivationRequirement()))
        {
            return false;
        }

        if (timed.IsPrintedKeywordMarkerBlock()
            || timed.IsReplaceFriendlyBaseRestWithSelfMarkerBlock()
            || timed.IsAttackRequiresOwnerFeatureDeployThisTurnMarkerBlock()
            || timed.IsForceNonTokenLowLevelDeployRestedMarkerBlock()
            || timed.IsPermanentAttackActiveEnemyMarkerBlock())
        {
            return false;
        }

        return true;
    }

    /// <summary>GD03-079 等。Rest 解決時に割り込む常時置換。配備時ワンショットにはしない。</summary>
    public static bool IsReplaceFriendlyBaseRestWithSelfMarkerBlock(this TimedEffectData timed)
    {
        if (timed == null || !timed.HasResolvedEffects())
        {
            return false;
        }

        IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
        bool any = false;
        for (int i = 0; i < resolved.Count; i++)
        {
            EffectData effect = resolved[i];
            if (effect == null)
            {
                continue;
            }

            if (effect.type != EffectType.ReplaceFriendlyBaseRestWithSelf)
            {
                return false;
            }

            any = true;
        }

        return any;
    }

    /// <summary>GD03-081 等。アタック可否は配備記録で判定。配備時ワンショットにはしない。</summary>
    public static bool IsAttackRequiresOwnerFeatureDeployThisTurnMarkerBlock(this TimedEffectData timed)
    {
        if (timed == null || !timed.HasResolvedEffects())
        {
            return false;
        }

        IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
        bool any = false;
        for (int i = 0; i < resolved.Count; i++)
        {
            EffectData effect = resolved[i];
            if (effect == null)
            {
                continue;
            }

            if (effect.type != EffectType.CanOnlyAttackIfOwnerDeployedTargetFeatureUnitThisTurn)
            {
                return false;
            }

            any = true;
        }

        return any;
    }

    /// <summary>GD04-022 等。【リンク中】のレスト配備マーカー。配備時ワンショットにはしない。</summary>
    public static bool IsForceNonTokenLowLevelDeployRestedMarkerBlock(this TimedEffectData timed)
    {
        if (timed == null || !timed.HasResolvedEffects())
        {
            return false;
        }

        IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
        bool any = false;
        for (int i = 0; i < resolved.Count; i++)
        {
            EffectData effect = resolved[i];
            if (effect == null)
            {
                continue;
            }

            if (effect.type != EffectType.ForceNonTokenLowLevelUnitsDeployRested)
            {
                return false;
            }

            any = true;
        }

        return any;
    }

    /// <summary>常時のアクティブ攻撃マーカー。配備時ワンショットにはしない（GD04-051 等）。</summary>
    public static bool IsPermanentAttackActiveEnemyMarkerBlock(this TimedEffectData timed)
    {
        if (timed == null || !timed.HasResolvedEffects())
        {
            return false;
        }

        IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
        bool any = false;
        for (int i = 0; i < resolved.Count; i++)
        {
            EffectData effect = resolved[i];
            if (effect == null)
            {
                continue;
            }

            if (effect.type != EffectType.AttackActiveEnemyUnit
                || effect.duration != EffectDuration.Permanent)
            {
                return false;
            }

            any = true;
        }

        return any;
    }

    /// <summary>印刷キーワード（突破／高機動／先制）の常時マーカー。配備時ワンショットにはしない。</summary>
    public static bool IsPrintedKeywordMarkerBlock(this TimedEffectData timed)
    {
        if (timed == null || !timed.HasResolvedEffects())
        {
            return false;
        }

        IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
        bool any = false;
        for (int i = 0; i < resolved.Count; i++)
        {
            EffectData effect = resolved[i];
            if (effect == null)
            {
                continue;
            }

            if (effect.duration != EffectDuration.Permanent)
            {
                return false;
            }

            if (effect.type != EffectType.Breach
                && effect.type != EffectType.HighMobility
                && effect.type != EffectType.FirstStrike)
            {
                return false;
            }

            any = true;
        }

        return any;
    }

    /// <summary>パイロット搭乗時（OnPilotMounted）に解決するブロック。</summary>
    public static bool IsOnPilotMountedResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null || timed.timing != EffectTiming.OnPilotMounted || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>Link 搭乗時（OnLink）に解決するブロック。</summary>
    public static bool IsOnLinkResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null || timed.timing != EffectTiming.OnLink || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>【リンク中】味方全体へ Feature を付与する常時パッシブ（RefreshDuringLinkFeatureGrants で維持）。</summary>
    public static bool IsDuringLinkFeatureGrantBlock(this TimedEffectData timed)
    {
        if (timed == null || !timed.HasResolvedEffects() || !timed.HasSourceUnitIsLinkedActivationRequirement())
        {
            return false;
        }

        IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
        for (int i = 0; i < resolved.Count; i++)
        {
            EffectData effect = resolved[i];
            if (effect != null
                && effect.type == EffectType.GrantFeature
                && effect.value > 0
                && (effect.target == TargetType.AllyAllUnits || effect.target == TargetType.AllyUnit))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 【リンク中】味方全体／他味方への Buff/Debuff（Julieta 自ターン、GD06-085 相手ターン等）。
    /// RefreshDuringLinkAllyFieldStatPassives で維持する。
    /// </summary>
    public static bool IsDuringLinkAllyFieldStatPassiveBlock(this TimedEffectData timed)
    {
        if (timed == null
            || !timed.HasResolvedEffects()
            || !timed.HasSourceUnitIsLinkedActivationRequirement()
            || timed.IsHandConditionalPassiveBlock())
        {
            return false;
        }

        IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
        for (int i = 0; i < resolved.Count; i++)
        {
            EffectData effect = resolved[i];
            if (effect == null)
            {
                continue;
            }

            if (effect.type != EffectType.Buff && effect.type != EffectType.Debuff)
            {
                continue;
            }

            if (effect.target != TargetType.AllyAllUnits
                && effect.target != TargetType.AllyOtherUnit)
            {
                continue;
            }

            if (effect.selectionMode.RequiresManualUnitPick())
            {
                continue;
            }

            return true;
        }

        return false;
    }

    /// <summary>【リンク中】Self への Buff/Debuff 常時パッシブ（RefreshDuringLinkSelfStatPassives で維持）。</summary>
    public static bool IsDuringLinkSelfStatPassiveBlock(this TimedEffectData timed)
    {
        if (timed == null || !timed.HasResolvedEffects() || !timed.HasSourceUnitIsLinkedActivationRequirement())
        {
            return false;
        }

        IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
        for (int i = 0; i < resolved.Count; i++)
        {
            EffectData effect = resolved[i];
            if (effect != null
                && (effect.type == EffectType.Buff || effect.type == EffectType.Debuff)
                && effect.target == TargetType.Self)
            {
                return true;
            }
        }

        return false;
    }

    public static bool HasSourceUnitIsLinkedActivationRequirement(this TimedEffectData timed)
    {
        if (timed?.activationConditions == null)
        {
            return false;
        }

        for (int i = 0; i < timed.activationConditions.Count; i++)
        {
            EffectActivationCondition c = timed.activationConditions[i];
            if (c != null && c.checkKind == EffectActivationCheckKind.SourceUnitIsLinked)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>破壊時（OnDestroyed / OnUnitDestroyed）に解決するブロック。</summary>
    public static bool IsOnUnitDestroyedResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null || !timed.HasResolvedEffects())
        {
            return false;
        }

        if (timed.timing != EffectTiming.OnDestroyed && timed.timing != EffectTiming.OnUnitDestroyed)
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>このカードが敵ユニットを破壊した時（OnEnemyUnitDestroyed）に解決するブロック。</summary>
    public static bool IsOnEnemyUnitDestroyedResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null || timed.timing != EffectTiming.OnEnemyUnitDestroyed || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>自分のユニットの効果破壊（EffectType.Destroy／効果ダメージ、自分相手いずれの効果でも）で解決するブロック。</summary>
    public static bool IsOnUnitDestroyedByOwnerEffectResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnUnitDestroyedByOwnerEffect
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>相手シールドエリアのカードをダメージ破壊したとき（OnOpponentShieldAreaCardDestroyed）に解決するブロック。</summary>
    public static bool IsOnOpponentShieldAreaCardDestroyedResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnOpponentShieldAreaCardDestroyed
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>
    /// 破壊者以外の場のユニットが監視するシールドエリア破壊か。
    /// DestroyedByHasFeature で破壊者を見るカード（GD02-001 等）のみ。
    /// 条件なしの「このユニットが破壊したとき」（ST03-001 等）は含めない。
    /// </summary>
    public static bool IsOnOpponentShieldAreaCardDestroyedOtherUnitWatchBlock(this TimedEffectData timed)
    {
        if (!timed.IsOnOpponentShieldAreaCardDestroyedResolutionBlock())
        {
            return false;
        }

        if (timed.activationConditions == null)
        {
            return false;
        }

        for (int i = 0; i < timed.activationConditions.Count; i++)
        {
            EffectActivationCondition condition = timed.activationConditions[i];
            if (condition != null
                && condition.checkKind == EffectActivationCheckKind.DestroyedByHasFeature)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>自分の必殺技コマンド発動時（OnOwnerSpecialMoveCommandActivated）に解決するブロック。</summary>
    public static bool IsOnOwnerSpecialMoveCommandActivatedResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnOwnerSpecialMoveCommandActivated
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>自分のコマンド【メイン】／【アクション】発動時（GD04-066）に解決するブロック。</summary>
    public static bool IsOnOwnerCommandMainOrActionActivatedResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnOwnerCommandMainOrActionActivated
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>自分のユニット効果へ①以上支払ったとき（GD04-100）。効果本文は専用処理が読む。</summary>
    public static bool IsOnOwnerPaidUnitEffectCostBlock(this TimedEffectData timed)
    {
        return timed != null && timed.timing == EffectTiming.OnOwnerPaidUnitEffectCost;
    }

    /// <summary>味方ユニット配備時（OnAllyUnitDeployed）に解決するブロック。</summary>
    public static bool IsOnAllyUnitDeployedResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnAllyUnitDeployed
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>EXリソース除外時（OnExResourceRemoved）に解決するブロック。</summary>
    public static bool IsOnExResourceRemovedResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnExResourceRemoved
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>EXリソース配置時（OnExResourcePlaced）に解決するブロック。</summary>
    public static bool IsOnExResourcePlacedResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnExResourcePlaced
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>この配備ベースが戦闘ダメージを受けたときに解決するブロック。</summary>
    public static bool IsOnThisBaseReceivedBattleDamageResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnThisBaseReceivedBattleDamage
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>相手ユニットにブロックされたとき（OnBlockedByEnemyUnit）に解決するブロック。</summary>
    public static bool IsOnBlockedByEnemyUnitResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnBlockedByEnemyUnit
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>ブロッカー起動（レスト確定）時に解決するブロック。</summary>
    public static bool IsOnBlockerActivatedResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnBlockerActivated
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>味方パイロットセット時（OnAllyPilotMounted）に解決するブロック。</summary>
    public static bool IsOnAllyPilotMountedResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnAllyPilotMounted
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>味方ユニット攻撃宣言時（OnAllyUnitAttack）に解決するブロック。</summary>
    public static bool IsOnAllyUnitAttackResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnAllyUnitAttack
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>
    /// 相手のターン中、味方ユニットが相手の効果でレストになったとき（OnAllyUnitRestedByOpponentEffect）。
    /// </summary>
    public static bool IsOnAllyUnitRestedByOpponentEffectResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnAllyUnitRestedByOpponentEffect
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>
    /// 味方ユニットが相手からダメージを受けたとき（OnAllyUnitDamagedByOpponent）。
    /// GD04-018 等。鉄華団／テイワズ専用の効果ダメージ監視とは別。
    /// </summary>
    public static bool IsOnAllyUnitDamagedByOpponentResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnAllyUnitDamagedByOpponent
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>
    /// 自分のターン中、〔鉄華団〕／〔テイワズ〕の味方ユニットが効果ダメージを受けたとき
    /// （OnAllyUnitTookEffectDamage）。
    /// </summary>
    public static bool IsOnAllyUnitTookEffectDamageResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnAllyUnitTookEffectDamage
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>味方ユニットがリンクしたとき（OnAllyUnitLinked）に解決するブロック。</summary>
    public static bool IsOnAllyUnitLinkedResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnAllyUnitLinked
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>このユニットの AP が相手の効果で減少したとき（OnApReducedByOpponentEffect）。</summary>
    public static bool IsOnApReducedByOpponentEffectResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnApReducedByOpponentEffect
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>このユニットが相手の効果ダメージを受けたとき（OnEffectDamageTakenFromOpponent）。</summary>
    public static bool IsOnEffectDamageTakenFromOpponentResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnEffectDamageTakenFromOpponent
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>
    /// このユニットが相手からダメージを受けるとき、そのダメージをその場で軽減するブロック。
    /// </summary>
    public static bool IsOnThisUnitReceivesDamageFromOpponentResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnThisUnitReceivesDamageFromOpponent
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>
    /// 自分のターン中、このユニットが効果ダメージを受けたとき（OnThisUnitTookEffectDamage）。
    /// </summary>
    public static bool IsOnThisUnitTookEffectDamageResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnThisUnitTookEffectDamage
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>レストのこのユニットが効果でアクティブになったとき（OnThisUnitActivatedByEffect）。</summary>
    public static bool IsOnThisUnitActivatedByEffectResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnThisUnitActivatedByEffect
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>
    /// 自分のユニットが相手ユニットへバトルダメージを与えたとき
    /// （OnAllyDealtBattleDamageToEnemyUnit）。
    /// </summary>
    public static bool IsOnAllyDealtBattleDamageToEnemyUnitResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnAllyDealtBattleDamageToEnemyUnit
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>ユニットが HP 回復したとき（OnUnitRepaired）に解決するブロック。</summary>
    public static bool IsOnUnitRepairedResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnUnitRepaired
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>
    /// 味方ユニットが敵ユニットを破壊したとき（OnAllyEnemyUnitDestroyed）に解決するブロック。
    /// </summary>
    public static bool IsOnAllyEnemyUnitDestroyedResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null
            || timed.timing != EffectTiming.OnAllyEnemyUnitDestroyed
            || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>Look 直後（OnLook）に解決するブロック。</summary>
    public static bool IsOnLookResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null || timed.timing != EffectTiming.OnLook || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    /// <summary>監視ユニットの行動時（OnObservedUnitTrigger）に解決するブロック。</summary>
    public static bool IsOnObservedUnitTriggerResolutionBlock(this TimedEffectData timed)
    {
        if (timed == null || timed.timing != EffectTiming.OnObservedUnitTrigger || !timed.HasResolvedEffects())
        {
            return false;
        }

        return !timed.IsHandConditionalPassiveBlock();
    }

    public static bool MatchesObservedUnitTriggerKind(this TimedEffectData timed, ObservedUnitTriggerKind triggerKind)
    {
        if (timed == null)
        {
            return false;
        }

        if (timed.observedUnitTriggerKind == ObservedUnitTriggerKind.Unset)
        {
            return true;
        }

        if (timed.observedUnitTriggerKind == triggerKind)
        {
            return true;
        }

        // 敵ユニット破壊時報酬はシールド／配備ベース／EXベース破壊でも同様に発動する
        return timed.observedUnitTriggerKind == ObservedUnitTriggerKind.EnemyUnitDestroyed
            && (triggerKind == ObservedUnitTriggerKind.ShieldDestroyed
                || triggerKind == ObservedUnitTriggerKind.BaseDestroyed
                || triggerKind == ObservedUnitTriggerKind.ExBaseDestroyed);
    }
}

