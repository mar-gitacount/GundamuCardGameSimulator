using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// GD04-100 ソシエ・ハイム。
/// 搭乗中、自分のユニット効果に①以上支払ったとき、ターン1回、
/// その支払いと同じ数だけ搭乗先をこのターン中 AP+ してもよい。
/// </summary>
public partial class BattleGameMain
{
    private struct Gd04100PaidCost
    {
        public PlayerType Side;
        public int Cost;
    }

    private struct Gd04100Watcher
    {
        public CardController Pilot;
        public CardController Host;
        public int BlockIndex;
        public bool OncePerTurn;
    }

    private readonly List<Gd04100PaidCost> _gd04100Queue = new List<Gd04100PaidCost>();
    private readonly HashSet<EntityId> _gd04100UsedEntityIds = new HashSet<EntityId>();
    private bool _gd04100FlushRunning;

    private void ClearGd04100UsesThisTurn()
    {
        _gd04100UsedEntityIds.Clear();
    }

    private void NotifyGd04100UnitEffectCostPaid(PlayerType side, int cost)
    {
        if (cost <= 0 || ShouldSkipAutomaticEffectsInTestPlay() || _applyingRemoteBattleAction)
        {
            return;
        }

        if (IsOnlineBattle() && side == PlayerType.Enemy)
        {
            return;
        }

        if (CollectGd04100Watchers(side).Count == 0)
        {
            return;
        }

        _gd04100Queue.Add(new Gd04100PaidCost { Side = side, Cost = cost });
        if (!_gd04100FlushRunning)
        {
            StartCoroutine(CoFlushGd04100());
        }
    }

    private IEnumerator CoFlushGd04100()
    {
        _gd04100FlushRunning = true;
        try
        {
            yield return null;
            while (_gd04100Queue.Count > 0)
            {
                while (isOnActionPopupOpen)
                {
                    yield return null;
                }

                Gd04100PaidCost paid = _gd04100Queue[0];
                _gd04100Queue.RemoveAt(0);

                bool done = false;
                ResolveGd04100Watchers(paid.Side, paid.Cost, CollectGd04100Watchers(paid.Side), 0, () => done = true);
                yield return new WaitUntil(() => done);
            }
        }
        finally
        {
            _gd04100FlushRunning = false;
            if (_gd04100Queue.Count > 0)
            {
                StartCoroutine(CoFlushGd04100());
            }
        }
    }

    private List<Gd04100Watcher> CollectGd04100Watchers(PlayerType side)
    {
        List<Gd04100Watcher> result = new List<Gd04100Watcher>();
        List<CardController> zone = side == PlayerType.Player ? playerBattleZoneCards : enemyBattleZoneCards;
        if (zone == null)
        {
            return result;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            CardController host = zone[i];
            CardController pilot = host != null ? host.MountedPilot : null;
            if (!TryGetGd04100Block(pilot, out int blockIndex, out bool oncePerTurn))
            {
                continue;
            }

            if (host.CurrentHp <= 0 || !IsCardOnBattleZone(host))
            {
                continue;
            }

            if (oncePerTurn && _gd04100UsedEntityIds.Contains(pilot.GetEntityId()))
            {
                continue;
            }

            result.Add(new Gd04100Watcher
            {
                Pilot = pilot,
                Host = host,
                BlockIndex = blockIndex,
                OncePerTurn = oncePerTurn
            });
        }

        return result;
    }

    private static bool TryGetGd04100Block(CardController pilot, out int blockIndex, out bool oncePerTurn)
    {
        blockIndex = -1;
        oncePerTurn = false;
        if (pilot?.Data?.timedEffects == null || !pilot.Data.IsPilot())
        {
            return false;
        }

        for (int i = 0; i < pilot.Data.timedEffects.Count; i++)
        {
            TimedEffectData timed = pilot.Data.timedEffects[i];
            if (timed == null || !timed.IsOnOwnerPaidUnitEffectCostBlock())
            {
                continue;
            }

            blockIndex = i;
            oncePerTurn = timed.oncePerTurn;
            return true;
        }

        return false;
    }

    private void ResolveGd04100Watchers(
        PlayerType side,
        int cost,
        List<Gd04100Watcher> watchers,
        int index,
        Action onComplete)
    {
        if (watchers == null || index >= watchers.Count || cost <= 0)
        {
            onComplete?.Invoke();
            return;
        }

        Gd04100Watcher watcher = watchers[index];
        CardController pilot = watcher.Pilot;
        CardController host = watcher.Host;
        if (pilot == null
            || host == null
            || host.CurrentHp <= 0
            || !IsCardOnBattleZone(host)
            || host.MountedPilot != pilot
            || (watcher.OncePerTurn && _gd04100UsedEntityIds.Contains(pilot.GetEntityId())))
        {
            ResolveGd04100Watchers(side, cost, watchers, index + 1, onComplete);
            return;
        }

        string hostName = host.Data != null ? host.Data.cardName : "このユニット";
        EffectData prompt = new EffectData
        {
            type = EffectType.Buff,
            value = cost,
            target = TargetType.Self,
            statTarget = EffectStatTarget.AP,
            duration = EffectDuration.UntilEndOfTurn,
            optionalPlayerConfirm = true,
            choicePromptJa = $"{hostName} を、このターン中 AP+{cost} しますか？",
            choicePromptEn = $"Give {hostName} AP+{cost} this turn?"
        };

        TryBeginOptionalConfirmedEffect(
            pilot,
            side,
            prompt,
            onAccepted: () =>
            {
                if (host != null && host.CurrentHp > 0 && host.MountedPilot == pilot)
                {
                    ApplyEffect(pilot, side, new EffectData
                    {
                        type = EffectType.Buff,
                        value = cost,
                        target = TargetType.Self,
                        statTarget = EffectStatTarget.AP,
                        duration = EffectDuration.UntilEndOfTurn
                    });
                    if (watcher.OncePerTurn)
                    {
                        _gd04100UsedEntityIds.Add(pilot.GetEntityId());
                    }

                    Debug.Log(
                        $"[GD04-100] AP+{cost} {host.Data?.cardName}(id:{host.Data?.id}) "
                        + $"pilot:{pilot.Data?.cardName} side:{side}");
                }

                ResolveGd04100Watchers(side, cost, watchers, index + 1, onComplete);
            },
            onDeclined: () => ResolveGd04100Watchers(side, cost, watchers, index + 1, onComplete));
    }
}
