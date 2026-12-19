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
public enum DollMove { Stand, Walk, Run, Crouch, CrouchWalk, Swing }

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
    /// <summary>
    /// The body's bare arms (0.3.3), cut out of its own frames: drawn back over something worn on the top layer
    /// (a tunic), so the arms stay in front of it as they swing.
    /// </summary>
    const string BareArmsPiece = "_bare_arms";
    static readonly string[] DirNames = { "south", "east", "north", "west" };

    /// <summary>File names of the moves, as in &lt;piece&gt;_&lt;name&gt;_&lt;direction&gt;.png.</summary>
    static readonly string[] MoveNames = { "", "walk", "run", "crouch", "crouch_walk", "swing" };

    /// <summary>One piece facing one way: standing, and a strip of frames for each move it has art for.</summary>
    sealed record Sheet(Texture2D Stand, Texture2D?[] Moves)
    {
        public int Frame => Stand.Height;
        public Texture2D? Strip(DollMove m) => m == DollMove.Stand ? Stand : Moves[(int)m];
        /// <summary>Top row of the figure in each frame of each move (index 0 standing), for moving what is held with the body.</summary>
        public int[]?[] Tops = new int[]?[MoveNames.Length];
        /// <summary>The body only: where the neck is in each frame of each move, and the lowest row (0.3.3), for pinning gear on.</summary>
        public Anchor[]?[] Necks = new Anchor[]?[MoveNames.Length];
    }

    /// <summary>A point on the body to pin worn gear to: the middle of the neck, and the lowest row the body reaches.</summary>
    /// <summary>Where gear pins to in a body frame: the neck (shoulders' middle, just under the chin), the lowest row, and the top middle of the head.</summary>
    readonly record struct Anchor(Vector2 Neck, float Bottom, Vector2 Head);

    /// <summary>
    /// Gear drawn as its own sprite (0.3.3): one picture per direction on the standing body's canvas, plus strips of its
    /// own for walking and running with any number of frames. It is pinned to the body's neck each frame, and squashed
    /// from the neck down when the body is shorter (crouching), so it never has to be redrawn for each body frame.
    /// </summary>
    /// <remarks>Crouch strips (&lt;layer&gt;_crouch_ / _crouch_walk_) are the exception: drawn frame for frame on the crouching
    /// body's canvas and placed like the body, neither pinned nor squashed (Miller, 0.3.3: the cloak side on).</remarks>
    sealed record Gear(Texture2D Stand, Texture2D? Walk, Texture2D? Run, Texture2D? Crouch = null, Texture2D? CrouchWalk = null)
    {
        public int Frame => Stand.Height;
    }

    readonly Dictionary<(DollLayer Layer, string Piece), Gear?[]> _gear = new();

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
                    var sheet = new Sheet(stand, moves);
                    if (layer == DollLayer.Body)
                    {
                        int headRows = -1;   // measured standing (moves come after), then kept for every move
                        for (int m = 0; m < MoveNames.Length; m++)
                            if (sheet.Strip((DollMove)m) is { } t) { sheet.Tops[m] = TopRows(t, stand.Height); sheet.Necks[m] = NeckAnchors(t, stand.Height, ref headRows, faceOn: d == 0); }
                    }
                    sheets[d] = sheet;
                }
                _pieces[(layer, piece)] = sheets;
            }
        }

        LoadGear(artFolder, load);
        if (_pieces.TryGetValue((DollLayer.Body, BodyPiece), out var bodySheets)) MakeBareArms(gd, bodySheets);

        if (!_pieces.TryGetValue((DollLayer.Body, BodyPiece), out var body) || body[0] is not { } south) return;
        Ready = true;
        LoadSwingHands(Path.Combine(root, "body", BodyPiece + "_swing_hands.txt"));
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
    /// <param name="rotation">Turns the whole doll about its feet, clockwise in radians (falling over when dying, 0.2.4).</param>
    /// <param name="size">Drawn this many times its size (the Character panel shows it at 3, 0.3.3).</param>
    /// <param name="mirror">Flipped left for right about the feet (0.4.1: the south swing, so the right hand swings).</param>
    public void Draw(Painter sb, Vector2 feet, DollFacing facing, IReadOnlyDictionary<DollLayer, string>? worn, Color color, DollMove move = DollMove.Stand, float phase = 0f, float rotation = 0f, float size = 1f, bool mirror = false)
    {
        _fx = mirror ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
        int d = (int)facing;
        // Seen from behind, what hangs on the back is in front of everything else.
        // Crouched side on, the hunched back sticks out past where a cloak hangs: it drapes over the back instead,
        // still under the arms (Miller, 0.3.3: the cloak vanished in a side crouch).
        bool drapes = (facing is DollFacing.East or DollFacing.West) && (move is DollMove.Crouch or DollMove.CrouchWalk);
        if (facing != DollFacing.North && !drapes) DrawLayer(sb, feet, d, DollLayer.Back, worn, color, move, phase, rotation, size);
        for (var layer = DollLayer.Body; layer <= DollLayer.Head; layer++)
        {
            if (drapes && layer == DollLayer.Arms) DrawLayer(sb, feet, d, DollLayer.Back, worn, color, move, phase, rotation, size);
            DrawLayer(sb, feet, d, layer, worn, color, move, phase, rotation, size);
        }
        if (facing == DollFacing.North) DrawLayer(sb, feet, d, DollLayer.Back, worn, color, move, phase, rotation, size);
    }

    /// <summary>Mirrored or not, for the doll being drawn now.</summary>
    SpriteEffects _fx;

    /// <summary>How far down a crouch squashes a doll with no crouch art (its height times this).</summary>
    const float SquashCrouch = 0.62f;

    void DrawLayer(Painter sb, Vector2 feet, int d, DollLayer layer, IReadOnlyDictionary<DollLayer, string>? worn, Color color, DollMove move, float phase, float rotation = 0f, float size = 1f)
    {
        string? piece = layer == DollLayer.Body ? BodyPiece : worn != null && worn.TryGetValue(layer, out var w) ? w : null;
        // Something worn over the chest and nothing on the arms: the bare arms go back over it.
        if (layer == DollLayer.Arms && piece == null && worn != null && worn.ContainsKey(DollLayer.Top)) piece = BareArmsPiece;
        if (piece == null) return;
        if (_gear.TryGetValue((layer, piece), out var gear)) { DrawGear(sb, feet, d, gear[d], color, move, phase, rotation, size, squashes: layer < DollLayer.Hair); return; }
        if (!_pieces.TryGetValue((layer, piece), out var sheets) || sheets[d] is not { } sheet) return;
        var scale = Vector2.One;
        var strip = sheet.Strip(move);
        if (strip == null && move == DollMove.Run) strip = sheet.Strip(DollMove.Walk);
        if (strip == null && move == DollMove.Swing) strip = sheet.Stand;
        if (strip == null && move == DollMove.CrouchWalk) { move = DollMove.Crouch; strip = sheet.Strip(move); }
        if (strip == null && move == DollMove.Crouch) { strip = sheet.Stand; scale.Y = SquashCrouch; }
        strip ??= sheet.Stand;
        int frames = Math.Max(1, strip.Width / sheet.Frame);
        // Crouching still: the strip goes from standing down to crouched, so it holds on the last frame.
        int frame = move == DollMove.Crouch ? frames - 1 : Math.Clamp((int)(phase * frames), 0, frames - 1);
        sb.Draw(strip, feet, new Rectangle(frame * sheet.Frame, 0, sheet.Frame, sheet.Frame), color, rotation, Flipped(Feet, sheet.Frame), scale * size, _fx, 0);
    }

    /// <summary>
    /// Where the hand holding a tool is, against where it is standing still, for a move
    /// <paramref name="phase"/> of the way through. The body's own rise and fall comes from the
    /// art (how far its top moves from frame to frame); on top of that the arm swings with the
    /// stride, wider running, and is drawn up and through by a tool swing. X is toward the side
    /// the player faces on screen.
    /// </summary>
    /// <param name="other">The other hand (0.4.1): it swings the opposite way to the stride.</param>
    public Vector2 HandShift(DollFacing facing, DollMove move, float phase, bool other = false)
    {
        if (!_pieces.TryGetValue((DollLayer.Body, BodyPiece), out var body) || body[(int)facing] is not { } sheet) return Vector2.Zero;
        // Same fallbacks as drawing.
        if (sheet.Strip(move) == null && move == DollMove.Run) move = DollMove.Walk;
        if (sheet.Strip(move) == null && move == DollMove.CrouchWalk) move = DollMove.Crouch;
        float drop = 0f;
        if (sheet.Tops[(int)move] is { } tops && sheet.Tops[0] is { } stand)
        {
            int frames = tops.Length;
            int frame = move == DollMove.Crouch ? frames - 1 : Math.Clamp((int)(phase * frames), 0, frames - 1);
            drop = tops[frame] - stand[0];
            // Crouching the hands come down less than the head does: about two thirds.
            if (move is DollMove.Crouch or DollMove.CrouchWalk) drop *= 0.65f;
        }
        else if (move is DollMove.Crouch or DollMove.CrouchWalk) drop = sheet.Frame * (1f - SquashCrouch) * 0.5f;
        bool side = facing is DollFacing.East or DollFacing.West;
        float wave = MathF.Sin(phase * MathF.Tau) * (other ? -1f : 1f);
        var sway = move switch
        {
            // Side on, the arm swings fore and back; seen from the front or back it bobs a little.
            DollMove.Walk => side ? new Vector2(2.5f * wave, -MathF.Abs(wave)) : new Vector2(0, wave),
            DollMove.Run => side ? new Vector2(4f * wave, -2f - 1.5f * MathF.Abs(wave)) : new Vector2(0.5f * wave, -2f + 1.5f * wave),
            DollMove.CrouchWalk => side ? new Vector2(1.5f * wave, 0) : new Vector2(0, 0.5f * wave),
            // A swing: back and up, then down and through in front.
            DollMove.Swing => SwingPath(phase),
            _ => Vector2.Zero,
        };
        return new Vector2(sway.X, sway.Y + drop);
    }

    /// <summary>The fist in each frame of the swing strip, each way the doll faces, and whether it is behind the body there.</summary>
    readonly (Vector2 At, bool Behind)[]?[] _swingFists = new (Vector2, bool)[]?[4];

    void LoadSwingHands(string path)
    {
        if (!File.Exists(path)) return;
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            int colon = line.IndexOf(':');
            if (line.StartsWith('#') || colon < 0) continue;
            int d = Array.IndexOf(DirNames, line[..colon].Trim().ToLowerInvariant());
            if (d < 0) continue;
            var pts = new List<(Vector2, bool)>();
            foreach (var tok in line[(colon + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                bool behind = tok.EndsWith('*');
                var xy = tok.TrimEnd('*').Split(',');
                if (xy.Length == 2 && float.TryParse(xy[0], System.Globalization.CultureInfo.InvariantCulture, out var x)
                    && float.TryParse(xy[1], System.Globalization.CultureInfo.InvariantCulture, out var y))
                    pts.Add((new Vector2(x, y), behind));
            }
            if (pts.Count > 0) _swingFists[d] = pts.ToArray();
        }
    }

    /// <summary>
    /// Swinging with swing art: where the fist is against the feet, <paramref name="t"/> of the way
    /// through, and whether it is behind the body then. False when there is no swing art or no fist list.
    /// </summary>
    public bool SwingFist(DollFacing facing, float t, out Vector2 fromFeet, out bool behind)
    {
        fromFeet = Vector2.Zero; behind = false;
        if (!HasMove(DollMove.Swing) || _swingFists[(int)facing] is not { } fists) return false;
        int frame = Math.Clamp((int)(t * fists.Length), 0, fists.Length - 1);
        fromFeet = fists[frame].At + new Vector2(0.5f, 0.5f) - Feet;
        behind = fists[frame].Behind;
        return true;
    }

    static Vector2 SwingPath(float t)
    {
        // Wind up over the first third, strike through the rest.
        if (t < 0.33f) { float u = t / 0.33f; return new Vector2(-2f * u, -7f * u); }
        float v = (t - 0.33f) / 0.67f;
        return new Vector2(MathHelper.Lerp(-2f, 4f, v), MathHelper.Lerp(-7f, 3f, v));
    }

    /// <summary>
    /// The bare arms of every body frame: below the neck, the skin and the dark outline touching it. In a side view
    /// the arm is the skin over the shirt; from the front or back, the skin either side of it.
    /// </summary>
    void MakeBareArms(GraphicsDevice gd, Sheet?[] body)
    {
        var arms = new Sheet?[4];
        for (int d = 0; d < 4; d++)
        {
            if (body[d] is not { } sheet) continue;
            Texture2D? Cut(Texture2D? strip, Anchor[]? necks)
            {
                if (strip == null) return null;
                var src = new Color[strip.Width * strip.Height];
                strip.GetData(src);
                int w = strip.Width, h = strip.Height, frame = sheet.Frame;
                bool Skin(int x, int y)
                {
                    if (x < 0 || y < 0 || x >= w || y >= h) return false;
                    var c = src[y * w + x];
                    int lo = Math.Min(c.R, Math.Min(c.G, c.B)), hi = Math.Max(c.R, Math.Max(c.G, c.B));
                    return c.A > 40 && lo <= 150 && hi >= 70 && c.R > c.B + 20;   // warm, neither the white shirt nor the dark outline
                }
                // Not below the lowest row of the white shorts in each frame: what is bare there is legs, not arms.
                int n = Math.Max(1, w / frame);
                var lowest = new int[n];
                for (int f = 0; f < n; f++)
                {
                    lowest[f] = frame - 1;
                    for (int y = frame - 1; y >= 0 && lowest[f] == frame - 1; y--)
                        for (int x = f * frame; x < (f + 1) * frame; x++)
                            if (src[y * w + x] is { A: > 40 } c && Math.Min(c.R, Math.Min(c.G, c.B)) > 150) { lowest[f] = y; break; }
                }
                var dst = new Color[src.Length];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int f = x / frame;
                        float neckY = necks != null && f < necks.Length ? necks[f].Neck.Y : frame;
                        if (y < neckY + 1 || f < n && y > lowest[f] || src[y * w + x].A <= 40) continue;
                        bool dark = Math.Max(src[y * w + x].R, Math.Max(src[y * w + x].G, src[y * w + x].B)) < 70;
                        if (Skin(x, y) || dark && (Skin(x - 1, y) || Skin(x + 1, y) || Skin(x, y - 1) || Skin(x, y + 1))) dst[y * w + x] = src[y * w + x];
                    }
                var t = new Texture2D(gd, w, h);
                t.SetData(dst);
                _owned.Add(t);
                return t;
            }
            var stand = Cut(sheet.Stand, sheet.Necks[0])!;
            var moves = new Texture2D?[MoveNames.Length];
            for (int m = 1; m < MoveNames.Length; m++) moves[m] = Cut(sheet.Moves[m], sheet.Necks[m]);
            arms[d] = new Sheet(stand, moves);
        }
        _pieces[(DollLayer.Arms, BareArmsPiece)] = arms;
    }

    /// <summary>Gear from art/gear/&lt;piece&gt;/&lt;layer&gt;_&lt;direction&gt;.png, with &lt;layer&gt;_walk_ and &lt;layer&gt;_run_ strips if it has them.</summary>
    void LoadGear(string artFolder, Func<string, Texture2D?> load)
    {
        string root = Path.Combine(artFolder, "gear");
        if (!Directory.Exists(root)) return;
        foreach (var dir in Directory.GetDirectories(root))
        {
            string piece = Path.GetFileName(dir);
            foreach (DollLayer layer in Enum.GetValues<DollLayer>())
            {
                string name = layer.ToString().ToLowerInvariant();
                var sets = new Gear?[4];
                bool any = false;
                for (int d = 0; d < 4; d++)
                {
                    string rel = Path.Combine("gear", piece);
                    if (load(Path.Combine(rel, $"{name}_{DirNames[d]}.png")) is not { } stand) continue;
                    var walk = load(Path.Combine(rel, $"{name}_walk_{DirNames[d]}.png"));
                    var run = load(Path.Combine(rel, $"{name}_run_{DirNames[d]}.png"));
                    var crouch = load(Path.Combine(rel, $"{name}_crouch_{DirNames[d]}.png"));
                    var crouchWalk = load(Path.Combine(rel, $"{name}_crouch_walk_{DirNames[d]}.png"));
                    foreach (var t in new[] { stand, walk, run, crouch, crouchWalk }) if (t != null) _owned.Add(t);
                    sets[d] = new Gear(stand, walk, run, crouch, crouchWalk);
                    any = true;
                }
                if (any) _gear[(layer, piece)] = sets;
            }
        }
    }

    /// <summary>
    /// A piece of gear pinned to the body: its own picture moved with the neck of the body frame being drawn, and
    /// squashed from the neck down by as much as the body is shorter there than standing.
    /// </summary>
    /// <param name="squashes">False for what sits above the neck (a hat): the head keeps its size in a crouch.</param>
    void DrawGear(Painter sb, Vector2 feet, int d, Gear? gear, Color color, DollMove move, float phase, float rotation, float size, bool squashes = true)
    {
        if (gear == null || !_pieces.TryGetValue((DollLayer.Body, BodyPiece), out var body) || body[d] is not { } sheet) return;
        // Drawn for the crouch itself: placed exactly like the body frame.
        var own = move == DollMove.CrouchWalk ? gear.CrouchWalk ?? gear.Crouch : move == DollMove.Crouch ? gear.Crouch : null;
        if (own != null)
        {
            bool still = own == gear.Crouch;
            int n = Math.Max(1, own.Width / gear.Frame);
            int k = still ? n - 1 : Math.Clamp((int)(phase * n), 0, n - 1);
            sb.Draw(own, feet, new Rectangle(k * gear.Frame, 0, gear.Frame, gear.Frame), color, rotation, Flipped(Feet, gear.Frame), new Vector2(size, size), _fx, 0);
            return;
        }
        if (sheet.Necks[0] is not { } standNecks) return;
        var rest = standNecks[0];
        // Where the neck is in the body frame drawn now (with the same fallbacks the body uses).
        var bodyMove = move;
        if (sheet.Strip(bodyMove) == null && bodyMove == DollMove.Run) bodyMove = DollMove.Walk;
        if (sheet.Strip(bodyMove) == null && bodyMove == DollMove.CrouchWalk) bodyMove = DollMove.Crouch;
        var now = rest;
        float squash = 1f;
        if (sheet.Necks[(int)bodyMove] is { } necks)
        {
            int frame = bodyMove == DollMove.Crouch ? necks.Length - 1 : Math.Clamp((int)(phase * necks.Length), 0, necks.Length - 1);
            now = necks[frame];
        }
        else if (bodyMove is DollMove.Crouch or DollMove.CrouchWalk) { now = rest with { Neck = Feet + (rest.Neck - Feet) * SquashCrouch }; }
        float restLen = rest.Bottom - rest.Neck.Y, nowLen = now.Bottom - now.Neck.Y;
        if (squashes && restLen > 0 && nowLen < restLen) squash = Math.Max(0.4f, nowLen / restLen);

        // The gear's own flutter: walking or running plays its strips, at their own frame count.
        var strip = move is DollMove.Run ? gear.Run ?? gear.Walk : move is DollMove.Walk or DollMove.CrouchWalk ? gear.Walk : null;
        strip ??= gear.Stand;
        int frames = Math.Max(1, strip.Width / gear.Frame);
        int f = Math.Clamp((int)(phase * frames), 0, frames - 1);

        // What sits on the head (a hat) follows the head itself, which leans out over the knees in a side crouch.
        var pin = squashes ? now.Neck : rest.Neck + (now.Head - rest.Head);
        var offset = (pin - Feet) * size;
        if (_fx != SpriteEffects.None) offset.X = -offset.X;
        if (rotation != 0f) offset = Vector2.Transform(offset, Matrix.CreateRotationZ(rotation));
        sb.Draw(strip, feet + offset, new Rectangle(f * gear.Frame, 0, gear.Frame, gear.Frame), color, rotation, Flipped(rest.Neck, gear.Frame), new Vector2(size, size * squash), _fx, 0);
    }

    /// <summary>A draw origin, given in the unflipped picture, for the picture as it is drawn now: mirrored across its frame when flipped.</summary>
    Vector2 Flipped(Vector2 origin, int frame) => _fx == SpriteEffects.None ? origin : new Vector2(frame - origin.X, origin.Y);

    /// <summary>
    /// The neck in each frame: the narrowest row 6 to 12 rows under the top of the head, at the middle of the
    /// shoulders just under it; and the lowest row the figure reaches.
    /// </summary>
    static Anchor[] NeckAnchors(Texture2D tex, int frame, ref int headRows, bool faceOn = false)
    {
        var data = new Color[tex.Width * tex.Height];
        tex.GetData(data);
        int n = Math.Max(1, tex.Width / frame);
        var anchors = new Anchor[n];
        for (int f = 0; f < n; f++)
        {
            int Left(int y) { for (int x = 0; x < frame; x++) if (data[y * tex.Width + f * frame + x].A > 40) return x; return -1; }
            int Right(int y) { for (int x = frame - 1; x >= 0; x--) if (data[y * tex.Width + f * frame + x].A > 40) return x; return -1; }
            int top = -1, bottom = frame - 1;
            for (int y = 0; y < frame; y++) if (Left(y) >= 0) { if (top < 0) top = y; bottom = y; }
            if (top < 0) { anchors[f] = new Anchor(new Vector2(frame / 2f, frame / 2f), frame - 1, new Vector2(frame / 2f, 0)); continue; }
            // The head is the same size in every frame, so the neck is as far under the top as it is standing
            // (found once, from the first frame: the narrowest row 6 to 12 under the top). Looking for the narrowest
            // row in every frame goes wrong when the body folds up in a crouch.
            if (headRows < 0)
            {
                int neck0 = top + 9, narrowest = int.MaxValue;
                for (int y = top + 6; y <= Math.Min(top + 12, frame - 1); y++)
                {
                    if (Left(y) < 0) continue;
                    int w = Right(y) - Left(y);
                    if (w <= narrowest) { narrowest = w; neck0 = y; }
                }
                headRows = neck0 - top;
            }
            int neck = Math.Min(top + headRows, frame - 1);
            // Crouched, the head sinks into the shoulders and there is no narrow neck: the shoulders start at the
            // first row wider than the head (Miller, 0.3.3: a cloak left the shirt showing under the head).
            int headWidth = 0;
            float headX = 0; int headN = 0;
            for (int y = top; y <= Math.Min(top + 5, frame - 1); y++)
            {
                if (Left(y) < 0) continue;
                headWidth = Math.Max(headWidth, Right(y) - Left(y));
                headX += (Left(y) + Right(y) + 1) / 2f; headN++;
            }
            // Not facing you: there the chin is in front of the shoulders and a cloak's clasp must stay under it.
            for (int y = top + 5; !faceOn && y < neck; y++)
                if (Left(y) >= 0 && Right(y) - Left(y) > headWidth) { neck = y - 1; break; }
            int sy = Math.Min(neck + 2, frame - 1);
            float cx = Left(sy) >= 0 ? (Left(sy) + Right(sy) + 1) / 2f : frame / 2f;
            anchors[f] = new Anchor(new Vector2(cx, neck + 1), bottom + 1, new Vector2(headN > 0 ? headX / headN : cx, top));
        }
        return anchors;
    }

    static int[] TopRows(Texture2D tex, int frame)
    {
        var data = new Color[tex.Width * tex.Height];
        tex.GetData(data);
        int n = Math.Max(1, tex.Width / frame);
        var tops = new int[n];
        for (int f = 0; f < n; f++)
        {
            tops[f] = frame - 1;
            for (int y = 0; y < frame && tops[f] == frame - 1; y++)
                for (int x = f * frame; x < (f + 1) * frame; x++)
                    if (data[y * tex.Width + x].A > 40) { tops[f] = y; break; }
        }
        return tops;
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
