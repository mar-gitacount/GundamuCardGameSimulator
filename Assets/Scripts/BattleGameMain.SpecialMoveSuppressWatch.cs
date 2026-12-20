using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 自分の〔必殺技〕コマンド【メイン】／【アクション】発動監視と、制圧のターン限定付与。
/// </summary>
public partial class BattleGameMain
{
    private const int SpecialMoveFeatureId = 11;

    private void ClearSuppressUntilEndOfTurnGrantsForAllInPlayUnits()
    {
        ClearSuppressUntilEndOfTurnGrantsOnZone(playerBattleZoneCards);
        ClearSuppressUntilEndOfTurnGrantsOnZone(enemyBattleZoneCards);
    }

    private static void ClearSuppressUntilEndOfTurnGrantsOnZone(List<CardController> zone)
    {
        if (zone == null)
        {
            return;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            zone[i]?.ClearSuppressUntilEndOfTurnGrants();
        }
    }

    private void ClearSuppressUntilEndOfBattleGrantsForAllInPlayUnits()
    {
        ClearSuppressUntilEndOfBattleGrantsOnZone(playerBattleZoneCards);
        ClearSuppressUntilEndOfBattleGrantsOnZone(enemyBattleZoneCards);
    }

    private static void ClearSuppressUntilEndOfBattleGrantsOnZone(List<CardController> zone)
    {
        if (zone == null)
        {
            return;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            zone[i]?.ClearSuppressUntilEndOfBattleGrants();
        }
    }

    /// <summary>
    /// duration が UntilEndOfTurn の Suppress をユニットへ付与する。
    /// Permanent（カード印刷の OnShieldAttack マーカー）は従来どおりデータ参照のみ。
    /// </summary>
    private void ApplyTimedSuppressGrant(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect,
        List<CardController> targets)
    {
        if (effect == null || effect.duration == EffectDuration.Permanent)
        {
            return;
        }

        if (effect.duration != EffectDuration.UntilEndOfTurn
            && effect.duration != EffectDuration.UntilEndOfBattle)
        {
            return;
        }

        int breaks = effect.value > 0 ? effect.value : DefaultSuppressShieldBreakCount;
        List<CardController> grantTargets = targets;
        if (grantTargets == null || grantTargets.Count == 0)
        {
            CardController selfHost = ResolveAttackActiveEnemyGrantHost(sourceCard);
            if (selfHost != null)
            {
                grantTargets = new List<CardController> { selfHost };
            }
        }

        if (grantTargets == null)
        {
            return;
        }

        for (int i = 0; i < grantTargets.Count; i++)
        {
            CardController unit = grantTargets[i];
            if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || unit.CurrentHp <= 0)
            {
                continue;
            }

            if (!IsCardOnBattleZone(unit)
                && !ReferenceEquals(unit, _pilotMountEffectHostUnit)
                && !ReferenceEquals(unit, ResolveEffectSourceBattleHost(sourceCard)))
            {
                continue;
            }

            if (effect.duration == EffectDuration.UntilEndOfBattle)
            {
                unit.AddSuppressUntilEndOfBattleGrant(breaks);
            }
            else
            {
                unit.AddSuppressUntilEndOfTurnGrant(breaks);
            }
            Debug.Log(
                $"[Suppress] {effect.duration} 付与 breaks:{breaks} → {unit.Data.cardName} "
                + $"(source:{sourceCard?.Data?.cardName} owner:{ownerType})");
        }
    }

    /// <summary>
    /// 手札コマンドや搭乗【メイン】でコマンドを発動した直後に呼ぶ。
    /// 先に GD04-066（任意のコマンド【メイン】／【アクション】）を解決し、
    /// 〔必殺技〕なら従来の必殺技監視へ続ける。
    /// </summary>
    private void NotifyOwnerSpecialMoveCommandActivated(
        PlayerType ownerType,
        CardData commandData,
        Action onComplete = null)
    {
        if (commandData == null || !commandData.IsCommand())
        {
            onComplete?.Invoke();
            return;
        }

        bool hasMainOrAction = HasEffectTiming(commandData, EffectTiming.OnMain)
            || HasEffectTiming(commandData, EffectTiming.OnAction);
        if (!hasMainOrAction)
        {
            onComplete?.Invoke();
            return;
        }

        NotifyOwnerCommandMainOrActionActivated(ownerType, () =>
        {
            if (!commandData.HasFeatureId(SpecialMoveFeatureId))
            {
                onComplete?.Invoke();
                return;
            }

            ContinueOwnerSpecialMoveCommandActivated(ownerType, commandData, onComplete);
        }, commandData);
    }

    private void ContinueOwnerSpecialMoveCommandActivated(
        PlayerType ownerType,
        CardData commandData,
        Action onComplete)
    {
        MarkOwnerSpecialMoveCommandActivatedThisTurn(ownerType);

        List<CardController> watchers = CollectOwnerBattleUnitsWithSpecialMoveWatch(ownerType);
        if (watchers.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        Debug.Log(
            $"[SpecialMoveWatch] {commandData.cardName}(id:{commandData.id}) activated → "
            + $"watchers:{watchers.Count} owner:{ownerType}");

        RunOwnerSpecialMoveWatchUnits(ownerType, watchers, 0, onComplete);
    }

    /// <summary>
    /// GD04-066: コマンドの【メイン】または【アクション】を発動したとき、
    /// 場のユニットの監視を解決する。〔必殺技〕かどうかは見ない。
    /// </summary>
    private void NotifyOwnerCommandMainOrActionActivated(
        PlayerType ownerType,
        Action onComplete,
        CardData activatedCommand = null)
    {
        AbsorbDeployedFieldUnitsIntoBattleZoneLists();
        List<CardController> watchers = CollectOwnerBattleUnitsWithCommandMainOrActionWatch(ownerType);
        if (watchers.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        Debug.Log(
            $"[CommandMainActionWatch] watchers:{watchers.Count} owner:{ownerType} "
            + $"command:{activatedCommand?.cardName ?? "-"}");
        RunOwnerCommandMainOrActionWatchUnits(ownerType, watchers, 0, onComplete, activatedCommand);
    }

    private List<CardController> CollectOwnerBattleUnitsWithCommandMainOrActionWatch(PlayerType ownerType)
    {
        List<CardController> result = new List<CardController>();
        List<CardController> zone = ownerType == PlayerType.Player
            ? playerBattleZoneCards
            : enemyBattleZoneCards;
        if (zone == null)
        {
            return result;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || unit.CurrentHp <= 0)
            {
                continue;
            }

            if (UnitHasCommandMainOrActionWatch(unit))
            {
                result.Add(unit);
            }
        }

        return result;
    }

    private static bool UnitHasCommandMainOrActionWatch(CardController unit)
    {
        if (unit?.Data?.timedEffects == null)
        {
            return false;
        }

        for (int t = 0; t < unit.Data.timedEffects.Count; t++)
        {
            if (unit.Data.timedEffects[t].IsOnOwnerCommandMainOrActionActivatedResolutionBlock())
            {
                return true;
            }
        }

        CardController pilot = unit.MountedPilot;
        if (pilot?.Data?.timedEffects == null)
        {
            return false;
        }

        for (int t = 0; t < pilot.Data.timedEffects.Count; t++)
        {
            if (pilot.Data.timedEffects[t].IsOnOwnerCommandMainOrActionActivatedResolutionBlock())
            {
                return true;
            }
        }

        return false;
    }

    private void RunOwnerCommandMainOrActionWatchUnits(
        PlayerType ownerType,
        List<CardController> watchers,
        int index,
        Action onComplete,
        CardData activatedCommand)
    {
        if (watchers == null || index >= watchers.Count)
        {
            onComplete?.Invoke();
            return;
        }

        CardController unit = watchers[index];
        if (unit == null)
        {
            RunOwnerCommandMainOrActionWatchUnits(ownerType, watchers, index + 1, onComplete, activatedCommand);
            return;
        }

        List<TimedEffectData> blocks = new List<TimedEffectData>();
        AppendCommandMainOrActionWatchBlocks(unit, ownerType, blocks, activatedCommand);
        CardController pilot = unit.MountedPilot;
        if (pilot != null && !ReferenceEquals(pilot, unit))
        {
            AppendCommandMainOrActionWatchBlocks(pilot, ownerType, blocks, activatedCommand);
        }

        if (blocks.Count == 0)
        {
            RunOwnerCommandMainOrActionWatchUnits(ownerType, watchers, index + 1, onComplete, activatedCommand);
            return;
        }

        EffectActivationContext watchContext = BuildActivationContext(ownerType, unit);
        watchContext.ActivatedCommand = activatedCommand;
        RunOnPlayedTimedBlocks(
            unit,
            ownerType,
            blocks,
            0,
            () => RunOwnerCommandMainOrActionWatchUnits(
                ownerType, watchers, index + 1, onComplete, activatedCommand),
            watchContext);
    }

    private void AppendCommandMainOrActionWatchBlocks(
        CardController source,
        PlayerType ownerType,
        List<TimedEffectData> blocks,
        CardData activatedCommand)
    {
        if (source?.Data?.timedEffects == null || blocks == null)
        {
            return;
        }

        EffectActivationContext activationContext = BuildActivationContext(ownerType, source);
        activationContext.ActivatedCommand = activatedCommand;
        for (int i = 0; i < source.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = source.Data.timedEffects[i];
            if (!timed.IsOnOwnerCommandMainOrActionActivatedResolutionBlock())
            {
                continue;
            }

            if (timed.oncePerTurn && HasUsedPaidActivationThisTurn(ownerType, source, i))
            {
                continue;
            }

            if (!CanRunTimedBlockAtChainTime(timed, activationContext, "OnOwnerCommandMainOrActionActivated"))
            {
                continue;
            }

            if (timed.oncePerTurn)
            {
                MarkPaidActivationUsedThisTurn(ownerType, source, i);
            }

            blocks.Add(timed);
        }
    }

    private List<CardController> CollectOwnerBattleUnitsWithSpecialMoveWatch(PlayerType ownerType)
    {
        List<CardController> result = new List<CardController>();
        List<CardController> zone = ownerType == PlayerType.Player
            ? playerBattleZoneCards
            : enemyBattleZoneCards;
        if (zone == null)
        {
            return result;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || unit.CurrentHp <= 0)
            {
                continue;
            }

            if (unit.Data.timedEffects == null)
            {
                continue;
            }

            for (int t = 0; t < unit.Data.timedEffects.Count; t++)
            {
                if (unit.Data.timedEffects[t].IsOnOwnerSpecialMoveCommandActivatedResolutionBlock())
                {
                    result.Add(unit);
                    break;
                }
            }
        }

        return result;
    }

    private void RunOwnerSpecialMoveWatchUnits(
        PlayerType ownerType,
        List<CardController> watchers,
        int index,
        Action onComplete)
    {
        if (watchers == null || index >= watchers.Count)
        {
            onComplete?.Invoke();
            return;
        }

        CardController unit = watchers[index];
        if (unit == null || unit.Data?.timedEffects == null)
        {
            RunOwnerSpecialMoveWatchUnits(ownerType, watchers, index + 1, onComplete);
            return;
        }

        EffectActivationContext activationContext = BuildActivationContext(ownerType, unit);
        List<TimedEffectData> blocks = new List<TimedEffectData>();
        for (int i = 0; i < unit.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = unit.Data.timedEffects[i];
            if (!timed.IsOnOwnerSpecialMoveCommandActivatedResolutionBlock())
            {
                continue;
            }

            if (timed.oncePerTurn && HasUsedPaidActivationThisTurn(ownerType, unit, i))
            {
                continue;
            }

            if (!CanRunTimedBlockAtChainTime(timed, activationContext, "OnOwnerSpecialMoveCommandActivated"))
            {
                continue;
            }

            if (timed.oncePerTurn)
            {
                MarkPaidActivationUsedThisTurn(ownerType, unit, i);
            }

            blocks.Add(timed);
        }

        if (blocks.Count == 0)
        {
            RunOwnerSpecialMoveWatchUnits(ownerType, watchers, index + 1, onComplete);
            return;
        }

        RunOnPlayedTimedBlocks(
            unit,
            ownerType,
            blocks,
            0,
            () => RunOwnerSpecialMoveWatchUnits(ownerType, watchers, index + 1, onComplete));
    }
}
