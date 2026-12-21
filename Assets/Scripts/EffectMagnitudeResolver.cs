using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// <see cref="EffectData.value"/> の解決（固定値 / 盤面カウント連動）。
/// 発動条件（activationConditions）とは独立。
/// </summary>
public static class EffectMagnitudeResolver
{
    public static int Resolve(EffectData effect, EffectActivationContext ctx, CardController sourceCard)
    {
        if (effect == null)
        {
            return 0;
        }

        if (effect.valueMode == EffectValueMode.OpponentPlayerCount)
        {
            // 現状は 1v1 固定。多人数対応時は対戦人数から相手数を算出する。
            return 1;
        }

        int perUnitOrFixed = Mathf.Max(0, Mathf.Abs(effect.value));
        if (perUnitOrFixed == 0)
        {
            return 0;
        }

        if (effect.valueMode == EffectValueMode.FixedOrIfOwnerHasLinkedFeature)
        {
            int boosted = effect.valueScaleMaximum > 0 ? effect.valueScaleMaximum : perUnitOrFixed + 1;
            return OwnerHasLinkedUnitWithValueCountFeature(effect, ctx) ? boosted : perUnitOrFixed;
        }

        if (effect.valueMode != EffectValueMode.MultiplyByBoardCount)
        {
            return perUnitOrFixed;
        }

        int count = CountForValueScale(effect, ctx, sourceCard);
        int total = perUnitOrFixed * count;
        if (effect.valueScaleMaximum > 0)
        {
            total = Mathf.Min(total, effect.valueScaleMaximum);
        }

        return total;
    }

    public static int CountForValueScale(EffectData effect, EffectActivationContext ctx, CardController sourceCard)
    {
        if (effect == null || ctx == null)
        {
            return 0;
        }

        IReadOnlyList<CardController> zone = ResolveZone(ctx, effect.valueCountBoardSide);
        switch (effect.valueCountKind)
        {
            case EffectValueCountKind.CardsWithFeature:
                return CountCardsWithAnyValueCountFeature(zone, effect, sourceCard);
            case EffectValueCountKind.UnitsWithLevelAtLeast:
                return CountAliveUnitsWithLevelAtLeast(zone, effect.valueCountMinUnitLevel, effect, sourceCard);
            case EffectValueCountKind.SourceUnitApPerEvery:
                return CountSourceUnitApPerEvery(sourceCard, effect.valueCountMinUnitLevel);
            case EffectValueCountKind.RestedAliveUnits:
                return CountRestedAliveUnits(zone, effect, sourceCard);
            case EffectValueCountKind.HandCards:
                return CountNonNullCards(zone);
            case EffectValueCountKind.AliveWhiteBlockerUnits:
                return CountAliveWhiteBlockerUnits(zone, effect, sourceCard);
            case EffectValueCountKind.DistinctTrashPilotOrCommandNamesWithFeature:
                return CountDistinctTrashPilotOrCommandNamesWithFeature(effect, ctx);
            case EffectValueCountKind.TrashUnitCardsWithFeature:
                return CountTrashUnitCardsWithFeature(effect, ctx);
            case EffectValueCountKind.TrashUnitCardsWithFeaturePerEvery:
                return CountTrashUnitCardsWithFeaturePerEvery(effect, ctx);
            case EffectValueCountKind.OwnerTotalLevelPerEvery:
                return CountOwnerTotalLevelPerEvery(effect, ctx);
            case EffectValueCountKind.TrashCommandCardsWithFeature:
                return CountTrashCommandCardsWithFeature(effect, ctx);
            case EffectValueCountKind.TrashUnitCardsWithNameContains:
                return CountTrashUnitCardsWithNameContains(effect, ctx);
            case EffectValueCountKind.ObservedCardsWithFeature:
                return CountObservedCardsWithFeature(effect, ctx);
            case EffectValueCountKind.AliveUnits:
            default:
                return CountAliveUnits(zone, effect, sourceCard, requireValueCountFeature: true);
        }
    }

    /// <summary>
    /// プレイヤーのレベル（TotalLevel）を valueCountMinUnitLevel ごとに切り捨てた回数。
    /// GD07-096：自分のLv.4につき。Lv.4〜7 なら 1、Lv.8 なら 2。場のユニットのレベル合計ではない。
    /// </summary>
    private static int CountOwnerTotalLevelPerEvery(EffectData effect, EffectActivationContext ctx)
    {
        if (ctx == null || ctx.OwnerTotalLevel < 0)
        {
            return 0;
        }

        int every = effect != null && effect.valueCountMinUnitLevel > 0
            ? effect.valueCountMinUnitLevel
            : 4;
        return ctx.OwnerTotalLevel / every;
    }

    private static int CountNonNullCards(IReadOnlyList<CardController> cards)
    {
        if (cards == null)
        {
            return 0;
        }

        int n = 0;
        for (int i = 0; i < cards.Count; i++)
        {
            if (cards[i] != null)
            {
                n++;
            }
        }

        return n;
    }

    private static int CountAliveWhiteBlockerUnits(
        IReadOnlyList<CardController> cards,
        EffectData effect,
        CardController sourceCard)
    {
        int n = 0;
        for (int i = 0; i < cards.Count; i++)
        {
            CardController c = cards[i];
            if (!IsAliveUnit(c) || ShouldExcludeSource(c, effect, sourceCard) || c.Data == null)
            {
                continue;
            }

            if (c.Data.color != CardColor.White)
            {
                continue;
            }

            if (!c.HasBlockerKeywordForEffectTarget())
            {
                continue;
            }

            n++;
        }

        return n;
    }

    private static int CountRestedAliveUnits(
        IReadOnlyList<CardController> cards,
        EffectData effect,
        CardController sourceCard)
    {
        int n = 0;
        for (int i = 0; i < cards.Count; i++)
        {
            CardController c = cards[i];
            if (!IsAliveUnit(c) || !c.IsRestState || ShouldExcludeSource(c, effect, sourceCard))
            {
                continue;
            }

            if (HasValueCountFeatureFilter(effect) && !MatchesAnyValueCountFeature(c, effect))
            {
                continue;
            }

            n++;
        }

        return n;
    }

    private static int CountSourceUnitApPerEvery(CardController sourceCard, int everyAp)
    {
        if (sourceCard == null || everyAp <= 0)
        {
            return 0;
        }

        return Mathf.Max(0, sourceCard.CurrentPower / everyAp);
    }

    private static IReadOnlyList<CardController> ResolveZone(EffectActivationContext ctx, EffectBoardSide side)
    {
        bool ownerIsPlayer = ctx.OwnerType == BattleGameMain.PlayerType.Player;
        switch (side)
        {
            case EffectBoardSide.OwnerBattleZone:
                return ownerIsPlayer ? ctx.PlayerBattleZone : ctx.EnemyBattleZone;
            case EffectBoardSide.OpponentBattleZone:
                return ownerIsPlayer ? ctx.EnemyBattleZone : ctx.PlayerBattleZone;
            case EffectBoardSide.OwnerHand:
                return ownerIsPlayer ? ctx.PlayerHand : ctx.EnemyHand;
            case EffectBoardSide.OpponentHand:
                return ownerIsPlayer ? ctx.EnemyHand : ctx.PlayerHand;
            default:
                return System.Array.Empty<CardController>();
        }
    }

    private static int CountAliveUnits(
        IReadOnlyList<CardController> cards,
        EffectData effect,
        CardController sourceCard,
        bool requireValueCountFeature = false)
    {
        int n = 0;
        for (int i = 0; i < cards.Count; i++)
        {
            CardController c = cards[i];
            if (!IsAliveUnit(c) || ShouldExcludeSource(c, effect, sourceCard))
            {
                continue;
            }

            if (requireValueCountFeature
                && HasValueCountFeatureFilter(effect)
                && !MatchesAnyValueCountFeature(c, effect))
            {
                continue;
            }

            n++;
        }

        return n;
    }

    private static int CountAliveUnitsWithLevelAtLeast(
        IReadOnlyList<CardController> cards,
        int minLevel,
        EffectData effect,
        CardController sourceCard)
    {
        int n = 0;
        for (int i = 0; i < cards.Count; i++)
        {
            CardController c = cards[i];
            if (!IsAliveUnit(c) || c.Data == null || ShouldExcludeSource(c, effect, sourceCard))
            {
                continue;
            }

            if (c.Data.level >= minLevel)
            {
                n++;
            }
        }

        return n;
    }

    /// <summary>
    /// オーナーの生存ユニットのうち、valueCountFeature を持ちリンク中のものが1体以上いるか。
    /// </summary>
    public static bool OwnerHasLinkedUnitWithValueCountFeature(EffectData effect, EffectActivationContext ctx)
    {
        if (effect == null || ctx == null)
        {
            return false;
        }

        CardFeatureData feature = ResolveValueCountFeature(effect);
        if (feature == null)
        {
            return false;
        }

        IReadOnlyList<CardController> zone = ctx.OwnerType == BattleGameMain.PlayerType.Player
            ? ctx.PlayerBattleZone
            : ctx.EnemyBattleZone;
        if (zone == null || zone.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < zone.Count; i++)
        {
            CardController unit = zone[i];
            if (unit == null || unit.Data == null || !unit.Data.IsUnitLike() || unit.CurrentHp <= 0)
            {
                continue;
            }

            if (!unit.HasFeatureId(feature.id)
                && !unit.Data.HasFeature(feature)
                && !unit.Data.HasFeatureId(feature.id))
            {
                continue;
            }

            if (UnitLinkExtensions.HasValidLinkPilot(unit.Data, unit.MountedPilot))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>トラッシュの〔特徴〕コマンドカード枚数。同名も1枚ずつ。パイロット単体は含めない。</summary>
    private static int CountTrashCommandCardsWithFeature(EffectData effect, EffectActivationContext ctx)
    {
        if (effect == null || ctx == null || !HasValueCountFeatureFilter(effect))
        {
            return 0;
        }

        List<CardFeatureData> features = CollectValueCountFeatures(effect);
        if (features.Count == 0)
        {
            return 0;
        }

        IReadOnlyList<int> trashIds = ResolveTrashIds(ctx, effect.valueCountBoardSide);
        return TrashCardQuery.CountCommandCardsWithAnyFeature(trashIds, features);
    }

    /// <summary>トラッシュの、カード名が指定文字列を含むユニットカード枚数。</summary>
    private static int CountTrashUnitCardsWithNameContains(EffectData effect, EffectActivationContext ctx)
    {
        if (effect == null || ctx == null || string.IsNullOrWhiteSpace(effect.valueCountCardNameContains))
        {
            return 0;
        }

        IReadOnlyList<int> trashIds = ResolveTrashIds(ctx, effect.valueCountBoardSide);
        return TrashCardQuery.CountUnitCardsWithNameContains(trashIds, effect.valueCountCardNameContains);
    }

    /// <summary>トラッシュの〔特徴〕ユニットカード枚数（パイロット／コマンドは含めない）。</summary>
    private static int CountTrashUnitCardsWithFeature(EffectData effect, EffectActivationContext ctx)
    {
        if (effect == null || ctx == null || !HasValueCountFeatureFilter(effect))
        {
            return 0;
        }

        List<CardFeatureData> features = CollectValueCountFeatures(effect);
        if (features.Count == 0)
        {
            return 0;
        }

        IReadOnlyList<int> trashIds = ResolveTrashIds(ctx, effect.valueCountBoardSide);
        return TrashCardQuery.CountUnitCardsWithAnyFeature(trashIds, features);
    }

    /// <summary>トラッシュの〔特徴〕ユニット枚数 ÷ every（切り捨て）。every は valueCountMinUnitLevel。</summary>
    private static int CountTrashUnitCardsWithFeaturePerEvery(EffectData effect, EffectActivationContext ctx)
    {
        int every = effect != null ? effect.valueCountMinUnitLevel : 0;
        if (every <= 0)
        {
            return 0;
        }

        return CountTrashUnitCardsWithFeature(effect, ctx) / every;
    }

    private static int CountDistinctTrashPilotOrCommandNamesWithFeature(
        EffectData effect,
        EffectActivationContext ctx)
    {
        if (effect == null || ctx == null || !HasValueCountFeatureFilter(effect))
        {
            return 0;
        }

        List<CardFeatureData> features = CollectValueCountFeatures(effect);
        if (features.Count == 0)
        {
            return 0;
        }

        IReadOnlyList<int> trashIds = ResolveTrashIds(ctx, effect.valueCountBoardSide);
        return TrashCardQuery.CountDistinctPilotOrCommandNamesWithFeature(trashIds, features);
    }

    private static List<CardFeatureData> CollectValueCountFeatures(EffectData effect)
    {
        var result = new List<CardFeatureData>(2);
        if (effect == null)
        {
            return result;
        }

        void TryAdd(CardFeatureData feature)
        {
            if (feature == null)
            {
                return;
            }

            for (int i = 0; i < result.Count; i++)
            {
                if (result[i] != null && result[i].id == feature.id)
                {
                    return;
                }
            }

            result.Add(feature);
        }

        TryAdd(effect.valueCountFeature);
        if (effect.valueCountFeatureId > 0)
        {
            CardFeatureRegistry.EnsureLoaded();
            TryAdd(CardFeatureRegistry.GetById(effect.valueCountFeatureId));
        }

        if (effect.valueCountFeatureIds != null)
        {
            CardFeatureRegistry.EnsureLoaded();
            for (int i = 0; i < effect.valueCountFeatureIds.Length; i++)
            {
                int id = effect.valueCountFeatureIds[i];
                if (id > 0)
                {
                    TryAdd(CardFeatureRegistry.GetById(id));
                }
            }
        }

        return result;
    }

    private static IReadOnlyList<int> ResolveTrashIds(EffectActivationContext ctx, EffectBoardSide side)
    {
        bool ownerIsPlayer = ctx.OwnerType == BattleGameMain.PlayerType.Player;
        switch (side)
        {
            case EffectBoardSide.OpponentTrash:
                return ownerIsPlayer ? ctx.OpponentTrashCardIds : ctx.OwnerTrashCardIds;
            case EffectBoardSide.OwnerTrash:
            default:
                return ownerIsPlayer ? ctx.OwnerTrashCardIds : ctx.OpponentTrashCardIds;
        }
    }

    private static CardFeatureData ResolveValueCountFeature(EffectData effect)
    {
        if (effect == null)
        {
            return null;
        }

        if (effect.valueCountFeature != null)
        {
            return effect.valueCountFeature;
        }

        if (effect.valueCountFeatureId > 0)
        {
            CardFeatureRegistry.EnsureLoaded();
            return CardFeatureRegistry.GetById(effect.valueCountFeatureId);
        }

        return null;
    }

    private static bool HasValueCountFeatureFilter(EffectData effect)
    {
        if (effect == null)
        {
            return false;
        }

        if (effect.valueCountFeature != null || effect.valueCountFeatureId > 0)
        {
            return true;
        }

        return effect.valueCountFeatureIds != null && effect.valueCountFeatureIds.Length > 0;
    }

    private static bool MatchesAnyValueCountFeature(CardController unit, EffectData effect)
    {
        if (unit == null || unit.Data == null || effect == null)
        {
            return false;
        }

        if (effect.valueCountFeature != null
            && (unit.Data.HasFeature(effect.valueCountFeature)
                || unit.Data.HasFeatureId(effect.valueCountFeature.id)))
        {
            return true;
        }

        if (effect.valueCountFeatureId > 0 && unit.Data.HasFeatureId(effect.valueCountFeatureId))
        {
            return true;
        }

        if (effect.valueCountFeatureIds == null || effect.valueCountFeatureIds.Length == 0)
        {
            return effect.valueCountFeature != null || effect.valueCountFeatureId > 0;
        }

        for (int i = 0; i < effect.valueCountFeatureIds.Length; i++)
        {
            int featureId = effect.valueCountFeatureIds[i];
            if (featureId > 0 && unit.Data.HasFeatureId(featureId))
            {
                return true;
            }
        }

        return false;
    }

    private static int CountCardsWithAnyValueCountFeature(
        IReadOnlyList<CardController> cards,
        EffectData effect,
        CardController sourceCard)
    {
        if (!HasValueCountFeatureFilter(effect))
        {
            return 0;
        }

        int n = 0;
        for (int i = 0; i < cards.Count; i++)
        {
            CardController c = cards[i];
            // バトルゾーン想定: 〔特徴〕を持つ生存ユニットのみ（パイロットカード等は含めない）
            if (!IsAliveUnit(c) || c.Data == null || ShouldExcludeSource(c, effect, sourceCard))
            {
                continue;
            }

            if (MatchesAnyValueCountFeature(c, effect))
            {
                n++;
            }
        }

        return n;
    }

    private static bool ShouldExcludeSource(CardController c, EffectData effect, CardController sourceCard)
    {
        return effect != null
            && effect.valueCountExcludeSource
            && sourceCard != null
            && c == sourceCard;
    }

    private static bool IsAliveUnit(CardController c)
    {
        return c != null
            && c.Data != null
            && c.Data.IsUnitLike()
            && c.CurrentHp > 0;
    }

    /// <summary>
    /// チェーン観測カードのうち、指定 Feature を持つ枚数。
    /// GD04-116：この効果でトラッシュに置いた〔ミネルバ隊〕だけを数える。
    /// </summary>
    private static int CountObservedCardsWithFeature(EffectData effect, EffectActivationContext ctx)
    {
        if (ctx == null || ctx.ObservedCards == null || ctx.ObservedCards.Count == 0)
        {
            return 0;
        }

        List<CardFeatureData> features = CollectValueCountFeatures(effect);
        if (features == null || features.Count == 0)
        {
            return 0;
        }

        int matched = 0;
        for (int i = 0; i < ctx.ObservedCards.Count; i++)
        {
            CardData data = ctx.ObservedCards[i];
            if (data != null && data.HasAnyFeature(features))
            {
                matched++;
            }
        }

        return matched;
    }
}
