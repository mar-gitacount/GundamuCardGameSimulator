using System;
using UnityEngine;

/// <summary>
/// 効果適用（ダメージ・バフ・デバフ等）の P2P 同期 payload。
/// </summary>
[Serializable]
public class OnlineBattleUnitEffectChange
{
    public int targetInstanceId;
    /// <summary>送信側視点のバトルゾーン（0=Player, 1=Enemy）。受信側は反転して検索する。</summary>
    public int targetZoneOwnerSide;
    /// <summary>BattleInstanceId が使えない／ずれた時のフォールバック用カード ID。</summary>
    public int targetCardId = -1;
    /// <summary>送信側視点のバトルゾーン内インデックス。-1 は未指定。</summary>
    public int targetZoneIndex = -1;
    /// <summary>Damage / Stat / Rest / Destroy</summary>
    public string changeKind;
    public int hpAfter;
    public int signedStatValue;
    public int statTarget;
    public int duration;
    /// <summary>Buff/Debuff の除去用。付与時に設定し、リモートでも同じ sourceKey で保持する。</summary>
    public string statModifierSourceKey;
    /// <summary>ClearStatGrantsFromSource 用。付与元ユニットの BattleInstanceId。</summary>
    public int grantSourceInstanceId;
    /// <summary>ClearStatGrantsFromSource 用。送信側視点の付与元ゾーン（0=Player, 1=Enemy）。</summary>
    public int grantSourceZoneOwnerSide;
    /// <summary>
    /// 相手所有カードの破壊時効果を相手クライアントで解決するための要求 ID。
    /// 0 は破壊時効果の完了待ちなし。
    /// </summary>
    public int onDestroyedRequestId;
    /// <summary>破壊元ユニットの BattleInstanceId（0=不明）。受信側 OnDestroyed 条件用。</summary>
    public int destroyerInstanceId;
    /// <summary>
    /// 効果破壊として扱わない除去なら 1（トークン消滅など）。既定の 0 は EffectType.Destroy による効果破壊。
    /// 受信側で「カード効果で破壊された時」の監視効果を発動させるために使う。
    /// 既定値が効果破壊なので、この項目を持たない旧ビルドからの同期でも発動する。
    /// </summary>
    public int nonEffectDestroy;
    public int apReducedWatchRequestId;
    /// <summary>
    /// 相手の効果で AP が減少したときの割り込み監視を受信側で解決するなら 1（GD02-009 等）。
    /// </summary>
    public int notifyApReducedByOpponent;
    /// <summary>相手の効果ダメージを受けたときの割り込み監視を受信側で解決するなら 1（GD02-010 等）。</summary>
    public int notifyEffectDamageTakenFromOpponent;
    /// <summary>notifyEffectDamageTakenFromOpponent 用の完了待ち ID。</summary>
    public int effectDamageTakenWatchRequestId;
    /// <summary>AttackActiveEnemy 付与：ダメージ中の ACTIVE のみ攻撃可なら 1。</summary>
    public int requireTargetDamaged;
    /// <summary>AttackActiveEnemy 付与：ステータス絞り込みがあるなら 1（0 のとき AP=0 デフォルトで誤解釈しない）。</summary>
    public int attackFilterHasStat;
    /// <summary>AttackActiveEnemy 付与：EffectTargetUnitFilterStat。</summary>
    public int attackFilterStat = -1;
    public int attackFilterCompareOp;
    public int attackFilterCompareValue;
    public int attackFilterCompareToSource;
}

/// <summary>
/// OnDestroyedComplete（破壊時効果の解決完了通知）の payload。
/// 所有者側 Look で手札回収した後の山札残数を破壊側ミラーへ反映する。
/// </summary>
[Serializable]
public class OnlineOnDestroyedCompletePayload
{
    public int requestId;
    /// <summary>解決完了時点の所有者（送信側視点 Player）山札残数。-1 は未指定。</summary>
    public int ownerDeckRemainCount = -1;
    /// <summary>OnDestroyed で自身を手札へ戻した場合のカード ID。-1 はなし。</summary>
    public int returnedToHandCardId = -1;
    /// <summary>破壊時効果で待機側プレイヤーが引く枚数。欠落時は 0。</summary>
    public int waiterDrawCount;

    public static string ToJson(
        int requestId,
        int ownerDeckRemainCount,
        int returnedToHandCardId = -1,
        int waiterDrawCount = 0)
    {
        return JsonUtility.ToJson(new OnlineOnDestroyedCompletePayload
        {
            requestId = requestId,
            ownerDeckRemainCount = ownerDeckRemainCount,
            returnedToHandCardId = returnedToHandCardId,
            waiterDrawCount = waiterDrawCount
        });
    }

    public static bool TryParse(string raw, out OnlineOnDestroyedCompletePayload payload)
    {
        payload = null;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        try
        {
            payload = JsonUtility.FromJson<OnlineOnDestroyedCompletePayload>(raw);
            return payload != null && payload.requestId > 0;
        }
        catch
        {
            return false;
        }
    }
}

[Serializable]
public class OnlineBattleEffectSyncPayload
{
    public OnlineBattleUnitEffectChange[] unitChanges;

    public const string ChangeKindDamage = "Damage";
    public const string ChangeKindRepair = "Repair";
    public const string ChangeKindStat = "Stat";
    public const string ChangeKindRest = "Rest";
    public const string ChangeKindActivate = "Activate";
    public const string ChangeKindDestroy = "Destroy";
    public const string ChangeKindBounce = "Bounce";
    public const string ChangeKindReturnToDeckBottom = "ReturnToDeckBottom";
    public const string ChangeKindClearStatGrantsFromSource = "ClearStatGrantsFromSource";
    public const string ChangeKindRefreshOwnerTurnFieldPassives = "RefreshOwnerTurnFieldPassives";
    /// <summary>Kindhearted 等：このターン両盤面のユニットを相手の効果破壊から守る。</summary>
    public const string ChangeKindPreventAllyDestroyByEnemyEffect = "PreventAllyDestroyByEnemyEffect";
    /// <summary>ST11-014 等：このターン敵ユニットのアタック先に選べない付与。</summary>
    public const string ChangeKindCannotBeChosenAsAttackTarget = "CannotBeChosenAsAttackTarget";
    /// <summary>GD04-107：このターン、相手ユニットはこのユニットだけをアタック先にしなければならない。</summary>
    public const string ChangeKindForceDestinedAttackTarget = "ForceDestinedAttackTarget";
    /// <summary>GD04-119：このターン中、相手ユニットからの効果ダメージを受けない。</summary>
    public const string ChangeKindIgnoreEnemyUnitEffectDamageUntilEndOfTurn = "IgnoreEnemyUnitEffectDamageUntilEndOfTurn";
    /// <summary>GD04-028 等：このターン《ブロッカー》を付与（相手盤面のユニット含む）。</summary>
    public const string ChangeKindGrantBlockerUntilEndOfTurn = "GrantBlockerUntilEndOfTurn";
    /// <summary>ハサウェイ等：UntilEOT/UntilEndOfBattle のアクティブ敵攻撃付与。</summary>
    public const string ChangeKindAttackActiveEnemy = "AttackActiveEnemy";
    /// <summary>ST08-009 等：次のスタートフェイズで通常アクティブ化しない。</summary>
    public const string ChangeKindSkipNextStartPhaseActive = "SkipNextStartPhaseActive";
    /// <summary>ST02-013 等：このバトル中、シールドエリアが相手 Lv≤N ユニットからダメージを受けない。</summary>
    public const string ChangeKindShieldAreaUnitDamageImmunity = "ShieldAreaUnitDamageImmunity";
    /// <summary>GD06-106 等：このバトル中、シールドエリアが相手 AP≤N ユニットからダメージを受けない。</summary>
    public const string ChangeKindShieldAreaUnitDamageImmunityAp = "ShieldAreaUnitDamageImmunityAp";
    /// <summary>GD06-049 等：送信側視点の配備ベース層（カード／EX）を破壊する。</summary>
    public const string ChangeKindDestroyDeployedBase = "DestroyDeployedBase";
    /// <summary>G007-050 等：対象ユニットにセットされたパイロットだけを破壊する。</summary>
    public const string ChangeKindDestroyPairedPilot = "DestroyPairedPilot";
    /// <summary>GD04-099 等：対象ユニットのパイロットを持ち主の手札へ戻す。ユニットは残す。</summary>
    public const string ChangeKindReturnPairedPilotToHand = "ReturnPairedPilotToHand";
    /// <summary>GD07-098：このターン中、アタック時に相手ユニット1体へ1ダメージ。</summary>
    public const string ChangeKindGrantAttackDeal1UntilEndOfTurn = "GrantAttackDeal1UntilEndOfTurn";
    /// <summary>GD07-039：このターン中、アタック中はダメージを受けた相手が《ブロッカー》を発動できない。</summary>
    public const string ChangeKindGrantDamagedEnemyBlockerLockUntilEndOfTurn = "GrantDamagedEnemyBlockerLockUntilEndOfTurn";

    public static string ToJson(OnlineBattleUnitEffectChange[] changes)
    {
        if (changes == null || changes.Length == 0)
        {
            return null;
        }

        return JsonUtility.ToJson(new OnlineBattleEffectSyncPayload { unitChanges = changes });
    }

    public static bool TryParse(string raw, out OnlineBattleEffectSyncPayload payload)
    {
        payload = null;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        try
        {
            payload = JsonUtility.FromJson<OnlineBattleEffectSyncPayload>(raw);
            return payload != null && payload.unitChanges != null && payload.unitChanges.Length > 0;
        }
        catch
        {
            return false;
        }
    }
}
