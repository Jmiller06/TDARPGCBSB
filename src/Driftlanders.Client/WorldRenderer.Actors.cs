using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;
/// <summary>Things that stand on the ground: players, trees, saplings, dropped items; and picking a tree with the mouse.</summary>
public sealed partial class WorldRenderer
{
    static readonly Color[] Palette =
    {
        new(240, 240, 245), new(120, 180, 255), new(255, 140, 120), new(140, 230, 140),
        new(250, 210, 100), new(210, 140, 250), new(110, 225, 220), new(255, 170, 210),
    };
    public static Color PlayerColor(int index) => Palette[((index % Palette.Length) + Palette.Length) % Palette.Length];

    void DrawActor(Painter sb, Actor a, float darkness)
    {
        if (a.Player is { } p) DrawPlayer(sb, p, darkness);
        else if (a.Tree is { } t) DrawTree(sb, t, a.Depth);
        else if (a.Drop is { } drop) DrawDrop(sb, drop);
        else if (a.Mob is { } mob) DrawMob(sb, mob);
        else if (a.Wall is { } wall) DrawWallPiece(sb, wall);
        else if (a.Sprite is { } sprite) { sb.Cell(a.Level, a.Depth); sb.Draw(sprite.Tex, sprite.At, sprite.Color); Note(sprite.Tex, sprite.At, null, sprite.Color, a.Tag); }
        else if (a.Sapling is { } sp)
        {
            var b = Iso.HexCenter(sp.Q, sp.R) - new Vector2(0, _tiles.NaturalHeight(sp.Q, sp.R) * Art.LevelPx);
            sb.Stand(a.Depth, Iso.HexCenter(sp.Q, sp.R).Y, _tiles.NaturalHeight(sp.Q, sp.R));
            var young = _art.SaplingOf(_world.Edits.TreeKindAt(sp.Q, sp.R));
            sb.Draw(young, new Vector2(MathF.Round(b.X) - young.Width / 2, MathF.Round(b.Y) - young.Height + 1), Color.White);
        }
    }

    public const float BabyScale = 0.6f;
    /// <summary>A boar is drawn this much bigger than a sow (0.3.3).</summary>
    public const float MaleScale = 1.15f;
    /// <summary>The Spork a click would feed (its id), or 0.</summary>
    public int FeedTarget;

    /// <summary>The quest star over each NPC for the player watching (0.5.2): by the kind of creature the NPC is. Set by the game.</summary>
    public readonly Dictionary<MobKind, Driftlanders.Core.Quests.QuestCategory> NpcMarks = new();
    /// <summary>The Spork under the mouse, with a Grub Root in hand, that is still waiting to breed again (0.3.3): its wait shows where the heart would be.</summary>
    public int RestTarget;

    /// <summary>How big a Spork is drawn.</summary>
    public static float SporkScale(Spork s) => s.Baby ? BabyScale : s.Male ? MaleScale : 1f;

    /// <summary>
    /// How long a Spork must still wait before it will breed again, over it where the heart would be (Miller, 0.3.3):
    /// a little pie of eight slices, full at the start of the wait (12 minutes) and a slice gone every 90 seconds.
    /// Drawn over the finished world in view pixels, like names.
    /// </summary>
    void DrawBreedWait(SpriteBatch sb)
    {
        if (RestTarget == 0) return;
        foreach (var v in Mobs)
        {
            if (v.Mob.Id != RestTarget || v.Mob is not Spork s || s.RestDays <= 0f) continue;
            int slices = Math.Clamp((int)MathF.Ceiling(s.RestDays * (float)SimConfig.DayLengthSeconds / BreedSliceSeconds - 0.001f), 1, 8);
            var pie = WaitPie(sb.GraphicsDevice, slices);
            var ground = Iso.ToScreen(v.WorldPos.X, v.WorldPos.Y);
            var feet = WorldToView(new Vector2(ground.X, ground.Y - v.Z * Art.LevelPx));
            float lift = (MathF.Round(13f * SporkScale(s)) + 9) * Zoom;
            int scale = Math.Max(1, (int)MathF.Round(Zoom));
            var at = new Vector2(MathF.Round(feet.X - pie.Width * scale / 2f), MathF.Round(feet.Y - lift - 2));
            sb.Draw(pie, at, null, Color.White, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
        }
    }

    /// <summary>Real seconds a slice of the wait pie stands for: eight of them make the half day (12 minutes).</summary>
    const float BreedSliceSeconds = 90f;
    readonly Texture2D?[] _waitPies = new Texture2D?[9];

    /// <summary>The wait pie with this many slices left, clockwise from the top, the rest dark.</summary>
    Texture2D WaitPie(GraphicsDevice gd, int slices)
    {
        if (_waitPies[slices] is { } known) return known;
        const int size = 13;
        var px = new Color[size * size];
        float c = (size - 1) / 2f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x - c, dy = y - c, d = MathF.Sqrt(dx * dx + dy * dy);
                if (d > c + 0.5f) continue;
                if (d > c - 0.6f) { px[y * size + x] = new Color(26, 14, 20); continue; }   // the rim
                float angle = MathF.Atan2(dx, -dy);
                if (angle < 0) angle += MathF.PI * 2f;
                int slice = (int)(angle / (MathF.PI / 4f)) % 8;
                // Thin lines between the slices, so the eight read.
                float off = angle % (MathF.PI / 4f);
                if (d > 0.8f && MathF.Min(off, MathF.PI / 4f - off) * d < 0.45f) { px[y * size + x] = new Color(26, 14, 20); continue; }
                px[y * size + x] = slice < slices ? new Color(244, 120, 150) : new Color(70, 40, 52) * 0.85f;
            }
        var t = new Texture2D(gd, size, size);
        t.SetData(px);
        return _waitPies[slices] = t;
    }

    /// <summary>
    /// The Spork drawn under a point of the view, if any passes <paramref name="ok"/>: the nearest whose body the
    /// point is on (a box about its picture).
    /// </summary>
    public int SporkAt(Vector2 view, Func<Spork, bool> ok) => MobAt(view, m => m is Spork s && ok(s));

    /// <summary>The creature drawn under a point of the view, if any passes <paramref name="ok"/> (0.3.3: a swing goes at it).</summary>
    public int MobAt(Vector2 view, Func<Mob, bool> ok)
    {
        int best = 0;
        float bestDist = float.MaxValue;
        foreach (var v in Mobs)
        {
            if (!ok(v.Mob)) continue;
            float scale = (v.Mob is Spork spork ? SporkScale(spork) : 1f) * Zoom;
            var ground = Iso.ToScreen(v.WorldPos.X, v.WorldPos.Y);
            var feet = WorldToView(new Vector2(ground.X, ground.Y - v.Z * Art.LevelPx - v.Air));
            float dx = view.X - feet.X, dy = view.Y - (feet.Y - 8f * scale);
            if (MathF.Abs(dx) > 14f * scale || MathF.Abs(dy) > 11f * scale) continue;
            float d = dx * dx + dy * dy;
            if (d < bestDist) { bestDist = d; best = v.Mob.Id; }
        }
        return best;
    }

    /// <summary>A creature: placed in the draw order where it stands, then drawn by the view of its kind (see Views/).</summary>
    void DrawMob(Painter sb, MobVisual v)
    {
        var ground = Iso.ToScreen(v.WorldPos.X, v.WorldPos.Y);
        var feet = new Vector2(MathF.Round(ground.X), MathF.Round(ground.Y - v.Z * Art.LevelPx));
        if (sb.Recording) sb.Stand(Iso.Depth(v.WorldPos.X, v.WorldPos.Y), ground.Y, v.Z);
        _mobViews.Of(v.Mob).Draw(sb, v, feet);
    }

    /// <summary>
    /// A weapon's swing through the air: a short bright streak sweeping round in front of the player,
    /// from one side of where they aim to the other. It lies flat on the ground plane at about waist height.
    /// </summary>
    void DrawSlash(Painter sb, Vector2 feet, float t, float angle)
    {
        const int Steps = 26;
        const float Reach = 18f, Half = 1.15f;
        // The streak's head runs ahead; a tail most of the arc long fades out behind it. It is a
        // crescent: thick and bright at the head, thinning to nothing.
        float head = MathHelper.Lerp(-Half, Half, MathF.Min(1f, t * 1.5f));
        float fade = 1f - MathF.Max(0f, t - 0.55f) / 0.45f;
        // It sweeps top to bottom on screen, like the chop: aimed to the left (west), that is the other way round.
        float turn = Iso.ToScreen(MathF.Cos(angle), MathF.Sin(angle)).X < 0f ? -1f : 1f;
        for (int i = 0; i < Steps; i++)
        {
            float back = i / (float)(Steps - 1);
            float a = head - back * Half * 1.6f;
            if (a < -Half) break;
            int size = back < 0.25f ? 3 : back < 0.6f ? 2 : 1;
            for (int ring = 0; ring < 2; ring++)
            {
                var world = new Vector2(MathF.Cos(angle + a * turn), MathF.Sin(angle + a * turn)) * (Reach - ring * 3f * (1f - back));
                var at = feet + Iso.ToScreen(world.X, world.Y) + new Vector2(0, -9);
                var color = ring == 0 ? new Color(255, 252, 235) : new Color(190, 215, 235);
                sb.Draw(_art.Pixel, new Rectangle((int)MathF.Round(at.X) - size / 2, (int)MathF.Round(at.Y) - size / 2, size, size), color * ((1f - back * 0.8f) * fade));
            }
        }
    }

    /// <summary>An item lying in the world: its icon at half size, bobbing a little, over a small shadow.</summary>
    void DrawDrop(Painter sb, Drop d)
    {
        if (!_art.Icons.TryGetValue(d.Item, out var icon)) return;
        var ground = Iso.ToScreen(d.X, d.Y);
        int floor = _world.FloorBelowAtPixel(d.X, d.Y, d.Z + 0.01f);
        if (floor != IslandWorld.NoGround)
        {
            float shrink = Math.Clamp(0.6f - (d.Z - floor) * 0.15f, 0.3f, 0.6f);
            if (sb.Recording) sb.Stand(Iso.Depth(d.X, d.Y), ground.Y, floor);   // its shadow lies on the floor under it
            sb.Draw(_art.Shadow, new Vector2(MathF.Round(ground.X), MathF.Round(ground.Y - floor * Art.LevelPx)), null,
                Color.White * 0.8f, 0, new Vector2(7, 3), shrink, SpriteEffects.None, 0);
        }
        float bob = d.Resting ? MathF.Round(MathF.Sin((float)Now * 3f + d.Id * 1.7f)) : 0f;
        var pos = new Vector2(MathF.Round(ground.X), MathF.Round(ground.Y - d.Z * Art.LevelPx) - 2 + bob);
        // Just dropped: can't be picked up yet, so it blinks in.
        float alpha = d.Age < Drops.PickupDelay ? 0.75f : 1f;
        if (sb.Recording) sb.Stand(Iso.Depth(d.X, d.Y), ground.Y, d.Z);
        sb.Draw(icon, pos, null, Color.White * alpha, 0, new Vector2(icon.Width / 2f, icon.Height), 0.5f, SpriteEffects.None, 0);
    }

    static readonly Vector2[] OutlineSteps = { new(-1, 0), new(1, 0), new(0, -1), new(0, 1) };
    /// <summary>
    /// The tree whose picture is under a point on screen (view pixels), among the
    /// hexes given; the one nearest the camera if several overlap.
    /// </summary>
    public (int Q, int R)? PickTree(Vector2 viewPoint, IEnumerable<(int Q, int R)> columns)
    {
        var p = Vector2.Transform(viewPoint, Matrix.Invert(CameraMatrix()));
        (int, int)? best = null;
        float bestDepth = float.MinValue;
        foreach (var (q, r) in columns)
        {
            if (_tiles.TreeAt(q, r) is not { } t) continue;
            var tex = _art.Oaks[Art.TreeIndex(t)];
            var b = Iso.ToScreen(t.X, t.Y) - new Vector2(0, _tiles.NaturalHeight(q, r) * Art.LevelPx);
            int x = (int)MathF.Floor(p.X - (MathF.Round(b.X) - tex.Width / 2f)), y = (int)MathF.Floor(p.Y - (MathF.Round(b.Y) - (tex.Height - 2)));
            if (x < 0 || y < 0 || x >= tex.Width || y >= tex.Height) continue;
            if ((Hash.Mix(_world.Seed, q, r, 24) & 1) != 0) x = tex.Width - 1 - x;   // drawn mirrored
            float depth = Iso.Depth(t.X, t.Y);
            if (!_art.OakSolid[Art.TreeIndex(t)][y * tex.Width + x] || depth <= bestDepth) continue;
            best = (q, r); bestDepth = depth;
        }
        return best;
    }

    void DrawTree(Painter sb, Tree t, float depth)
    {
        var tex = _art.Oaks[Art.TreeIndex(t)];
        var b = Iso.ToScreen(t.X, t.Y) - new Vector2(0, _tiles.NaturalHeight(t.Q, t.R) * Art.LevelPx);
        var pos = new Vector2(MathF.Round(b.X), MathF.Round(b.Y));
        if (sb.Recording) sb.Stand(depth, Iso.ToScreen(t.X, t.Y).Y, _tiles.NaturalHeight(t.Q, t.R));
        sb.Draw(_art.TreeShadow, pos - new Vector2(14, 5), Color.White);
        if (ShakeUntil != null && ShakeUntil.TryGetValue((t.Q, t.R), out var until) && Now < until)
            pos.X += MathF.Round(MathF.Sin((float)Now * 60f) * 1.5f);

        // See-through when the canopy hides someone standing behind it.
        var rect = new Rectangle((int)pos.X - tex.Width / 2, (int)pos.Y - tex.Height + 2, tex.Width, tex.Height - 4);
        float alpha = 1f;
        // Standing on ground that's been cut away to show what's under it: fade with it.
        int under = _tiles.NaturalHeight(t.Q, t.R) - 1;
        if (_under.Ghost.Contains((t.Q, t.R, under))) alpha = 0f;
        else foreach (var (ps, pd, _) in _playerScreens)
        {
            if (pd >= depth) continue; // they're in front
            if (rect.Contains((int)ps.X, (int)ps.Y - 10)) { alpha = 0.45f; break; }
        }
        // Mirror some trees so groves don't look stamped.
        var fx = (Hash.Mix(_world.Seed, t.Q, t.R, 24) & 1) == 0 ? SpriteEffects.None : SpriteEffects.FlipHorizontally;
        var origin = new Vector2(tex.Width / 2f, tex.Height - 2);
        if (TreeTarget is { } tt && tt.Q == t.Q && tt.R == t.R)
        {
            // Selected: its shape in the selection colour, a pixel out each way, shows as an outline round it.
            alpha = 1f;
            var mask = _art.OakMasks[Art.TreeIndex(t)];
            foreach (var off in OutlineSteps) sb.Draw(mask, pos + off, null, tt.Color, 0, origin, 1f, fx, 0);
        }
        sb.Draw(tex, pos, null, Color.White * alpha, 0, origin, 1f, fx, 0);
        Note(tex, pos - origin, null, Color.White * alpha, new SeenTag(Seen.Tree, t.Q, t.R, 0), fx == SpriteEffects.FlipHorizontally);
    }

    static readonly RasterizerState ClipState = new() { ScissorTestEnable = true, CullMode = CullMode.None };

    /// <summary>How far out from the body's middle the lantern hangs, in pixels, on the side away from the tool.</summary>
    const float LanternOut = 6f;

    /// <summary>How far down the hands (held tool, lantern) go when crouched, in pixels.</summary>
    const float CrouchDrop = 6f;

    /// <summary>
    /// Where each hand is in the standing picture, each way the doll faces (South, East, North, West), in the
    /// 36-pixel frame, and whether it is in front of the body or behind it (0.4.1). The main hand is the player's
    /// right: on screen left facing south, right facing north, in front facing east, behind facing west.
    /// The off hand is the left, the opposite each time.
    /// </summary>
    static readonly (Vector2 Right, bool RightFront, Vector2 Left, bool LeftFront)[] HandSpots =
    {
        (new(13, 23), true,  new(22, 23), true),    // South
        (new(17, 24), true,  new(19, 23), false),   // East
        (new(23, 23), false, new(12, 23), false),   // North
        (new(16, 23), false, new(18, 24), true),    // West
    };

    /// <summary>
    /// The player's body doing <paramref name="move"/> (<paramref name="phase"/> of the way through it),
    /// with <paramref name="item"/> in the main (right) hand and <paramref name="off"/> in the off (left) hand,
    /// each drawn behind the body or in front of it as that hand is (0.4.1). <paramref name="swing"/> is how
    /// far through a swing of the main hand they are, or negative. Gives back which way the picture faces;
    /// in <paramref name="hands"/> the feet moved as the main hand moves (for the slash), and where each
    /// hand's grip is.
    /// </summary>
    SpriteEffects DrawBody(Painter sb, Vector2 pos, Vector2 faceScreen, DollMove move, float phase, float swing, ItemId item, ItemId off, Color skin, Color tint, float alpha,
        out Vector2 hands, out Vector2 mainHand, out Vector2 offHand, IReadOnlyDictionary<DollLayer, string>? worn = null)
    {
        bool crouched = move is DollMove.Crouch or DollMove.CrouchWalk;
        bool swinging = swing >= 0f;
        if (!_art.Doll.Ready)
        {
            // No doll art: the old one-piece figure, the tool on the side it faces, the off hand on the other.
            var ofx = faceScreen.X < -0.001f ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
            float s = ofx == SpriteEffects.FlipHorizontally ? -1 : 1;
            sb.Draw(_art.Player, pos, null, tint * alpha, 0, new Vector2(8, 23), new Vector2(1f, crouched ? 0.6f : 1f), ofx, 0);
            hands = pos + new Vector2(0, crouched ? CrouchDrop : 0);
            mainHand = hands + new Vector2(s * 4, -10);
            offHand = hands + new Vector2(-s * LanternOut, -7);
            DrawHandItem(sb, offHand, s > 0, off, -1f, alpha);
            DrawHandItem(sb, mainHand, s < 0, item, swing, alpha);
            return ofx;
        }

        var facing = PlayerDoll.FacingOf(faceScreen);
        var spot = HandSpots[(int)facing];
        Vector2 FromFeet(Vector2 at) => at + new Vector2(0.5f, 0.5f) - _art.Doll.Feet;
        // The main hand's tool leans out on its own side of the body (or ahead side on); the off hand's is its mirror.
        bool mainFlip = facing is DollFacing.South or DollFacing.West;
        // ...except facing east, where the off hand's item is drawn the right way round (Miller, 0.4.1).
        bool offFlip = facing != DollFacing.East && !mainFlip;
        // A swing plays its own arm animation where there is art for the right arm. Facing south the art swings
        // the arm on the viewer's right, the player's left, so it is drawn mirrored; facing west it swings the
        // near arm, the left, so there the right hand swings the tool behind the body on the standing picture.
        bool swingArt = swinging && !crouched && _art.Doll.HasMove(DollMove.Swing) && facing != DollFacing.West;
        bool mirror = swingArt && facing == DollFacing.South;
        Vector2? fist = null;
        bool fistBehind = false;
        if (swingArt && _art.Doll.SwingFist(facing, swing, out var at, out fistBehind))
        {
            if (mirror) at.X = -at.X;
            fist = new Vector2(MathF.Round(pos.X + at.X), MathF.Round(pos.Y + at.Y));
        }
        else swingArt = false;
        // Each hand moves with the body, up and down, and against the stride: the two arms swing opposite ways.
        float ahead = facing == DollFacing.West ? -1f : 1f;   // HandShift's X is toward the way the player faces
        var mShift = _art.Doll.HandShift(facing, move, phase);
        if (swinging && !crouched && fist == null) mShift += _art.Doll.HandShift(facing, DollMove.Swing, swing);
        var oShift = _art.Doll.HandShift(facing, move, phase, other: true);
        mShift.X *= ahead; oShift.X *= ahead;
        static Vector2 Snap(Vector2 v) => new(MathF.Round(v.X), MathF.Round(v.Y));
        hands = pos + Snap(mShift);
        mainHand = fist ?? Snap(pos + FromFeet(spot.Right) + mShift);
        offHand = Snap(pos + FromFeet(spot.Left) + oShift);
        bool mainFront = fist != null ? !fistBehind : spot.RightFront;

        // What is in a hand behind the body first, then the body, then what is in a hand in front of it.
        if (!spot.LeftFront) DrawHandItem(sb, offHand, offFlip, off, -1f, alpha);
        if (!mainFront) DrawHandItem(sb, mainHand, mainFlip, item, swing, alpha);
        _art.Doll.Draw(sb, pos, facing, worn, skin * alpha, swingArt ? DollMove.Swing : move, swingArt ? swing : phase, mirror: mirror);
        if (spot.LeftFront) DrawHandItem(sb, offHand, offFlip, off, -1f, alpha);
        if (mainFront) DrawHandItem(sb, mainHand, mainFlip, item, swing, alpha);
        return facing == DollFacing.West ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
    }

    /// <summary>
    /// What a hand holds, with its grip (the end of the handle, the foot of a torch) at <paramref name="hand"/>:
    /// a tool angled out, or swinging along the arc; hand equipment upright at its full size; anything else small.
    /// <paramref name="flip"/> mirrors it, leaning the other way.
    /// </summary>
    void DrawHandItem(Painter sb, Vector2 hand, bool flip, ItemId item, float swing, float alpha)
    {
        if (item == ItemId.None || !_art.Icons.TryGetValue(item, out var icon)) return;
        var fx = flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
        float side = flip ? -1 : 1;
        bool swinging = swing >= 0f;
        var (grip, _) = _art.GripOf(item);
        var origin = flip ? new Vector2(icon.Width - grip.X, grip.Y) : grip;   // the origin is in the unflipped picture
        if (ItemCatalog.ToolOf(item) != ToolKind.None)
        {
            float angle = side * (swinging ? MathHelper.Lerp(-1.4f, 1.1f, swing) : -0.35f);
            sb.Draw(icon, hand, null, Color.White * alpha, angle, origin, 1f, fx, 0);   // full size (Miller, 0.4.1)
            return;
        }
        // Using it pushes it forward a little.
        float reach = swinging ? MathF.Round(MathF.Sin(swing * MathF.PI) * 3f) : 0f;
        if (ItemCatalog.Find(item) is { IsHandEquipment: true })
            sb.Draw(icon, hand + new Vector2(side * reach, 0), null, Color.White * alpha, 0f, origin, 1f, fx, 0);
        else
            sb.Draw(icon, hand + new Vector2(side * reach, 1), null, Color.White * alpha, 0f, new Vector2(icon.Width / 2f, icon.Height), 0.4f, fx, 0);
    }

    /// <summary>Where a torch held with its grip at <paramref name="hand"/> burns: a little under its top.</summary>
    Vector2 FlameAt(Vector2 hand)
    {
        var (grip, top) = _art.GripOf(ItemId.Torch);
        return hand - new Vector2(0, grip.Y - top - 2);
    }

    /// <summary>
    /// Test aid (--doll-sheet): every move, facing and step of it in a grid, holding <paramref name="item"/>,
    /// on a plain ground colour, with the view's top left at <paramref name="origin"/>.
    /// </summary>
    public void DrawDollSheet(SpriteBatch batch, Vector2 origin, ItemId item, IReadOnlyDictionary<DollLayer, string>? worn = null, ItemId off = ItemId.None)
    {
        var sb = _paint.Direct(batch);
        var faces = new[] { new Vector2(0, 1), new Vector2(1, 0), new Vector2(0, -1), new Vector2(-1, 0) };
        var moves = new[] { DollMove.Stand, DollMove.Walk, DollMove.Run, DollMove.Crouch, DollMove.CrouchWalk, DollMove.Swing };
        const int Cols = 8, CellW = 26, CellH = 30;
        int row = 0;
        foreach (var m in moves)
            for (int f = 0; f < 4; f++, row++)
                for (int c = 0; c < Cols; c++)
                {
                    var feet = origin + new Vector2(14 + c * CellW, 28 + (row % 12) * CellH) + new Vector2(row >= 12 ? Cols * CellW + 10 : 0, 0);
                    float t = c / (float)Cols;
                    DrawBody(sb, feet, faces[f], m == DollMove.Swing ? DollMove.Stand : m, m == DollMove.Swing ? 0f : t, m == DollMove.Swing ? t : -1f, item, off, Color.White, Color.White, 1f, out _, out _, out _, worn);
                }
    }

    /// <param name="again">Drawn a second time over the selection outline: no shadow, no light.</param>
    void DrawPlayer(Painter sb, PlayerVisual p, float darkness, bool again = false, float alpha = 1f)
    {
        var ground = Iso.ToScreen(p.WorldPos.X, p.WorldPos.Y);
        var feet = ground - new Vector2(0, p.State.Z * Art.LevelPx);
        float row = Iso.Depth(p.WorldPos.X, p.WorldPos.Y);
        if (sb.Recording) sb.Stand(row, ground.Y, p.State.Z);
        // Asleep (0.2.4): lying on their back along the cot, drawn over it.
        if (p.State.Mode == PlayerMode.Sleeping && PlayerSim.CotUnder(_world, p.State) is { } cot)
        {
            var at = Iso.HexCenter(cot.Q, cot.R) - new Vector2(0, cot.Level * Art.LevelPx) - Art.FurnitureAnchor;
            if (sb.Recording) sb.Stand(Iso.HalfRowOf(cot.Q, cot.R) + 0.01f, Iso.HexCenter(cot.Q, cot.R).Y, cot.Level);   // on the cot, just after it
            sb.Draw(_art.Sleepers[cot.Axis], at, (again ? Color.White * 0.5f : Color.White) * alpha);
            return;
        }
        if (p.State.Mode == PlayerMode.Dead) { DrawDead(sb, p, feet, ground, again, alpha); return; }
        if (p.State.Mode == PlayerMode.Falling)
        {
            float t = p.State.FallTime;
            feet.Y += 300f * t * t;   // drop away into the clouds
            if (sb.Recording) sb.Stand(row, ground.Y, p.State.Z - 300f * t * t / Art.LevelPx);   // ...really falling: lower and lower in the order too
            alpha = Math.Clamp(1f - t / SimConfig.FallDuration, 0f, 1f);
        }
        else
        {
            // Shadow on whatever is underneath, which shows how high a jump is.
            int floor = _world.FloorBelowAtPixel(p.WorldPos.X, p.WorldPos.Y, p.State.Z, SimConfig.StepUp);
            if (floor != IslandWorld.NoGround && !again)
            {
                float sy = ground.Y - floor * Art.LevelPx;
                float shrink = Math.Clamp(1f - (p.State.Z - floor) * 0.25f, 0.5f, 1f);
                if (sb.Recording) sb.Stand(row, ground.Y, floor);   // the shadow lies on the floor under them
                sb.Draw(_art.Shadow, new Vector2(MathF.Round(ground.X), MathF.Round(sy)), null, Color.White * shrink, 0, new Vector2(7, 3), shrink, SpriteEffects.None, 0);
                if (sb.Recording) sb.Stand(row, ground.Y, p.State.Z);
            }
        }

        var faceScreen = Iso.ToScreen(p.State.FaceX, p.State.FaceY);
        var pos = new Vector2(MathF.Round(feet.X), MathF.Round(feet.Y));
        var st = p.State;
        var move = st.Crouched ? (p.Walk >= 0f ? DollMove.CrouchWalk : DollMove.Crouch)
            : p.Walk < 0f ? DollMove.Stand : st.Sprinting ? DollMove.Run : DollMove.Walk;
        // Just lost health: a red flash that fades back.
        var skin = p.Hurt >= 0f && !again ? Color.Lerp(new Color(255, 70, 70), Color.White, p.Hurt) : Color.White;
        // The main hand (0.4.1): what is picked on the toolbar, or with nothing picked, what is equipped there.
        var mainItem = p.Held != ItemId.None ? p.Held : p.Hands.Main;
        var swingItem = p.Swing >= 0f && p.SwingItem != ItemId.None ? p.SwingItem : mainItem;
        if (p.Swing >= 0f && swingItem == ItemId.None) swingItem = ItemId.DriftersHatchet;
        // The off hand shows its item while left Alt is held, or always if it is hand equipment such as a torch (0.4.1).
        var off = p.Hands.Off;
        bool offShown = st.Mode == PlayerMode.Walking && off != ItemId.None && (p.Hands.OffOut || ItemCatalog.Find(off) is { IsHandEquipment: true });
        DrawBody(sb, pos, faceScreen, move, MathF.Max(p.Walk, 0f), p.Swing, st.Mode == PlayerMode.Walking ? swingItem : ItemId.None, offShown ? off : ItemId.None,
            skin, p.Tint, alpha, out pos, out var mainAt, out var offAt, p.Worn);

        if (p.Slash >= 0f && p.State.Mode == PlayerMode.Walking && !again) DrawSlash(sb, pos, p.Slash, p.SlashAngle);

        // No lantern and no light of your own any more (Miller, 0.4.1): a torch in either hand lights the way.
        if (st.Mode != PlayerMode.Walking) return;
        if (darkness > 0.05f && alpha > 0.05f && !again)
        {
            Vector2? flame = off == ItemId.Torch ? FlameAt(offAt) : mainItem == ItemId.Torch ? FlameAt(mainAt) : null;
            if (flame is { } at) _lights.Add(new LightSource(WorldToView(at), 0f, p.WorldPos.X, p.WorldPos.Y, p.State.Z + LightHeight, Carried: true));
        }
    }

    /// <summary>Seconds a dying player sways on their feet, then takes to topple, then bounces (0.2.4).</summary>
    public const float SwoonSeconds = 0.8f, ToppleSeconds = 0.32f, SettleSeconds = 0.18f;

    /// <summary>
    /// Dead (Miller, 0.2.4): they swoon, swaying and sagging on their feet, then pitch over and lie face down,
    /// seen from behind, with nothing in their hands.
    /// </summary>
    void DrawDead(Painter sb, PlayerVisual p, Vector2 feet, Vector2 ground, bool again, float alpha)
    {
        float t = p.State.FallTime;
        var faceScreen = Iso.ToScreen(p.State.FaceX, p.State.FaceY);
        float side = faceScreen.X < -0.001f ? -1f : 1f;   // they go over toward the side they face
        float rotation, sink = 0f;
        DollFacing facing;
        if (t < SwoonSeconds)
        {
            // Swoon: a growing, unsteady sway, knees going.
            float u = t / SwoonSeconds;
            rotation = side * 0.16f * u * MathF.Sin(u * MathF.PI * 2.6f);
            sink = MathF.Round(u * 2f);
            facing = PlayerDoll.FacingOf(faceScreen);
        }
        else
        {
            // Over they go, faster and faster, face down: from here on we see their back.
            float u = Math.Clamp((t - SwoonSeconds) / ToppleSeconds, 0f, 1f);
            rotation = side * MathF.PI / 2f * u * u;
            float b = (t - SwoonSeconds - ToppleSeconds) / SettleSeconds;
            if (b > 0f && b < 1f) sink = -MathF.Round(2f * MathF.Sin(b * MathF.PI));   // a small bounce as they hit the ground
            facing = u < 0.35f ? PlayerDoll.FacingOf(faceScreen) : DollFacing.North;
        }
        if (!again)
        {
            // A shadow that stretches out under them as they go down.
            float lie = Math.Clamp(MathF.Abs(rotation) / (MathF.PI / 2f), 0f, 1f);
            var at = new Vector2(MathF.Round(ground.X + side * 11f * lie), MathF.Round(feet.Y));
            sb.Draw(_art.Shadow, at, null, Color.White, 0, new Vector2(7, 3), new Vector2(1f + 1.2f * lie, 1f), SpriteEffects.None, 0);
        }
        var pos = new Vector2(MathF.Round(feet.X), MathF.Round(feet.Y + sink));
        // Lying on the ground the body rests on its side, a few pixels above the feet's line.
        pos.Y -= MathF.Round(3f * Math.Clamp(MathF.Abs(rotation) / (MathF.PI / 2f), 0f, 1f));
        var color = (again ? Color.White * 0.5f : Color.White) * alpha;
        if (_art.Doll.Ready) _art.Doll.Draw(sb, pos, facing, p.Worn, color, DollMove.Stand, 0f, rotation);
        else sb.Draw(_art.Player, pos, null, p.Tint * alpha, rotation, new Vector2(8, 23), 1f, side < 0 ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
    }
}
