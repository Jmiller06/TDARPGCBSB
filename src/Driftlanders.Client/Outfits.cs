using System.Collections.Generic;
using Driftlanders.Core.Items;

namespace Driftlanders.Client;

/// <summary>
/// Which pieces of doll art each wearable item puts on the player (0.3.3). A piece is a file set in
/// art/player/&lt;layer&gt;/ (see <see cref="PlayerDoll"/>); an item may cover more than one layer, as a cloak hangs
/// down the back and lies over the shoulders.
/// </summary>
public static class Outfits
{
    static readonly Dictionary<ItemId, (DollLayer Layer, string Piece)[]> Art = new()
    {
        [ItemId.GrablinFurCloak] = new[] { (DollLayer.Back, "grablin_cloak"), (DollLayer.Shoulders, "grablin_cloak") },
    };

    static readonly Dictionary<string, IReadOnlyDictionary<DollLayer, string>?> Cache = new();

    /// <summary>The doll pieces for what is worn, or null for nothing.</summary>
    public static IReadOnlyDictionary<DollLayer, string>? Pieces(Equipment? worn)
    {
        if (worn == null || !worn.Any) return null;
        string key = System.Convert.ToHexString(worn.ToBytes());
        if (Cache.TryGetValue(key, out var known)) return known;
        var pieces = new Dictionary<DollLayer, string>();
        for (var slot = EquipSlot.Head; (int)slot < Equipment.Slots; slot++)
            if (Art.TryGetValue(worn[slot], out var parts))
                foreach (var (layer, piece) in parts) pieces[layer] = piece;
        return Cache[key] = pieces.Count > 0 ? pieces : null;
    }
}
