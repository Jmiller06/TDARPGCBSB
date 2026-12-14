using System;
using System.Collections.Generic;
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
        .For<DoomDropper>(_ => new DoomDropperView(this));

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
            // A baby is the same Spork drawn small (Miller, 0.2.4).
            float scale = m.Baby ? BabyScale : 1f;
            sb.Draw(Art.Shadow, feet, null, Color.White * 0.9f, 0, new Vector2(7, 3), scale, SpriteEffects.None, 0);
            var facing = FacingOf(m);
            var sprites = Art.Spork;
            // Legs follow the ground covered; rooting runs on the clock (offset per creature so a clump is not in step).
            // One standing over a Grub Root it turned up snuffles at it; one following or courting walks only while it moves.
            bool rooting = m.Act == MobAct.Root || m.Act == MobAct.Eye && v.Walked <= 0f;
            float phase = rooting ? (float)((Now * 1.6 + m.Id * 0.37) % 1.0)
                : m.Act is MobAct.Wander or MobAct.Flee or MobAct.Strike || m.Act is MobAct.Follow or MobAct.Court or MobAct.Eye && v.Walked > 0f ? v.Walked / (MobSprites.Stride * scale) % 1f : -1f;
            sprites.Draw(sb, feet, facing, rooting ? MobPose.Root : phase >= 0 ? MobPose.Walk : MobPose.Stand, MathF.Max(phase, 0f), Color.White, scale);
            if (m.Hurt < 0.12f) sprites.DrawFlash(sb, feet, facing, Color.White * 0.8f, scale);
            // A heart over one in mating mode; the outline of one over the Spork a held Grub Root would go to.
            var over = feet - new Vector2(3, MathF.Round(13f * scale) + 9 + MathF.Round(MathF.Sin((float)Now * 4f + m.Id)));
            if (m.Love > 0f) sb.Draw(Art.Heart, over, Color.White);
            else if (m.Id == R.FeedTarget) sb.Draw(Art.HeartOutline, over, Color.White * 0.8f);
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
}
