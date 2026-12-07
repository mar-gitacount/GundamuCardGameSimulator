using System.Collections.Generic;

/// <summary>
/// 味方ユニットがバトルダメージで相手ユニットを破壊した Feature のターン記録
/// （GD03-120 不死身のコーラサワー等）。
/// </summary>
public partial class BattleGameMain
{
    private readonly Dictionary<PlayerType, HashSet<int>> _ownerAllyBattleDamageKillFeatureIdsThisTurn =
        new Dictionary<PlayerType, HashSet<int>>();

    private void RecordOwnerAllyBattleDamageKillFeaturesThisTurn(
        CardController killer,
        PlayerType killerOwner)
    {
        if (killer?.Data == null || !killer.Data.IsUnitLike())
        {
            return;
        }

        if (!_ownerAllyBattleDamageKillFeatureIdsThisTurn.TryGetValue(killerOwner, out HashSet<int> dest)
            || dest == null)
        {
            dest = new HashSet<int>();
            _ownerAllyBattleDamageKillFeatureIdsThisTurn[killerOwner] = dest;
        }

        killer.Data.EnsureFeaturesResolved();
        if (killer.Data.features != null)
        {
            for (int i = 0; i < killer.Data.features.Count; i++)
            {
                CardFeatureData feature = killer.Data.features[i];
                if (feature != null && feature.id > 0)
                {
                    dest.Add(feature.id);
                }
            }
        }

        killer.CollectRuntimeGrantedFeatureIds(dest);
    }

    private IReadOnlyList<int> GetOwnerAllyBattleDamageKillFeatureIdsThisTurn(PlayerType ownerType)
    {
        if (_ownerAllyBattleDamageKillFeatureIdsThisTurn.TryGetValue(ownerType, out HashSet<int> set)
            && set != null
            && set.Count > 0)
        {
            return new List<int>(set);
        }

        return System.Array.Empty<int>();
    }

    private void ClearOwnerAllyBattleDamageKillFeaturesThisTurn(PlayerType ownerType)
    {
        _ownerAllyBattleDamageKillFeatureIdsThisTurn.Remove(ownerType);
    }
}
