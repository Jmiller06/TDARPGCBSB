using System;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;

namespace Driftlanders.Client;

/// <summary>Where a torch sits on screen, for drawing it and for picking it with the mouse.</summary>
public static class TorchLayout
{
    /// <summary>From a torch's foot to its flame, for a torch leaning by <paramref name="lean"/> radians.</summary>
    public static Vector2 Tip(float lean) => new(MathF.Sin(lean) * 14f, -MathF.Cos(lean) * 14f);

    /// <summary>
    /// Where a torch in the cell at <paramref name="level"/> of the hex centred at c
    /// is drawn: the screen point of its foot, and how far it leans. One standing
    /// on the floor is upright in the middle; a sconce has its foot part way up
    /// the face it hangs on and leans out from it.
    /// </summary>
    public static (Vector2 Foot, float Lean) Pose(IslandWorld world, Vector2 c, int level, BlockKind kind, (int Q, int R)? cell = null)
    {
        if (kind.TorchFace() is >= 0 and var face)
        {
            // Hung on the log or beam in its own cell: foot on that side of the block, leaning out from it.
            var o = Iso.HexCenter(Hex.Neighbors[face].Dq, Hex.Neighbors[face].Dr);
            var at = c + o * 0.3f - new Vector2(0, level * Art.LevelPx + 4);
            return (new Vector2(MathF.Round(at.X) + 0.5f, MathF.Round(at.Y)), o.X > 0 ? 0.5f : o.X < 0 ? -0.5f : 0f);
        }
        int mount = kind.TorchMount();
        if (mount < 0) return (new Vector2(MathF.Round(c.X) + 0.5f, MathF.Round(c.Y - level * Art.LevelPx) + 1), 0f);
        var (dq, dr) = Hex.Neighbors[mount];
        var toward = Iso.HexCenter(dq, dr);
        // A log or beam is half a hex wide, so its face is further off than a cell of ground's.
        int cq = (int)MathF.Round(c.X / Iso.ColW);
        var (q, r) = cell ?? (cq, (int)MathF.Round((c.Y - Iso.HalfRow * cq) / Iso.HexH));
        float reach = !world.GroundAt(q + dq, r + dr, level) && world.Edits.BlockAt(q + dq, r + dr, level).IsSolid() ? 0.7f : 0.44f;
        var foot = c + toward * reach - new Vector2(0, level * Art.LevelPx + 4);
        float lean = toward.X > 0 ? -0.5f : toward.X < 0 ? 0.5f : 0f;
        return (new Vector2(MathF.Round(foot.X) + 0.5f, MathF.Round(foot.Y)), lean);
    }
}
