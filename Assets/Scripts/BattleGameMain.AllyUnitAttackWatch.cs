using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 味方ユニットの攻撃宣言監視（The-O 等）。
/// The-O 等：【セット中】の監視ユニットが場にいるとき、他のリペア持ちが攻撃したら
/// 攻撃ユニットの Lv 以下の相手を一覧してレストする。
/// </summary>
public partial class BattleGameMain
{
    /// <summary>OnAllyUnitAttack の Lv 比較参照（攻撃ユニット）。</summary>
    private CardController _allyUnitAttackStatCompareReference;

    /// <summary>同一攻撃宣言で監視を一度だけ走らせる。</summary>
    private CardController _allyUnitAttackWatchResolvedAttacker;

    /// <summary>
    /// 味方ユニットが攻撃宣言した直後（攻撃者自身の OnAttack 非戦闘効果の後）に呼ぶ。
    /// </summary>
    private void NotifyAllyUnitAttack(
        PlayerType ownerType,
        CardController attackingUnit,
        Action onComplete = null)
    {
        if (attackingUnit == null || attackingUnit.Data == null || !attackingUnit.Data.IsUnitLike())
        {
            onComplete?.Invoke();
            return;
        }

        if (ReferenceEquals(_allyUnitAttackWatchResolvedAttacker, attackingUnit))
        {
            onComplete?.Invoke();
            return;
        }

        _allyUnitAttackWatchResolvedAttacker = attackingUnit;

        if (GetResolvedTurnEndRepairAmount(attackingUnit) <= 0
            && attackingUnit.GetTurnEndRepairAmount() <= 0)
        {
            Debug.Log(
                $"[AllyUnitAttackWatch] skip — attacker has no Repair "
                + $"{attackingUnit.Data.cardName}(id:{attackingUnit.Data.id})");
            onComplete?.Invoke();
            return;
        }

        List<CardController> watchers = CollectOwnerBattleUnitsWithAllyUnitAttackWatch(ownerType, attackingUnit);
        if (watchers.Count == 0)
        {
            Debug.Log(
                $"[AllyUnitAttackWatch] no watchers owner:{ownerType} "
                + $"attacker:{attackingUnit.Data.cardName}");
            onComplete?.Invoke();
            return;
        }

        Debug.Log(
            $"[AllyUnitAttackWatch] attacker:{attackingUnit.Data.cardName}(id:{attackingUnit.Data.id}) "
            + $"lv:{attackingUnit.CurrentLevel} watchers:{watchers.Count} owner:{ownerType}");

        RunAllyUnitAttackWatchUnits(ownerType, attackingUnit, watchers, 0, onComplete);
    }

    private List<CardController> CollectOwnerBattleUnitsWithAllyUnitAttackWatch(
        PlayerType ownerType,
        CardController attackingUnit)
    {
        List<CardController> result = new List<CardController>();
        List<CardController> zone = ownerType == PlayerType.Player
            ? playerBattleZoneCards
            : enemyBattleZoneCards;
        if (zone == null)
        {
            return result;
        }

        AbsorbDeployedFieldUnitsIntoBattleZoneLists();
        zone = ownerType == PlayerType.Player ? playerBattleZoneCards : enemyBattleZoneCards;

        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || unit.CurrentHp <= 0)
            {
                continue;
            }

            if (attackingUnit != null && ReferenceEquals(unit, attackingUnit))
            {
                continue;
            }

            if (CardHasAllyUnitAttackWatch(unit) && WatcherIsPairedForAllyUnitAttack(unit))
            {
                result.Add(unit);
            }
        }

        return result;
    }

    private static bool CardHasAllyUnitAttackWatch(CardController card)
    {
        if (card?.Data?.timedEffects == null)
        {
            return false;
        }

        for (int t = 0; t < card.Data.timedEffects.Count; t++)
        {
            if (card.Data.timedEffects[t].IsOnAllyUnitAttackResolutionBlock())
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>【セット中】条件がある監視は、パイロットが乗っていないと発動しない。</summary>
    private static bool WatcherIsPairedForAllyUnitAttack(CardController unit)
    {
        if (unit?.Data?.timedEffects == null)
        {
            return false;
        }

        bool requiresPair = false;
        for (int t = 0; t < unit.Data.timedEffects.Count; t++)
        {
            TimedEffectData timed = unit.Data.timedEffects[t];
            if (timed == null || !timed.IsOnAllyUnitAttackResolutionBlock())
            {
                continue;
            }

            if (timed.HasMountedPilotActivationRequirement())
            {
                requiresPair = true;
                break;
            }
        }

        if (!requiresPair)
        {
            return true;
        }

        return unit.MountedPilot != null
            && unit.MountedPilot.Data != null
            && unit.MountedPilot.Data.IsPilot();
    }

    /// <summary>攻撃ユニットの実効 Lv 以下の、相手の生存ユニット。</summary>
    private List<CardController> CollectAllyUnitAttackRestCandidates(
        PlayerType ownerType,
        CardController attackingUnit)
    {
        List<CardController> result = new List<CardController>();
        if (attackingUnit == null)
        {
            return result;
        }

        int attackerLevel = attackingUnit.CurrentLevel;
        List<CardController> enemies = GetAliveEnemyUnits(ownerType);
        for (int i = 0; i < enemies.Count; i++)
        {
            CardController unit = enemies[i];
            if (unit == null || unit.Data == null || unit.CurrentHp <= 0)
            {
                continue;
            }

            if (unit.CurrentLevel > attackerLevel)
            {
                continue;
            }

            result.Add(unit);
        }

        return result;
    }

    private EffectActivationContext BuildAllyUnitAttackActivationContext(
        PlayerType ownerType,
        CardController watcher,
        CardController attackingUnit)
    {
        Gundam2024RuleScript.PlayerState ownerState = ownerType == PlayerType.Player
            ? gundamRule.Player
            : gundamRule.Enemy;

        return new EffectActivationContext(
            ownerType,
            watcher,
            playerBattleZoneCards,
            enemyBattleZoneCards,
            CollectHandControllers(cardGameRule),
            CollectHandControllers(enemyCardGameRule),
            isOwnerTurn: ownerType == currentPlayerType,
            mountHostUnit: attackingUnit,
            mountedPilot: watcher != null ? watcher.MountedPilot : null,
            observedCards: GetActiveObservedCardsForActivation(),
            ownerTrashCardIds: cardGameRule.GetTrashCardIds(),
            opponentTrashCardIds: enemyCardGameRule.GetTrashCardIds(),
            priorChainDealtDamage: GetEffectChainDealtDamage(),
            ownerHasDeployedBase: HasOwnerBaseOrExForActivation(ownerType),
            ownerTotalLevel: ownerState.TotalLevel);
    }

    private void RunAllyUnitAttackWatchUnits(
        PlayerType ownerType,
        CardController attackingUnit,
        List<CardController> watchers,
        int index,
        Action onComplete)
    {
        if (watchers == null || index >= watchers.Count)
        {
            onComplete?.Invoke();
            return;
        }

        CardController watcher = watchers[index];
        if (watcher == null || watcher.Data == null)
        {
            RunAllyUnitAttackWatchUnits(ownerType, attackingUnit, watchers, index + 1, onComplete);
            return;
        }

        List<TimedEffectData> blocks = new List<TimedEffectData>();
        for (int t = 0; t < watcher.Data.timedEffects.Count; t++)
        {
            TimedEffectData timed = watcher.Data.timedEffects[t];
            if (timed != null && timed.IsOnAllyUnitAttackResolutionBlock())
            {
                blocks.Add(timed);
            }
        }

        if (blocks.Count == 0)
        {
            RunAllyUnitAttackWatchUnits(ownerType, attackingUnit, watchers, index + 1, onComplete);
            return;
        }

        RunAllyUnitAttackWatchTimedBlocks(
            ownerType,
            watcher,
            attackingUnit,
            blocks,
            0,
            () => RunAllyUnitAttackWatchUnits(ownerType, attackingUnit, watchers, index + 1, onComplete));
    }

    private void RunAllyUnitAttackWatchTimedBlocks(
        PlayerType ownerType,
        CardController watcher,
        CardController attackingUnit,
        List<TimedEffectData> blocks,
        int blockIndex,
        Action onComplete)
    {
        if (blocks == null || blockIndex >= blocks.Count)
        {
            onComplete?.Invoke();
            return;
        }

        TimedEffectData timed = blocks[blockIndex];
        IReadOnlyList<EffectData> effects = timed.GetResolvedEffects();
        if (effects == null || effects.Count == 0)
        {
            RunAllyUnitAttackWatchTimedBlocks(
                ownerType, watcher, attackingUnit, blocks, blockIndex + 1, onComplete);
            return;
        }

        BeginEffectChainObservationScope(forceNewRoot: blockIndex == 0);
        _allyUnitAttackStatCompareReference = attackingUnit;

        RunAllyUnitAttackEffectChain(
            watcher,
            ownerType,
            attackingUnit,
            effects,
            0,
            () =>
            {
                _allyUnitAttackStatCompareReference = null;
                EndEffectChainObservationScope();
                RunAllyUnitAttackWatchTimedBlocks(
                    ownerType,
                    watcher,
                    attackingUnit,
                    blocks,
                    blockIndex + 1,
                    onComplete);
            });
    }

    private void RunAllyUnitAttackEffectChain(
        CardController sourceCard,
        PlayerType ownerType,
        CardController attackingUnit,
        IReadOnlyList<EffectData> effects,
        int effectIndex,
        Action onComplete)
    {
        if (effects == null || effectIndex >= effects.Count)
        {
            onComplete?.Invoke();
            return;
        }

        EffectData effect = effects[effectIndex];
        if (effect == null)
        {
            RunAllyUnitAttackEffectChain(
                sourceCard, ownerType, attackingUnit, effects, effectIndex + 1, onComplete);
            return;
        }

        void ContinueChain()
        {
            RunAllyUnitAttackEffectChain(
                sourceCard, ownerType, attackingUnit, effects, effectIndex + 1, onComplete);
        }

        List<CardController> candidates = effect.type == EffectType.Rest
            ? CollectAllyUnitAttackRestCandidates(ownerType, attackingUnit)
            : ResolveSelectableEffectTargets(sourceCard, ownerType, effect, attackingUnit);

        if (candidates.Count == 0)
        {
            Debug.Log(
                $"[AllyUnitAttackWatch] no candidates "
                + $"watcher:{sourceCard?.Data?.cardName} attacker:{attackingUnit?.Data?.cardName} "
                + $"atkLv:{attackingUnit?.CurrentLevel} type:{effect.type}");
            ContinueChain();
            return;
        }

        if (RequiresInteractiveManualUnitSelectionUi(ownerType)
            || EffectRequiresManualUnitSelection(effect))
        {
            if (RequiresInteractiveManualUnitSelectionUi(ownerType))
            {
                StartCoroutine(CoRunAllyUnitAttackPlayerManualSelection(
                    sourceCard,
                    ownerType,
                    effect,
                    candidates,
                    ContinueChain,
                    ContinueChain));
                return;
            }

            TryExecuteManualUnitSelectionEffect(
                sourceCard,
                ownerType,
                effect,
                null,
                ContinueChain,
                ContinueChain);
            return;
        }

        ApplyEffectToSpecificTargets(sourceCard, ownerType, effect, candidates);
        ContinueChain();
    }

    private IEnumerator CoRunAllyUnitAttackPlayerManualSelection(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect,
        List<CardController> candidates,
        Action onDone,
        Action onSkipped)
    {
        bool resolved = false;
        OpenManualUnitTargetSelectionUI(
            sourceCard,
            ownerType,
            effect,
            candidates,
            null,
            picked =>
            {
                resolved = true;
                if (picked != null)
                {
                    Debug.Log(
                        $"[AllyUnitAttackWatch] pick:{picked.Data?.cardName} lv:{picked.CurrentLevel} "
                        + $"rest from {sourceCard?.Data?.cardName}");
                    ApplyEffectToSpecificTargets(
                        sourceCard,
                        ownerType,
                        effect,
                        new List<CardController> { picked });
                    onDone?.Invoke();
                }
                else
                {
                    onSkipped?.Invoke();
                }
            });

        yield return new WaitUntil(() => resolved);
    }
}
