using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>HP 回復（ターン終了 isRepair / 効果 RecoverHp）。</summary>
public partial class BattleGameMain
{
    private struct PendingPostCombatRecover
    {
        public CardController Unit;
        public int Amount;
    }

    private readonly List<PendingPostCombatRecover> _pendingPostCombatRecovers =
        new List<PendingPostCombatRecover>();

    /// <summary>
    /// 攻撃アクション中の RecoverHp はダメージステップ後まで遅延する。
    /// （満タン時に先に回復すると 0 になり、ダメージ後に効いていないように見える）
    /// 配備ベースはユニット交換に参加しないため遅延しない。
    /// </summary>
    private bool ShouldDeferRecoverHpUntilAfterCombatDamage(IReadOnlyList<CardController> targets)
    {
        if (AreAllRecoverHpTargetsDeployedBases(targets))
        {
            return false;
        }

        if (_actionStepSession != null && _actionStepSession.IsAttackContext)
        {
            return true;
        }

        return attackFlowAttackerUnit != null
            || attackFlowStrikeKind != AttackFlowStrikeKind.None;
    }

    private static bool AreAllRecoverHpTargetsDeployedBases(IReadOnlyList<CardController> targets)
    {
        if (targets == null || targets.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < targets.Count; i++)
        {
            CardController unit = targets[i];
            if (unit == null || unit.Data == null || unit.Data.type != Type.Base)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>選択 UI のプレビュークローンではなく、場の配備ベース本体へ解決する。</summary>
    private CardController ResolveRecoverHpLiveTarget(CardController unit)
    {
        if (unit == null || unit.Data == null)
        {
            return unit;
        }

        if (unit.Data.type == Type.Base)
        {
            if (IsCardInBaseSlot(unit) && unit.CurrentHp > 0)
            {
                return unit;
            }

            PlayerType owner = ResolveDeployedBaseOwner(unit);
            CardController deployed = GetDeployedBaseForRuleSide(ToRuleSide(owner));
            if (deployed != null && deployed.Data != null && deployed.Data.id == unit.Data.id)
            {
                return deployed;
            }

            CardController playerBase = GetDeployedBaseForRuleSide(Gundam2024RuleScript.PlayerSide.Player);
            if (playerBase != null && playerBase.Data != null && playerBase.Data.id == unit.Data.id)
            {
                return playerBase;
            }

            CardController enemyBase = GetDeployedBaseForRuleSide(Gundam2024RuleScript.PlayerSide.Enemy);
            if (enemyBase != null && enemyBase.Data != null && enemyBase.Data.id == unit.Data.id)
            {
                return enemyBase;
            }

            return unit;
        }

        return ResolveLiveBattleZoneUnit(unit);
    }

    private void QueuePostCombatRecover(IReadOnlyList<CardController> targets, int amount)
    {
        if (targets == null || amount <= 0)
        {
            return;
        }

        for (int i = 0; i < targets.Count; i++)
        {
            CardController unit = targets[i];
            if (unit == null || unit.Data == null)
            {
                continue;
            }

            _pendingPostCombatRecovers.Add(new PendingPostCombatRecover
            {
                Unit = unit,
                Amount = amount
            });
            Debug.Log(
                $"[RecoverHp] defer until after damage {unit.Data.cardName}(id:{unit.Data.id}) +{amount}");
        }
    }

    private void FlushPendingPostCombatRecovers()
    {
        if (_pendingPostCombatRecovers.Count == 0)
        {
            return;
        }

        List<PendingPostCombatRecover> pending = new List<PendingPostCombatRecover>(_pendingPostCombatRecovers);
        _pendingPostCombatRecovers.Clear();

        List<CardController> targets = new List<CardController>();
        int amount = 0;
        for (int i = 0; i < pending.Count; i++)
        {
            CardController unit = pending[i].Unit;
            if (!IsCardControllerInstanceValid(unit) || unit.CurrentHp <= 0 || pending[i].Amount <= 0)
            {
                continue;
            }

            targets.Clear();
            targets.Add(unit);
            amount = pending[i].Amount;
            bool nestedBatch = _onlineEffectSyncActive;
            if (!nestedBatch)
            {
                BeginOnlineEffectSyncBatch(ResolveCardOwner(unit.transform));
            }

            ApplyRecoverHpEffectImmediate(targets, amount);
            if (!nestedBatch)
            {
                FlushOnlineEffectSyncBatch();
            }
        }
    }

    /// <summary>
    /// 効果による HP 回復（<see cref="EffectType.RecoverHp"/>）。
    /// 戦闘ダメージ撃破・エフェクトバトル撃破など、敵ユニット破壊時の回復にも再利用する。
    /// コウ・ウラキは【起動・アクション】時点で回復する（バトル終了時へ遅延しない）。
    /// </summary>
    private void ApplyRecoverHpEffect(
        IReadOnlyList<CardController> targets,
        int amount,
        CardController sourceCard = null)
    {
        if (ShouldDeferRecoverHpUntilAfterCombatDamage(targets) && !IsKouUrakiCard(sourceCard))
        {
            QueuePostCombatRecover(targets, amount);
            return;
        }

        ApplyRecoverHpEffectImmediate(targets, amount);
    }

    private void ApplyRecoverHpEffectImmediate(IReadOnlyList<CardController> targets, int amount)
    {
        if (targets == null || amount <= 0)
        {
            return;
        }

        List<CardController> healedUnits = new List<CardController>();
        for (int i = 0; i < targets.Count; i++)
        {
            CardController unit = ResolveRecoverHpLiveTarget(targets[i]);
            if (unit == null || !unit.IsRepairEligibleUnit())
            {
                continue;
            }

            int before = unit.CurrentHp;
            int healed = unit.TryApplyRepair(amount);
            if (unit.Data != null && unit.Data.type == Type.Base)
            {
                RefreshDeployedBaseHpOverlay(unit);
                if (healed > 0)
                {
                    PlayerType baseOwner = ResolveDeployedBaseOwner(unit);
                    MarkPendingDefenderDeployedBaseHpForOnlineSync(unit.CurrentHp);
                    SyncBaseZoneHeaderDisplay(ToRuleSide(baseOwner));
                }
            }

            if (healed <= 0)
            {
                continue;
            }

            QueueOnlineUnitRepair(unit);
            healedUnits.Add(unit);
            Debug.Log(
                $"[RecoverHp] {unit.Data?.cardName}(id:{unit.Data?.id}) +{healed} HP "
                + $"({before}->{unit.CurrentHp}/{unit.GetRepairHpCap()})");
        }

        if (healedUnits.Count > 0)
        {
            StartCoroutine(CoNotifyUnitRepairedAfterHeal(healedUnits));
        }
    }

    private IEnumerator CoNotifyUnitRepairedAfterHeal(List<CardController> healedUnits)
    {
        bool done = false;
        NotifyUnitRepairedUnits(healedUnits, () => done = true);
        yield return new WaitUntil(() => done);
    }

    /// <summary>
    /// 盤上の isRepair ユニットを回復する。ターン終了 OnAction の直後・OnTurnEnd 効果の前に呼ぶ。
    /// </summary>
    private void ApplyTurnEndRepairForAllInPlayUnits()
    {
        // オンラインでは「自分のターン終了」だけローカル適用＋同期する。
        // 相手ターン終了は EffectSync(Repair) のみで反映する（二重計算禁止）。
        if (IsOnlineBattle() && currentPlayerType != PlayerType.Player)
        {
            Debug.Log("[Repair] skip local turn-end repair (online, not local turn owner)");
            return;
        }

        List<CardController> targets = CollectTurnEndRepairTargets();
        if (targets.Count == 0)
        {
            return;
        }

        Debug.Log($"[Repair] ターン終了リペア開始 targets:{targets.Count}");
        bool syncOnline = IsOnlineBattle() && !_applyingRemoteBattleAction;
        if (syncOnline)
        {
            BeginOnlineEffectSyncBatch(PlayerType.Player);
        }

        List<CardController> healedUnits = new List<CardController>();
        for (int i = 0; i < targets.Count; i++)
        {
            CardController unit = targets[i];
            if (unit == null)
            {
                continue;
            }

            int amount = GetResolvedTurnEndRepairAmount(unit);
            if (amount <= 0)
            {
                continue;
            }

            int healed = unit.TryApplyRepair(amount);
            if (healed <= 0)
            {
                continue;
            }

            PlayerType owner = ResolveCardOwner(unit.transform);
            if (syncOnline && owner == PlayerType.Player)
            {
                QueueOnlineUnitRepair(unit);
            }

            healedUnits.Add(unit);
            Debug.Log(
                $"[Repair] {unit.Data?.cardName}(id:{unit.Data?.id}) +{healed} HP → {unit.CurrentHp}/{unit.GetRepairHpCap()} owner:{owner}");
        }

        if (syncOnline)
        {
            FlushOnlineEffectSyncBatch();
        }

        if (healedUnits.Count > 0)
        {
            StartCoroutine(CoNotifyUnitRepairedAfterHeal(healedUnits));
        }
    }

    /// <summary>
    /// ターン終了時、付与されたリソースアクティブ化をオーナー側に解決する。
    /// </summary>
    private void ApplyTurnEndActivateResourceBonusesForSide(PlayerType endingTurnSide)
    {
        List<CardController> zone = endingTurnSide == PlayerType.Player
            ? playerBattleZoneCards
            : enemyBattleZoneCards;
        if (zone == null || gundamRule == null)
        {
            return;
        }

        int total = 0;
        Gundam2024RuleScript.PlayerSide side = ToRuleSide(endingTurnSide);
        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (unit == null || unit.CurrentHp <= 0)
            {
                continue;
            }

            int amount = unit.GetTurnEndActivateResourceBonus();
            if (amount <= 0)
            {
                continue;
            }

            unit.ClearTurnEndActivateResourceBonus();
            for (int n = 0; n < amount; n++)
            {
                if (!gundamRule.TryActivateRestedResource(side, 1))
                {
                    break;
                }

                total++;
            }
        }

        if (total <= 0)
        {
            return;
        }

        MarkOwnerActivatedResourceByEffectThisTurn(endingTurnSide);
        SyncResourceViewsFromRule(side);
        if (side == Gundam2024RuleScript.PlayerSide.Player)
        {
            NotifyLocalPlayerResourceSnapshotAfterCost();
        }

        Debug.Log($"[TurnEndActivateResource] x{total} side:{endingTurnSide}");
    }

    /// <summary>
    /// ターン終了リペア適用後、効果付与分のボーナスを解除し SyncTurnEndRepairBonus を再計算する。
    /// </summary>
    private void ClearTemporaryTurnEndRepairBonusesForAllInPlay()
    {
        ClearTurnEndRepairBonusOnZone(playerBattleZoneCards);
        ClearTurnEndRepairBonusOnZone(enemyBattleZoneCards);
        TryClearTurnEndRepairBonus(GetDeployedBaseForRuleSide(Gundam2024RuleScript.PlayerSide.Player));
        TryClearTurnEndRepairBonus(GetDeployedBaseForRuleSide(Gundam2024RuleScript.PlayerSide.Enemy));
        RefreshSyncTurnEndRepairBonusesForSide(PlayerType.Player);
        RefreshSyncTurnEndRepairBonusesForSide(PlayerType.Enemy);
    }

    private static void ClearTurnEndRepairBonusOnZone(List<CardController> zone)
    {
        if (zone == null)
        {
            return;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            TryClearTurnEndRepairBonus(zone[i]);
        }
    }

    private static void TryClearTurnEndRepairBonus(CardController card)
    {
        if (card != null)
        {
            card.ClearTurnEndRepairBonus();
            card.ClearTurnEndActivateResourceBonus();
        }
    }

    private List<CardController> CollectTurnEndRepairTargets()
    {
        List<CardController> result = new List<CardController>();
        List<CardController> activeTurnZone =
            currentPlayerType == PlayerType.Player
                ? playerBattleZoneCards
                : enemyBattleZoneCards;
        CollectTurnEndRepairFromZone(activeTurnZone, result);
        TryAddTurnEndRepairTarget(GetDeployedBaseForRuleSide(Gundam2024RuleScript.PlayerSide.Player), result);
        TryAddTurnEndRepairTarget(GetDeployedBaseForRuleSide(Gundam2024RuleScript.PlayerSide.Enemy), result);
        return result;
    }

    private void CollectTurnEndRepairFromZone(List<CardController> zone, List<CardController> result)
    {
        if (zone == null)
        {
            return;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            TryAddTurnEndRepairTarget(zone[i], result);
        }
    }

    private void TryAddTurnEndRepairTarget(CardController unit, List<CardController> result)
    {
        if (unit == null || result == null || !unit.IsRepairEligibleUnit())
        {
            return;
        }

        if (GetResolvedTurnEndRepairAmount(unit) <= 0)
        {
            return;
        }

        if (!result.Contains(unit))
        {
            result.Add(unit);
        }
    }

    private int GetResolvedTurnEndRepairAmount(CardController unit)
    {
        if (unit == null || unit.Data == null || unit.CurrentHp <= 0)
        {
            return 0;
        }

        // Hashmal: ターン終了時、その時点の自軍 Pluma 数だけ回復する。
        if (unit.Data.id == 144)
        {
            PlayerType owner = ResolveCardOwner(unit.transform);
            int plumaCount = CountOwnedPlumaTokens(owner);
            Debug.Log(
                $"[HashmalRepair] owner:{owner} plumaCount:{plumaCount} currentHp:{unit.CurrentHp}");
            return plumaCount;
        }

        int amount = unit.GetTurnEndRepairAmount();
        // 【リンク中】リペアは常時 isRepair ではなく、現時点で Link 条件を満たす搭乗があるときだけ加算する。
        if (UnitLinkExtensions.HasValidLinkPilot(unit.Data, unit.MountedPilot))
        {
            amount += GetWhileLinkedRepairAmount(unit);
        }

        amount += GetWhileMountedPilotRepairAmount(unit);
        amount += GetWhilePairedRepairAmount(unit);
        amount += GetWhileHostHasAlphacideRepairAmount(unit);
        amount += GetWhileOtherUnitWithFeatureRepairAmount(unit);
        amount += GetWhileSelfHpRepairAmount(unit);

        return amount;
    }

    private const string GrantRepair1WhileMountedOnBlueHostEffectName = "GrantRepair1_WhileMountedOnBlueHost";
    private const string GrantRepair1WhileLinkedEffectName = "GrantRepair1_WhileLinked";
    private const string GrantRepair2WhileLinkedEffectName = "GrantRepair2_WhileLinked";
    private const string GrantRepair2WhilePairedEffectName = "GrantRepair2_WhilePaired";
    private const string GrantRepair2WhilePairedAsunoFamilyEffectName = "GrantRepair2_WhilePairedAsunoFamily";
    private const int AsunoFamilyFeatureId = 69;
    private const string GrantRepair1WhileOtherUnitWithFeatureEffectName = "GrantRepair1_WhileOtherUnitWithFeature";
    private const string GrantRepair3WhileHp1EffectName = "GrantRepair3_WhileHp1";
    private const string GrantRepair2WhileHostHasAlphacideEffectName = "GrantRepair2_WhileHostHasAlphacide";
    private const int AlphacideFeatureId = 78;

    /// <summary>
    /// 搭乗パイロットの常時効果（GD01-087 セイラ等）。
    /// ホストが青ユニットの間、《リペア1》を加算（ユニット定義の isRepair と合算）。
    /// </summary>
    private static int GetWhileMountedPilotRepairAmount(CardController hostUnit)
    {
        if (hostUnit?.Data == null || hostUnit.Data.color != CardColor.Blue)
        {
            return 0;
        }

        CardController pilot = hostUnit.MountedPilot;
        if (pilot?.Data?.timedEffects == null)
        {
            return 0;
        }

        int total = 0;
        for (int i = 0; i < pilot.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = pilot.Data.timedEffects[i];
            if (timed == null || string.IsNullOrWhiteSpace(timed.effectsName))
            {
                continue;
            }

            if (string.Equals(
                    timed.effectsName.Trim(),
                    GrantRepair1WhileMountedOnBlueHostEffectName,
                    StringComparison.Ordinal))
            {
                total += 1;
            }
        }

        return total;
    }

    /// <summary>
    /// 【セット中】ユニット自身が得る《リペア》（GD03-008 ボリノーク・サマーン等）。
    /// 任意のパイロットが乗っていればよい（リンク条件は不要）。
    /// </summary>
    private static int GetWhilePairedRepairAmount(CardController hostUnit)
    {
        if (hostUnit?.Data == null)
        {
            return 0;
        }

        CardController pilot = hostUnit.MountedPilot;
        if (pilot?.Data == null || !pilot.Data.IsPilot())
        {
            return 0;
        }

        int total = 0;
        if (hostUnit.Data.timedEffects == null)
        {
            return 0;
        }

        for (int i = 0; i < hostUnit.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = hostUnit.Data.timedEffects[i];
            if (timed == null || string.IsNullOrWhiteSpace(timed.effectsName))
            {
                continue;
            }

            string effectName = timed.effectsName.Trim();
            if (string.Equals(effectName, GrantRepair2WhilePairedEffectName, StringComparison.Ordinal))
            {
                total += 2;
                continue;
            }

            // GD07-022：〔アスノ家〕パイロットがセットされている間だけ《リペア2》。
            if (string.Equals(effectName, GrantRepair2WhilePairedAsunoFamilyEffectName, StringComparison.Ordinal)
                && pilot.Data.HasFeatureId(AsunoFamilyFeatureId))
            {
                total += 2;
            }
        }

        return total;
    }

    /// <summary>
    /// このユニット以外の指定 Feature 味方ユニットがいる間の《リペア1》（GD03-013 ハイザック等）。
    /// </summary>
    private int GetWhileOtherUnitWithFeatureRepairAmount(CardController hostUnit)
    {
        if (hostUnit?.Data?.timedEffects == null)
        {
            return 0;
        }

        PlayerType owner = ResolveCardOwner(hostUnit.transform);
        EffectActivationContext ctx = BuildActivationContext(owner, hostUnit);
        int total = 0;
        for (int i = 0; i < hostUnit.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = hostUnit.Data.timedEffects[i];
            if (timed == null || string.IsNullOrWhiteSpace(timed.effectsName))
            {
                continue;
            }

            if (!string.Equals(
                    timed.effectsName.Trim(),
                    GrantRepair1WhileOtherUnitWithFeatureEffectName,
                    StringComparison.Ordinal))
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, ctx))
            {
                continue;
            }

            total += 1;
        }

        return total;
    }

    /// <summary>
    /// このユニットが HP1 の間《リペア3》（GD03-061 バルバトス第6形態）。
    /// 自分のターン終了時に、その時点の HP で判定する。
    /// </summary>
    private int GetWhileSelfHpRepairAmount(CardController hostUnit)
    {
        if (hostUnit?.Data?.timedEffects == null || hostUnit.CurrentHp <= 0)
        {
            return 0;
        }

        PlayerType owner = ResolveCardOwner(hostUnit.transform);
        EffectActivationContext ctx = BuildActivationContext(owner, hostUnit);
        int total = 0;
        for (int i = 0; i < hostUnit.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = hostUnit.Data.timedEffects[i];
            if (timed == null || string.IsNullOrWhiteSpace(timed.effectsName))
            {
                continue;
            }

            if (!string.Equals(
                    timed.effectsName.Trim(),
                    GrantRepair3WhileHp1EffectName,
                    StringComparison.Ordinal))
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, ctx))
            {
                continue;
            }

            total += 3;
        }

        return total;
    }

    /// <summary>
    /// 搭乗パイロット：ホストが〔アルファサイド〕の間《リペア2》（GD06-081 アマテ等）。
    /// リンク条件は不要。ホストの特徴（ランタイム付与含む）を見る。
    /// </summary>
    private static int GetWhileHostHasAlphacideRepairAmount(CardController hostUnit)
    {
        if (hostUnit == null || !hostUnit.HasFeatureId(AlphacideFeatureId))
        {
            return 0;
        }

        CardController pilot = hostUnit.MountedPilot;
        if (pilot?.Data?.timedEffects == null)
        {
            return 0;
        }

        int total = 0;
        for (int i = 0; i < pilot.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = pilot.Data.timedEffects[i];
            if (timed == null || string.IsNullOrWhiteSpace(timed.effectsName))
            {
                continue;
            }

            if (string.Equals(
                    timed.effectsName.Trim(),
                    GrantRepair2WhileHostHasAlphacideEffectName,
                    StringComparison.Ordinal))
            {
                total += 2;
            }
        }

        return total;
    }

    /// <summary>
    /// 【リンク中】に得る《リペア》量。
    /// ユニット／搭乗パイロットの GrantRepair*_WhileLinked マーカーを合算する。
    /// </summary>
    private static int GetWhileLinkedRepairAmount(CardController unit)
    {
        if (unit?.Data == null)
        {
            return 0;
        }

        int total = GetWhileLinkedRepairAmountFromCardData(unit.Data);
        if (unit.MountedPilot?.Data != null)
        {
            total += GetWhileLinkedRepairAmountFromCardData(unit.MountedPilot.Data);
        }

        return total;
    }

    private static int GetWhileLinkedRepairAmountFromCardData(CardData data)
    {
        if (data?.timedEffects == null)
        {
            return 0;
        }

        int total = 0;
        for (int i = 0; i < data.timedEffects.Count; i++)
        {
            TimedEffectData timed = data.timedEffects[i];
            if (timed == null || string.IsNullOrWhiteSpace(timed.effectsName))
            {
                continue;
            }

            string name = timed.effectsName.Trim();
            if (string.Equals(name, GrantRepair1WhileLinkedEffectName, StringComparison.Ordinal))
            {
                total += 1;
            }
            else if (string.Equals(name, GrantRepair2WhileLinkedEffectName, StringComparison.Ordinal))
            {
                total += 2;
            }
        }

        return total;
    }

    private int CountOwnedPlumaTokens(PlayerType owner)
    {
        List<CardController> zone = owner == PlayerType.Player ? playerBattleZoneCards : enemyBattleZoneCards;
        if (zone == null)
        {
            return 0;
        }

        int count = 0;
        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (unit == null || unit.Data == null || unit.CurrentHp <= 0)
            {
                continue;
            }

            if (unit.Data.id == 143)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// 盤上の isRepair ユニットへ、SyncTurnEndRepairBonus 定義に基づきボーナスを再計算する。
    /// プルーマ配備後など、ターン中の枚数変動に追従する。
    /// </summary>
    private void RefreshSyncTurnEndRepairBonusesForSide(PlayerType side)
    {
        List<CardController> zone = side == PlayerType.Player ? playerBattleZoneCards : enemyBattleZoneCards;
        if (zone == null)
        {
            return;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (unit?.Data == null || !unit.Data.isRepair)
            {
                continue;
            }

            EffectData syncEffect = FindSyncTurnEndRepairBonusEffect(unit.Data);
            if (syncEffect == null)
            {
                continue;
            }

            ApplySyncTurnEndRepairBonusEffect(unit, side, syncEffect);
        }
    }

    private static EffectData FindSyncTurnEndRepairBonusEffect(CardData data)
    {
        if (data?.timedEffects == null)
        {
            return null;
        }

        for (int i = 0; i < data.timedEffects.Count; i++)
        {
            TimedEffectData timed = data.timedEffects[i];
            if (timed == null)
            {
                continue;
            }

            IReadOnlyList<EffectData> resolved = timed.GetResolvedEffects();
            for (int j = 0; j < resolved.Count; j++)
            {
                EffectData effect = resolved[j];
                if (effect != null && effect.type == EffectType.SyncTurnEndRepairBonus)
                {
                    return effect;
                }
            }
        }

        return null;
    }

    private void ApplySyncTurnEndRepairBonusEffect(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect)
    {
        if (sourceCard == null || effect == null || effect.type != EffectType.SyncTurnEndRepairBonus)
        {
            return;
        }

        sourceCard.ClearTurnEndRepairBonus();
        int perToken = Mathf.Max(1, effect.value);
        int tokenCount = CountOwnerUnitTokensMatchingEffectFilter(ownerType, effect, sourceCard);
        int bonus = perToken * tokenCount;
        if (bonus > 0)
        {
            sourceCard.AddTurnEndRepairBonus(bonus);
        }

        Debug.Log(
            $"[SyncTurnEndRepairBonus] {sourceCard.Data?.cardName}(id:{sourceCard.Data?.id}) "
            + $"tokens:{tokenCount} bonus:+{bonus} total:{sourceCard.GetTurnEndRepairAmount()}");
    }

    private int CountOwnerUnitTokensMatchingEffectFilter(
        PlayerType ownerType,
        EffectData effect,
        CardController sourceCard)
    {
        List<CardController> zone = ownerType == PlayerType.Player ? playerBattleZoneCards : enemyBattleZoneCards;
        if (zone == null || effect == null)
        {
            return 0;
        }

        CardFeatureData feature = null;
        if (effect.valueCountFeature != null)
        {
            feature = effect.valueCountFeature;
        }
        else if (effect.valueCountFeatureId > 0)
        {
            CardFeatureRegistry.EnsureLoaded();
            feature = CardFeatureRegistry.GetById(effect.valueCountFeatureId);
        }

        int count = 0;
        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (unit == null || unit.Data == null || unit.CurrentHp <= 0 || !unit.Data.IsUnitToken())
            {
                continue;
            }

            if (!effect.MatchesTargetCardTypeFilter(unit.Data))
            {
                continue;
            }

            if (feature != null && !unit.Data.HasFeature(feature) && !unit.Data.HasFeatureId(feature.id))
            {
                continue;
            }

            if (effect.valueCountExcludeSource && sourceCard != null && unit == sourceCard)
            {
                continue;
            }

            count++;
        }

        return count;
    }
}
