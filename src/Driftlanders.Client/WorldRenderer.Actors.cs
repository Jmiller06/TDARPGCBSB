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
            sb.Draw(_art.Sapling, new Vector2(MathF.Round(b.X) - _art.Sapling.Width / 2, MathF.Round(b.Y) - _art.Sapling.Height + 1), Color.White);
        }
    }

    public const float BabyScale = 0.6f;
    /// <summary>The Spork a click would feed (its id), or 0.</summary>
    public int FeedTarget;

    /// <summary>
    /// The Spork drawn under a point of the view, if any passes <paramref name="ok"/>: the nearest whose body the
    /// point is on (a box about its picture).
    /// </summary>
    public int SporkAt(Vector2 view, Func<Mob, bool> ok)
    {
        int best = 0;
        float bestDist = float.MaxValue;
        foreach (var v in Mobs)
        {
            if (v.Mob.Kind != MobKind.Spork || !ok(v.Mob)) continue;
            float scale = (v.Mob.Baby ? BabyScale : 1f) * Zoom;
            var ground = Iso.ToScreen(v.WorldPos.X, v.WorldPos.Y);
            var feet = WorldToView(new Vector2(ground.X, ground.Y - v.Z * Art.LevelPx));
            float dx = view.X - feet.X, dy = view.Y - (feet.Y - 8f * scale);
            if (MathF.Abs(dx) > 14f * scale || MathF.Abs(dy) > 11f * scale) continue;
            float d = dx * dx + dy * dy;
            if (d < bestDist) { bestDist = d; best = v.Mob.Id; }
        }
        return best;
    }

    /// <summary>A creature: its shadow, then the frame for what it is doing and which way it faces. It flashes white when hit.</summary>
    void DrawMob(Painter sb, MobVisual v)
    {
        var m = v.Mob;
        var ground = Iso.ToScreen(v.WorldPos.X, v.WorldPos.Y);
        var feet = new Vector2(MathF.Round(ground.X), MathF.Round(ground.Y - v.Z * Art.LevelPx));
        if (sb.Recording) sb.Stand(Iso.Depth(v.WorldPos.X, v.WorldPos.Y), ground.Y, v.Z);
        if (m.Kind == MobKind.DoomDropper) { DrawDoomDropper(sb, v, feet); return; }
        // A baby is the same Spork drawn small (Miller, 0.2.4).
        float scale = m.Baby ? BabyScale : 1f;
        sb.Draw(_art.Shadow, feet, null, Color.White * 0.9f, 0, new Vector2(7, 3), scale, SpriteEffects.None, 0);
        var facing = PlayerDoll.FacingOf(Iso.ToScreen(m.FaceX, m.FaceY));
        var sprites = _art.Spork;
        // Legs follow the ground covered; rooting runs on the clock (offset per creature so a clump is not in step).
        // One standing over a Grub Root it turned up snuffles at it; one following or courting walks only while it moves.
        bool rooting = m.Act == MobAct.Root || m.Act == MobAct.Eye && v.Walked <= 0f;
        float phase = rooting ? (float)((Now * 1.6 + m.Id * 0.37) % 1.0)
            : m.Act is MobAct.Wander or MobAct.Flee or MobAct.Strike || m.Act is MobAct.Follow or MobAct.Court or MobAct.Eye && v.Walked > 0f ? v.Walked / (MobSprites.Stride * scale) % 1f : -1f;
        sprites.Draw(sb, feet, facing, rooting ? MobPose.Root : phase >= 0 ? MobPose.Walk : MobPose.Stand, MathF.Max(phase, 0f), Color.White, scale);
        if (m.Hurt < 0.12f) sprites.DrawFlash(sb, feet, facing, Color.White * 0.8f, scale);
        // A heart over one in mating mode; the outline of one over the Spork a held Grub Root would go to.
        var over = feet - new Vector2(3, MathF.Round(13f * scale) + 9 + MathF.Round(MathF.Sin((float)Now * 4f + m.Id)));
        if (m.Love > 0f) sb.Draw(_art.Heart, over, Color.White);
        else if (m.Id == FeedTarget) sb.Draw(_art.HeartOutline, over, Color.White * 0.8f);
    }

    /// <summary>
    /// A Doom Dropper: its shadow on the ground under it, faint while it is far up and darkening as it comes down,
    /// the stone skull itself that much higher, and stars going round its head while it sits dazed.
    /// </summary>
    readonly Dictionary<int, float> _doomAir = new();

    void DrawDoomDropper(Painter sb, MobVisual v, Vector2 feet)
    {
        var m = v.Mob;
        if (m.Act != MobAct.Plunge)
        {
            float near = 1f - Math.Clamp(v.Air / Driftlanders.Core.Sim.Mobs.DoomFallHeight, 0f, 1f);
            float dark = 0.12f + 0.88f * near * near;
            float wide = 1.6f - 0.4f * near;   // a wide soft patch from high up, tightening as it nears
            sb.Draw(_art.Shadow, feet, null, Color.White * dark, 0, new Vector2(7, 3), new Vector2(2.2f * wide, 1.8f * wide), SpriteEffects.None, 0);
        }
        var at = feet - new Vector2(0, MathF.Round(v.Air));
        var facing = PlayerDoll.FacingOf(Iso.ToScreen(m.FaceX, m.FaceY));
        // Falling, it comes face first; dazed, it rocks a little.
        if (m.Act == MobAct.Fall) facing = DollFacing.South;
        if (m.Act == MobAct.Stunned) at.X += MathF.Round(MathF.Sin((float)Now * 5f + m.Id));
        // The hop's six pictures (rest, squash, rise, top, fall, land) follow how high it is and whether it is still going up.
        float up = Math.Clamp(v.Air / Driftlanders.Core.Sim.Mobs.DoomHopHeight, 0f, 1f);
        bool rising = !_doomAir.TryGetValue(m.Id, out float lastAir) || v.Air >= lastAir;
        _doomAir[m.Id] = v.Air;
        int frame = m.Act != MobAct.Hop ? -1 : rising ? (up < 0.15f ? 1 : up < 0.8f ? 2 : 3) : up > 0.8f ? 3 : up > 0.15f ? 4 : 5;
        _art.DoomDropper.Draw(sb, at, facing, frame < 0 ? MobPose.Stand : MobPose.Walk, (frame + 0.5f) / 6f, Color.White);
        if (m.Hurt < 0.12f) _art.DoomDropper.DrawFlash(sb, at, facing, Color.White * 0.8f);
        // Its eyes burn: a small glow in the dark, from the front and the sides.
        if (facing != DollFacing.North && m.Act != MobAct.Plunge) _glows.Add(WorldToView(at + new Vector2(0, -17)));
        if (m.Act == MobAct.Stunned)
            for (int k = 0; k < 3; k++)
            {
                float a = (float)Now * 4.5f + k * MathF.PI * 2f / 3f;
                var star = at + new Vector2(MathF.Round(MathF.Cos(a) * 12f), -36 + MathF.Round(MathF.Sin(a) * 3f));
                var color = MathF.Sin(a) > 0 ? new Color(255, 236, 130) : new Color(214, 180, 90);   // dimmer round the back
                sb.Draw(_art.Pixel, new Rectangle((int)star.X - 1, (int)star.Y, 3, 1), color);
                sb.Draw(_art.Pixel, new Rectangle((int)star.X, (int)star.Y - 1, 1, 3), color);
            }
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
            var tex = _art.Oaks[(int)t.Size];
            var b = Iso.ToScreen(t.X, t.Y) - new Vector2(0, _tiles.NaturalHeight(q, r) * Art.LevelPx);
            int x = (int)MathF.Floor(p.X - (MathF.Round(b.X) - tex.Width / 2f)), y = (int)MathF.Floor(p.Y - (MathF.Round(b.Y) - (tex.Height - 2)));
            if (x < 0 || y < 0 || x >= tex.Width || y >= tex.Height) continue;
            if ((Hash.Mix(_world.Seed, q, r, 24) & 1) != 0) x = tex.Width - 1 - x;   // drawn mirrored
            float depth = Iso.Depth(t.X, t.Y);
            if (!_art.OakSolid[(int)t.Size][y * tex.Width + x] || depth <= bestDepth) continue;
            best = (q, r); bestDepth = depth;
        }
        return best;
    }

    void DrawTree(Painter sb, Tree t, float depth)
    {
        var tex = _art.Oaks[(int)t.Size];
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
            var mask = _art.OakMasks[(int)t.Size];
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
    /// The player's body doing <paramref name="move"/> (<paramref name="phase"/> of the way through it),
    /// and what they hold, which follows the hand. <paramref name="swing"/> is how far through a tool
    /// swing they are, or negative. Gives back which way the picture faces, and in
    /// <paramref name="hands"/> the feet moved by where the hands are (for the lantern and slash).
    /// </summary>
    SpriteEffects DrawBody(Painter sb, Vector2 pos, Vector2 faceScreen, DollMove move, float phase, float swing, ItemId item, Color skin, Color tint, float alpha, out Vector2 hands)
    {
        var fx = faceScreen.X < -0.001f ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
        var handShift = Vector2.Zero;   // where the hands are against standing still: held things follow
        bool crouched = move is DollMove.Crouch or DollMove.CrouchWalk;
        bool swinging = swing >= 0f;
        Vector2? fist = null;   // with swing art: the tool goes in the fist drawn in that frame
        bool behind = false;
        var feet = pos;
        if (_art.Doll.Ready)
        {
            // The doll has art for each way it can face, and its own colours: nothing is mirrored or tinted.
            var facing = PlayerDoll.FacingOf(faceScreen);
            fx = facing == DollFacing.West ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
            // A tool swing plays its own arm animation, where there is art for it, standing up.
            bool swingArt = swinging && !crouched && _art.Doll.HasMove(DollMove.Swing);
            if (swingArt && _art.Doll.SwingFist(facing, swing, out var at, out behind)) fist = new Vector2(MathF.Round(pos.X + at.X), MathF.Round(pos.Y + at.Y));
            if (fist is { } f0 && behind) DrawHeld(sb, f0, fx, item, swing, alpha, feet);
            _art.Doll.Draw(sb, pos, facing, null, skin * alpha, swingArt ? DollMove.Swing : move, swingArt ? swing : phase);
            // What is held moves with the hand: up and down with the body, swaying with the stride.
            var shift = _art.Doll.HandShift(facing, move, phase);
            if (swinging && !crouched && fist == null) shift += _art.Doll.HandShift(facing, DollMove.Swing, swing);
            handShift = new Vector2(facing == DollFacing.West ? -shift.X : shift.X, shift.Y);
        }
        else
        {
            sb.Draw(_art.Player, pos, null, tint * alpha, 0, new Vector2(8, 23), new Vector2(1f, crouched ? 0.6f : 1f), fx, 0);
            if (crouched) handShift.Y = CrouchDrop;
        }
        pos += new Vector2(MathF.Round(handShift.X), MathF.Round(handShift.Y));
        hands = pos;
        float side = fx == SpriteEffects.FlipHorizontally ? -1 : 1;
        if (fist is { } f1) { if (!behind) DrawHeld(sb, f1, fx, item, swing, alpha, feet); }
        else DrawHeld(sb, pos + new Vector2(side * 4, -10), fx, item, swing, alpha, pos);
        return fx;
    }

    /// <summary>
    /// What a player holds, with its grip at <paramref name="hand"/>: a tool by the end of its handle,
    /// angled over the shoulder or, swinging, along the arc; anything else small in the hand.
    /// </summary>
    void DrawHeld(Painter sb, Vector2 hand, SpriteEffects fx, ItemId item, float swing, float alpha, Vector2 body)
    {
        if (item == ItemId.None || !_art.Icons.TryGetValue(item, out var icon)) return;
        float side = fx == SpriteEffects.FlipHorizontally ? -1 : 1;
        bool swinging = swing >= 0f;
        if (ItemCatalog.ToolOf(item) != ToolKind.None)
        {
            float angle = side * (swinging ? MathHelper.Lerp(-1.4f, 1.1f, swing) : -0.35f);
            sb.Draw(icon, hand, null, Color.White * alpha, angle, new Vector2(side < 0 ? 14 : 2, 13), 0.8f, fx, 0);
        }
        else
        {
            // Anything else sits in the hand in miniature; using it pushes it forward a little.
            float reach = swinging ? MathF.Sin(swing * MathF.PI) * 3f : 0f;
            var at = body + new Vector2(side * (6 + reach), -7);
            sb.Draw(icon, at, null, Color.White * alpha, 0f, new Vector2(icon.Width / 2f, icon.Height), 0.4f, fx, 0);
        }
    }

    /// <summary>
    /// Test aid (--doll-sheet): every move, facing and step of it in a grid, holding <paramref name="item"/>,
    /// on a plain ground colour, with the view's top left at <paramref name="origin"/>.
    /// </summary>
    public void DrawDollSheet(SpriteBatch batch, Vector2 origin, ItemId item)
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
                    DrawBody(sb, feet, faces[f], m == DollMove.Swing ? DollMove.Stand : m, m == DollMove.Swing ? 0f : t, m == DollMove.Swing ? t : -1f, item, Color.White, Color.White, 1f, out _);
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
        var swingItem = p.Swing >= 0f && p.SwingItem != ItemId.None ? p.SwingItem : p.Held;
        if (p.Swing >= 0f && swingItem == ItemId.None) swingItem = ItemId.SimpleAxe;
        var fx = DrawBody(sb, pos, faceScreen, move, MathF.Max(p.Walk, 0f), p.Swing, st.Mode == PlayerMode.Walking ? swingItem : ItemId.None, skin, p.Tint, alpha, out pos);

        if (p.Slash >= 0f && p.State.Mode == PlayerMode.Walking && !again) DrawSlash(sb, pos, p.Slash, p.SlashAngle);

        if (darkness > 0.05f)
        {
            // Lantern in the other hand from the tool (Miller, 0.2.3): away from the side the player faces.
            float side = fx == SpriteEffects.FlipHorizontally ? -1 : 1;
            var lantern = pos + new Vector2(-side * LanternOut - 2, -12);
            sb.Draw(_art.Lantern, lantern, Color.White * alpha);
            if (alpha > 0.05f && !again) _lights.Add(new LightSource(WorldToView(lantern + new Vector2(2, 2)), 0f, p.WorldPos.X, p.WorldPos.Y, p.State.Z + LightHeight, Carried: true));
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
        if (_art.Doll.Ready) _art.Doll.Draw(sb, pos, facing, null, color, DollMove.Stand, 0f, rotation);
        else sb.Draw(_art.Player, pos, null, p.Tint * alpha, rotation, new Vector2(8, 23), 1f, side < 0 ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
    }
}
