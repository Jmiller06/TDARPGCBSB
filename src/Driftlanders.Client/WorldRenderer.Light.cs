using System;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// A lantern or torch: where it is in the view (pixels), a number of its own that paces its
/// shimmer and stays the same wherever the camera is, and where it is in the world (pixels,
/// and its height in levels).
/// </summary>
public readonly record struct LightSource(Vector2 View, float Seed, float X, float Y, float Z);

/// <summary>What a light reaches: ground and solid blocks stand in its way.</summary>
public sealed partial class WorldRenderer
{
    /// <summary>How far above the feet of its carrier, or the floor of its cell, a light sits, in levels: enough to shine onto a step one level up.</summary>
    public const float LightHeight = 1.2f;
    /// <summary>How many hexes out from a light its reach is worked out. Its pool ends inside that.</summary>
    const int LightReach = 6;

    /// <summary>Is there a clear line from the light to a point (world pixels, height in levels)?</summary>
    bool Reaches(LightSource l, float x, float y, float h)
    {
        float dx = x - l.X, dy = y - l.Y, dh = h - l.Z;
        int steps = Math.Max(1, (int)MathF.Ceiling(MathF.Sqrt(dx * dx + dy * dy) / 3f));
        for (int i = 1; i < steps; i++)
        {
            float t = i / (float)steps;
            var (q, r) = Hex.FromPixel(l.X + dx * t, l.Y + dy * t);
            if (_world.IsSolid(q, r, (int)MathF.Floor(l.Z + dh * t))) return false;
        }
        return true;
    }

    /// <summary>
    /// Draws, over a white picture the size of the view, the ground and blocks round a light the
    /// way the world draws them, back to front: white where the light reaches a face, black where
    /// something solid stands between. The light's pool is multiplied by it.
    /// </summary>
    public void DrawLightReach(SpriteBatch sb, LightSource l)
    {
        var (lq, lr) = Hex.FromPixel(l.X, l.Y);
        int lh = Iso.HalfRowOf(lq, lr);
        const int W = Iso.HexW, WallH = Iso.HexW / 4 + Art.LevelPx;
        sb.Begin(samplerState: SamplerState.PointClamp, transformMatrix: CameraMatrix());
        for (int d = lh - 2 * LightReach; d <= lh + 2 * LightReach; d++)
            for (int q = lq - LightReach; q <= lq + LightReach; q++)
            {
                if (((d - q) & 1) != 0) continue;
                int r = (d - q) >> 1;
                if (Hex.Distance(q, r, lq, lr) > LightReach) continue;
                var col = _tiles.Span(q, r);
                var blocks = _world.Edits.BlocksIn(q, r);
                if (!col.Any && blocks.Count == 0) continue;
                var c = Iso.HexCenter(q, r);
                var (wx, wy) = Hex.Center(q, r);
                int bi = 0;

                void Block(int i)
                {
                    int level = blocks[i].Key;
                    if (!blocks[i].Value.IsSolid() || !_under.Shows((q, r, level))) return;
                    // Lit from any side it can be seen from, or from above.
                    bool lit = !_world.IsSolid(q, r, level + 1) && Reaches(l, wx, wy, level + 1.1f);
                    for (int side = 0; side < 6 && !lit; side++)
                    {
                        int nq = q + Hex.Neighbors[side].Dq, nr = r + Hex.Neighbors[side].Dr;
                        if (_world.IsSolid(nq, nr, level)) continue;
                        var (nx, ny) = Hex.Center(nq, nr);
                        lit = Reaches(l, nx, ny, level + 0.5f);
                    }
                    var (walls, top) = _art.SolidBlockLook(blocks[i].Value);
                    float topY = c.Y - (level + 1) * Art.LevelPx;
                    var shade = lit ? Color.White : Color.Black;
                    sb.Draw(_art.ShapeOf(walls), new Vector2(c.X - Art.LogW / 2, topY), shade);
                    sb.Draw(_art.ShapeOf(top), new Vector2(c.X - Art.LogW / 2, topY - Art.LogH / 2), shade);
                }

                if (col.Any)
                {
                    int variant = (int)(Hash.Mix(_world.Seed, q, r, 5) % Art.TileVariants);
                    for (int level = col.Lo; level < col.Hi; level++)
                    {
                        while (bi < blocks.Count && blocks[bi].Key < level) Block(bi++);
                        if (!_tiles.GroundAt(col, q, r, level) || !_under.Shows((q, r, level))) continue;
                        var kind = _world.CellKind(q, r, level);
                        // The three sides that face the camera: south-west, south, south-east.
                        for (int f = 0; f < 3; f++)
                        {
                            int nq = f == 0 ? q - 1 : f == 1 ? q : q + 1, nr = f == 2 ? r : r + 1;
                            if (_world.GroundAt(nq, nr, level) || !_under.InSpace((nq, nr, level))) continue;
                            var (nx, ny) = Hex.Center(nq, nr);
                            var part = Art.FaceRect(f, W, WallH);
                            sb.Draw(_art.ShapeOf(_art.CellWalls[(int)kind]), new Vector2(c.X - W / 2 + part.X, c.Y - (level + 1) * Art.LevelPx), part,
                                Reaches(l, nx, ny, level + 0.5f) ? Color.White : Color.Black);
                        }
                        if (_world.GroundAt(q, r, level + 1) || !_under.InSpace((q, r, level + 1))) continue;
                        sb.Draw(_art.ShapeOf(_art.Tops[(int)kind, variant]), new Vector2(c.X - W / 2, c.Y - Iso.HexH / 2 - (level + 1) * Art.LevelPx),
                            Reaches(l, wx, wy, level + 1.1f) ? Color.White : Color.Black);
                    }
                }
                while (bi < blocks.Count) Block(bi++);
            }
        sb.End();
    }
}
