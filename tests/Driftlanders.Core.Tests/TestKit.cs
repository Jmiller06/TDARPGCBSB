using Driftlanders.Core.Items;

namespace Driftlanders.Core.Tests;

public static class TestKit
{
    /// <summary>The starting inventory plus a shovel and a pickaxe, which players now have to make.</summary>
    public static Inventory Starter()
    {
        var inv = Inventory.Starter();
        inv.Add(ItemId.SimpleAxe);
        inv.Add(ItemId.SimpleShovel);
        inv.Add(ItemId.SimplePickaxe);
        return inv;
    }
}
