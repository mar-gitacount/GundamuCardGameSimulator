using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// GD04-029：相手から受けるダメージを、条件を満たすときその場で軽減する。
/// ターン終了までの軽減バフにはしない。
/// </summary>
public partial class BattleGameMain
{
    private struct OpponentDamageReductionUseKey : System.IEquatable<OpponentDamageReductionUseKey>
    {
        public EntityId CardEntityId;
        public int BlockIndex;

        public bool Equals(OpponentDamageReductionUseKey other)
        {
            return CardEntityId == other.CardEntityId && BlockIndex == other.BlockIndex;
        }

        public override bool Equals(object obj)
        {
            return obj is OpponentDamageReductionUseKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            return System.HashCode.Combine(CardEntityId, BlockIndex);
        }
    }

    private readonly HashSet<OpponentDamageReductionUseKey> _opponentDamageReductionUsedThisTurn =
        new HashSet<OpponentDamageReductionUseKey>();

    private void ClearOpponentDamageReductionUsesThisTurn()
    {
        _opponentDamageReductionUsedThisTurn.Clear();
    }

    /// <summary>
    /// 相手が与えるダメージを、対象ユニットのターン1回軽減で減らして返す。
    /// 条件を満たさない、またはこのターン既に使ったときは量を変えない。
    /// </summary>
    private int ApplyOncePerTurnOpponentDamageReduction(
        CardController target,
        PlayerType sourceOwner,
        int damage)
    {
        if (damage <= 0
            || target == null
            || target.Data == null
            || !target.Data.IsUnitLike()
            || ShouldSkipAutomaticEffectsInTestPlay())
        {
            return damage;
        }

        PlayerType targetOwner = ResolveCardOwner(target.transform);
        if (targetOwner == sourceOwner)
        {
            return damage;
        }

        int remaining = ApplyOncePerTurnOpponentDamageReductionOnCard(
            target,
            targetOwner,
            damage);
        if (remaining != damage)
        {
            Debug.Log(
                $"[OpponentDmgReduction] {target.Data.cardName}(id:{target.Data.id}) "
                + $"{damage} → {remaining}");
        }

        return remaining;
    }

    private int ApplyOncePerTurnOpponentDamageReductionOnCard(
        CardController card,
        PlayerType ownerType,
        int damage)
    {
        if (card?.Data?.timedEffects == null || damage <= 0)
        {
            return damage;
        }

        EffectActivationContext ctx = BuildActivationContext(ownerType, card);
        int remaining = damage;
        for (int i = 0; i < card.Data.timedEffects.Count; i++)
        {
            if (remaining <= 0)
            {
                break;
            }

            TimedEffectData timed = card.Data.timedEffects[i];
            if (timed == null || !timed.IsOnThisUnitReceivesDamageFromOpponentResolutionBlock())
            {
                continue;
            }

            OpponentDamageReductionUseKey onceKey = new OpponentDamageReductionUseKey
            {
                CardEntityId = card.GetEntityId(),
                BlockIndex = i
            };
            if (timed.oncePerTurn && _opponentDamageReductionUsedThisTurn.Contains(onceKey))
            {
                continue;
            }

            if (!EffectActivationEvaluator.AreTimedConditionsMet(timed, ctx))
            {
                continue;
            }

            int reduce = SumResolvingDamageReduction(timed);
            if (reduce <= 0)
            {
                continue;
            }

            if (timed.oncePerTurn)
            {
                _opponentDamageReductionUsedThisTurn.Add(onceKey);
            }

            remaining = Mathf.Max(0, remaining - reduce);
        }

        return remaining;
    }

    private static int SumResolvingDamageReduction(TimedEffectData timed)
    {
        IReadOnlyList<EffectData> effects = timed.GetResolvedEffects();
        int total = 0;
        for (int i = 0; i < effects.Count; i++)
        {
            EffectData effect = effects[i];
            if (effect == null || effect.type != EffectType.ReduceResolvingDamage)
            {
                continue;
            }

            total += effect.value > 0 ? effect.value : 1;
        }

        return total;
    }
}
