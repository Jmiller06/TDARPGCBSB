using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// How each kind of creature is drawn (0.3): one view class per <see cref="Mob"/> class, made by a
/// <see cref="ViewFactory{TModel,TView}"/>. A new creature needs its class in the rules, a view class here and one
/// line in the factory.
/// </summary>
public sealed partial class WorldRenderer
{
    ViewFactory<Mob, MobView>? _mobViewFactory;

    /// <summary>The views of creatures, one per class of creature.</summary>
    ViewFactory<Mob, MobView> _mobViews => _mobViewFactory ??= new ViewFactory<Mob, MobView>(mob => mob.GetType())
        .For<Spork>(_ => new SporkView(this))
        .For<DoomDropper>(_ => new DoomDropperView(this))
        .For<Grablin>(_ => new GrablinView(this))
        .For<Herald>(_ => new HeraldView(this))
        .For<StoneHermit>(_ => new StoneHermitView(this));

    /// <summary>The picture side of one kind of creature. One view draws every creature of its kind.</summary>
    abstract class MobView
    {
        protected readonly WorldRenderer R;
        protected Art Art => R._art;
        protected double Now => R.Now;
        protected MobView(WorldRenderer renderer) => R = renderer;

        /// <summary>Draws one creature whose feet are at this point of the screen. The painter is already placed where it stands.</summary>
        public abstract void Draw(Painter sb, MobVisual v, Vector2 feet);

        protected static DollFacing FacingOf(Mob m) => PlayerDoll.FacingOf(Iso.ToScreen(m.FaceX, m.FaceY));
    }

    /// <summary>A Spork: its shadow, then the frame for what it is doing and which way it faces. It flashes white when hit.</summary>
    sealed class SporkView : MobView
    {
        public SporkView(WorldRenderer r) : base(r) { }

        public override void Draw(Painter sb, MobVisual v, Vector2 feet)
        {
            var m = (Spork)v.Mob;
            // A baby is the same Spork drawn small (Miller, 0.2.4); a boar has its own art, drawn a little bigger (0.3.3).
            float scale = SporkScale(m);
            sb.Draw(Art.Shadow, feet, null, Color.White * 0.9f, 0, new Vector2(7, 3), scale, SpriteEffects.None, 0);
            var facing = FacingOf(m);
            var sprites = m.Male ? Art.SporkMale : Art.Spork;
            // Legs follow the ground covered; rooting runs on the clock (offset per creature so a clump is not in step).
            // One standing over a Grub Root it turned up snuffles at it; one following or courting walks only while it moves.
            bool rooting = m.Act == MobAct.Root || m.Act == MobAct.Eye && v.Walked <= 0f;
            float phase = rooting ? (float)((Now * 1.6 + m.Id * 0.37) % 1.0)
                : m.Act is MobAct.Wander or MobAct.Flee or MobAct.Strike or MobAct.Charge || m.Act is MobAct.Follow or MobAct.Court or MobAct.Eye && v.Walked > 0f ? v.Walked / (MobSprites.Stride * scale) % 1f : -1f;
            sprites.Draw(sb, feet, facing, rooting ? MobPose.Root : phase >= 0 ? MobPose.Walk : MobPose.Stand, MathF.Max(phase, 0f), Color.White, scale);
            if (m.Hurt < 0.12f) sprites.DrawFlash(sb, feet, facing, Color.White * 0.8f, scale);
            // A heart over one in mating mode; the outline of one over the Spork a held Grub Root would go to.
            var over = feet - new Vector2(3, MathF.Round(13f * scale) + 9 + MathF.Round(MathF.Sin((float)Now * 4f + m.Id)));
            if (m.Love > 0f) sb.Draw(Art.Heart, over, Color.White);
            else if (m.Id == R.FeedTarget) sb.Draw(Art.HeartOutline, over, Color.White * 0.8f);
            // (one still waiting to breed again shows its wait there instead: WorldRenderer.DrawBreedWait)
        }
    }

    /// <summary>
    /// A Doom Dropper: its shadow on the ground under it, faint while it is far up and darkening as it comes down,
    /// the stone skull itself that much higher, and stars going round its head while it sits dazed.
    /// </summary>
    sealed class DoomDropperView : MobView
    {
        /// <summary>How high each one was when last drawn, to tell rising from falling.</summary>
        readonly Dictionary<int, float> _lastAir = new();

        public DoomDropperView(WorldRenderer r) : base(r) { }

        public override void Draw(Painter sb, MobVisual v, Vector2 feet)
        {
            var m = v.Mob;
            if (m.Act != MobAct.Plunge)
            {
                float near = 1f - Math.Clamp(v.Air / DoomDropper.FallHeight, 0f, 1f);
                float dark = 0.12f + 0.88f * near * near;
                float wide = 1.6f - 0.4f * near;   // a wide soft patch from high up, tightening as it nears
                sb.Draw(Art.Shadow, feet, null, Color.White * dark, 0, new Vector2(7, 3), new Vector2(2.2f * wide, 1.8f * wide), SpriteEffects.None, 0);
            }
            var at = feet - new Vector2(0, MathF.Round(v.Air));
            var facing = FacingOf(m);
            // Falling, it comes face first; dazed, it rocks a little.
            if (m.Act == MobAct.Fall) facing = DollFacing.South;
            if (m.Act == MobAct.Stunned) at.X += MathF.Round(MathF.Sin((float)Now * 5f + m.Id));
            // The hop's six pictures (rest, squash, rise, top, fall, land) follow how high it is and whether it is still going up.
            float up = Math.Clamp(v.Air / DoomDropper.HopHeight, 0f, 1f);
            bool rising = !_lastAir.TryGetValue(m.Id, out float lastAir) || v.Air >= lastAir;
            _lastAir[m.Id] = v.Air;
            int frame = m.Act != MobAct.Hop ? -1 : rising ? (up < 0.15f ? 1 : up < 0.8f ? 2 : 3) : up > 0.8f ? 3 : up > 0.15f ? 4 : 5;
            Art.DoomDropper.Draw(sb, at, facing, frame < 0 ? MobPose.Stand : MobPose.Walk, (frame + 0.5f) / 6f, Color.White);
            if (m.Hurt < 0.12f) Art.DoomDropper.DrawFlash(sb, at, facing, Color.White * 0.8f);
            // Its eyes burn: a small glow in the dark, from the front and the sides.
            if (facing != DollFacing.North && m.Act != MobAct.Plunge) R._glows.Add(R.WorldToView(at + new Vector2(0, -17)));
            if (m.Act == MobAct.Stunned)
                for (int k = 0; k < 3; k++)
                {
                    float a = (float)Now * 4.5f + k * MathF.PI * 2f / 3f;
                    var star = at + new Vector2(MathF.Round(MathF.Cos(a) * 12f), -36 + MathF.Round(MathF.Sin(a) * 3f));
                    var color = MathF.Sin(a) > 0 ? new Color(255, 236, 130) : new Color(214, 180, 90);   // dimmer round the back
                    sb.Draw(Art.Pixel, new Rectangle((int)star.X - 1, (int)star.Y, 3, 1), color);
                    sb.Draw(Art.Pixel, new Rectangle((int)star.X, (int)star.Y - 1, 1, 3), color);
                }
        }
    }

    /// <summary>
    /// A Night Grablin (0.3.2): a small shadow, the hunched little body, and whatever it has snatched held up over
    /// its head. Squealing over a fresh prize it hops on the spot; at dawn it goes up in a puff of dust.
    /// </summary>
    /// <summary>
    /// The Herald of Serenity (0.4.3): floating a little above its platform, gently rising and sinking, over a soft
    /// shadow that tightens as it comes down. With its own idle strip the frames carry the float; without one the
    /// whole picture bobs.
    /// </summary>
    sealed class HeraldView : MobView
    {
        /// <summary>How high the point of its legs hangs over the platform, and how far it rises and sinks (screen px).</summary>
        public const float Hover = 3f, Bob = 2f;
        /// <summary>How far over its feet the quest star hangs: clear of the halo.</summary>
        public const float StarHeight = 66f;
        /// <summary>Seconds for one rise and fall.</summary>
        public const float BobSeconds = 3.2f;
        /// <summary>Seconds for one run through its idle strip (8 frames: 5 a second).</summary>
        public const float IdleSeconds = 1.6f;

        public HeraldView(WorldRenderer r) : base(r) { }

        public override void Draw(Painter sb, MobVisual v, Vector2 feet)
        {
            var m = v.Mob;
            var facing = FacingOf(m);
            bool idle = Art.Herald.HasIdle(facing);
            float phase = (float)(Now / (idle ? IdleSeconds : BobSeconds) % 1.0);
            float lift = idle ? 0f : MathF.Round((1f - MathF.Cos(phase * MathF.PI * 2f)) * 0.5f * Bob);
            sb.Draw(Art.Shadow, feet, null, Color.White * (0.55f - lift * 0.08f), 0, new Vector2(7, 3), 1f - lift * 0.05f, SpriteEffects.None, 0);
            var at = feet - new Vector2(0, Hover + lift);
            Art.Herald.Draw(sb, at, facing, idle ? MobPose.Idle : MobPose.Stand, phase, Color.White);
            // The star of a quest it has for you, or is part of (Miller, 0.5.2): turning slowly over its halo.
            if (R.NpcMarks.TryGetValue(m.Kind, out var mark))
            {
                var (star, src) = Art.QuestStar(mark, Now);
                float bob = MathF.Round(MathF.Sin((float)Now * 2.2f) * 1.5f);
                sb.Draw(star, at - new Vector2(0, StarHeight + bob), src, Color.White, 0, new Vector2(src.Width / 2, src.Height), 1f, SpriteEffects.None, 0);
            }
        }
    }

    sealed class GrablinView : MobView
    {
        public GrablinView(WorldRenderer r) : base(r) { }

        public override void Draw(Painter sb, MobVisual v, Vector2 feet)
        {
            var m = (Grablin)v.Mob;
            float poof = m.Act == MobAct.Poof ? 1f - Math.Clamp(m.ActTime / Grablin.PoofSeconds, 0f, 1f) : 0f;
            if (poof < 0.5f)
            {
                float fade = 1f - poof * 2f;
                sb.Draw(Art.Shadow, feet, null, Color.White * 0.8f * fade, 0, new Vector2(7, 3), 0.6f, SpriteEffects.None, 0);
                var at = feet;
                // A hop of glee over a fresh prize.
                if (m.Act == MobAct.Grab) at.Y -= MathF.Round(MathF.Abs(MathF.Sin((float)Now * 14f)) * 3f);
                var facing = FacingOf(m);
                float phase = v.Walked > 0f ? v.Walked / (MobSprites.Stride * 0.7f) % 1f : -1f;
                Art.Grablin.Draw(sb, at, facing, phase >= 0 ? MobPose.Walk : MobPose.Stand, MathF.Max(phase, 0f), Color.White * fade);
                if (m.Hurt < 0.12f) Art.Grablin.DrawFlash(sb, at, facing, Color.White * 0.8f);
                // The prize, held high and jiggling.
                if (m.Held != ItemId.None && Art.Icons.TryGetValue(m.Held, out var icon))
                {
                    var over = at - new Vector2(icon.Width * 0.3f, 17 + icon.Height * 0.6f + MathF.Round(MathF.Sin((float)Now * 9f + m.Id)));
                    sb.Draw(icon, over, null, Color.White * fade, 0, Vector2.Zero, 0.6f, SpriteEffects.None, 0);
                }
            }
            if (m.Act == MobAct.Poof) DrawPoof(sb, feet, poof, m.Id);
        }

        /// <summary>A little ninja puff: grey-white blobs bursting out and fading, a few specks flying off.</summary>
        void DrawPoof(Painter sb, Vector2 feet, float t, int seed)
        {
            var mid = feet - new Vector2(0, 6);
            float spread = 3f + t * 9f, alpha = 1f - t * t;
            for (int k = 0; k < 7; k++)
            {
                float a = k * MathF.PI * 2f / 7f + seed * 0.7f;
                var c = mid + new Vector2(MathF.Cos(a) * spread, MathF.Sin(a) * spread * 0.6f - t * 4f);
                int size = (int)MathF.Round(4f + 3f * (1f - t));
                var col = (k % 2 == 0 ? new Color(232, 230, 236) : new Color(176, 172, 184)) * alpha;
                sb.Draw(Art.Pixel, new Rectangle((int)c.X - size / 2, (int)c.Y - size / 2, size, size), col);
            }
            for (int k = 0; k < 4; k++)
            {
                float a = k * MathF.PI / 2f + 0.4f + seed;
                var c = mid + new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.6f) * (6f + t * 16f);
                sb.Draw(Art.Pixel, new Rectangle((int)c.X, (int)c.Y, 1, 1), new Color(220, 220, 228) * alpha);
            }
        }
    }

    /// <summary>
    /// A Stone Hermit (0.4.4): just struck, the stone it was passing for shakes and lifts; then it is up on its legs. It
    /// keeps its size, a twentieth off a Stone Node's, and rears back a little as it snaps.
    /// </summary>
    sealed class StoneHermitView : MobView
    {
        public StoneHermitView(WorldRenderer r) : base(r) { }

        /// <summary>When each one was first seen getting up: those who joined aren't sent how long an act has left.</summary>
        readonly Dictionary<int, double> _risen = new();

        public override void Draw(Painter sb, MobVisual v, Vector2 feet)
        {
            var m = (StoneHermit)v.Mob;
            var facing = FacingOf(m);
            sb.Draw(Art.Shadow, feet, null, Color.White * 0.9f, 0, new Vector2(7, 3), 1.2f, SpriteEffects.None, 0);
            if (m.Act == MobAct.Rise)
            {
                if (_risen.Count > 100) _risen.Clear();
                if (!_risen.TryGetValue(m.Id, out double since)) _risen[m.Id] = since = Now;
                float t = (float)(Now - since) / StoneHermit.RiseSeconds;
                if (t < 0.5f)
                {
                    // Still a stone, shaking.
                    var lump = Art.StoneNodeSprites[m.Big ? 2 : 1];
                    float shake = t < 0.12f ? 0f : MathF.Sin((float)Now * 60f) > 0f ? 1f : -1f;
                    sb.Draw(lump, feet + new Vector2(shake - lump.Width / 2, 3 - lump.Height), Color.White);
                    return;
                }
            }
            else _risen.Remove(m.Id);
            if (m.Act == MobAct.Snap)
            {
                // The claws go out at whoever is in front of it, and back.
                var to = Iso.ToScreen(m.FaceX, m.FaceY);
                float len = MathF.Max(to.Length(), 0.01f), reach = Math.Clamp(m.Hurt / StoneHermit.SnapSeconds, 0f, 1f);
                feet += to / len * MathF.Round(MathF.Sin(reach * MathF.PI) * 4f);
                feet = new Vector2(MathF.Round(feet.X), MathF.Round(feet.Y));
            }
            float phase = v.Walked > 0f ? v.Walked / MobSprites.Stride % 1f : -1f;
            Art.StoneHermit.Draw(sb, feet, facing, phase >= 0 ? MobPose.Walk : MobPose.Stand, MathF.Max(phase, 0f), Color.White, m.Scale);
            if (m.Hurt < 0.12f) Art.StoneHermit.DrawFlash(sb, feet, facing, Color.White * 0.8f, m.Scale);
        }
    }
}
