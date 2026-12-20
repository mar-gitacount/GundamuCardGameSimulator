using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// GD04-129 ウィルゲム。
/// 自分のターン中、味方ユニットの効果で①以上を支払ったとき、ターン1回、このベースを2回復する。
/// ユニット効果でユニットを出すために払ったコストも含む。
/// </summary>
public partial class BattleGameMain
{
    private readonly HashSet<EntityId> _gd04129UsedEntityIds = new HashSet<EntityId>();

    private void ClearGd04129UsesThisTurn()
    {
        _gd04129UsedEntityIds.Clear();
    }

    /// <summary>味方ユニット効果への支払いを、配備中のウィルゲムへ通知する。</summary>
    private void NotifyGd04129UnitEffectCostPaid(PlayerType side, int cost)
    {
        if (cost <= 0 || ShouldSkipAutomaticEffectsInTestPlay() || _applyingRemoteBattleAction)
        {
            return;
        }

        if (IsOnlineBattle() && side == PlayerType.Enemy)
        {
            return;
        }

        // 【自分のターン中】のみ。
        if (currentPlayerType != side)
        {
            return;
        }

        CardController deployedBase = GetDeployedBaseForRuleSide(ToRuleSide(side));
        if (!TryGetGd04129RecoverAmount(deployedBase, out int recoverAmount, out bool oncePerTurn))
        {
            return;
        }

        if (oncePerTurn && _gd04129UsedEntityIds.Contains(deployedBase.GetEntityId()))
        {
            return;
        }

        bool ownedBatch = !_onlineEffectSyncActive;
        if (ownedBatch)
        {
            BeginOnlineEffectSyncBatch(side);
        }

        int hpBefore = deployedBase.CurrentHp;
        ApplyRecoverHpEffect(new List<CardController> { deployedBase }, recoverAmount, deployedBase);
        if (oncePerTurn)
        {
            _gd04129UsedEntityIds.Add(deployedBase.GetEntityId());
        }

        if (ownedBatch)
        {
            FlushOnlineEffectSyncBatch();
        }

        Debug.Log(
            $"[GD04-129] ユニット効果コスト{cost}支払い → {deployedBase.Data?.cardName} を{recoverAmount}回復 "
            + $"HP:{hpBefore}->{deployedBase.CurrentHp} side:{side}");
    }

    /// <summary>
    /// ユニット効果による「コストを支払ってユニットを出す」支払いを通知する。
    /// 効果の発生源が味方ユニット、またはその搭乗パイロットのときだけ数える。
    /// </summary>
    private void NotifyGd04129PaidToDeployUnitByEffect(PlayerType side, CardController effectSource, CardData deployedData)
    {
        if (effectSource?.Data == null || deployedData == null)
        {
            return;
        }

        bool sourceIsUnit = effectSource.Data.IsUnitLike();
        bool sourceIsMountedPilot = effectSource.Data.IsPilot()
            && (effectSource.MountedUnit != null || FindHostUnitMountingPilot(effectSource) != null);
        if (!sourceIsUnit && !sourceIsMountedPilot)
        {
            return;
        }

        ResolveTrashDeployPrintedLevelAndCost(side, deployedData, out _, out int cost);
        if (cost <= 0)
        {
            return;
        }

        NotifyGd04129UnitEffectCostPaid(side, cost);
    }

    private static bool TryGetGd04129RecoverAmount(CardController deployedBase, out int recoverAmount, out bool oncePerTurn)
    {
        recoverAmount = 0;
        oncePerTurn = false;
        if (deployedBase?.Data == null
            || deployedBase.Data.type != Type.Base
            || deployedBase.CurrentHp <= 0
            || deployedBase.Data.timedEffects == null)
        {
            return false;
        }

        for (int i = 0; i < deployedBase.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = deployedBase.Data.timedEffects[i];
            if (timed == null || !timed.IsOnOwnerPaidUnitEffectCostBlock())
            {
                continue;
            }

            IReadOnlyList<EffectData> effects = timed.GetResolvedEffects();
            for (int e = 0; e < effects.Count; e++)
            {
                EffectData effect = effects[e];
                if (effect == null || effect.type != EffectType.RecoverHp || effect.value <= 0)
                {
                    continue;
                }

                recoverAmount = effect.value;
                oncePerTurn = timed.oncePerTurn;
                return true;
            }
        }

        return false;
    }
}
