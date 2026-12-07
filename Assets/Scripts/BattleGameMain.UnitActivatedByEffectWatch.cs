using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// レストのユニットが効果でアクティブになったとき
/// （GD03-098 グラハム・エーカー：リンク中なら HP3 以下の敵をバウンス）。
/// スタートフェイズの立て直しでは発火しない。
/// </summary>
public partial class BattleGameMain
{
    private int _unitActivatedByEffectWatchRunning;

    /// <summary>効果による REST→ACTIVE が成立したあと、ユニット／搭乗パイロットの誘発を積む。</summary>
    private void NotifyUnitActivatedByEffectIfNeeded(CardController unit)
    {
        if (ShouldSkipAutomaticEffectsInTestPlay())
        {
            return;
        }

        if (_applyingRemoteBattleAction)
        {
            return;
        }

        if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || unit.CurrentHp <= 0)
        {
            return;
        }

        PlayerType ownerType = ResolveCardOwner(unit.transform);
        if (IsOnlineBattle() && ownerType == PlayerType.Enemy)
        {
            return;
        }

        if (!CardHasActivatedByEffectWatch(unit.Data)
            && !CardHasActivatedByEffectWatch(unit.MountedPilot?.Data))
        {
            return;
        }

        StartCoroutine(CoNotifyUnitActivatedByEffect(unit, ownerType));
    }

    private static bool CardHasActivatedByEffectWatch(CardData data)
    {
        if (data?.timedEffects == null)
        {
            return false;
        }

        for (int i = 0; i < data.timedEffects.Count; i++)
        {
            if (data.timedEffects[i].IsOnThisUnitActivatedByEffectResolutionBlock())
            {
                return true;
            }
        }

        return false;
    }

    private IEnumerator CoNotifyUnitActivatedByEffect(CardController unit, PlayerType ownerType)
    {
        _unitActivatedByEffectWatchRunning++;
        try
        {
            yield return null;

            if (unit == null || unit.Data == null || unit.CurrentHp <= 0)
            {
                yield break;
            }

            bool unitDone = false;
            TriggerTimedEffectsForCard(
                unit,
                ownerType,
                EffectTiming.OnThisUnitActivatedByEffect,
                onComplete: () => unitDone = true);
            yield return new WaitUntil(() => unitDone);

            CardController pilot = unit.MountedPilot;
            if (pilot == null || pilot.Data == null)
            {
                yield break;
            }

            bool pilotDone = false;
            TriggerTimedEffectsForCard(
                pilot,
                ownerType,
                EffectTiming.OnThisUnitActivatedByEffect,
                onComplete: () => pilotDone = true);
            yield return new WaitUntil(() => pilotDone);
        }
        finally
        {
            _unitActivatedByEffectWatchRunning = Mathf.Max(0, _unitActivatedByEffectWatchRunning - 1);
        }
    }

    private void ClearPilotMountedThisTurnForSide(PlayerType ownerType)
    {
        List<CardController> zone = ownerType == PlayerType.Player
            ? playerBattleZoneCards
            : enemyBattleZoneCards;
        if (zone == null)
        {
            return;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            zone[i]?.ClearPilotMountedThisTurn();
        }
    }
}
