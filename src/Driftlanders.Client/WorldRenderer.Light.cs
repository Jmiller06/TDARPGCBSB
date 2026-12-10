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
    public const float LightHeight = 1.8f;
    /// <summary>How many hexes out from a light its reach is worked out. Its pool ends inside that.</summary>
    const int LightReach = 6;

    /// <summary>
    /// Is there a clear line from the light to a point (world pixels, height in levels)? Ground,
    /// solid blocks and Oak Walls stand in the way. The cell given as <paramref name="skip"/> does
    /// not: the block standing on a patch of ground must not count as shading that ground from itself.
    /// </summary>
    bool Reaches(LightSource l, float x, float y, float h, (int Q, int R, int Level) skip)
    {
        float dx = x - l.X, dy = y - l.Y, dh = h - l.Z;
        float dist = MathF.Sqrt(dx * dx + dy * dy);
        int steps = Math.Max(1, (int)MathF.Ceiling(dist / 3f));
        bool walls = _world.Edits.WallCount > 0;
        for (int i = 1; i < steps; i++)
        {
            float t = i / (float)steps, sx = l.X + dx * t, sy = l.Y + dy * t, sh = l.Z + dh * t;
            var (q, r) = Hex.FromPixel(sx, sy);
            int level = (int)MathF.Floor(sh);
            if ((q, r, level) != skip && _world.IsSolid(q, r, level)) return false;
            // Walls are thin: not right at the light (held against one) nor right at the point lit (a wall runs through its hex).
            if (walls && dist * t > 4f && dist * (1f - t) > 4.5f && _world.WallDistance(sx, sy, sh - 0.01f, 0.02f) < IslandWorld.WallHalfWidth + 0.3f) return false;
        }
        return true;
    }

    readonly System.Collections.Generic.List<(int Slot, WallPiece Piece)> _litWalls = new();

    /// <summary>What an unlit face still gets of a light: a little, so shade reads as shade and not as a hole.</summary>
    const float ShadeFloor = 0.1f;
    static readonly (float X, float Y)[] Spread = { (0, 0), (6, 0), (-6, 0), (3, 5.2f), (-3, 5.2f), (3, -5.2f), (-3, -5.2f) };

    /// <summary>How much of a patch round a point the light reaches, as a grey: tested at seven spots, so shade comes on by degrees.</summary>
    Color Share(LightSource l, float x, float y, float h, (int Q, int R, int Level) skip)
    {
        int lit = 0;
        foreach (var (ox, oy) in Spread)
            if (Reaches(l, x + ox, y + oy, h, skip)) lit++;
        float k = ShadeFloor + (1f - ShadeFloor) * lit / Spread.Length;
        return new Color(k, k, k, 1f);
    }

    /// <summary>
    /// Draws, over a white picture, the ground and blocks round a light the way the world draws
    /// them, back to front: white where the light reaches a face, dark where something solid
    /// stands between. The light's pool is multiplied by it. <paramref name="scale"/> is the size
    /// of that picture against the view: drawn small and stretched back, its edges come out soft.
    /// </summary>
    public void DrawLightReach(SpriteBatch sb, LightSource l, float scale)
    {
        var (lq, lr) = Hex.FromPixel(l.X, l.Y);
        int lh = Iso.HalfRowOf(lq, lr);
        const int W = Iso.HexW, WallH = Iso.HexW / 4 + Art.LevelPx;
        var none = (int.MinValue, 0, 0);
        // Oak Walls near it, a quarter at a time as the world draws them: each as lit as the side of it that faces the camera.
        _litWalls.Clear();
        if (_world.Edits.WallCount > 0)
            for (int q = lq - LightReach; q <= lq + LightReach; q++)
                for (int r = lr - LightReach; r <= lr + LightReach; r++)
                    foreach (var (dir, level) in _world.Edits.WallsFrom(q, r))
                    {
                        var (dq, dr) = Hex.Neighbors[dir];
                        if (!_under.Shows((q, r, level)) && !_under.Shows((q + dq, r + dr, level))) continue;
                        var (ax, ay) = Hex.Center(q, r);
                        var (bx, by) = Hex.Center(q + dq, r + dr);
                        var foot = Iso.HexCenter(q, r) - new Vector2(0, level * Art.LevelPx);
                        bool covered = _world.Edits.HasWall(q, r, dir, level + 1);
                        int h = Iso.HalfRowOf(q, r), dh = Iso.HalfRowOf(dq, dr);
                        for (int i = 0; i < 4; i++)
                        {
                            if ((i == 0 && _world.Edits.BlockAt(q, r, level).IsSolid()) || (i == 3 && _world.Edits.BlockAt(q + dq, r + dr, level).IsSolid())) continue;
                            float t = (i + 0.5f) / 4f, mx = ax + (bx - ax) * t, my = ay + (by - ay) * t;
                            // The side that shows is the south one; a wall seen end on shows whichever side the light is on.
                            float ox = dir == 2 ? (l.X < mx ? -6f : 6f) : 0f, oy = dir == 2 ? 0f : 6f;
                            _litWalls.Add((i < 2 ? h : h + dh, new WallPiece(foot, dir, i, Share(l, mx + ox, my + oy, level + 0.5f, none), float.MinValue, covered)));
                        }
                    }
        sb.Begin(samplerState: SamplerState.LinearClamp, transformMatrix: CameraMatrix() * Matrix.CreateScale(scale, scale, 1));
        for (int d = lh - 2 * LightReach - 2; d <= lh + 2 * LightReach + 2; d++)
        {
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
                    // As lit as its best lit side, or its top.
                    float best = _world.IsSolid(q, r, level + 1) ? 0f : Share(l, wx, wy, level + 1.1f, none).R;
                    for (int side = 0; side < 6; side++)
                    {
                        int nq = q + Hex.Neighbors[side].Dq, nr = r + Hex.Neighbors[side].Dr;
                        if (_world.IsSolid(nq, nr, level)) continue;
                        var (nx, ny) = Hex.Center(nq, nr);
                        best = MathF.Max(best, Share(l, (nx + wx) / 2, (ny + wy) / 2, level + 0.5f, (q, r, level)).R);
                    }
                    var (walls, top) = _art.SolidBlockLook(blocks[i].Value);
                    float topY = c.Y - (level + 1) * Art.LevelPx;
                    int grey = Math.Max((int)best, (int)(ShadeFloor * 255)); var shade = new Color(grey, grey, grey, 255);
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
                                Share(l, nx, ny, level + 0.5f, none));
                        }
                        if (_world.GroundAt(q, r, level + 1) || !_under.InSpace((q, r, level + 1))) continue;
                        sb.Draw(_art.ShapeOf(_art.Tops[(int)kind, variant]), new Vector2(c.X - W / 2, c.Y - Iso.HexH / 2 - (level + 1) * Art.LevelPx),
                            Share(l, wx, wy, level + 1.1f, (q, r, level + 1)));
                    }
                }
                while (bi < blocks.Count) Block(bi++);
            }
            foreach (var (slot, piece) in _litWalls)
                if (slot == d) DrawWallPiece(sb, piece, shape: true);
        }
        sb.End();
    }
}
