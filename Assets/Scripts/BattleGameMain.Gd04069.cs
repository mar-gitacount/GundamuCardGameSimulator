using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// GD04-069 ∀ガンダム。
/// 【リンク中】このユニット以外の〔ミリシャ〕／〔ディアナ・カウンター〕ユニットの効果で
/// ①以上を支払ったターンの終了時、〔ミリシャ〕の自分のユニット1つをアクティブにする。
/// </summary>
public partial class BattleGameMain
{
    private const int Gd04069CardId = 1000452;
    private const int Gd04069MilitiaFeatureId = 24;
    private const int Gd04069DianaCounterFeatureId = 79;

    private struct Gd04069UnitEffectPayment
    {
        public CardController Host;
        public int HostInstanceId;
        public int Cost;
        public bool MilitiaOrDianaCounter;
    }

    private readonly List<Gd04069UnitEffectPayment> _playerGd04069Payments =
        new List<Gd04069UnitEffectPayment>();

    private readonly List<Gd04069UnitEffectPayment> _enemyGd04069Payments =
        new List<Gd04069UnitEffectPayment>();

    /// <summary>
    /// ユニット本体、またはそのユニットに乗ったパイロットの効果コストを記録する。
    /// コマンドやユニットのプレイコストはここへ来ない。
    /// </summary>
    private void RecordGd04069UnitEffectPayment(PlayerType side, CardController source, int cost)
    {
        if (cost <= 0 || source == null || source.Data == null)
        {
            return;
        }

        CardController host = source.Data.IsUnitLike()
            ? source
            : source.MountedUnit != null
                ? source.MountedUnit
                : FindHostUnitMountingPilot(source);
        if (host == null || host.Data == null || !host.Data.IsUnitLike())
        {
            return;
        }

        AssignBattleInstanceIdIfNeeded(host);
        bool featured = host.HasFeatureId(Gd04069MilitiaFeatureId)
            || host.HasFeatureId(Gd04069DianaCounterFeatureId);
        List<Gd04069UnitEffectPayment> list = side == PlayerType.Player
            ? _playerGd04069Payments
            : _enemyGd04069Payments;
        list.Add(new Gd04069UnitEffectPayment
        {
            Host = host,
            HostInstanceId = host.BattleInstanceId,
            Cost = cost,
            MilitiaOrDianaCounter = featured
        });
    }

    private void ClearGd04069UnitEffectPayments()
    {
        _playerGd04069Payments.Clear();
        _enemyGd04069Payments.Clear();
    }

    /// <summary>効果源以外の〔ミリシャ〕か〔ディアナ・カウンター〕の効果に、このターン①以上払っている。</summary>
    private bool HasPaidOtherMilitiaOrDianaCounterUnitEffectThisTurn(PlayerType side, CardController source)
    {
        CardController self = ResolveEffectSourceBattleHost(source) ?? source;
        int selfInstanceId = self != null ? self.BattleInstanceId : 0;
        List<Gd04069UnitEffectPayment> list = side == PlayerType.Player
            ? _playerGd04069Payments
            : _enemyGd04069Payments;
        for (int i = 0; i < list.Count; i++)
        {
            Gd04069UnitEffectPayment payment = list[i];
            if (payment.Cost <= 0 || !payment.MilitiaOrDianaCounter)
            {
                continue;
            }

            if (payment.Host != null && IsSameBattleUnit(payment.Host, self))
            {
                continue;
            }

            if (payment.Host == null
                && selfInstanceId > 0
                && payment.HostInstanceId == selfInstanceId)
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private IEnumerator CoResolveGd04069EndPhaseActivates(PlayerType endingTurnSide, bool includeOtherSide)
    {
        yield return CoResolveGd04069ForSide(endingTurnSide);
        if (includeOtherSide)
        {
            yield return CoResolveGd04069ForSide(OpponentSide(endingTurnSide));
        }
    }

    private IEnumerator CoResolveGd04069ForSide(PlayerType side)
    {
        List<CardController> zone = side == PlayerType.Player ? playerBattleZoneCards : enemyBattleZoneCards;
        if (zone == null || zone.Count == 0)
        {
            yield break;
        }

        List<CardController> sources = new List<CardController>();
        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (!IsGd04069ReadyToActivateAlly(side, unit))
            {
                continue;
            }

            sources.Add(unit);
        }

        for (int i = 0; i < sources.Count; i++)
        {
            CardController source = sources[i];
            if (!IsGd04069ReadyToActivateAlly(side, source))
            {
                continue;
            }

            List<CardController> candidates = CollectGd04069MilitiaUnits(side);
            if (candidates.Count == 0)
            {
                continue;
            }

            EffectData effect = FindGd04069ActivateEffect(source);
            CardController picked = null;
            if (candidates.Count == 1 || !RequiresInteractiveManualUnitSelectionUi(side))
            {
                picked = PickGd04069ActivateTarget(candidates);
            }
            else
            {
                bool done = false;
                OpenManualUnitTargetSelectionUI(
                    source,
                    side,
                    effect,
                    candidates,
                    null,
                    choice =>
                    {
                        picked = choice;
                        done = true;
                    });
                yield return new WaitUntil(() => done);
                if (picked == null)
                {
                    picked = PickGd04069ActivateTarget(candidates);
                }
            }

            ApplyGd04069Activate(side, picked);
            yield return new WaitUntil(() => _unitActivatedByEffectWatchRunning <= 0);
        }
    }

    private bool IsGd04069ReadyToActivateAlly(PlayerType side, CardController unit)
    {
        if (unit == null || unit.Data == null || unit.Data.id != Gd04069CardId || unit.CurrentHp <= 0)
        {
            return false;
        }

        if (!UnitLinkExtensions.HasValidLinkPilot(unit.Data, unit.MountedPilot))
        {
            return false;
        }

        return HasPaidOtherMilitiaOrDianaCounterUnitEffectThisTurn(side, unit);
    }

    private List<CardController> CollectGd04069MilitiaUnits(PlayerType side)
    {
        List<CardController> zone = side == PlayerType.Player ? playerBattleZoneCards : enemyBattleZoneCards;
        List<CardController> result = new List<CardController>();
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

            if (!unit.HasFeatureId(Gd04069MilitiaFeatureId))
            {
                continue;
            }

            result.Add(unit);
        }

        return result;
    }

    /// <summary>レストの〔ミリシャ〕を優先する。全員アクティブなら先頭。</summary>
    private static CardController PickGd04069ActivateTarget(List<CardController> candidates)
    {
        if (candidates == null || candidates.Count == 0)
        {
            return null;
        }

        for (int i = 0; i < candidates.Count; i++)
        {
            CardController unit = candidates[i];
            if (unit != null && unit.IsRestState)
            {
                return unit;
            }
        }

        return candidates[0];
    }

    private static EffectData FindGd04069ActivateEffect(CardController source)
    {
        if (source?.Data?.timedEffects != null)
        {
            for (int i = 0; i < source.Data.timedEffects.Count; i++)
            {
                TimedEffectData timed = source.Data.timedEffects[i];
                if (timed == null || timed.timing != EffectTiming.OnTurnEnd)
                {
                    continue;
                }

                IReadOnlyList<EffectData> effects = timed.GetResolvedEffects();
                for (int j = 0; j < effects.Count; j++)
                {
                    EffectData effect = effects[j];
                    if (effect != null && effect.type == EffectType.Activate)
                    {
                        effect.forbidSkipUnitPick = true;
                        return effect;
                    }
                }
            }
        }

        return new EffectData
        {
            type = EffectType.Activate,
            value = 1,
            target = TargetType.AllyUnit,
            selectionMode = EffectSelectionMode.SelectSingle,
            targetFeatureId = Gd04069MilitiaFeatureId,
            forbidSkipUnitPick = true
        };
    }

    private void ApplyGd04069Activate(PlayerType side, CardController unit)
    {
        if (unit == null || unit.Data == null || unit.CurrentHp <= 0)
        {
            return;
        }

        // バッチをここで始めたときだけ送る。進行中の効果同期は呼び出し元の Flush に任せる。
        bool ownedBatch = !_onlineEffectSyncActive;
        if (TryApplyActivateByCardEffect(side, unit, grantAttack: true))
        {
            QueueOnlineUnitActivate(unit);
            if (ownedBatch)
            {
                FlushOnlineEffectSyncBatch();
            }

            Debug.Log(
                $"[GD04-069] ACTIVE: {unit.Data.cardName}(id:{unit.Data.id}) side:{side}");
        }
    }
}
