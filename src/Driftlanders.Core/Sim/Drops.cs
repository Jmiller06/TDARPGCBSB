using System;
using System.Collections.Generic;
using System.IO;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>An item lying in the world. Position is in world pixels, Z in levels.</summary>
public struct Drop
{
    public int Id;
    public ItemId Item;
    public int Count;
    public float X, Y, Z, VZ;
    /// <summary>Seconds since it appeared. It can't be picked up for the first PickupDelay.</summary>
    public float Age;
    public bool Resting;
}

/// <summary>
/// Items lying in the world, waiting to be picked up. The host owns the real
/// list and sends it whole whenever a drop appears or is taken; in between,
/// every machine runs the same Step so drops fall and slide the same way.
/// Only the host hands items to players.
/// </summary>
public sealed class Drops
{
    /// <summary>A fresh drop can't be picked up for this long, so you see it land.</summary>
    public const float PickupDelay = 0.5f;
    /// <summary>Within this distance (world px, about a hex) a drop slides to the player.</summary>
    public const float MagnetRange = 20f;
    /// <summary>Within this distance it goes into the inventory.</summary>
    public const float PickupRange = 6f;
    public const float MagnetSpeed = 110f;
    /// <summary>Oldest drops vanish past this many, so the list can't grow without end.</summary>
    public const int MaxDrops = 600;

    readonly List<Drop> _list = new();
    int _nextId = 1;

    public IReadOnlyList<Drop> All => _list;

    /// <summary>Goes up when a drop appears or goes away (not when one moves).</summary>
    public int Version { get; private set; }

    /// <summary>Returns the new drop's id (0 when nothing was dropped).</summary>
    public int Spawn(ItemId item, int count, float x, float y, float z, float vz = 0f)
    {
        if (count <= 0 || !ItemCatalog.Exists(item)) return 0;
        if (_list.Count >= MaxDrops) _list.RemoveAt(0);
        _list.Add(new Drop { Id = _nextId++, Item = item, Count = count, X = x, Y = y, Z = z, VZ = vz });
        Version++;
        return _nextId - 1;
    }

    /// <summary>The drop with that id, if it still lies there.</summary>
    public Drop? Find(int id)
    {
        foreach (var d in _list) if (d.Id == id) return d;
        return null;
    }

    /// <summary>Host: a drop is gone without anyone picking it up (a Spork ate it). False if it was no longer there.</summary>
    public bool Take(int id)
    {
        int i = _list.FindIndex(d => d.Id == id);
        if (i < 0) return false;
        _list.RemoveAt(i);
        Version++;
        return true;
    }

    /// <summary>Can this player reach a drop at this height? From a block below their feet to just over their head.</summary>
    static bool HeightInReach(in PlayerState s, float z) => z >= s.Z - 1.2f && z <= s.Z + s.Height + 0.5f;

    /// <summary>
    /// One tick: drops fall to the floor under them (or hang in the air where
    /// there is none: nothing is lost to the sky), and slide to a player who
    /// comes close.
    /// </summary>
    /// <param name="onPickup">Host only: called with (peer, item, count) as a drop is taken. Null on clients, which only animate.</param>
    public void Step(IslandWorld world, float dt, IEnumerable<KeyValuePair<int, PlayerState>> players, Action<int, ItemId, int>? onPickup)
    {
        for (int i = _list.Count - 1; i >= 0; i--)
        {
            var d = _list[i];
            d.Age += dt;

            // The nearest player close enough to draw it in.
            int peer = 0; PlayerState target = default; float best = MagnetRange;
            if (d.Age >= PickupDelay)
                foreach (var (id, s) in players)
                {
                    if (s.Mode != PlayerMode.Walking || !HeightInReach(s, d.Z)) continue;
                    float dist = MathF.Sqrt((s.X - d.X) * (s.X - d.X) + (s.Y - d.Y) * (s.Y - d.Y));
                    if (dist < best) { best = dist; peer = id; target = s; }
                }

            if (peer != 0)
            {
                if (best <= PickupRange && onPickup != null)
                {
                    _list.RemoveAt(i);
                    Version++;
                    onPickup(peer, d.Item, d.Count);
                    continue;
                }
                if (best > 0.01f)
                {
                    float move = MathF.Min(best, MagnetSpeed * dt) / best;
                    d.X += (target.X - d.X) * move;
                    d.Y += (target.Y - d.Y) * move;
                }
                d.Z += (target.Z + 0.5f - d.Z) * MathF.Min(1f, 10f * dt);
                d.VZ = 0; d.Resting = false;
            }
            else
            {
                // Up to a level of "step up" pops a drop out of a block placed on top of it.
                int floor = world.FloorBelowAtPixel(d.X, d.Y, d.Z, 1f);
                if (floor == IslandWorld.NoGround) { d.VZ = 0; d.Resting = true; }
                else if (d.Z < floor) { d.Z = floor; d.VZ = 0; d.Resting = true; }
                else if (d.Z > floor || d.VZ > 0)
                {
                    d.VZ -= SimConfig.Gravity * dt;
                    d.Z += d.VZ * dt;
                    d.Resting = false;
                    if (d.Z <= floor) { d.Z = floor; d.VZ = 0; d.Resting = true; }
                }
                else d.Resting = true;
            }
            _list[i] = d;
        }
    }

    public byte[] Encode()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((ushort)_list.Count);
        foreach (var d in _list)
        {
            w.Write(d.Id); w.Write((byte)d.Item); w.Write(d.Count);
            w.Write(d.X); w.Write(d.Y); w.Write(d.Z); w.Write(d.VZ); w.Write(d.Age); w.Write(d.Resting);
        }
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Client: replace the list with the host's. False (and no change) if the data is malformed.</summary>
    public bool Decode(byte[] data)
    {
        try
        {
            using var r = new BinaryReader(new MemoryStream(data));
            int n = r.ReadUInt16();
            var list = new List<Drop>(n);
            for (int i = 0; i < n; i++)
            {
                var d = new Drop
                {
                    Id = r.ReadInt32(), Item = (ItemId)r.ReadByte(), Count = r.ReadInt32(),
                    X = r.ReadSingle(), Y = r.ReadSingle(), Z = r.ReadSingle(), VZ = r.ReadSingle(),
                    Age = r.ReadSingle(), Resting = r.ReadBoolean(),
                };
                if (ItemCatalog.Exists(d.Item) && d.Count > 0) list.Add(d);
            }
            _list.Clear();
            _list.AddRange(list);
            Version++;
            return true;
        }
        catch (EndOfStreamException) { return false; }
    }
}
