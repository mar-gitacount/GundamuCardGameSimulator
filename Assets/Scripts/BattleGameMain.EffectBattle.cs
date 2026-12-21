using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// エフェクトバトル（攻撃宣言・レストなしでダメージ交換）と実行可否確認 UI。
/// </summary>
public partial class BattleGameMain
{
    private CardController _effectBattleAttackerOverride;

    private const int St13001QubeleyCardId = 1000670;
    /// <summary>OnMain / OnAction 共通のターン1回キー（ブロック index と衝突しない）。</summary>
    private const int St13001TokenBattleOncePerTurnKey = 670;
    /// <summary>場のキュベレイ起動をターン1回に固定する。</summary>
    private readonly HashSet<EntityId> _qubeleyFieldActionUsedEntityIds = new HashSet<EntityId>();
    private readonly HashSet<int> _qubeleyFieldActionUsedBattleInstanceIds = new HashSet<int>();
    private readonly HashSet<CardController> _qubeleyFieldActionUsedSources = new HashSet<CardController>();
    private bool _qubeleyAttackActionUsedPlayer;
    private bool _qubeleyAttackActionUsedEnemy;

    private static bool IsSt13001Qubeley(CardController source)
    {
        return source != null && source.Data != null && source.Data.id == St13001QubeleyCardId;
    }

    private static bool TimedHasEffectBattle(TimedEffectData timed)
    {
        if (timed == null || !timed.HasResolvedEffects())
        {
            return false;
        }

        IReadOnlyList<EffectData> effects = timed.GetResolvedEffects();
        for (int i = 0; i < effects.Count; i++)
        {
            if (effects[i] != null && effects[i].type == EffectType.EffectBattle)
            {
                return true;
            }
        }

        return false;
    }

    private const int BitFunnelTokenCardId = 1000703;

    private static bool IsQubeleyEffectBattleToken(CardController unit)
    {
        if (unit == null || unit.Data == null)
        {
            return false;
        }

        if (unit.CurrentHp < 0)
        {
            return false;
        }

        if (unit.Data.IsUnitToken())
        {
            return true;
        }

        if (unit.Data.id == BitFunnelTokenCardId
            || string.Equals(unit.Data.gcgOfficialId, "T-029", System.StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        string name = unit.Data.cardName;
        return !string.IsNullOrEmpty(name)
            && (name.IndexOf("Bit-Funnel", System.StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Bit Funnel", System.StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("ビットファンネル", System.StringComparison.Ordinal) >= 0);
    }

    /// <summary>
    /// アタック時アクション：ビットファンネル／ユニットトークン、または〔ネオジオン〕ベースがあるか。
    /// </summary>
    private bool HasQubeleyActionFuelNow(PlayerType side)
    {
        AbsorbDeployedFieldUnitsIntoBattleZoneLists();
        return OwnerHasBitFunnelOrUnitTokenNow(side) || OwnerHasNeoZeonBaseNow(side);
    }

    private bool OwnerHasBitFunnelOrUnitTokenNow(PlayerType side)
    {
        AbsorbDeployedFieldUnitsIntoBattleZoneLists();
        List<CardController> ownZone = side == PlayerType.Player ? playerBattleZoneCards : enemyBattleZoneCards;
        if (AnyOwnedBitFunnelOrToken(ownZone, side))
        {
            return true;
        }

        List<CardController> otherZone = side == PlayerType.Player ? enemyBattleZoneCards : playerBattleZoneCards;
        if (AnyOwnedBitFunnelOrToken(otherZone, side))
        {
            return true;
        }

        if (AnyOwnedBitFunnelOrTokenOnPanel(side == PlayerType.Player ? cardGameRule : enemyCardGameRule, side))
        {
            return true;
        }

        if (AnyOwnedBitFunnelOrTokenOnPanel(side == PlayerType.Player ? enemyCardGameRule : cardGameRule, side))
        {
            return true;
        }

        return AnyOwnedBitFunnelOrTokenUnder(attackFlowDeclaredDefenderUnit, side)
            || AnyOwnedBitFunnelOrTokenUnder(attackFlowBlockRedirectUnit, side);
    }

    private bool AnyOwnedBitFunnelOrTokenOnPanel(CardGameRule rule, PlayerType side)
    {
        if (rule == null || rule.PlayerDeployPanel == null)
        {
            return false;
        }

        CardController[] nested = rule.PlayerDeployPanel.GetComponentsInChildren<CardController>(true);
        for (int i = 0; nested != null && i < nested.Length; i++)
        {
            if (IsOwnedBitFunnelOrToken(nested[i], side))
            {
                return true;
            }
        }

        return false;
    }

    private bool AnyOwnedBitFunnelOrToken(List<CardController> units, PlayerType side)
    {
        if (units == null)
        {
            return false;
        }

        for (int i = 0; i < units.Count; i++)
        {
            if (IsOwnedBitFunnelOrToken(units[i], side)
                || AnyOwnedBitFunnelOrTokenUnder(units[i], side))
            {
                return true;
            }
        }

        return false;
    }

    private bool AnyOwnedBitFunnelOrTokenUnder(CardController host, PlayerType side)
    {
        if (host == null)
        {
            return false;
        }

        CardController[] nested = host.GetComponentsInChildren<CardController>(true);
        for (int i = 0; nested != null && i < nested.Length; i++)
        {
            if (IsOwnedBitFunnelOrToken(nested[i], side))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsOwnedBitFunnelOrToken(CardController unit, PlayerType side)
    {
        if (unit == null || unit.Data == null || !IsQubeleyEffectBattleToken(unit))
        {
            return false;
        }

        if (IsCardInAnyHandOrShield(unit))
        {
            return false;
        }

        List<CardController> otherZone = side == PlayerType.Player ? enemyBattleZoneCards : playerBattleZoneCards;
        if (otherZone != null && otherZone.Contains(unit))
        {
            return false;
        }

        return true;
    }

    private bool OwnerHasNeoZeonBaseNow(PlayerType side)
    {
        if (IsAliveNeoZeonBase(GetDeployedBaseForRuleSide(ToRuleSide(side))))
        {
            return true;
        }

        CardGameRule rule = GetCardRuleForRuleSide(ToRuleSide(side));
        if (rule?.BaseSlotContent == null)
        {
            return false;
        }

        for (int i = 0; i < rule.BaseSlotContent.childCount; i++)
        {
            CardController occupant = rule.BaseSlotContent.GetChild(i).GetComponent<CardController>();
            if (IsAliveNeoZeonBase(occupant))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsAliveNeoZeonBase(CardController baseCard)
    {
        return baseCard != null
            && baseCard.Data != null
            && baseCard.Data.type == Type.Base
            && baseCard.CurrentHp > 0
            && (baseCard.HasFeatureId(NeoZeonFeatureId) || baseCard.Data.HasFeatureKey("Neo_Zeon"));
    }

    /// <summary>アクションステップで都度、枠上のトークンと相手ユニットを数え直す。</summary>
    private bool HasQubeleyTokenBattleTargetsNow(PlayerType side)
    {
        AbsorbDeployedFieldUnitsIntoBattleZoneLists();
        if (!OwnerHasBitFunnelOrUnitTokenNow(side))
        {
            return false;
        }

        PlayerType opponent = side == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
        List<CardController> enemies = GetAliveUnitsForEffectBattle(opponent);
        EnsureCombatPairUnitsInEffectBattleList(opponent, enemies);
        if (enemies.Count > 0)
        {
            return true;
        }

        // 相手アタック中は攻撃ユニットが一覧から外れても対象ありとみなす
        return (_actionStepSession != null && _actionStepSession.IsAttackContext)
            || IsRemoteOnActionAttackContext(_onlineOnActionActiveContext)
            || attackFlowAttackerUnit != null
            || pendingUnitAttackAttacker != null;
    }

    /// <summary>攻撃中ユニットが一覧から外れても効果バトル対象に残す。</summary>
    private void EnsureCombatPairUnitsInEffectBattleList(PlayerType ownerType, List<CardController> units)
    {
        if (units == null)
        {
            return;
        }

        TryAddCombatPairUnitToEffectBattleList(ownerType, units, attackFlowAttackerUnit);
        TryAddCombatPairUnitToEffectBattleList(ownerType, units, pendingUnitAttackAttacker);
        TryAddCombatPairUnitToEffectBattleList(ownerType, units, attackFlowDeclaredDefenderUnit);
        TryAddCombatPairUnitToEffectBattleList(ownerType, units, attackFlowBlockRedirectUnit);
    }

    private void TryAddCombatPairUnitToEffectBattleList(
        PlayerType ownerType,
        List<CardController> units,
        CardController unit)
    {
        if (unit == null
            || unit.Data == null
            || !unit.Data.IsUnitLike()
            || unit.CurrentHp <= 0
            || units.Contains(unit))
        {
            return;
        }

        bool isAttacker = ReferenceEquals(unit, attackFlowAttackerUnit)
            || ReferenceEquals(unit, pendingUnitAttackAttacker);
        bool isDefender = ReferenceEquals(unit, attackFlowDeclaredDefenderUnit)
            || ReferenceEquals(unit, attackFlowBlockRedirectUnit);
        if (isAttacker)
        {
            if (ownerType == attackFlowAttackerOwner)
            {
                units.Add(unit);
            }

            return;
        }

        if (isDefender)
        {
            if (ownerType != attackFlowAttackerOwner)
            {
                units.Add(unit);
            }

            return;
        }

        units.Add(unit);
    }

    private bool HasUsedQubeleyAttackActionThisTurn(PlayerType side)
    {
        return side == PlayerType.Player ? _qubeleyAttackActionUsedPlayer : _qubeleyAttackActionUsedEnemy;
    }

    private bool HasUsedQubeleyFieldActionThisTurn(PlayerType side, CardController source)
    {
        if (source == null)
        {
            return false;
        }

        if (HasUsedQubeleyAttackActionThisTurn(side))
        {
            return true;
        }

        if (_qubeleyFieldActionUsedSources.Contains(source))
        {
            return true;
        }

        EntityId entityId = source.GetEntityId();
        if (entityId != default && _qubeleyFieldActionUsedEntityIds.Contains(entityId))
        {
            return true;
        }

        return source.BattleInstanceId > 0
            && _qubeleyFieldActionUsedBattleInstanceIds.Contains(source.BattleInstanceId);
    }

    private void MarkQubeleyFieldActionUsedThisTurn(PlayerType side, CardController source)
    {
        if (source == null)
        {
            return;
        }

        if (side == PlayerType.Player)
        {
            _qubeleyAttackActionUsedPlayer = true;
        }
        else
        {
            _qubeleyAttackActionUsedEnemy = true;
        }

        _qubeleyFieldActionUsedSources.Add(source);
        EntityId entityId = source.GetEntityId();
        if (entityId != default)
        {
            _qubeleyFieldActionUsedEntityIds.Add(entityId);
        }

        if (source.BattleInstanceId > 0)
        {
            _qubeleyFieldActionUsedBattleInstanceIds.Add(source.BattleInstanceId);
        }
    }

    /// <summary>ターンが変わったら【ターン1回】をリセットする。相手ターンは別ターン。</summary>
    private void ClearAllQubeleyOncePerTurnBecauseTurnChanged()
    {
        _qubeleyAttackActionUsedPlayer = false;
        _qubeleyAttackActionUsedEnemy = false;
        _qubeleyFieldActionUsedEntityIds.Clear();
        _qubeleyFieldActionUsedBattleInstanceIds.Clear();
        _qubeleyFieldActionUsedSources.Clear();

        List<PaidActivationUseKey> remove = new List<PaidActivationUseKey>();
        foreach (PaidActivationUseKey key in _paidActivationUsesThisTurn)
        {
            if (key.TimedBlockIndex == St13001TokenBattleOncePerTurnKey)
            {
                remove.Add(key);
            }
        }

        for (int i = 0; i < remove.Count; i++)
        {
            _paidActivationUsesThisTurn.Remove(remove[i]);
        }
    }

    private void ClearQubeleyFieldActionUsesForSide(PlayerType side)
    {
        if (side == PlayerType.Player)
        {
            _qubeleyAttackActionUsedPlayer = false;
        }
        else
        {
            _qubeleyAttackActionUsedEnemy = false;
        }

        List<CardController> zone = side == PlayerType.Player ? playerBattleZoneCards : enemyBattleZoneCards;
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

            _qubeleyFieldActionUsedSources.Remove(unit);
            EntityId entityId = unit.GetEntityId();
            if (entityId != default)
            {
                _qubeleyFieldActionUsedEntityIds.Remove(entityId);
            }

            if (unit.BattleInstanceId > 0)
            {
                _qubeleyFieldActionUsedBattleInstanceIds.Remove(unit.BattleInstanceId);
            }
        }
    }

    private bool HasUsedSt13001TokenBattleThisTurn(PlayerType side, CardController source)
    {
        return HasUsedQubeleyFieldActionThisTurn(side, source)
            || HasUsedPaidActivationThisTurn(side, source, St13001TokenBattleOncePerTurnKey);
    }

    private void MarkSt13001TokenBattleUsedThisTurn(PlayerType side, CardController source)
    {
        MarkQubeleyFieldActionUsedThisTurn(side, source);
        MarkPaidActivationUsedThisTurn(side, source, St13001TokenBattleOncePerTurnKey);
    }

    private bool TryResolveQubeleyTokenEffectBattle(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect,
        Action onComplete)
    {
        if (!IsSt13001Qubeley(sourceCard) || effect == null || effect.type != EffectType.EffectBattle)
        {
            return false;
        }

        List<CardController> ownerUnits = GetAliveUnitsForEffectBattle(ownerType);
        EnsureCombatPairUnitsInEffectBattleList(ownerType, ownerUnits);
        ownerUnits.RemoveAll(unit => !IsQubeleyEffectBattleToken(unit));
        PlayerType opponentType = ownerType == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
        List<CardController> enemyUnits = GetAliveUnitsForEffectBattle(opponentType);
        EnsureCombatPairUnitsInEffectBattleList(opponentType, enemyUnits);
        if (ownerUnits.Count == 0 || enemyUnits.Count == 0)
        {
            onComplete?.Invoke();
            return true;
        }

        EffectData tokenPickEffect = new EffectData
        {
            type = EffectType.EffectBattle,
            value = 1,
            target = TargetType.TokenUnit,
            selectionMode = EffectSelectionMode.SelectSingle,
            filterByTargetCardType = true,
            targetCardType = Type.UnitToken
        };
        EffectData enemyPickEffect = new EffectData
        {
            type = EffectType.EffectBattle,
            value = 1,
            target = TargetType.EnemyUnit,
            selectionMode = EffectSelectionMode.SelectSingle
        };

        void ResolvePair(CardController token, CardController enemy)
        {
            if (token != null && enemy != null)
            {
                ResolveEffectBattleCombat(token, enemy, ownerType);
            }
            onComplete?.Invoke();
        }

        if (ownerType == PlayerType.Enemy)
        {
            ResolvePair(
                PickHighestPowerEffectBattleUnit(ownerUnits),
                PickHighestPowerEffectBattleUnit(enemyUnits));
            return true;
        }

        OpenManualUnitTargetSelectionUI(
            sourceCard,
            ownerType,
            tokenPickEffect,
            ownerUnits,
            null,
            token =>
            {
                if (token == null)
                {
                    onComplete?.Invoke();
                    return;
                }

                OpenManualUnitTargetSelectionUI(
                    sourceCard,
                    ownerType,
                    enemyPickEffect,
                    enemyUnits,
                    null,
                    enemy => ResolvePair(token, enemy));
            });
        return true;
    }

    private bool TryResolveFinalVictorEffectBattle(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect,
        Action onComplete)
    {
        if (sourceCard?.Data?.id != 1000666 || effect == null || effect.type != EffectType.EffectBattle)
        {
            return false;
        }

        List<CardController> ownerUnits = GetAliveUnitsForEffectBattle(ownerType);
        PlayerType opponentType = ownerType == PlayerType.Player ? PlayerType.Enemy : PlayerType.Player;
        List<CardController> opponentUnits = GetAliveUnitsForEffectBattle(opponentType);
        if (ownerUnits.Count == 0 || opponentUnits.Count == 0)
        {
            Debug.Log(
                $"[ST12-013] バトルに必要なユニットが不足 owner:{ownerUnits.Count} "
                + $"opponent:{opponentUnits.Count}");
            onComplete?.Invoke();
            return true;
        }

        void ResolveWithAttacker(CardController attacker)
        {
            if (attacker == null)
            {
                onComplete?.Invoke();
                return;
            }

            if (ownerType == PlayerType.Player && IsOnlineBattle() && !_applyingRemoteBattleAction)
            {
                EffectData opponentPickEffect = new EffectData
                {
                    type = EffectType.EffectBattle,
                    value = 1,
                    target = TargetType.EnemyUnit,
                    selectionMode = EffectSelectionMode.SelectSingle,
                    opponentChoosesTarget = true
                };
                _effectBattleAttackerOverride = attacker;
                Action finishOnlinePick = () =>
                {
                    _effectBattleAttackerOverride = null;
                    onComplete?.Invoke();
                };
                if (TryBeginOnlineOpponentUnitPick(
                    sourceCard,
                    attacker,
                    ownerType,
                    opponentPickEffect,
                    opponentUnits,
                    finishOnlinePick,
                    finishOnlinePick))
                {
                    return;
                }

                _effectBattleAttackerOverride = null;
            }

            if (ownerType == PlayerType.Enemy)
            {
                EffectData defenderPickEffect = new EffectData
                {
                    type = EffectType.EffectBattle,
                    value = 1,
                    target = TargetType.EnemyUnit,
                    selectionMode = EffectSelectionMode.SelectSingle,
                    opponentChoosesTarget = true
                };
                OpenManualUnitTargetSelectionUI(
                    sourceCard,
                    ownerType,
                    defenderPickEffect,
                    opponentUnits,
                    null,
                    defender =>
                    {
                        if (defender != null)
                        {
                            ResolveEffectBattleCombat(attacker, defender, ownerType);
                        }
                        onComplete?.Invoke();
                    });
                return;
            }

            CardController aiDefender = PickHighestPowerEffectBattleUnit(opponentUnits);
            if (aiDefender != null)
            {
                ResolveEffectBattleCombat(attacker, aiDefender, ownerType);
            }
            onComplete?.Invoke();
        }

        if (ownerType == PlayerType.Enemy)
        {
            ResolveWithAttacker(PickHighestPowerEffectBattleUnit(ownerUnits));
            return true;
        }

        EffectData ownerPickEffect = new EffectData
        {
            type = EffectType.EffectBattle,
            value = 1,
            target = TargetType.AllyUnit,
            selectionMode = EffectSelectionMode.SelectSingle
        };
        OpenManualUnitTargetSelectionUI(
            sourceCard,
            ownerType,
            ownerPickEffect,
            ownerUnits,
            null,
            ResolveWithAttacker);
        return true;
    }

    private List<CardController> GetAliveUnitsForEffectBattle(PlayerType ownerType)
    {
        AbsorbDeployedFieldUnitsIntoBattleZoneList(ownerType);
        List<CardController> source =
            ownerType == PlayerType.Player ? playerBattleZoneCards : enemyBattleZoneCards;
        List<CardController> result = new List<CardController>();
        HashSet<CardController> seen = new HashSet<CardController>();
        if (source != null)
        {
            for (int i = 0; i < source.Count; i++)
            {
                TryAddAliveEffectBattleUnit(source[i], result, seen);
            }
        }

        // ゾーン一覧漏れでも配備枠上の生存ユニットは効果バトル対象にする
        AppendAliveDeployPanelUnitsForEffectBattle(ownerType, result, seen);
        return result;
    }

    private void AppendAliveDeployPanelUnitsForEffectBattle(
        PlayerType ownerType,
        List<CardController> result,
        HashSet<CardController> seen)
    {
        CardGameRule rule = ownerType == PlayerType.Player ? cardGameRule : enemyCardGameRule;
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
            TryAddAliveEffectBattleUnit(nested[i], result, seen);
        }
    }

    private static void TryAddAliveEffectBattleUnit(
        CardController unit,
        List<CardController> result,
        HashSet<CardController> seen)
    {
        if (unit == null
            || unit.Data == null
            || !unit.Data.IsUnitLike()
            || unit.CurrentHp <= 0
            || seen == null
            || !seen.Add(unit))
        {
            return;
        }

        result.Add(unit);
    }

    private static CardController PickHighestPowerEffectBattleUnit(List<CardController> candidates)
    {
        CardController best = null;
        for (int i = 0; candidates != null && i < candidates.Count; i++)
        {
            CardController unit = candidates[i];
            if (unit == null || unit.Data == null || unit.CurrentHp <= 0)
            {
                continue;
            }

            if (best == null
                || unit.CurrentPower > best.CurrentPower
                || (unit.CurrentPower == best.CurrentPower && unit.CurrentHp > best.CurrentHp))
            {
                best = unit;
            }
        }
        return best;
    }

    private void TryBeginOptionalConfirmedEffect(
        CardController sourceCard,
        PlayerType ownerType,
        EffectData effect,
        Action onAccepted,
        Action onDeclined)
    {
        if (effect == null || !effect.optionalPlayerConfirm)
        {
            onAccepted?.Invoke();
            return;
        }

        if (ownerType == PlayerType.Enemy)
        {
            onAccepted?.Invoke();
            return;
        }

        StartCoroutine(ShowOptionalEffectConfirmCoroutine(effect, onAccepted, onDeclined));
    }

    private IEnumerator ShowOptionalEffectConfirmCoroutine(
        EffectData effect,
        Action onAccepted,
        Action onDeclined)
    {
        Canvas canvas = ResolveBattleCanvas();
        if (canvas == null)
        {
            onDeclined?.Invoke();
            yield break;
        }

        DestroyActiveOnActionPopupIfAny();
        GameObject root = new GameObject(
            "OptionalEffectConfirm",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        activeOnActionPopupRoot = root;
        isOnActionPopupOpen = true;
        root.transform.SetParent(canvas.transform, false);
        root.transform.SetAsLastSibling();
        root.SetFullSize();
        EnsureOnActionPopupOverlayCanvas(root);
        Image dim = root.GetComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.62f);
        dim.raycastTarget = true;

        TextMeshProUGUI title = root.CreateChildTextCustom("OptionalEffectTitle", UIAnchor.TopCenter, 760, 48);
        if (effect != null && effect.type == EffectType.EffectBattle)
        {
            title.SetLocalizedText("エフェクトバトルを開始しますか？", "Start Effect Battle?");
        }
        else if (effect != null && effect.mountPaidCardFromTrash)
        {
            title.SetLocalizedText(
                "トラッシュのコマンドをガンダム・ルブリスにセットしますか？",
                "Set the Command from Trash onto a Gundam Lfrith?");
        }
        else if (effect != null && effect.type == EffectType.MountSelfFromTrashAsPilot)
        {
            title.SetLocalizedText("トラッシュからこのパイロットを搭乗させますか？", "Set this Pilot from Trash?");
        }
        else if (effect != null && effect.type == EffectType.ActivateObservedSpecialMoveCommandOnMain)
        {
            title.SetLocalizedText(
                "捨てた〔必殺技〕の【メイン】を発動しますか？",
                "Activate [Main] of the discarded (Special Move)?");
        }
        else if (effect != null
            && effect.type == EffectType.Buff
            && effect.statTarget == EffectStatTarget.IncomingDamageReduction)
        {
            title.SetLocalizedText(
                "味方ユニット1体にダメージ軽減を付与しますか？",
                "Grant damage reduction to 1 ally Unit?");
        }
        else if (effect != null
            && effect.type == EffectType.DeployUnit
            && effect.deployUnitSource == DeployUnitSource.Trash)
        {
            title.SetLocalizedText(
                "トラッシュからユニットを配備しますか？",
                "Deploy a Unit from Trash?");
        }
        else if (effect != null
            && effect.type == EffectType.Damage
            && effect.target == TargetType.Self)
        {
            title.SetLocalizedText(
                "このユニットに1ダメージを与えますか？",
                "Deal 1 damage to this Unit?");
        }
        else if (effect != null && effect.type == EffectType.RecoverHp)
        {
            int recoverAmount = effect.value > 0 ? effect.value : 1;
            title.SetLocalizedText(
                $"自分のユニット1つを{recoverAmount}回復しますか？",
                $"Recover {recoverAmount} HP on 1 of your Units?");
        }
        else if (effect != null && effect.type == EffectType.DeployBase)
        {
            title.SetLocalizedText(
                "【バースト】このベースを配備しますか？",
                "[Burst] Deploy this Base?");
        }
        else if (effect != null && effect.type == EffectType.DeploySelfAsBattleUnit)
        {
            title.SetLocalizedText(
                "【バースト】このカードをユニットとして配備しますか？",
                "[Burst] Deploy this card as a Unit?");
        }
        else if (effect != null && effect.type == EffectType.Bounce)
        {
            title.SetLocalizedText(
                "その相手のユニットを手札に戻しますか？",
                "Return that enemy Unit to its owner's hand?");
        }
        else if (effect != null && effect.type == EffectType.GrantBlockerUntilEndOfTurn)
        {
            if (effect.target.IsOpponentUnitTarget())
            {
                title.SetLocalizedText(
                    effect.requireTargetIsNotRest
                        ? "アクティブな相手ユニット1つに《ブロッカー》を与えますか？"
                        : "相手ユニット1つに《ブロッカー》を与えますか？",
                    effect.requireTargetIsNotRest
                        ? "Grant <Blocker> to 1 active enemy Unit?"
                        : "Grant <Blocker> to 1 enemy Unit?");
            }
            else
            {
                title.SetLocalizedText(
                    "味方ユニット1つに《ブロッカー》を与えますか？",
                    "Grant <Blocker> to 1 of your Units?");
            }
        }
        else if (effect != null
            && !string.IsNullOrEmpty(effect.choicePromptJa)
            && !string.IsNullOrEmpty(effect.choicePromptEn))
        {
            title.SetLocalizedText(effect.choicePromptJa, effect.choicePromptEn);
        }
        else if (effect != null
            && effect.type == EffectType.Rest
            && effect.target == TargetType.Self)
        {
            title.SetLocalizedText(
                "このユニットをレストにしますか？",
                "Rest this Unit?");
        }
        else
        {
            title.SetLocalizedText("この効果を発動しますか？", "Activate this effect?");
        }

        title.fontSize = 26;
        title.fontStyle = FontStyles.Bold;
        title.color = Color.white;
        title.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -120f);

        TextMeshProUGUI subtitle = root.CreateChildTextCustom("OptionalEffectSubtitle", UIAnchor.TopCenter, 760, 40);
        if (effect != null && effect.type == EffectType.EffectBattle)
        {
            subtitle.SetLocalizedText(
                "レスト不要・攻撃コストなし。選んだ敵ユニットにバトルダメージを与えます。",
                "No Rest / no attack cost. Deal battle damage with a chosen enemy Unit.");
        }
        else if (effect != null && effect.type == EffectType.MountSelfFromTrashAsPilot)
        {
            subtitle.SetLocalizedText(
                "パイロット未搭乗の味方〔MF〕ユニットを選んでください。",
                "Choose an ally [MF] Unit with no Pilot.");
        }
        else if (effect != null && effect.type == EffectType.ActivateObservedSpecialMoveCommandOnMain)
        {
            subtitle.SetLocalizedText("コストなし。辞退もできます。", "No cost. You may decline.");
        }
        else if (effect != null
            && effect.type == EffectType.DeployUnit
            && effect.deployUnitSource == DeployUnitSource.Trash)
        {
            subtitle.SetLocalizedText(
                "辞退すると攻撃／アクションステップへ進みます。",
                "Decline to continue to attack / Action Step.");
        }
        else if (effect != null
            && (effect.type == EffectType.DeployBase
                || effect.type == EffectType.DeploySelfAsBattleUnit))
        {
            subtitle.SetLocalizedText(
                "辞退するとトラッシュへ送られます（バーストを発動しなくてもよい）。",
                "Decline to send it to Trash (you may skip Burst).");
        }
        else if (effect != null && effect.type == EffectType.GrantBlockerUntilEndOfTurn)
        {
            subtitle.SetLocalizedText(
                effect.target.IsOpponentUnitTarget()
                    ? "相手盤面のユニットも対象。レストにすることでアタック先をこのユニットにする。辞退もできます。"
                    : "《ブロッカー》：レストにすることでアタック先をこのユニットにする。辞退もできます。",
                effect.target.IsOpponentUnitTarget()
                    ? "Includes a Unit on the opponent's board. By Resting, this Unit becomes the attack target. You may decline."
                    : "<Blocker>: by Resting, this Unit becomes the attack target. You may decline.");
        }
        else
        {
            subtitle.text = string.Empty;
        }
        subtitle.fontSize = 17;
        subtitle.color = new Color(0.85f, 0.92f, 1f, 1f);
        subtitle.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -170f);

        bool dismissed = false;
        bool accepted = false;

        void ClosePopup()
        {
            isOnActionPopupOpen = false;
            if (activeOnActionPopupRoot == root)
            {
                activeOnActionPopupRoot = null;
            }

            Image overlay = root != null ? root.GetComponent<Image>() : null;
            if (overlay != null)
            {
                overlay.raycastTarget = false;
            }

            if (root != null)
            {
                Destroy(root);
            }
        }

        Button noBtn = root.CreateChildButton("No");
        RectTransform noRt = noBtn.GetComponent<RectTransform>();
        noRt.sizeDelta = new Vector2(180f, 50f);
        noRt.anchorMin = new Vector2(0.5f, 0f);
        noRt.anchorMax = new Vector2(0.5f, 0f);
        noRt.pivot = new Vector2(0.5f, 0f);
        noRt.anchoredPosition = new Vector2(-110f, 120f);
        TextMeshProUGUI noLabel = noBtn.GetComponentInChildren<TextMeshProUGUI>();
        if (noLabel != null)
        {
            noLabel.text = "No";
        }

        noBtn.onClick.AddListener(() =>
        {
            accepted = false;
            dismissed = true;
            ClosePopup();
        });

        Button yesBtn = root.CreateChildButton("Yes");
        RectTransform yesRt = yesBtn.GetComponent<RectTransform>();
        yesRt.sizeDelta = new Vector2(180f, 50f);
        yesRt.anchorMin = new Vector2(0.5f, 0f);
        yesRt.anchorMax = new Vector2(0.5f, 0f);
        yesRt.pivot = new Vector2(0.5f, 0f);
        yesRt.anchoredPosition = new Vector2(110f, 120f);
        TextMeshProUGUI yesLabel = yesBtn.GetComponentInChildren<TextMeshProUGUI>();
        if (yesLabel != null)
        {
            yesLabel.text = "Yes";
        }

        yesBtn.onClick.AddListener(() =>
        {
            accepted = true;
            dismissed = true;
            ClosePopup();
        });

        yield return new WaitUntil(() => dismissed || root == null);

        if (!dismissed)
        {
            onDeclined?.Invoke();
            yield break;
        }

        if (accepted)
        {
            onAccepted?.Invoke();
        }
        else
        {
            onDeclined?.Invoke();
        }
    }

    /// <summary>
    /// エフェクトバトル解決。攻撃宣言・レストなしでダメージ交換のみ行う。
    /// </summary>
    private void ResolveEffectBattleCombat(
        CardController attacker,
        CardController defender,
        PlayerType attackerOwner)
    {
        if (!IsCardControllerInstanceValid(attacker)
            || !IsCardControllerInstanceValid(defender)
            || attacker.Data == null
            || defender.Data == null
            || !attacker.Data.IsUnitLike()
            || !defender.Data.IsUnitLike())
        {
            Debug.LogWarning("[EffectBattle] Invalid combatants — skipped.");
            return;
        }

        if (attacker.CurrentHp <= 0 || defender.CurrentHp <= 0)
        {
            Debug.Log("[EffectBattle] Combatant HP is 0 — skipped.");
            return;
        }

        PlayerType defenderOwner = ResolveCardOwner(defender.transform);
        int attackerStrike = GetUnitStrikeDamagePower(attacker);
        int defenderStrike = GetUnitStrikeDamagePower(defender);

        Debug.Log(
            $"[EffectBattle] {attacker.Data.cardName}(AP:{attackerStrike}) vs {defender.Data.cardName}(AP:{defenderStrike}) "
            + $"owners atk:{attackerOwner} def:{defenderOwner} note:no REST / no attack declare / no block");

        int attackerHpBefore = attacker.CurrentHp;
        int defenderHpBefore = defender.CurrentHp;

        ApplyUnitVsUnitCombatDamageExchange(
            attacker,
            defender,
            attackerOwner,
            defenderOwner,
            attackerStrike,
            defenderStrike);

        TryResolveOnDealtBattleDamageEffects(
            attacker,
            attackerOwner,
            defender,
            attackerStrike,
            defenderHpBefore,
            defender.CurrentHp,
            defenderStrike,
            attackerHpBefore,
            attacker.CurrentHp);

        NotifyAllyDealtBattleDamageToEnemyUnitWatchThen(
            attacker,
            attackerOwner,
            defender,
            defenderOwner,
            attackerHpBefore,
            defenderHpBefore,
            () => FinishEffectBattleAfterDealtDamageWatch(
                attacker,
                attackerOwner,
                defender,
                defenderOwner,
                attackerHpBefore,
                defenderHpBefore));
    }

    private void FinishEffectBattleAfterDealtDamageWatch(
        CardController attacker,
        PlayerType attackerOwner,
        CardController defender,
        PlayerType defenderOwner,
        int attackerHpBefore,
        int defenderHpBefore)
    {
        int attackerHpAfter = attacker != null ? attacker.CurrentHp : 0;
        int defenderHpAfter = defender != null ? defender.CurrentHp : 0;

        AssignBattleInstanceIdIfNeeded(attacker);
        AssignBattleInstanceIdIfNeeded(defender);

        // 撃破→突破を先に解決し、UnitAttack 1通に防御領域スナップショットを同梱する
        // （別メッセージの ShieldAttack だと相手側で領域同期が欠落することがあった）
        bool includeAreaSnapshot = false;
        int areaShieldAfter = -1;
        int areaExBaseAfter = -1;
        int areaBaseHpAfter = -1;
        if (defender != null
            && defenderHpAfter <= 0
            && IsCardOnBattleZone(defender)
            && !ShouldSuppressBattleTrashDueToIncomingRedirect(defender))
        {
            ClearPendingDefenderDeployedBaseHpForOnlineSync();
            _suppressOnlineDefenderAreaStateNotify = true;
            try
            {
                SendCardToTrash(
                    defender,
                    defenderOwner,
                    attacker,
                    destroyedByBattleDamage: true);
            }
            finally
            {
                _suppressOnlineDefenderAreaStateNotify = false;
            }

            if (gundamRule != null)
            {
                Gundam2024RuleScript.PlayerState enemyState = gundamRule.Enemy;
                areaShieldAfter = enemyState.shield;
                areaExBaseAfter = enemyState.exBase;
            }

            areaBaseHpAfter = ConsumePendingDefenderDeployedBaseHpForOnlineSync();
            if (areaBaseHpAfter < 0)
            {
                areaBaseHpAfter = ResolveOnlineSyncDeployedBaseHp(Gundam2024RuleScript.PlayerSide.Enemy);
            }

            includeAreaSnapshot = true;
        }

        NotifyLocalUnitAttackResolved(
            attacker,
            defender,
            attackerHpAfter,
            defenderHpAfter,
            blockCombat: false,
            skipAttackDeclarationRest: true,
            includeDefenderAreaSnapshot: includeAreaSnapshot,
            defenderShieldAfter: areaShieldAfter,
            defenderExBaseAfter: areaExBaseAfter,
            defenderDeployedBaseHpAfter: areaBaseHpAfter);

        if (attacker != null
            && attacker.CurrentHp <= 0
            && IsCardOnBattleZone(attacker)
            && !ShouldSuppressBattleTrashDueToIncomingRedirect(attacker))
        {
            SendCardToTrash(attacker, attackerOwner);
        }

        Debug.Log(
            $"[EffectBattle] Result {attacker?.Data?.cardName} HP:{attackerHpBefore}->{attackerHpAfter} "
            + $"{defender?.Data?.cardName} HP:{defenderHpBefore}->{defenderHpAfter} "
            + $"areaSnap:{includeAreaSnapshot} baseHp:{areaBaseHpAfter}");

        ClearEndOfBattleCombatModifiers("effect battle");
        SyncAllResourceViewsFromRule();
    }

    private void ApplyEffectBattleToTargets(
        CardController sourceCard,
        PlayerType ownerType,
        List<CardController> targets)
    {
        if (sourceCard == null || targets == null || targets.Count == 0)
        {
            return;
        }

        CardController attacker = _effectBattleAttackerOverride != null
            ? _effectBattleAttackerOverride
            : sourceCard;
        _effectBattleAttackerOverride = null;
        if (attacker.Data == null || !attacker.Data.IsUnitLike())
        {
            // パイロット側から発火した場合は搭乗ホストを攻撃側にする
            if (_pilotMountEffectHostUnit != null
                && _pilotMountEffectHostUnit.Data != null
                && _pilotMountEffectHostUnit.Data.IsUnitLike())
            {
                attacker = _pilotMountEffectHostUnit;
            }
        }

        for (int i = 0; i < targets.Count; i++)
        {
            CardController defender = targets[i];
            if (defender == null || defender.Data == null || !defender.Data.IsUnitLike())
            {
                continue;
            }

            ResolveEffectBattleCombat(attacker, defender, ownerType);
            break;
        }
    }
}
