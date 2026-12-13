using System;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// Furniture art (0.2.4): the Simple Cot turned its three ways, and a player asleep on it. Both are built as little
/// 3D models (sticks, a woven fiber bed, a body lying on its back) and painted point by point through the camera's
/// projection, so every way they turn is drawn the same.
/// </summary>
public sealed partial class Art
{
    /// <summary>A cot for each axis (0 to 2): <see cref="FurnitureW"/> by <see cref="FurnitureH"/>, the hex centre on its floor at <see cref="FurnitureAnchor"/>.</summary>
    public readonly Texture2D[] Cots = new Texture2D[3];
    /// <summary>A player asleep on a cot of each axis, drawn over the cot with the same anchor.</summary>
    public readonly Texture2D[] Sleepers = new Texture2D[3];

    public const int FurnitureW = 40, FurnitureH = 34;
    public static readonly Vector2 FurnitureAnchor = new(20, 24);

    // The stick palette (Miller, 0.2.3: things made of sticks use it), and woven fiber.
    static readonly Color StickLight = new(150, 104, 62), StickDark = new(122, 84, 50), Lashing = new(200, 186, 120);
    static readonly Color FiberLight = new(206, 190, 124), FiberDark = new(176, 158, 98);
    // The player doll's own colours: skin, linen underclothes, the belt and feet, and the outline.
    static readonly Color Skin = new(195, 132, 109), Linen = new(238, 237, 235), Belt = new(69, 54, 53), Outline = new(60, 50, 51);

    /// <summary>Paints points of a model into a small picture, keeping for each pixel the point nearest the camera.</summary>
    sealed class Splat
    {
        public readonly int W, H;
        public readonly Color[] Px;
        readonly float[] _depth;
        readonly byte[] _part;
        /// <summary>Which part the points painted now belong to (for the lines between parts; 0 for none).</summary>
        public byte Part;
        readonly float _ax, _ay, _scale;
        readonly Vector2 _anchor;
        public Splat(int w, int h, Vector2 anchor, int axis, float scale = 1f)
        {
            W = w; H = h; _anchor = anchor; _scale = scale;
            Px = new Color[w * h];
            _depth = new float[w * h];
            _part = new byte[w * h];
            Array.Fill(_depth, float.NegativeInfinity);
            (_ax, _ay) = IslandWorld.CotAxisVector(axis);
        }

        /// <summary>
        /// One point, in the cot's own frame: u along it (minus is the head end), v across it, both in world pixels;
        /// z in screen pixels above the floor. (nu, nv, nz) is the surface's outward normal there, for the light.
        /// </summary>
        public void Point(float u, float v, float z, float nu, float nv, float nz, Color c)
        {
            float wx = u * _ax - v * _ay, wy = u * _ay + v * _ax;
            var s = Iso.ToScreen(wx, wy) * _scale;
            int x = (int)MathF.Floor(_anchor.X + s.X), y = (int)MathF.Floor(_anchor.Y + s.Y - z * _scale);
            if (x < 0 || y < 0 || x >= W || y >= H) return;
            // Nearer the camera is further south (on the same pixel, that is also higher up).
            int i = y * W + x;
            if (wy < _depth[i] - 0.001f) return;
            _depth[i] = wy;
            _part[i] = Part;
            // Light from the south-west, above.
            float nx = nu * _ax - nv * _ay, ny = nu * _ay + nv * _ax;
            float len = MathF.Sqrt(nx * nx + ny * ny + nz * nz);
            float lit = len < 1e-4f ? 1f : (nx * -0.42f + ny * 0.45f + nz * 0.79f) / len;
            Px[i] = Shade(c, 0.66f + 0.34f * Math.Clamp(lit, 0f, 1f) + (lit > 0.9f ? 0.06f : 0f));
        }

        /// <summary>A solid round stick from one point to another (u, v, z as for <see cref="Point"/>), r thick.</summary>
        public void Stick(Vector3 a, Vector3 b, float r, Func<float, Color> color)
        {
            var d = b - a;
            float len = d.Length();
            var dir = d / len;
            // Two directions square to the stick, to go round it.
            var side = MathF.Abs(dir.Z) < 0.9f ? Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitZ)) : Vector3.UnitX;
            var up = Vector3.Cross(side, dir);
            for (float t = 0; t <= len; t += 0.12f)
                for (float ang = 0; ang < MathF.Tau; ang += 0.25f)
                {
                    var n = side * MathF.Cos(ang) + up * MathF.Sin(ang);
                    var p = a + dir * t + n * r;
                    Point(p.X, p.Y, p.Z, n.X, n.Y, n.Z, color(t / len));
                }
        }

        /// <summary>A solid egg shape centred at c with half-sizes s (u, v in world pixels, z in screen pixels).</summary>
        public void Blob(Vector3 c, Vector3 s, Func<Vector3, Color> color)
        {
            for (float th = 0; th <= MathF.PI; th += 0.05f)
                for (float ph = 0; ph < MathF.Tau; ph += 0.05f)
                {
                    var n = new Vector3(MathF.Sin(th) * MathF.Cos(ph), MathF.Sin(th) * MathF.Sin(ph), MathF.Cos(th));
                    var p = c + n * s;
                    Point(p.X, p.Y, p.Z, n.X / s.X, n.Y / s.Y, n.Z / s.Z, color(n));
                }
        }

        /// <summary>
        /// A dark line where one part passes in front of another: on the pixels of the part behind, next to the part
        /// in front. Parts numbered 0 get none.
        /// </summary>
        public void PartLines(Color ink)
        {
            var copy = (Color[])Px.Clone();
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    if (copy[i].A == 0 || _part[i] == 0) continue;
                    foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                        int j = ny * W + nx;
                        if (copy[j].A != 0 && _part[j] != 0 && _part[j] != _part[i] && _depth[j] > _depth[i] + 0.25f) { Px[i] = ink; break; }
                    }
                }
        }

        /// <summary>A dark line round everything painted, one pixel wide, on the outside.</summary>
        public void Outline(Color ink)
        {
            var copy = (Color[])Px.Clone();
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    if (copy[y * W + x].A != 0) continue;
                    bool next = x > 0 && copy[y * W + x - 1].A != 0 || x < W - 1 && copy[y * W + x + 1].A != 0
                        || y > 0 && copy[(y - 1) * W + x].A != 0 || y < H - 1 && copy[(y + 1) * W + x].A != 0;
                    if (next) Px[y * W + x] = ink;
                }
        }

        public Texture2D ToTexture(GraphicsDevice gd)
        {
            var t = new Texture2D(gd, W, H);
            t.SetData(Px);
            return t;
        }
    }

    static float CotTopPx => IslandWorld.CotTop * LevelPx;

    /// <summary>The Simple Cot: crossed stick legs at each end, a stick rail down each side, fiber woven between them.</summary>
    static void PaintCot(Splat s)
    {
        const float L = IslandWorld.CotHalfLength, W = IslandWorld.CotHalfWidth;
        float top = CotTopPx;
        Color Stick(float t) => (int)(t * 9) % 4 == 0 ? StickDark : StickLight;
        // The woven bed, sagging a little between the rails, under the rails so they show on top of it.
        for (float u = -L + 0.6f; u <= L - 0.6f; u += 0.1f)
            for (float v = -W + 0.5f; v <= W - 0.5f; v += 0.1f)
            {
                float sag = 0.6f * (1f - v * v / (W * W));
                bool over = ((int)MathF.Floor((u + L) / 1.4f) + (int)MathF.Floor((v + W) / 1.4f)) % 2 == 0;
                s.Point(u, v, top - sag, 0, 0, 1, over ? FiberLight : FiberDark);
            }
        // Crossed legs at each end, lashed where they cross, standing on the floor.
        foreach (float end in new[] { -L + 1.6f, L - 1.6f })
        {
            s.Stick(new Vector3(end, -W, 0), new Vector3(end, W, top - 0.4f), 0.55f, Stick);
            s.Stick(new Vector3(end, W, 0), new Vector3(end, -W, top - 0.4f), 0.55f, Stick);
            s.Blob(new Vector3(end, 0, top / 2f - 0.2f), new Vector3(0.7f, 0.8f, 0.9f), _ => Lashing);
        }
        // The side rails and the end bars.
        s.Stick(new Vector3(-L, -W, top), new Vector3(L, -W, top), 0.75f, Stick);
        s.Stick(new Vector3(-L, W, top), new Vector3(L, W, top), 0.75f, Stick);
        s.Stick(new Vector3(-L + 0.4f, -W, top), new Vector3(-L + 0.4f, W, top), 0.6f, Stick);
        s.Stick(new Vector3(L - 0.4f, -W, top), new Vector3(L - 0.4f, W, top), 0.6f, Stick);
        // Fiber lashings where the bars meet the rails.
        foreach (float u in new[] { -L + 0.6f, L - 0.6f })
            foreach (float v in new[] { -W, W })
                s.Blob(new Vector3(u, v, top + 0.2f), new Vector3(0.8f, 0.8f, 0.9f), _ => Lashing);
    }

    /// <summary>
    /// A player asleep on their back along the cot: head on a fiber roll at the head end, a linen blanket pulled up
    /// to the shoulders, with their feet making a bump at the end.
    /// </summary>
    static void PaintSleeper(Splat s)
    {
        float top = CotTopPx;
        // A rolled-up bundle of fiber for a pillow.
        s.Part = 1;
        s.Blob(new Vector3(-7.7f, 0, top + 0.9f), new Vector3(1.4f, 3.3f, 1.1f), _ => FiberLight);
        // Shoulders, just showing above the blanket.
        s.Part = 2;
        s.Blob(new Vector3(-4.6f, 0, top + 1.8f), new Vector3(1.3f, 2.6f, 1.6f), _ => Skin);
        // The blanket: how high the body under it stands along the cot (chest, belly, legs, the feet's bump).
        static float Body(float u) =>
            u < -4.2f ? 0f : u < -1f ? 3.2f : u < 2.5f ? 3.2f - (u + 1f) * 0.25f : u < 6.8f ? 2.3f : u < 8.8f ? 2.3f + 1.4f * MathF.Sin((u - 6.8f) / 2f * MathF.PI) : 0f;
        const float Half = 3.3f;
        float Height(float u, float v)
        {
            float b = Body(u);
            if (b <= 0f || MathF.Abs(v) > Half) return -1f;
            float k = MathF.Abs(v) / Half;
            return top + 0.3f + b * MathF.Sqrt(MathF.Max(0f, 1f - k * k * k * k));
        }
        s.Part = 3;
        for (float u = -4.2f; u <= 8.8f; u += 0.08f)
            for (float v = -Half; v <= Half; v += 0.08f)
            {
                float z = Height(u, v);
                if (z < 0) continue;
                float du = (Height(u + 0.2f, v) is var a && a >= 0 ? a : z) - (Height(u - 0.2f, v) is var b && b >= 0 ? b : z);
                float dv = (Height(u, v + 0.2f) is var c && c >= 0 ? c : top) - (Height(u, v - 0.2f) is var d && d >= 0 ? d : top);
                // The hem turned down at the shoulders is a little brighter; faint folds run across the rest.
                var col = u < -3.4f ? Linen : ((int)MathF.Floor((u + v * 0.3f) * 0.9f) % 3 == 0 ? Shade(Linen, 0.93f) : Shade(Linen, 0.98f));
                s.Point(u, v, z, -du / 0.4f, -dv / 0.4f, 1f, col);
            }
        // The head on the pillow, face up.
        s.Part = 6;
        s.Blob(new Vector3(-7.0f, 0, top + 3.4f), new Vector3(2.4f, 2.5f, 2.8f), _ => Skin);
    }

    void LoadFurniture(GraphicsDevice gd)
    {
        for (int axis = 0; axis < 3; axis++)
        {
            var cot = new Splat(FurnitureW, FurnitureH, FurnitureAnchor, axis);
            PaintCot(cot);
            cot.Outline(new Color(64, 44, 30));
            Cots[axis] = cot.ToTexture(gd);
            var sleeper = new Splat(FurnitureW, FurnitureH, FurnitureAnchor, axis);
            PaintSleeper(sleeper);
            sleeper.PartLines(Outline);
            sleeper.Outline(Outline);
            Sleepers[axis] = sleeper.ToTexture(gd);
        }
        // Dev aid: DRIFT_DUMP_FURNITURE=dir writes the pictures out to look at.
        if (Environment.GetEnvironmentVariable("DRIFT_DUMP_FURNITURE") is { Length: > 0 } dump)
            for (int axis = 0; axis < 3; axis++)
            {
                using (var f = System.IO.File.Create(System.IO.Path.Combine(dump, $"cot_{axis}.png"))) Cots[axis].SaveAsPng(f, FurnitureW, FurnitureH);
                using (var f = System.IO.File.Create(System.IO.Path.Combine(dump, $"sleeper_{axis}.png"))) Sleepers[axis].SaveAsPng(f, FurnitureW, FurnitureH);
            }
        if (TryLoad("icon_simple_cot.png") is { } icon) Icons[ItemId.SimpleCot] = icon;
        else
        {
            // The cot side on, shrunk to fit the slot.
            var small = new Splat(16, 16, new Vector2(8, 11), 0, 0.5f);
            PaintCot(small);
            small.Outline(Ink);
            Icons[ItemId.SimpleCot] = small.ToTexture(gd);
        }
    }

    void DisposeFurniture()
    {
        foreach (var t in Cots) t?.Dispose();
        foreach (var t in Sleepers) t?.Dispose();
    }
}
