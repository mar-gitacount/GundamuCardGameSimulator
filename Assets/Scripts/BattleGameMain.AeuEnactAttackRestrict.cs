using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// GD03-081 AEUイナクト（デモカラー）：
/// 〔超大国群〕／〔国連〕の自分のユニットが配備されたターン中しかアタックできない。
/// </summary>
public partial class BattleGameMain
{
    private const int AeuEnactDemoColorCardId = 1000341;

    private readonly HashSet<int> _playerDeployedUnitFeatureIdsThisTurn = new HashSet<int>();
    private readonly HashSet<int> _enemyDeployedUnitFeatureIdsThisTurn = new HashSet<int>();

    private void ClearOwnerDeployedUnitFeaturesThisTurn(PlayerType ownerType)
    {
        GetOwnerDeployedUnitFeatureIdsThisTurn(ownerType).Clear();
    }

    private HashSet<int> GetOwnerDeployedUnitFeatureIdsThisTurn(PlayerType ownerType)
    {
        return ownerType == PlayerType.Player
            ? _playerDeployedUnitFeatureIdsThisTurn
            : _enemyDeployedUnitFeatureIdsThisTurn;
    }

    /// <summary>自分のユニットをバトルゾーンへ配備したとき、その Feature をターン記録する。</summary>
    private void RecordOwnerUnitDeployedThisTurn(PlayerType ownerType, CardController deployedUnit)
    {
        if (deployedUnit == null || deployedUnit.Data == null || !deployedUnit.Data.IsUnitLike())
        {
            return;
        }

        deployedUnit.Data.EnsureFeaturesResolved();
        HashSet<int> ids = GetOwnerDeployedUnitFeatureIdsThisTurn(ownerType);
        IList<CardFeatureData> features = deployedUnit.Data.features;
        if (features != null)
        {
            for (int i = 0; i < features.Count; i++)
            {
                CardFeatureData feature = features[i];
                if (feature != null && feature.id > 0)
                {
                    ids.Add(feature.id);
                }
            }
        }

        if (deployedUnit.Data.HasFeatureKey("Superpower_Bloc"))
        {
            ids.Add(61);
        }

        if (deployedUnit.Data.HasFeatureKey("UN"))
        {
            ids.Add(64);
        }
    }

    /// <summary>攻撃宣言 UI／AI がアタック開始してよいか（攻撃権＋配備制限）。</summary>
    private bool CanUnitDeclareAttackNow(CardController unit)
    {
        if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || unit.CurrentHp <= 0)
        {
            return false;
        }

        if (unit.Data.id == 1000703)
        {
            return false;
        }

        if (unit.AttackFlgState != AttackFlg.True)
        {
            return false;
        }

        return UnitMeetsAttackFeatureDeployRestriction(unit);
    }

    /// <summary>攻撃権消費前の新規宣言で、配備制限を満たしているか。</summary>
    private bool UnitMeetsAttackFeatureDeployRestriction(CardController unit)
    {
        EffectData restrict = GetAttackRequiresOwnerFeatureDeployThisTurnEffect(unit);
        if (restrict == null && (unit == null || unit.Data == null || unit.Data.id != AeuEnactDemoColorCardId))
        {
            return true;
        }

        PlayerType owner = ResolveCardOwner(unit.transform);
        HashSet<int> deployedIds = GetOwnerDeployedUnitFeatureIdsThisTurn(owner);
        IReadOnlyList<CardFeatureData> required = restrict != null
            ? restrict.GetTargetFeatures()
            : null;
        if (required != null && required.Count > 0)
        {
            for (int i = 0; i < required.Count; i++)
            {
                CardFeatureData feature = required[i];
                if (feature != null && deployedIds.Contains(feature.id))
                {
                    return true;
                }
            }

            return false;
        }

        return deployedIds.Contains(61) || deployedIds.Contains(64);
    }

    private static EffectData GetAttackRequiresOwnerFeatureDeployThisTurnEffect(CardController unit)
    {
        if (unit?.Data?.timedEffects == null)
        {
            return null;
        }

        for (int i = 0; i < unit.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = unit.Data.timedEffects[i];
            if (timed == null || !timed.HasResolvedEffects())
            {
                continue;
            }

            IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
            for (int e = 0; e < resolved.Count; e++)
            {
                EffectData effect = resolved[e];
                if (effect != null
                    && effect.type == EffectType.CanOnlyAttackIfOwnerDeployedTargetFeatureUnitThisTurn)
                {
                    return effect;
                }
            }
        }

        return null;
    }
}
