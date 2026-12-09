using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>Which way a player's doll looks. West has its own art (it is not East mirrored).</summary>
public enum DollFacing { South, East, North, West }

/// <summary>
/// The layers of the player doll, in the order they are drawn when the player
/// faces the camera: the body first, then what is worn over it. Each layer
/// holds at most one piece at a time.
/// </summary>
public enum DollLayer { Back, Body, Bottoms, Shoes, Top, Waist, Arms, Hands, Shoulders, Hair, Head }

/// <summary>
/// The player drawn as a paper doll: a base body with pieces of equipment
/// layered over it. Every piece is drawn on the same canvas as the body, so a
/// piece lines up just by being drawn at the same spot.
///
/// Art lives in art/player/&lt;layer&gt;/ as &lt;piece&gt;_&lt;direction&gt;.png
/// (south, east, north, west), for example art/player/body/base_south.png.
/// A file may hold several frames side by side, each as wide as it is tall;
/// then it is an animation and &lt;piece&gt;_walk_&lt;direction&gt;.png is the walk.
/// </summary>
public sealed class PlayerDoll : IDisposable
{
    public const string BodyPiece = "base";
    static readonly string[] DirNames = { "south", "east", "north", "west" };

    /// <summary>One piece facing one way: standing, and walking if it has frames for it.</summary>
    sealed record Sheet(Texture2D Stand, Texture2D? Walk)
    {
        public int Frame => Stand.Height;
        public int WalkFrames => Walk == null ? 0 : Walk.Width / Walk.Height;
    }

    readonly Dictionary<(DollLayer Layer, string Piece), Sheet?[]> _pieces = new();
    readonly List<Texture2D> _owned = new();

    /// <summary>The body was found on disk, so the doll can be drawn at all.</summary>
    public bool Ready { get; }
    /// <summary>Where the feet are on the canvas: the spot that goes on the player's position.</summary>
    public Vector2 Feet { get; }
    /// <summary>The body's shape facing each way, all white, for outlines.</summary>
    public Texture2D?[] Masks { get; } = new Texture2D?[4];

    public PlayerDoll(GraphicsDevice gd, string artFolder, Func<string, Texture2D?> load)
    {
        string root = Path.Combine(artFolder, "player");
        if (!Directory.Exists(root)) return;
        foreach (DollLayer layer in Enum.GetValues<DollLayer>())
        {
            string dir = Path.Combine(root, layer.ToString().ToLowerInvariant());
            if (!Directory.Exists(dir)) continue;
            foreach (var file in Directory.GetFiles(dir, "*_south.png"))
            {
                string name = Path.GetFileName(file);
                if (name.EndsWith("_walk_south.png", StringComparison.Ordinal)) continue;
                string piece = name[..^"_south.png".Length];
                var sheets = new Sheet?[4];
                for (int d = 0; d < 4; d++)
                {
                    string rel = Path.Combine("player", layer.ToString().ToLowerInvariant());
                    var stand = load(Path.Combine(rel, $"{piece}_{DirNames[d]}.png"));
                    if (stand == null) continue;
                    var walk = load(Path.Combine(rel, $"{piece}_walk_{DirNames[d]}.png"));
                    _owned.Add(stand);
                    if (walk != null) _owned.Add(walk);
                    sheets[d] = new Sheet(stand, walk);
                }
                _pieces[(layer, piece)] = sheets;
            }
        }

        if (!_pieces.TryGetValue((DollLayer.Body, BodyPiece), out var body) || body[0] is not { } south) return;
        Ready = true;
        Feet = new Vector2(south.Frame / 2f, LowestRow(south.Stand, south.Frame) + 1);
        for (int d = 0; d < 4; d++)
            if (body[d] is { } s) _owned.Add(Masks[d] = MakeMask(gd, s.Stand, s.Frame));
    }

    public static DollFacing FacingOf(Vector2 faceOnScreen)
    {
        if (MathF.Abs(faceOnScreen.X) > MathF.Abs(faceOnScreen.Y) + 0.001f)
            return faceOnScreen.X < 0 ? DollFacing.West : DollFacing.East;
        return faceOnScreen.Y < -0.001f ? DollFacing.North : DollFacing.South;
    }

    public bool Has(DollLayer layer, string piece) => _pieces.ContainsKey((layer, piece));

    /// <summary>
    /// Draws the body and what is worn over it with the feet at <paramref name="feet"/>.
    /// <paramref name="walk"/> is how far through a walk cycle the player is (0 to 1), or negative when standing.
    /// </summary>
    public void Draw(SpriteBatch sb, Vector2 feet, DollFacing facing, IReadOnlyDictionary<DollLayer, string>? worn, Color color, float walk = -1f)
    {
        int d = (int)facing;
        // Seen from behind, what hangs on the back is in front of everything else.
        if (facing != DollFacing.North) DrawLayer(sb, feet, d, DollLayer.Back, worn, color, walk);
        for (var layer = DollLayer.Body; layer <= DollLayer.Head; layer++) DrawLayer(sb, feet, d, layer, worn, color, walk);
        if (facing == DollFacing.North) DrawLayer(sb, feet, d, DollLayer.Back, worn, color, walk);
    }

    void DrawLayer(SpriteBatch sb, Vector2 feet, int d, DollLayer layer, IReadOnlyDictionary<DollLayer, string>? worn, Color color, float walk)
    {
        string? piece = layer == DollLayer.Body ? BodyPiece : worn != null && worn.TryGetValue(layer, out var w) ? w : null;
        if (piece == null || !_pieces.TryGetValue((layer, piece), out var sheets) || sheets[d] is not { } sheet) return;
        if (walk >= 0f && sheet.Walk is { } strip)
        {
            int frame = Math.Min((int)(walk * sheet.WalkFrames), sheet.WalkFrames - 1);
            sb.Draw(strip, feet, new Rectangle(frame * sheet.Frame, 0, sheet.Frame, sheet.Frame), color, 0, Feet, 1f, SpriteEffects.None, 0);
        }
        else sb.Draw(sheet.Stand, feet, new Rectangle(0, 0, sheet.Frame, sheet.Frame), color, 0, Feet, 1f, SpriteEffects.None, 0);
    }

    static int LowestRow(Texture2D tex, int frame)
    {
        var data = new Color[tex.Width * tex.Height];
        tex.GetData(data);
        for (int y = frame - 1; y >= 0; y--)
            for (int x = 0; x < frame; x++)
                if (data[y * tex.Width + x].A > 40) return y;
        return frame - 1;
    }

    static Texture2D MakeMask(GraphicsDevice gd, Texture2D tex, int frame)
    {
        var src = new Color[tex.Width * tex.Height];
        tex.GetData(src);
        var data = new Color[frame * frame];
        for (int y = 0; y < frame; y++)
            for (int x = 0; x < frame; x++)
                data[y * frame + x] = src[y * tex.Width + x].A > 40 ? Color.White : Color.Transparent;
        var mask = new Texture2D(gd, frame, frame);
        mask.SetData(data);
        return mask;
    }

    public void Dispose()
    {
        foreach (var t in _owned) t.Dispose();
    }
}
