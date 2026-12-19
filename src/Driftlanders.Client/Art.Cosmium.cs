using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// Cosmium (Miller, 0.4.2): "a shimmering dark purple alloy that seems to contain twinkling stars", laid as platforms and
/// floor slices. The pieces are the stone ones in Cosmium: the colour comes from art/terrain/cosmium.png when it is there
/// (a tiling texture), else from a dark violet drawn here. Stars that twinkle are drawn over them each frame (see
/// <see cref="CosmiumStars"/>).
/// </summary>
public sealed partial class Art
{
    public Texture2D CosmiumPlatform = null!, CosmiumPlatformTop = null!, CosmiumPlatformEdge = null!;
    public Texture2D[] CosmiumFloorPieces = new Texture2D[12];

    /// <summary>Where twinkling stars may show on a Cosmium Platform's top, and on each floor slice: pixels of the picture.</summary>
    public Point[] CosmiumTopSpots = Array.Empty<Point>();
    public Point[][] CosmiumPieceSpots = new Point[12][];

    Color[,]? _cosmiumStone;
    static readonly Color CosmiumDeep = new(38, 22, 66), CosmiumSheen = new(104, 74, 158), CosmiumStar = new(236, 228, 255);

    void BuildCosmiumArt(GraphicsDevice gd)
    {
        _cosmiumStone = LoadPixels(System.IO.Path.Combine("terrain", "cosmium.png"));
        CosmiumPlatform = TryLoad("block_cosmium_platform.png") ?? Recosmium(gd, StonePlatform);
        (CosmiumPlatformTop, CosmiumPlatformEdge) = SplitDeck(gd, CosmiumPlatform);
        for (int k = 0; k < 12; k++)
        {
            CosmiumFloorPieces[k] = Recosmium(gd, StoneFloorPieces[k]);
            CosmiumPieceSpots[k] = StarSpots(CosmiumFloorPieces[k]);
        }
        CosmiumTopSpots = StarSpots(CosmiumPlatformTop);
        // Cosmium always looks fully lit, without lighting anything else (Miller, 0.4.3): its pictures have glow masks.
        foreach (var t in new[] { CosmiumPlatform, CosmiumPlatformTop, CosmiumPlatformEdge }.Concat(CosmiumFloorPieces))
            if (!_glowMasks.ContainsKey(t)) _glowMasks[t] = Silhouette(gd, t);
        Icons[ItemId.CosmiumPlatform] = TryLoad("icon_cosmium_platform.png") ?? Recosmium(gd, Icons[ItemId.StonePlatform], icon: true);
        Icons[ItemId.CosmiumFloor] = TryLoad("icon_cosmium_floor.png") ?? Recosmium(gd, Icons[ItemId.StoneFloor], icon: true);
        Icons[ItemId.CosmiumFloorA] = TryLoad("icon_cosmium_floor_a.png") ?? Recosmium(gd, Icons[ItemId.StoneFloorA], icon: true);
    }

    void DisposeCosmiumArt()
    {
        CosmiumPlatform.Dispose(); CosmiumPlatformTop.Dispose(); CosmiumPlatformEdge.Dispose();
        foreach (var t in CosmiumFloorPieces) t.Dispose();
        foreach (var m in _glowMasks.Values) m.Dispose();
        _glowMasks.Clear();
    }

    readonly Dictionary<Texture2D, Texture2D> _glowMasks = new();

    /// <summary>
    /// The glow mask of a picture, or null: the shape of a material that always looks fully lit (Cosmium, 0.4.3), in white.
    /// Where it shows, the night's darkness is lifted entirely; it casts no light of its own.
    /// </summary>
    public Texture2D? GlowMaskOf(Texture2D tex) => _glowMasks.TryGetValue(tex, out var m) ? m : null;

    static Texture2D Silhouette(GraphicsDevice gd, Texture2D tex)
    {
        var data = new Color[tex.Width * tex.Height];
        tex.GetData(data);
        for (int i = 0; i < data.Length; i++) data[i] = data[i].A > 0 ? new Color(data[i].A, data[i].A, data[i].A, data[i].A) : Color.Transparent;
        var mask = new Texture2D(gd, tex.Width, tex.Height);
        mask.SetData(data);
        return mask;
    }

    /// <summary>The Cosmium at (x, y) of the texture, tiled; or the colour drawn here when there is no texture.</summary>
    Color CosmiumAt(int x, int y)
    {
        if (_cosmiumStone is { } t)
        {
            int w = t.GetLength(0), h = t.GetLength(1);
            var c = t[((x % w) + w) % w, ((y % h) + h) % h];
            return new Color(c.R, c.G, c.B);
        }
        // Deep violet, clouded, with streaks of sheen running down to the right and a few fixed stars.
        float n = ValueNoise.Fbm(907, x / 6f, y / 6f, 3);
        var c2 = Color.Lerp(CosmiumDeep, new Color(64, 38, 104), n);
        float streak = MathF.Abs(((x * 0.5f + y + n * 6f) % 11f) - 5.5f);
        if (streak < 0.8f) c2 = Color.Lerp(c2, CosmiumSheen, 0.55f);
        if (Hash.Unit(911, x, y, 3) > 0.988f) c2 = CosmiumStar;
        return c2;
    }

    /// <summary>A stone picture in Cosmium: its shape and its light, the colour from <see cref="CosmiumAt"/>.</summary>
    Texture2D Recosmium(GraphicsDevice gd, Texture2D stone, bool icon = false)
    {
        var data = new Color[stone.Width * stone.Height];
        stone.GetData(data);
        float most = 1f;
        foreach (var c in data) if (c.A > 0) most = MathF.Max(most, (c.R + c.G + c.B) / 3f);
        for (int i = 0; i < data.Length; i++)
        {
            var c = data[i];
            if (c.A == 0) continue;
            float lum = (c.R + c.G + c.B) / 3f;
            if (lum < 40f) continue;   // ink
            int x = i % stone.Width, y = i / stone.Width;
            var a = CosmiumAt(x * (icon ? 2 : 1) + 5, y * (icon ? 2 : 1) + 9);
            bool star = a.R > 180 && a.G > 170;
            // An alloy, not flagstones: the stone's joints show only faintly.
            float light = star ? 1f : MathF.Min(1.15f, 1f - (1f - lum / most) * 0.6f + 0.06f);
            var lit = Shade(a, light);
            data[i] = new Color(lit.R, lit.G, lit.B, c.A);
        }
        var t = new Texture2D(gd, stone.Width, stone.Height);
        t.SetData(data);
        return t;
    }

    /// <summary>The pixels of a picture away from its edge, where a star can twinkle.</summary>
    static Point[] StarSpots(Texture2D picture)
    {
        var data = new Color[picture.Width * picture.Height];
        picture.GetData(data);
        bool Solid(int x, int y) => x >= 0 && y >= 0 && x < picture.Width && y < picture.Height && data[y * picture.Width + x].A > 200;
        var spots = new List<Point>();
        for (int y = 0; y < picture.Height; y++)
            for (int x = 0; x < picture.Width; x++)
                if (Solid(x, y) && Solid(x - 1, y) && Solid(x + 1, y) && Solid(x, y - 1) && Solid(x, y + 1)) spots.Add(new Point(x, y));
        return spots.ToArray();
    }

    /// <summary>How many twinkling stars a Cosmium Platform's top shows at once, and a floor slice.</summary>
    public const int CosmiumTopStars = 5, CosmiumPieceStars = 1;

    /// <summary>
    /// The twinkling stars on a piece of Cosmium at <paramref name="at"/> (Miller, 0.4.2): each star comes and goes on its
    /// own slow beat, at a spot fixed by the piece's place and the beat it is on, so it shows up somewhere new each time.
    /// </summary>
    public IEnumerable<(Point Spot, float Bright)> CosmiumStars(Point[] spots, int count, int seed, double now)
    {
        if (spots.Length == 0) yield break;
        for (int i = 0; i < count; i++)
        {
            float period = 1.6f + Hash.Unit(seed, i, 0, 41) * 1.8f;
            double phase = now / period + Hash.Unit(seed, i, 1, 42);
            int beat = (int)Math.Floor(phase);
            float t = (float)(phase - beat);
            float bright = MathF.Max(0f, MathF.Sin(t * MathF.PI * 2f - MathF.PI / 2f) * 0.5f + 0.5f);
            bright = bright * bright;
            if (bright < 0.08f) continue;
            int pick = (int)(Hash.Mix(seed, i, beat, 43) % (uint)spots.Length);
            yield return (spots[pick], bright);
        }
    }
}
