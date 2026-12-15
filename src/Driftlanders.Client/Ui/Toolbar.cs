using System.Linq;
using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Driftlanders.Client;

/// <summary>
/// The 10 quick slots, keys 1 to 9 then 0. Slots point at a kind of item, not
/// a stack: the count shown is how many of it the inventory holds, so a slot
/// keeps its item when you run out and fills again when you get more. Purely
/// local; the host only checks that you really have what you use.
/// </summary>
public sealed class Toolbar
{
    public const int Slots = 10;
    readonly ItemId[] _slots = new ItemId[Slots];

    public int Selected { get; set; }
    public ItemId this[int i] => _slots[i];
    public ItemId SelectedItem => _slots[Selected];

    /// <summary>Puts an item in a slot. An item lives in one slot at a time, so it moves if it was elsewhere.</summary>
    public void Assign(int slot, ItemId item)
    {
        for (int i = 0; i < Slots; i++) if (_slots[i] == item) _slots[i] = ItemId.None;
        _slots[slot] = item;
    }

    public void Clear(int slot) => _slots[slot] = ItemId.None;

    public void Swap(int a, int b) => (_slots[a], _slots[b]) = (_slots[b], _slots[a]);

    public int SlotOf(ItemId item) => Array.IndexOf(_slots, item);

    /// <summary>The slots and which is selected, packed for the world save: one byte per slot, then the selected slot.</summary>
    public byte[] Encode()
    {
        var data = new byte[Slots + 1];
        for (int i = 0; i < Slots; i++) data[i] = (byte)_slots[i];
        data[Slots] = (byte)Selected;
        return data;
    }

    /// <summary>Sets the slots from <see cref="Encode"/>'s bytes. Anything it cannot make sense of leaves that slot empty; false if the bytes are not a toolbar at all.</summary>
    public bool Restore(byte[] data)
    {
        if (data.Length != Slots + 1) return false;
        for (int i = 0; i < Slots; i++)
        {
            var item = (ItemId)data[i];
            _slots[i] = Enum.IsDefined(item) && Array.IndexOf(_slots, item, 0, i) < 0 ? item : ItemId.None;
        }
        Selected = Math.Clamp((int)data[Slots], 0, Slots - 1);
        return true;
    }

    /// <summary>Slot number as printed: 1..9, then 0.</summary>
    public static string Label(int slot) => slot == 9 ? "0" : (slot + 1).ToString();

    /// <summary>Slot for a number key, or -1.</summary>
    public static int SlotForKey(Keys k) => k switch
    {
        >= Keys.D1 and <= Keys.D9 => k - Keys.D1,
        Keys.D0 => 9,
        >= Keys.NumPad1 and <= Keys.NumPad9 => k - Keys.NumPad1,
        Keys.NumPad0 => 9,
        _ => -1,
    };
}
