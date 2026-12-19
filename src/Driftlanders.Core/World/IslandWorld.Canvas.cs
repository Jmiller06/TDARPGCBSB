using System;
using System.Collections.Generic;

namespace Driftlanders.Core.World;

/// <summary>
/// Creator Canvas (Miller, 0.4.2): a world that is only a flat patch of grass about one screen across, for designing
/// structures to export. Nothing grows on it, no creatures come, and things can be placed anywhere on it.
/// </summary>
public sealed partial class IslandWorld
{
    /// <summary>This world is a Creator Canvas, not a seeded sky of islands.</summary>
    public bool IsCanvas { get; private init; }

    /// <summary>How far from a player (in hexes, and in levels up or down) things can be placed and taken: 3 in a world, the whole canvas there.</summary>
    public int PlaceRange { get; private init; } = Sim.SimConfig.PlaceRange;

    /// <summary>The seed a canvas is made with (it only sets the canvas's spawn tile, which is the same for every seed).</summary>
    public const int CanvasSeed = 1;

    /// <summary>How deep the canvas's ground is: Aetherroot at -3, dirt at -2, grass at -1, so its surface is level 0.</summary>
    public const int CanvasDepth = 3;

    /// <summary>
    /// How far the canvas reaches from the middle of its spawn tile, in world pixels: east and west, north, south. On
    /// screen (1.39 and 0.8 screen pixels per world pixel) that is about 560 by 240 of the 640 by 360 view, leaving room for
    /// the buttons above and the toolbar below.
    /// </summary>
    public const float CanvasHalfWidth = 200f, CanvasNorth = 165f, CanvasSouth = 135f;

    /// <summary>Reach on the canvas: from the hidden builder, past every edge of it.</summary>
    const int CanvasReach = 40;

    /// <summary>A new, empty Creator Canvas.</summary>
    public static IslandWorld CreateCanvas() => new(CanvasSeed) { IsCanvas = true, PlaceRange = CanvasReach };

    /// <summary>The hex at the middle of the canvas, which structures are measured from.</summary>
    public (int Q, int R) CanvasOrigin => SpawnTile;

    /// <summary>Is this hex part of the canvas's ground?</summary>
    public bool OnCanvas(int q, int r)
    {
        if (!IsCanvas) return false;
        var (oq, or) = SpawnTile;
        var (ox, oy) = Hex.Center(oq, or);
        var (x, y) = Hex.Center(q, r);
        float dx = x - ox, dy = y - oy;
        return MathF.Abs(dx) <= CanvasHalfWidth && dy >= -CanvasNorth && dy <= CanvasSouth;
    }

    List<(int Q, int R)>? _canvasHexes;

    /// <summary>Every hex of the canvas, and a ring <paramref name="margin"/> hexes wide of the sky round it (things can hang out over its edges).</summary>
    public IReadOnlyList<(int Q, int R)> CanvasHexes(int margin = 0)
    {
        if (margin == 0 && _canvasHexes != null) return _canvasHexes;
        var list = new List<(int Q, int R)>();
        var (oq, or) = SpawnTile;
        int reachQ = (int)(CanvasHalfWidth / Hex.ColStep) + 2 + margin, reachR = (int)((CanvasNorth + CanvasSouth) / Hex.Width) + 2 + margin + reachQ;
        var inside = new HashSet<(int, int)>();
        for (int q = oq - reachQ; q <= oq + reachQ; q++)
            for (int r = or - reachR; r <= or + reachR; r++)
                if (OnCanvas(q, r)) inside.Add((q, r));
        for (int q = oq - reachQ; q <= oq + reachQ; q++)
            for (int r = or - reachR; r <= or + reachR; r++)
            {
                bool near = inside.Contains((q, r));
                for (int dq = -margin; dq <= margin && !near; dq++)
                    for (int dr = -margin; dr <= margin && !near; dr++)
                        if (Hex.Distance(q, r, q + dq, r + dr) <= margin && inside.Contains((q + dq, r + dr))) near = true;
                if (near) list.Add((q, r));
            }
        if (margin == 0) _canvasHexes = list;
        return list;
    }

    /// <summary>The canvas's column at a hex: flat grass over a little dirt and Aetherroot, or open sky off its edges.</summary>
    ColumnGen CanvasColumn(int q, int r) => OnCanvas(q, r)
        ? new ColumnGen(true, 0, -CanvasDepth, TileKind.Grass, 1)
        : default;
}
