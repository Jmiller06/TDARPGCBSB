using System;
using System.Collections.Generic;
using Driftlanders.Core;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// How each family of placed block is drawn (0.3): one view class per <see cref="BlockType"/> family, made by a
/// <see cref="ViewFactory{TModel,TView}"/>. The renderer asks the view of a block's kind to draw it; it does not
/// ask what kind the block is.
/// </summary>
public sealed partial class WorldRenderer
{
    /// <summary>One block to draw: its hex centre on screen, level, kind (which carries its turn), tint, place in the draw order and what the mouse finds there.</summary>
    readonly record struct BlockSpot(Vector2 C, int Level, BlockKind Kind, Color Color, float Row, SeenTag Seen);

    ViewFactory<BlockType, BlockView>? _blockViewFactory;
    BlockView? _plainBlock;

    /// <summary>The views of blocks, by family. A new family of block needs a view class and one line here.</summary>
    ViewFactory<BlockType, BlockView> _blockViews => _blockViewFactory ??= new ViewFactory<BlockType, BlockView>(type => type)
        .For<CoreBlock>(b => new CoreBlockView(this, b))
        .For<PlatformBlock>(b => new PlatformBlockView(this, b))
        .For<StairBlock>(b => new StairBlockView(this, b))
        .For<TorchBlock>(b => new TorchBlockView(this, b))
        .For<LadderBlock>(b => new LadderBlockView(this, b))
        .For<CotBlock>(b => new FurnitureBlockView(this, b, () => _art.Cots))
        .For<OrnamentBlock>(b => b == BlockCatalog.AetherCrystal ? new CrystalView(this, b) : new BrazierView(this, b))
        .For<StationBlock>(b => b.Station switch
        {
            CraftStation.Kiln => new KilnView(this, b),
            CraftStation.MasonrySlab => new FurnitureBlockView(this, b, () => _art.MasonrySlabs),
            _ => new FurnitureBlockView(this, b, () => _art.Workbenches),
        })
        .For<LooseBlock>(b => b == BlockCatalog.IncendiumNode ? new LooseBlockView(this, b, _ => (_art.NodeSprite, _art.NodeMask), lift: 3)
            : b == BlockCatalog.FeroNode ? new LooseBlockView(this, b, _ => (_art.FeroNodeSprite, _art.FeroNodeMask), lift: 4)
            : b == BlockCatalog.StoneNode ? new LooseBlockView(this, b, v => (_art.StoneNodeSprites[v], _art.StoneNodeMasks[v]), lift: 3, byKind: true)
            : b == BlockCatalog.SporkDroppings ? new LooseBlockView(this, b, _ => (_art.Droppings, _art.DroppingsMask), lift: 2)
            : b == BlockCatalog.TallGrass ? new LooseBlockView(this, b, v => (_art.GrassSprites[v], _art.GrassMasks[v]), lift: 1, scattered: true)
            : new LooseBlockView(this, b, v => (_art.RockSprites[v], _art.RockMasks[v]), lift: 2, scattered: true))
        .For<PlantBlock>(b => b == BlockCatalog.GrubSprout ? new LooseBlockView(this, b, _ => (_art.GrubSprout, _art.GrubSproutMask), lift: 2)
            : new LooseBlockView(this, b, _ => (_art.GrubPlant, _art.GrubPlantMask), lift: 2));

    /// <summary>The view of a kind of block. A kind with no type (none, or one from a newer game) is drawn as a plain log block, as before.</summary>
    BlockView ViewOf(BlockKind kind) => BlockCatalog.Find(kind) is { } type ? _blockViews.Of(type) : _plainBlock ??= new CoreBlockView(this, BlockCatalog.OakLog);

    /// <summary>The picture side of one kind of block.</summary>
    abstract class BlockView
    {
        protected readonly WorldRenderer R;
        protected Art Art => R._art;
        public BlockType Type { get; }
        protected BlockView(WorldRenderer renderer, BlockType type) { R = renderer; Type = type; }

        /// <summary>Draws one of these. The painter is already placed in the middle of the block's cell; a view that stands or lies elsewhere says so.</summary>
        public abstract void Draw(Painter sb, in BlockSpot spot);

        /// <summary>The selection outline, for a family with a shape of its own. False: the usual block outline is drawn.</summary>
        public virtual bool Outline(Painter sb, Pick p, Vector2 c, Color color) => false;
    }

    /// <summary>Solid blocks: all the same half-width hex block with their own sides and top.</summary>
    sealed class CoreBlockView : BlockView
    {
        public CoreBlockView(WorldRenderer r, CoreBlock type) : base(r, type) { }

        public override void Draw(Painter sb, in BlockSpot s)
        {
            var (walls, top) = Art.SolidBlockLook(s.Kind, s.C, s.Level);
            float topY = s.C.Y - (s.Level + 1) * Art.LevelPx;
            sb.Draw(walls, new Vector2(s.C.X - Art.LogW / 2, topY), s.Color);
            sb.Draw(top, new Vector2(s.C.X - Art.LogW / 2, topY - Art.LogH / 2), s.Color);
            R.Note(walls, new Vector2(s.C.X - Art.LogW / 2, topY), null, s.Color, s.Seen);
            R.Note(top, new Vector2(s.C.X - Art.LogW / 2, topY - Art.LogH / 2), null, s.Color, s.Seen);
        }
    }

    /// <summary>Platforms: the top lies on the floor of its cell; the edge hangs down the front of the cell below, with whatever is there.</summary>
    sealed class PlatformBlockView : BlockView
    {
        public PlatformBlockView(WorldRenderer r, PlatformBlock type) : base(r, type) { }
        bool Stone => Type.Material == BuildMaterial.Stone;
        bool Marble => Type.Material == BuildMaterial.Marble;
        bool Cosmium => Type.Material == BuildMaterial.Cosmium;
        bool Basalt => Type.Material == BuildMaterial.Basalt;

        public override void Draw(Painter sb, in BlockSpot s)
        {
            var wood = Art.Of(Type.Material.Wood);
            // An Oathstone one takes its part of the texture from where it lies (0.5.1), so it lines up with what is beside it.
            int oath = Type.Material.Oath;
            var flatAt = new Vector2(s.C.X - Iso.HexW / 2, s.C.Y - Iso.HexH / 2);
            var deck = oath > 0 ? Art.OathFlat(Art.StonePlatform, oath, flatAt) : Basalt ? Art.Basalt.Platform : Cosmium ? Art.CosmiumPlatform : Marble ? Art.MarblePlatform : Stone ? Art.StonePlatform : wood.Platform;
            // A low one (0.4.1) lies on the bottom of its cell, its top a quarter up; the others fill the top quarter of the cell below.
            float lift = s.Kind.IsLowPlatform() ? Art.PlatformThick : 0;
            var deckAt = new Vector2(s.C.X - Iso.HexW / 2, s.C.Y - s.Level * Art.LevelPx - lift - Iso.HexH / 2);
            if (sb.Recording && deck.Width == Iso.HexW)
            {
                sb.Floor(s.Level, s.Row);
                sb.Draw(oath > 0 ? Art.OathFlat(Art.StonePlatformTop, oath, flatAt) : Basalt ? Art.Basalt.PlatformTop : Cosmium ? Art.CosmiumPlatformTop : Marble ? Art.MarblePlatformTop : Stone ? Art.StonePlatformTop : wood.PlatformTop, deckAt, s.Color);
                if (Cosmium) R.DrawTwinkles(sb, deckAt, Art.CosmiumTopSpots, Art.CosmiumTopStars, s, s.Color);
                sb.Cell(s.Level - 1, s.Row + 0.99f);   // at the front edge of its hex: in front of whoever stands under it, behind the ground next door
                sb.Draw(oath > 0 ? Art.OathUpright(Art.StonePlatformEdge, oath, flatAt.X, s.Level - 1) : Basalt ? Art.Basalt.PlatformEdge : Cosmium ? Art.CosmiumPlatformEdge : Marble ? Art.MarblePlatformEdge : Stone ? Art.StonePlatformEdge : wood.PlatformEdge, deckAt, s.Color);
                sb.Floor(s.Level, s.Row);
            }
            else
                sb.Draw(deck, deckAt, s.Color);
            R.Note(deck, deckAt, null, s.Color, s.Seen);
        }

        /// <summary>
        /// The whole tile ringed, at the height its top lies at. With a platform in hand (0.4.1), the whole space it
        /// lies in, as a block a hex wide, and the face pointed at in it.
        /// </summary>
        public override bool Outline(Painter sb, Pick p, Vector2 c, Color color)
        {
            bool low = R._world.Edits.PlatformAt(p.Q, p.R, p.Level).IsLowPlatform();
            if (R.PlatformAsBlock)
            {
                var top = low ? c : c + new Vector2(0, Art.LevelPx);   // the top of its space
                if (R.OnPlanks && p.Side is >= 0 and < 6)
                    R.DrawPlankOutline(sb, top, c + new Vector2(0, Art.LevelPx - (low ? Art.PlatformThick : 0)), p.Side, color);
                else R.DrawSpaceOutline(sb, top, p.Side, color);
                return true;
            }
            sb.Draw(Art.TileOutline, new Vector2(c.X - Iso.HexW / 2, c.Y + Art.LevelPx - (low ? Art.PlatformThick : 0) - Iso.HexH / 2), color);
            return true;
        }
    }

    /// <summary>A ladder (0.4.4): standing on the edge of its hex toward what it hangs against, so whoever is in the cell is in front of it or behind it as they should be.</summary>
    sealed class LadderBlockView : BlockView
    {
        public LadderBlockView(WorldRenderer r, LadderBlock type) : base(r, type) { }

        public override void Draw(Painter sb, in BlockSpot s)
        {
            int side = Math.Max(0, s.Kind.LadderSide());
            float out_ = 0.49f * Iso.HalfRowOf(Hex.Neighbors[side].Dq, Hex.Neighbors[side].Dr);
            if (sb.Recording) sb.Stand(s.Row + out_, s.C.Y + out_ * Iso.HalfRow, s.Level, levels: 1);
            var at = new Vector2(s.C.X, s.C.Y - s.Level * Art.LevelPx) - LadderLayout.Anchor;
            sb.Draw(Art.Ladders[side], at, s.Color);
            R.Note(Art.Ladders[side], at, null, s.Color, s.Seen);
            // The top one of a chain: its rope ends lie over the edge of what it hangs from, so you can tell from above
            // that a ladder goes down there, also down a side you can't see.
            var (dq, dr) = Hex.Neighbors[side];
            int q = (int)MathF.Round(s.C.X / Iso.ColW), r = (int)MathF.Round((s.C.Y - Iso.HalfRow * q) / Iso.HexH);
            if (R._world.Edits.BlockAt(q, r, s.Level + 1).IsLadder() || R._world.IsSolid(q + dq, r + dr, s.Level + 1) || !R._world.GroundAt(q + dq, r + dr, s.Level)) return;
            var wall = Iso.HexCenter(q + dq, r + dr);
            if (sb.Recording) sb.Floor(s.Level + 1, wall.Y / Iso.HalfRow);
            sb.Draw(Art.LadderEnds[(side + 3) % 6], new Vector2(wall.X - Iso.HexW / 2, wall.Y - (s.Level + 1) * Art.LevelPx - Iso.HexH / 2), s.Color);
        }

        /// <summary>Its own shape, ringed.</summary>
        public override bool Outline(Painter sb, Pick p, Vector2 c, Color color)
        {
            int side = Math.Max(0, ItemUse.Picked(R._world, p).LadderSide());
            var at = new Vector2(c.X, c.Y + Art.LevelPx) - LadderLayout.Anchor;
            var shape = Art.ShapeOf(Art.Ladders[side]);
            foreach (var step in OutlineSteps) sb.Draw(shape, at + step, color);
            sb.Draw(Art.Ladders[side], at, Color.White);
            return true;
        }
    }

    /// <summary>One-tile flights of stairs, turned six ways.</summary>
    sealed class StairBlockView : BlockView
    {
        public StairBlockView(WorldRenderer r, StairBlock type) : base(r, type) { }

        public override void Draw(Painter sb, in BlockSpot s)
        {
            int dir = s.Kind.StairDir();
            var flight = (Type.Material == BuildMaterial.Basalt ? Art.Basalt.Stairs : Type.Material == BuildMaterial.Marble ? Art.MarbleStairs : Type.Stone || Type.Material.Oath > 0 ? Art.StoneStairs : Art.Of(Type.Material.Wood).Stairs)[dir];
            if (Type.Material.Oath > 0) flight = Art.OathUpright(flight, Type.Material.Oath, s.C.X - Iso.HexW / 2, s.Level);   // its part of the texture, from where it stands (0.5.1)
            var at = new Vector2(s.C.X - Iso.HexW / 2, s.C.Y - (s.Level + 1) * Art.LevelPx - Iso.HexH / 2);
            sb.Draw(flight, at, s.Color);
            R.Note(flight, at, null, s.Color, s.Seen);
            if (!s.Kind.IsRailedStairs()) return;
            // Each rail stands where it is, north to south, so someone on the flight is between the far rail and the near one.
            var (nx, ny) = Hex.Center(Hex.Lines[dir].Dq, Hex.Lines[dir].Dr);
            float len = MathF.Sqrt(nx * nx + ny * ny);
            var railAt = at - new Vector2(0, Art.RailLift);
            for (int side = 0; side < 2; side++)
            {
                float across = (side == 0 ? -1f : 1f) * IslandWorld.StairHalfWidth;
                float off = Iso.Depth(-ny / len * across, nx / len * across);
                if (sb.Recording) sb.Stand(s.Row + off, s.C.Y + off * Iso.HalfRow, s.Level, levels: 3);
                var rail = Art.Of(Type.Stone ? Wood.Oak : Type.Material.Wood).StairRails[dir, side];
                sb.Draw(rail, railAt, s.Color);
                R.Note(rail, railAt, null, s.Color, s.Seen);
            }
        }
    }

    /// <summary>
    /// A torch stands in the middle of its hex, or hangs out from it toward the side it is fixed to: on the face of
    /// the ground next door (most of the way there), or on a face of the block in its own cell (just outside that).
    /// </summary>
    sealed class TorchBlockView : BlockView
    {
        public TorchBlockView(WorldRenderer r, TorchBlock type) : base(r, type) { }

        public override void Draw(Painter sb, in BlockSpot s)
        {
            var (c, level, kind, color) = (s.C, s.Level, s.Kind, s.Color);
            var (foot, lean) = R.TorchPose(c, level, kind);
            float out_ = kind.TorchMount() is >= 0 and var mount ? 0.45f * Iso.HalfRowOf(Hex.Neighbors[mount].Dq, Hex.Neighbors[mount].Dr)
                : kind.TorchFace() is >= 0 and var hung ? 0.3f * Iso.HalfRowOf(Hex.Neighbors[hung].Dq, Hex.Neighbors[hung].Dr) : 0f;
            if (sb.Recording) sb.Stand(s.Row + out_, c.Y + out_ * Iso.HalfRow, level);
            // Under a floor one level up, its tip would stick out over the floor tile behind: cut it off at the floor's far edge.
            int tq = (int)MathF.Round(c.X / Iso.ColW), tr = (int)MathF.Round((c.Y - Iso.HalfRow * tq) / Iso.HexH);
            int cut = 0;
            if (R._world.Edits.FloorAt(tq, tr, level + 1) && !R._under.DeckHidden((tq, tr, level + 1)))
                cut = Math.Clamp((int)MathF.Ceiling(c.Y - (level + 1) * Art.LevelPx - Iso.HexH / 2 - (foot.Y + TorchTip(lean).Y)) + 2, 0, Art.TorchSprite.Height - 1);
            // Left out by the indoor lens: not drawn, but it still gives its light.
            // A see-through preview of one being placed still shows.
            bool shown = color.A <= 200 || !R._under.LensHidesTorch(tq, tr, level, kind);
            if (shown)
            {
                var tipAt = foot + TorchTip(lean);
                R.NoteBox(new Rectangle((int)MathF.Min(foot.X, tipAt.X) - 3, (int)tipAt.Y - 2, (int)MathF.Abs(foot.X - tipAt.X) + 6, (int)(foot.Y - tipAt.Y) + 3), color, s.Seen);
                sb.Draw(Art.TorchSprite, foot, new Rectangle(0, cut, Art.TorchSprite.Width, Art.TorchSprite.Height - cut), color, lean, TorchOrigin - new Vector2(0, cut), 1f, SpriteEffects.None, 0);
            }
            if (Type.Light == BlockLight.Lamp && color.A > 200)
            {
                var w = Iso.ToWorld(c.X, c.Y);
                // One hung on a block shines from just outside that block, not from inside it.
                if (kind.TorchFace() is >= 0 and var face) { var (ox, oy) = Hex.Center(Hex.Neighbors[face].Dq, Hex.Neighbors[face].Dr); w += new Vector2(ox, oy) * 0.56f; }
                R._lights.Add(new LightSource(R.WorldToView(foot + TorchTip(lean) * 0.8f), foot.X * 0.37f + foot.Y * 0.11f, w.X, w.Y, level + LightHeight));
            }
        }

        /// <summary>Its own shape, ringed.</summary>
        public override bool Outline(Painter sb, Pick p, Vector2 c, Color color)
        {
            var (foot, lean) = R.TorchPose(Iso.HexCenter(p.Q, p.R), p.Level, ItemUse.Picked(R._world, p), (p.Q, p.R));
            foreach (var step in OutlineSteps)
                sb.Draw(Art.TorchMask, foot + step, null, color, lean, TorchOrigin, 1f, SpriteEffects.None, 0);
            sb.Draw(Art.TorchSprite, foot, null, Color.White, lean, TorchOrigin, 1f, SpriteEffects.None, 0);
            return true;
        }
    }

    /// <summary>Furniture standing on the floor of its cell, with one picture for each way it can be turned: a Simple Cot, a Workbench, a Masonry Slab.</summary>
    class FurnitureBlockView : BlockView
    {
        readonly Func<Texture2D[]>? _turned;
        public FurnitureBlockView(WorldRenderer r, FurnitureBlock type, Func<Texture2D[]>? turned) : base(r, type) => _turned = turned;

        /// <summary>The picture of this one, turned as its kind says.</summary>
        protected virtual Texture2D Picture(in BlockSpot s) => _turned!()[s.Kind.FurnitureAxis()];
        /// <summary>Anything more once it is drawn.</summary>
        protected virtual void After(in BlockSpot s) { }
        /// <summary>Where the middle of the floor under it is in its picture.</summary>
        protected virtual Vector2 Anchor => Art.FurnitureAnchor;

        public sealed override void Draw(Painter sb, in BlockSpot s)
        {
            var at = new Vector2(s.C.X, s.C.Y - s.Level * Art.LevelPx) - Anchor;
            if (sb.Recording) sb.Stand(s.Row, s.C.Y, s.Level);
            var pic = Picture(s);
            sb.Draw(pic, at, s.Color);
            R.Note(pic, at, null, s.Color, s.Seen);
            After(s);
        }
    }

    /// <summary>
    /// The Aetherium Brazier (0.4.2): its picture for the way it faces, the flame flickering between its frames, and a
    /// purple light that lights the ground round it like a torch's.
    /// </summary>
    sealed class BrazierView : FurnitureBlockView
    {
        public BrazierView(WorldRenderer r, OrnamentBlock type) : base(r, type, null) { }

        protected override Texture2D Picture(in BlockSpot s)
        {
            // Each brazier flickers on its own beat.
            int seed = (int)(s.C.X * 3 + s.C.Y * 7) + s.Level * 31;
            int frame = (int)(Hash.Mix(seed, (int)(R.Now * 7.0), 0, 59) % Art.BrazierFrames);
            return Art.Braziers[s.Kind.FurnitureAxis() * Art.BrazierFrames + frame];
        }

        protected override void After(in BlockSpot s)
        {
            if (s.Color.A <= 200) return;
            var flame = new Vector2(s.C.X, s.C.Y - s.Level * Art.LevelPx - 15f);
            var w = Iso.ToWorld(s.C.X, s.C.Y);
            R._lights.Add(new LightSource(R.WorldToView(flame), s.C.X * 0.37f + s.C.Y * 0.11f, w.X, w.Y, s.Level + LightHeight, Tint: LightTint.Arcane));
        }
    }

    /// <summary>The Aether Crystal (0.4.2): bobbing up and down in its ring, slowly, each on its own beat, with a soft blue light.</summary>
    sealed class CrystalView : FurnitureBlockView
    {
        public CrystalView(WorldRenderer r, OrnamentBlock type) : base(r, type, null) { }
        protected override Vector2 Anchor => Art.CrystalAnchor;

        protected override Texture2D Picture(in BlockSpot s)
        {
            int seed = (int)(s.C.X * 3 + s.C.Y * 7) + s.Level * 31;
            double phase = R.Now / Art.CrystalPeriod + (seed & 255) / 256.0;
            return Art.Crystals[(int)((phase - Math.Floor(phase)) * Art.CrystalFrames) % Art.CrystalFrames];
        }

        protected override void After(in BlockSpot s)
        {
            if (s.Color.A <= 200) return;
            var glow = new Vector2(s.C.X, s.C.Y - s.Level * Art.LevelPx - 18f);
            var w = Iso.ToWorld(s.C.X, s.C.Y);
            R._lights.Add(new LightSource(R.WorldToView(glow), s.C.X * 0.37f + s.C.Y * 0.11f, w.X, w.Y, s.Level + LightHeight, Tint: LightTint.Aether));
        }
    }

    /// <summary>The Stone Kiln: one picture cold, one lit; a fueled kiln glows red (Miller, 0.2.4).</summary>
    sealed class KilnView : FurnitureBlockView
    {
        public KilnView(WorldRenderer r, StationBlock type) : base(r, type, null) { }

        bool Burning(in BlockSpot s) => R._noteCell is { } kc && R._world.Edits.KilnAt(kc.Q, kc.R, s.Level).Fueled;
        protected override Texture2D Picture(in BlockSpot s) => Burning(s) ? Art.KilnLit : Art.Kiln;
        protected override void After(in BlockSpot s)
        {
            if (Burning(s) && s.Color.A > 200) R._glows.Add(R.WorldToView(new Vector2(s.C.X, s.C.Y - (s.Level + IslandWorld.KilnTop) * Art.LevelPx)));
        }
    }

    /// <summary>
    /// Small things lying or growing on the ground: rocks, ore nodes, tall grass, Grub Roots. Each is one sprite (some
    /// have two looks) standing on the floor of its cell; rocks and grass lie a little off centre, each hex its own way.
    /// </summary>
    sealed class LooseBlockView : BlockView
    {
        readonly Func<int, (Texture2D Sprite, Texture2D Mask)> _look;
        readonly int _lift;
        readonly bool _scattered, _byKind;

        /// <param name="look">The sprite and its outline mask, for look 0 or 1.</param>
        /// <param name="lift">How many pixels of the sprite's foot sit below the floor line.</param>
        /// <param name="scattered">Has two looks and lies off centre, by the hex.</param>
        /// <param name="byKind">Has a look for each of the type's kinds (a Stone Node, and the two sizes of Stone Hermit passing for one).</param>
        public LooseBlockView(WorldRenderer r, LooseBlock type, Func<int, (Texture2D, Texture2D)> look, int lift, bool scattered = false, bool byKind = false) : base(r, type)
        { _look = look; _lift = lift; _scattered = scattered; _byKind = byKind; }

        /// <summary>The sprite, its outline mask and where its top-left corner goes.</summary>
        public (Texture2D Sprite, Texture2D Mask, Vector2 At) Pose(Vector2 c, int level, BlockKind kind)
        {
            int q = (int)MathF.Round(c.X / Iso.ColW), r = (int)MathF.Round((c.Y - Iso.HalfRow * q) / Iso.HexH);
            uint roll = Hash.Mix(R._world.Seed, q, r, 62);
            var foot = new Vector2(MathF.Round(c.X), MathF.Round(c.Y - level * Art.LevelPx));
            int v = _byKind ? Math.Max(0, Type.TurnOf(kind)) : 0;
            if (_scattered)
            {
                v = (int)(roll & 1);
                foot += new Vector2((int)((roll >> 4) % 9) - 4, (int)((roll >> 8) % 5) - 2);
            }
            var (sprite, mask) = _look(v);
            return (sprite, mask, foot - new Vector2(sprite.Width / 2, sprite.Height - _lift));
        }

        /// <summary>
        /// Where each plant of a cell of tilled soil stands (Miller, 0.3.3: up to seven): the middle first, then round it.
        /// Listed back to front for drawing.
        /// </summary>
        static readonly Vector2[] Plots = { new(0, 0), new(-8, 0), new(8, 0), new(-4, -4), new(4, 4), new(4, -4), new(-4, 4) };

        /// <summary>The plants standing in this cell, back to front: one, or for a crop the count in the cell.</summary>
        IEnumerable<Vector2> PlantsAt(Vector2 c, int level)
        {
            if (Type is not PlantBlock) { yield return Vector2.Zero; yield break; }
            int q = (int)MathF.Round(c.X / Iso.ColW), r = (int)MathF.Round((c.Y - Iso.HalfRow * q) / Iso.HexH);
            int n = Math.Clamp(R._world.Edits.CropsAt(q, r, level), 1, Plots.Length);
            if (n == 1) { yield return Vector2.Zero; yield break; }
            var used = new List<Vector2>(Plots[..n]);
            used.Sort((a, b) => a.Y.CompareTo(b.Y));
            foreach (var v in used) yield return v;
        }

        public override void Draw(Painter sb, in BlockSpot s)
        {
            var (sprite, _, at) = Pose(s.C, s.Level, s.Kind);
            if (sb.Recording) sb.Stand(s.Row, s.C.Y, s.Level);
            foreach (var shift in PlantsAt(s.C, s.Level))
            {
                sb.Draw(sprite, at + shift, s.Color);
                R.Note(sprite, at + shift, null, s.Color, s.Seen);
            }
            if (Type.Light == BlockLight.Glow && s.Color.A > 200) R._glows.Add(R.WorldToView(at + new Vector2(sprite.Width / 2f, sprite.Height / 2f)));
        }

        public override bool Outline(Painter sb, Pick p, Vector2 c, Color color)
        {
            var centre = Iso.HexCenter(p.Q, p.R);
            var (sprite, mask, at) = Pose(centre, p.Level, R._world.Edits.BlockAt(p.Q, p.R, p.Level));
            var plants = new List<Vector2>(PlantsAt(centre, p.Level));
            foreach (var shift in plants) foreach (var step in OutlineSteps) sb.Draw(mask, at + shift + step, color);
            foreach (var shift in plants) sb.Draw(sprite, at + shift, Color.White);
            return true;
        }
    }
}
