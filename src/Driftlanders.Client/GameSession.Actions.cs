using Driftlanders.Core.Quests;
using Driftlanders.Core.Canvas;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Save;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using LiteNetLib;
using Microsoft.Xna.Framework;

namespace Driftlanders.Client;

/// <summary>What this player does: each action is done here when hosting or alone, and sent to the host when joined.</summary>
public sealed partial class GameSession
{
    // ---------------------------------------------------------------- what this player does

    /// <summary>The name others see for this player.</summary>
    public string MyName => _myName;

    /// <summary>Change the name others see for this player.</summary>
    public void SetMyName(string name)
    {
        _myName = name;
        if (_host != null) _host.SetHostName(name);
        else if (World != null) _net!.Send(new HelloMsg(_myName).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Tell everyone which item is in your hand (the one selected on the toolbar, if you have any).</summary>
    /// <param name="offOut">Left Alt is held (0.4.1): the off hand's item is out.</param>
    public void SetHeld(ItemId item, bool offOut = false)
    {
        if (_host != null) { _host.SetHeld(HostId, item, offOut); return; }
        if (_clientHeld.GetValueOrDefault(_myId) == item && _clientOffOut.Contains(_myId) == offOut) return;
        _clientHeld[_myId] = item;
        if (offOut) _clientOffOut.Add(_myId); else _clientOffOut.Remove(_myId);
        _net!.Send(new HeldMsg(item, offOut).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>
    /// Use the item in the selected toolbar slot (axe: chop, acorn: plant).
    /// Returns false while the cooldown is running.
    /// </summary>
    public bool UseItem(ItemId item)
    {
        if (World == null || item == ItemId.None || _now - _myLastUse < SimConfig.UseCooldown) return false;
        if (MyState is not { Mode: PlayerMode.Walking }) return false;
        _myLastUse = _now;
        StartSwing(_myId, item); // feel instant, even before the host answers
        if (_host != null) { _host.Now = _now; _host.Use(HostId, item); }
        else _net!.Send(new UseItemMsg(item).Encode(), DeliveryMethod.ReliableOrdered);
        return true;
    }

    /// <summary>Creator Canvas: take away what is picked, whatever it is (Delete, 0.4.2). The canvas is always played alone.</summary>
    public bool CanvasErase(Pick pick) => _host != null && World is { IsCanvas: true } && _host.CanvasErase(_myId, pick);

    /// <summary>Creator Canvas: jump between noon and midnight (the canvas clock stands still, 0.4.2).</summary>
    public void ToggleCanvasDayNight()
    {
        if (World is not { IsCanvas: true }) return;
        Clock.TimeOfDay = Clock.IsNight ? 0.5f : 0f;
    }

    /// <summary>Use the selected item on the selected face: place a block against it, chop, or plant.</summary>
    public bool UseItemAt(ItemId item, Pick pick)
    {
        if (World == null || item == ItemId.None || _now - _myLastUse < HostSim.CooldownFor(item, MyState?.Talents ?? default)) return false;
        if (MyState is not { Mode: PlayerMode.Walking }) return false;
        _myLastUse = _now;
        StartSwing(_myId, item);
        if (_host != null) { _host.Now = _now; _host.UseAt(HostId, item, pick); }
        else _net!.Send(new UseAtMsg(item, pick).Encode(), DeliveryMethod.ReliableOrdered);
        return true;
    }

    /// <summary>
    /// Swing a weapon. <paramref name="dir"/> is where it is aimed in world space (zero: the way you face).
    /// With <paramref name="tryUse"/> the host first tries the tool on what you face, and swings only if that does nothing.
    /// </summary>
    /// <param name="target">The creature the mouse is on (0.3.3): the swing goes at it, and only so does it hit a baby.</param>
    public bool Attack(ItemId item, Vector2 dir, bool tryUse, int target = 0)
    {
        if (World == null || item == ItemId.None || _now - _myLastUse < HostSim.CooldownFor(item, MyState?.Talents ?? default)) return false;
        if (MyState is not { Mode: PlayerMode.Walking }) return false;
        _myLastUse = _now;
        StartSwing(_myId, item);
        if (_host != null) { _host.Now = _now; _host.Attack(HostId, item, dir.X, dir.Y, tryUse, target); }
        else _net!.Send(new AttackMsg(item, dir.X, dir.Y, tryUse, (ushort)target).Encode(), DeliveryMethod.ReliableOrdered);
        return true;
    }

    /// <summary>Eat or drink one of an item. The host checks it and sends the new inventory and health.</summary>
    /// <summary>Hold the Grub Root in hand out to a Spork (0.2.4): it eats it and goes into mating mode.</summary>
    public void FeedMob(int mob)
    {
        if (MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.FeedMob(HostId, mob);
        else _net!.Send(new FeedMobMsg(mob).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Put on an item (0.3.3): in a slot, or with none wherever it goes. The host checks it and sends the new inventory.</summary>
    public void Equip(ItemId item, EquipSlot? slot = null)
    {
        if (World == null || MyState is not { } me || me.Mode == PlayerMode.Dead) return;
        if (_host != null) _host.Equip(HostId, item, slot);
        else _net!.Send(new EquipMsg(item, slot is { } at ? (byte)at : EquipMsg.AnySlot).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>What the NPC just spoken to says (0.5.2), until the game has taken it to show.</summary>
    public Speech? Spoken { get; set; }

    /// <summary>Speak with the NPC you stand by (0.5.2). The host works out what they say; it comes back in <see cref="Spoken"/>.</summary>
    public void Talk()
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) Spoken = _host.Talk(HostId);
        else _net!.Send(new TalkMsg().Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Show or hide a quest on the objective tracker (0.5.2).</summary>
    public void TrackQuest(string quest, bool tracked)
    {
        if (World == null) return;
        if (_host != null) _host.TrackQuest(HostId, quest, tracked);
        else _net!.Send(new TrackQuestMsg(quest, tracked).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Put a talent point in a talent (0.4.1). The host checks the rules; the new ranks come back in the snapshot.</summary>
    public void LearnTalent(Talent talent)
    {
        if (World == null || MyState is not { } me || TalentTree.Problem(me, talent) != null) return;
        if (_host != null) _host.LearnTalent(HostId, talent);
        else _net!.Send(new LearnTalentMsg((byte)talent).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Take off what is worn in a slot, back into the inventory (0.3.3).</summary>
    public void Unequip(EquipSlot slot)
    {
        if (World == null) return;
        if (_host != null) _host.Unequip(HostId, slot);
        else _net!.Send(new EquipMsg(ItemId.None, (byte)slot).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>What a player wears (0.3.3), for drawing them; null when nothing is known.</summary>
    /// <summary>What a player has in each hand (0.4.1), and whether their off hand's item is out.</summary>
    HandsShown Hands(int id) => WornBy(id) is { } worn ? new HandsShown(worn[EquipSlot.MainHand], worn[EquipSlot.OffHand], OffOut(id)) : default;

    public Equipment? WornBy(int id) =>
        _host != null ? _host.InventoryOf(id)?.Worn : id == _myId ? MyInventory.Worn : _clientWorn.GetValueOrDefault(id);

    public void Consume(ItemId item)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.Consume(HostId, item);
        else _net!.Send(new ConsumeMsg(item).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Take the picked torch back into the inventory (right click with torches in hand).</summary>
    public void TakeAt(Pick pick)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.TakeAt(HostId, pick);
        else _net!.Send(new TakeAtMsg(pick.Q, pick.R, pick.Level, pick.IsHung ? pick.Side : (sbyte)-1).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Run a wall from cell (q, r, level) for length steps toward neighbour dir (0 to 5).</summary>
    public void PlaceWall(int q, int r, int level, int dir, int length, WallKind kind = WallKind.OakWall)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.PlaceWall(HostId, q, r, level, dir, length, kind);
        else _net!.Send(new PlaceWallMsg(q, r, level, (byte)dir, (byte)length, (byte)kind).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Take up one piece of the Oak Floor in a cell with the hatchet in hand.</summary>
    public void TakeFloorPiece(ItemId tool, int q, int r, int level, int piece)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.TakeFloorPiece(HostId, tool, q, r, level, piece);
        else _net!.Send(new TakeFloorPieceMsg(q, r, level, (byte)piece, (ushort)tool).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Swap the wall sections from cell (q, r, level) toward dir, length of them, for sections of this kind.</summary>
    public void SwapWalls(int q, int r, int level, int dir, int length, WallKind kind)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.SwapWalls(HostId, q, r, level, dir, length, kind);
        else _net!.Send(new SwapWallsMsg(q, r, level, (byte)dir, (byte)length, (byte)kind).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Hang a door on the section from cell (q, r, level) toward neighbour dir (0 to 5).</summary>
    public void PlaceDoor(int q, int r, int level, int dir, DoorKind kind = DoorKind.OakDoor)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.PlaceDoor(HostId, q, r, level, dir, kind);
        else _net!.Send(new PlaceDoorMsg(q, r, level, (byte)dir, (byte)kind).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Build Oak Wall Stairs into the wall section from home hex (q, r) toward dir (0 to 2) at this level.</summary>
    public void PlaceWallStairs(int q, int r, int dir, int level, bool up, bool left, Wood wood = Wood.Oak)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.PlaceWallStairs(HostId, q, r, dir, level, up, left, wood);
        else _net!.Send(new PlaceWallStairsMsg(q, r, level, (byte)dir, (byte)((up ? 1 : 0) | (left ? 2 : 0) | (int)wood << 2)).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Put Oak Stairs in cell (q, r, level), climbing toward neighbour dir (0 to 5); or a Simple Cot turned dir sixths.</summary>
    public void PlaceStairs(int q, int r, int level, int dir, ItemId item = ItemId.OakStairs)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.PlaceStairs(HostId, q, r, level, dir, item);
        else _net!.Send(new PlaceStairsMsg(q, r, level, (byte)dir, item).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Lie down to sleep on the cot in cell (q, r, level) (0.2.4).</summary>
    public void Sleep(int q, int r, int level)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.Sleep(HostId, q, r, level);
        else _net!.Send(new SleepMsg(q, r, level).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Fuel a Stone Kiln, take unlit fuel out of it, or switch its fuel (0.2.4).</summary>
    public void UseKiln(int q, int r, int level, KilnAction action)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.UseKiln(HostId, q, r, level, action);
        else _net!.Send(new KilnMsg(q, r, level, action).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Dead (0.2.4): come back at the cot you last slept on, or at the origin.</summary>
    public void Respawn(bool atCot)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Dead }) return;
        if (_host != null) _host.Respawn(HostId, atCot);
        else _net!.Send(new RespawnMsg(atCot).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Test aid (host only): drop dead on the spot.</summary>
    public void DebugDie()
    {
        if (_host == null || !_host.States.TryGetValue(HostId, out var s) || s.Mode == PlayerMode.Dead) return;
        PlayerSim.Die(ref s);
        _host.SetState(HostId, s);
    }

    /// <summary>Have I a cot to respawn at (the last one I slept on, still standing)?</summary>
    public bool HasSpawnCot => MyState is { HasSpawn: true };

    /// <summary>When the last night was slept away (session seconds), for the fade back in; negative before any.</summary>
    public double DawnAt { get; private set; } = -100;

    /// <summary>How many players are asleep, and how many there are, as last seen.</summary>
    public (int Asleep, int Players) SleepCount()
    {
        int asleep = 0, all = 0;
        foreach (var p in AllPlayers()) { all++; if (p.Mode == PlayerMode.Sleeping) asleep++; }
        return (asleep, all);
    }

    /// <summary>Lay Oak Floor over the area from cell (aq, ar, level) to tile (bq, br).</summary>
    public void PlaceFloor(int aq, int ar, int level, int bq, int br, int piece = 255, ItemId item = ItemId.OakFloor)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.PlaceFloor(HostId, aq, ar, level, bq, br, piece, item);
        else _net!.Send(new PlaceFloorMsg(aq, ar, level, bq, br, (byte)piece, item).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Put down what was dragged out from cell (aq, ar, level): platforms or ground as far as tile (bq, br), or blocks up or down to toLevel.</summary>
    public void PlaceDrag(ItemId item, bool high, int aq, int ar, int level, int bq, int br, int toLevel)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.PlaceDrag(HostId, item, high, aq, ar, level, bq, br, toLevel);
        else _net!.Send(new PlaceDragMsg(item, aq, ar, level, bq, br, toLevel, high).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Open or shut a door (or with take, chop it down), named by its home hex, direction and foot.</summary>
    public void UseDoor(Door d, bool take)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.UseDoor(HostId, d.Q, d.R, d.Level, d.Dir, take);
        else _net!.Send(new DoorMsg(d.Q, d.R, d.Level, d.Dir, take).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Craft a recipe, up to <paramref name="times"/> times over. The result arrives in the inventory when the host has checked it.</summary>
    public void Craft(Recipe recipe, int times = 1)
    {
        if (World == null) return;
        times = Math.Clamp(times, 1, ushort.MaxValue);
        _craftedAt = _now;
        Sfx.Play("craft", CraftVolume);
        if (_host != null) _host.Craft(HostId, recipe.Id, times);
        else _net!.Send(new CraftMsg(recipe.Id, (ushort)times).Encode(), DeliveryMethod.ReliableOrdered);
    }
}
