using System;
using System.IO;
using System.Text;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Driftlanders.Client;
/// <summary>
/// Test aids: the bots that play by themselves in scripted runs (--bot=chop,
/// build, dig) and the counters behind fake clicks and scripted crafting.
/// </summary>
public sealed partial class DriftGame
{
    bool _botWantsUse, _botJump, _building;
    double _lastFakeClick;
    int _fakeClicks;
    int _crafted;

    /// <summary>
    /// Test bot (--bot=dig): stands still and digs the hexes around it, one
    /// column at a time as deep as it can reach, with whichever tool fits.
    /// </summary>
    Vector2 DigBotMove(InventoryUi ui)
    {
        _botWantsUse = false;
        _placeTarget = null;
        if (_session?.World is not { } world || _session.MyState is not { Mode: PlayerMode.Walking } s) return Vector2.Zero;
        var (sq, sr) = Hex.FromPixel(s.X, s.Y);
        foreach (var c in Nearby(s))
        {
            if (Hex.Distance(c.Q, c.R, sq, sr) != 1) continue;
            int top = world.NaturalHeight(c.Q, c.R);
            if (top == IslandWorld.NoGround) continue;
            var pick = new Pick(c.Q, c.R, top - 1);
            foreach (var row in _session.MyInventory.Rows)
            {
                if (ItemCatalog.ToolOf(row.Id) is not (ToolKind.Shovel or ToolKind.Pickaxe) || !WouldActHere(row.Id, pick)) continue;
                ui.Toolbar.Selected = Math.Max(0, ui.Toolbar.SlotOf(row.Id));
                _placeTarget = pick;
                _botWantsUse = true;
                return Vector2.Zero;
            }
        }
        return Vector2.Zero;
    }

    /// <summary>
    /// Test bot (--bot=chop): walks to the nearest tree, chops it down, plants
    /// the acorn, and moves on. Returns a world-space move.
    /// </summary>
    Vector2 ChopBotMove(InventoryUi ui)
    {
        _botWantsUse = false;
        if (_session?.World is not { } world || _session.MyState is not { Mode: PlayerMode.Walking } s) return Vector2.Zero;
        var inv = _session.MyInventory;

        // Build bot: once it has a few logs, stack them around itself and hop about.
        if (_options.Bot == "build" && inv.Count(ItemId.OakLog) >= 1 && (inv.Count(ItemId.OakLog) >= 6 || _building))
        {
            _building = true;
            ui.Toolbar.Assign(2, ItemId.OakLog);
            ui.Toolbar.Selected = 2;
            _placeTarget = null;
            var (sq, sr) = Hex.FromPixel(s.X, s.Y);
            foreach (var c in Nearby(s))
            {
                int top = world.ColumnTop(c.Q, c.R);
                if (top == IslandWorld.NoGround) continue;
                // Build a beam off the side of a 3-high post, else stack posts.
                var side = new Pick(c.Q, c.R, 2, 0);
                if (world.Edits.BlockAt(c.Q, c.R, 2) != BlockKind.None && WouldActHere(ItemId.OakLog, side)) { _placeTarget = side; break; }
                var onTop = new Pick(c.Q, c.R, top - 1);
                if (Hex.Distance(c.Q, c.R, sq, sr) == 2 && (c.Q + c.R * 3) % 4 == 0 && top < 3 && WouldActHere(ItemId.OakLog, onTop))
                { _placeTarget = onTop; break; }
            }
            _botWantsUse = _placeTarget != null;
            _botJump = ((int)(_elapsed * 2)) % 3 == 0;
            return Vector2.Zero;
        }

        // Felled trees leave their logs and acorn on the ground: walk over them.
        Drop? nearest = null; float nearestD = 80f;
        foreach (var d in world.Drops.All)
        {
            float dist = Vector2.Distance(new Vector2(d.X, d.Y), new Vector2(s.X, s.Y));
            if (dist < nearestD && MathF.Abs(d.Z - s.Z) < 1f) { nearestD = dist; nearest = d; }
        }
        if (nearest is { } drop)
        {
            var to = new Vector2(drop.X - s.X, drop.Y - s.Y);
            return to.Length() < 0.5f ? Vector2.Zero : Vector2.Normalize(to);
        }

        if (inv.Has(ItemId.OakAcorn))
        {
            ui.Toolbar.Selected = Math.Max(0, ui.Toolbar.SlotOf(ItemId.OakAcorn));
            var (pq, pr) = ItemUse.PlantTile(s);
            if (world.CanPlantAt(pq, pr))
            { _botWantsUse = true; return Vector2.Zero; }
            return new Vector2(-s.FaceY, s.FaceX); // turn until there's room
        }

        ui.Toolbar.Selected = Math.Max(0, ui.Toolbar.SlotOf(ItemId.DriftersHatchet));
        if (ItemUse.ChopTarget(world, s) != null) { _botWantsUse = true; return Vector2.Zero; }

        var (tx, ty) = Hex.FromPixel(s.X, s.Y);
        Tree? best = null; float bestD = float.MaxValue;
        for (int y = ty - 12; y <= ty + 12; y++)
            for (int x = tx - 12; x <= tx + 12; x++)
                if (world.TreeAt(x, y) is { } t && world.IsGround(x - 1, y))
                {
                    float d = Vector2.Distance(new Vector2(t.X, t.Y), new Vector2(s.X, s.Y));
                    if (d < bestD) { bestD = d; best = t; }
                }
        if (best is not { } goal) return Vector2.Zero;
        // Approach from the west side of the trunk.
        var dir = new Vector2(goal.X - 10 - s.X, goal.Y - s.Y);
        if (dir.Length() < 2f) return new Vector2(1, 0);
        dir.Normalize();
        return dir;
    }

    /// <summary>
    /// Fight bot: walks up to the nearest Spork and swings at it, picks up what it drops, and eats
    /// Raw Spam when hurt.
    /// </summary>
    Vector2 FightBotMove(InventoryUi ui)
    {
        _botWantsUse = false;
        if (_session?.World is not { } world || _session.MyState is not { Mode: PlayerMode.Walking } s) return Vector2.Zero;
        var inv = _session.MyInventory;
        var me = new Vector2(s.X, s.Y);
        _placeTarget = null;
        if (s.Health < s.MaxHealth && inv.Has(ItemId.RawSpam)) _session.Consume(ItemId.RawSpam);
        ui.Toolbar.Selected = Math.Max(0, ui.Toolbar.SlotOf(inv.Has(ItemId.FeroAxe) ? ItemId.FeroAxe : ItemId.DriftersHatchet));

        Mob? target = null; float best = 400f;
        foreach (var m in world.Mobs.All)
        {
            float d = Vector2.Distance(new Vector2(m.X, m.Y), me);
            if (d < best) { best = d; target = m; }
        }
        if (target is { } mob)
        {
            var to = new Vector2(mob.X, mob.Y) - me;
            if (best < Mobs.AttackReach - 4f) { _botAim = Vector2.Normalize(to); _botWantsUse = true; return Vector2.Zero; }
            return Vector2.Normalize(to);
        }
        foreach (var d in world.Drops.All)
        {
            var to = new Vector2(d.X, d.Y) - me;
            if (to.Length() < 200f && to.Length() > 0.5f) return Vector2.Normalize(to);
        }
        return Vector2.Zero;
    }
}
