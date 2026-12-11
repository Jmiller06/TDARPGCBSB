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

/// <summary>What the doll is doing, each its own strip of frames: &lt;piece&gt;_&lt;move&gt;_&lt;direction&gt;.png (standing has no move name).</summary>
public enum DollMove { Stand, Walk, Run, Crouch, CrouchWalk }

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

    /// <summary>File names of the moves, as in &lt;piece&gt;_&lt;name&gt;_&lt;direction&gt;.png.</summary>
    static readonly string[] MoveNames = { "", "walk", "run", "crouch", "crouch_walk" };

    /// <summary>One piece facing one way: standing, and a strip of frames for each move it has art for.</summary>
    sealed record Sheet(Texture2D Stand, Texture2D?[] Moves)
    {
        public int Frame => Stand.Height;
        public Texture2D? Strip(DollMove m) => m == DollMove.Stand ? Stand : Moves[(int)m];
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
                string piece = name[..^"_south.png".Length];
                if (Array.Exists(MoveNames, m => m.Length > 0 && piece.EndsWith("_" + m, StringComparison.Ordinal))) continue;   // a move's strip, not a piece
                var sheets = new Sheet?[4];
                for (int d = 0; d < 4; d++)
                {
                    string rel = Path.Combine("player", layer.ToString().ToLowerInvariant());
                    var stand = load(Path.Combine(rel, $"{piece}_{DirNames[d]}.png"));
                    if (stand == null) continue;
                    _owned.Add(stand);
                    var moves = new Texture2D?[MoveNames.Length];
                    for (int m = 1; m < MoveNames.Length; m++)
                        if ((moves[m] = load(Path.Combine(rel, $"{piece}_{MoveNames[m]}_{DirNames[d]}.png"))) is { } strip) _owned.Add(strip);
                    sheets[d] = new Sheet(stand, moves);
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

    /// <summary>Does the body have its own art for this move (facing south)? Without it a stand-in is drawn.</summary>
    public bool HasMove(DollMove move) =>
        _pieces.TryGetValue((DollLayer.Body, BodyPiece), out var body) && body[0] is { } s && s.Strip(move) != null;

    /// <summary>
    /// Draws the body and what is worn over it with the feet at <paramref name="feet"/>, doing
    /// <paramref name="move"/>, <paramref name="phase"/> of the way through its frames (0 to 1).
    /// A piece with no art for the move falls back: running to walking, crouch-walking to
    /// crouching, crouching to standing squashed down; walking to standing.
    /// </summary>
    public void Draw(SpriteBatch sb, Vector2 feet, DollFacing facing, IReadOnlyDictionary<DollLayer, string>? worn, Color color, DollMove move = DollMove.Stand, float phase = 0f)
    {
        int d = (int)facing;
        // Seen from behind, what hangs on the back is in front of everything else.
        if (facing != DollFacing.North) DrawLayer(sb, feet, d, DollLayer.Back, worn, color, move, phase);
        for (var layer = DollLayer.Body; layer <= DollLayer.Head; layer++) DrawLayer(sb, feet, d, layer, worn, color, move, phase);
        if (facing == DollFacing.North) DrawLayer(sb, feet, d, DollLayer.Back, worn, color, move, phase);
    }

    /// <summary>How far down a crouch squashes a doll with no crouch art (its height times this).</summary>
    const float SquashCrouch = 0.62f;

    void DrawLayer(SpriteBatch sb, Vector2 feet, int d, DollLayer layer, IReadOnlyDictionary<DollLayer, string>? worn, Color color, DollMove move, float phase)
    {
        string? piece = layer == DollLayer.Body ? BodyPiece : worn != null && worn.TryGetValue(layer, out var w) ? w : null;
        if (piece == null || !_pieces.TryGetValue((layer, piece), out var sheets) || sheets[d] is not { } sheet) return;
        var scale = Vector2.One;
        var strip = sheet.Strip(move);
        if (strip == null && move == DollMove.Run) strip = sheet.Strip(DollMove.Walk);
        if (strip == null && move == DollMove.CrouchWalk) { move = DollMove.Crouch; strip = sheet.Strip(move); }
        if (strip == null && move == DollMove.Crouch) { strip = sheet.Stand; scale.Y = SquashCrouch; }
        strip ??= sheet.Stand;
        int frames = Math.Max(1, strip.Width / sheet.Frame);
        // Crouching still: the strip goes from standing down to crouched, so it holds on the last frame.
        int frame = move == DollMove.Crouch ? frames - 1 : Math.Clamp((int)(phase * frames), 0, frames - 1);
        sb.Draw(strip, feet, new Rectangle(frame * sheet.Frame, 0, sheet.Frame, sheet.Frame), color, 0, Feet, scale, SpriteEffects.None, 0);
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
