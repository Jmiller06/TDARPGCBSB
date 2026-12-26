using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// One big sheet that the game's small pictures are copied onto (0.5). The graphics card is sent a batch each time
/// the picture being drawn changes; with every tile, block and wall a picture of its own that was thousands of batches
/// a frame. Drawn from a shared sheet, the same pictures go out in a handful.
///
/// Nothing else changes: the art is still made and kept as separate pictures, and whoever draws asks
/// <see cref="Find"/> where a picture's copy is. A picture is copied the first time it is asked for, so it must not
/// be changed after that (none of the art is). Pictures drawn into (render targets) and very large ones stay as they are.
/// </summary>
public sealed class Atlas : IDisposable
{
    public const int PageSize = 2048;
    /// <summary>Pictures wider or taller than this are not worth the room.</summary>
    const int MaxSide = 512;
    /// <summary>Clear pixels kept round every copy, so a turned or scaled picture never picks up its neighbour.</summary>
    const int Pad = 1;

    public readonly record struct Spot(Texture2D Page, int X, int Y);

    sealed class Page
    {
        public Texture2D Sheet = null!;
        public readonly List<(int Y, int H, int X)> Shelves = new();
        public int NextY;
    }

    readonly GraphicsDevice _gd;
    readonly Dictionary<Texture2D, Spot> _spots = new();
    readonly HashSet<Texture2D> _left = new();
    readonly List<Page> _pages = new();
    Color[] _buf = new Color[64 * 64];

    public Atlas(GraphicsDevice gd) => _gd = gd;

    public int Pictures => _spots.Count;
    public int Pages => _pages.Count;

    /// <summary>Where this picture's copy is, copying it now if this is the first time. False for a picture that is left as it is.</summary>
    public bool Find(Texture2D tex, out Spot spot)
    {
        if (_spots.TryGetValue(tex, out spot)) return true;
        if (_left.Contains(tex)) return false;
        if (tex is RenderTarget2D || tex.IsDisposed || tex.Format != SurfaceFormat.Color || tex.Width > MaxSide || tex.Height > MaxSide)
        {
            _left.Add(tex);
            return false;
        }
        spot = Add(tex);
        _spots[tex] = spot;
        return true;
    }

    Spot Add(Texture2D tex)
    {
        int w = tex.Width + Pad * 2, h = tex.Height + Pad * 2;
        var (page, x, y) = Place(w, h);
        int n = tex.Width * tex.Height;
        if (_buf.Length < n) _buf = new Color[n];
        tex.GetData(_buf, 0, n);
        page.Sheet.SetData(0, new Rectangle(x + Pad, y + Pad, tex.Width, tex.Height), _buf, 0, n);
        // Reading a picture back leaves it as the card's current one without the device knowing: make it set its own again.
        _gd.Textures[0] = null;
        return new Spot(page.Sheet, x + Pad, y + Pad);
    }

    /// <summary>Shelves: rows as tall as the first picture put in them; a picture goes in the first row it fits without wasting much.</summary>
    (Page Page, int X, int Y) Place(int w, int h)
    {
        foreach (var page in _pages)
        {
            for (int i = 0; i < page.Shelves.Count; i++)
            {
                var s = page.Shelves[i];
                if (h > s.H || s.H > h + h / 4 + 2 || s.X + w > PageSize) continue;
                page.Shelves[i] = (s.Y, s.H, s.X + w);
                return (page, s.X, s.Y);
            }
            if (page.NextY + h <= PageSize)
            {
                int y = page.NextY;
                page.Shelves.Add((y, h, w));
                page.NextY += h;
                return (page, 0, y);
            }
        }
        var fresh = new Page { Sheet = new Texture2D(_gd, PageSize, PageSize) };
        fresh.Sheet.SetData(new Color[PageSize * PageSize]);
        _pages.Add(fresh);
        fresh.Shelves.Add((0, h, w));
        fresh.NextY = h;
        return (fresh, 0, 0);
    }

    public void Dispose()
    {
        foreach (var p in _pages) p.Sheet.Dispose();
        _pages.Clear();
        _spots.Clear();
        _left.Clear();
    }
}
