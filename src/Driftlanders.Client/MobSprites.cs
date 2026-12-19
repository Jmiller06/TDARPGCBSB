using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

public enum MobPose { Stand, Walk, Root, Idle }

/// <summary>
/// One kind of creature's pictures: standing, walking and rooting, facing
/// each of four ways. Art lives in art/mobs/ as &lt;name&gt;_&lt;direction&gt;.png,
/// &lt;name&gt;_walk_&lt;direction&gt;.png and &lt;name&gt;_root_&lt;direction&gt;.png, the last two
/// with their frames side by side, each as wide as it is tall. A missing
/// west is east mirrored; with no art at all a built-in placeholder is drawn.
/// </summary>
public sealed class MobSprites : IDisposable
{
    /// <summary>World pixels covered in one turn of the walk frames.</summary>
    public const float Stride = 14f;
    static readonly string[] DirNames = { "south", "east", "north", "west" };

    readonly Texture2D?[] _stand = new Texture2D?[4], _walk = new Texture2D?[4], _root = new Texture2D?[4], _idle = new Texture2D?[4], _mask = new Texture2D?[4];
    readonly bool[] _mirror = new bool[4];
    readonly Texture2D _fallback, _fallbackMask;
    Vector2 _feet;

    public MobSprites(GraphicsDevice gd, string name, Func<string, Texture2D?> load, Texture2D fallback)
    {
        _fallback = fallback;
        _fallbackMask = MakeMask(gd, fallback, fallback.Width, fallback.Height);
        for (int d = 0; d < 4; d++)
        {
            _stand[d] = load(Path.Combine("mobs", $"{name}_{DirNames[d]}.png"));
            _walk[d] = load(Path.Combine("mobs", $"{name}_walk_{DirNames[d]}.png"));
            _root[d] = load(Path.Combine("mobs", $"{name}_root_{DirNames[d]}.png"));
            _idle[d] = load(Path.Combine("mobs", $"{name}_idle_{DirNames[d]}.png"));
        }
        // No west of its own: east turned round.
        if (_stand[3] == null && _stand[1] != null) { _stand[3] = _stand[1]; _walk[3] = _walk[1]; _root[3] = _root[1]; _idle[3] = _idle[1]; _mirror[3] = true; }
        for (int d = 0; d < 4; d++)
            if (_stand[d] is { } t) _mask[d] = MakeMask(gd, t, t.Height, t.Height);
        if (_stand[0] is { } south) _feet = new Vector2(south.Height / 2f, LowestRow(south) + 1);
    }

    /// <summary>Has it an idle strip of its own facing that way (0.4.3: the Herald's float)?</summary>
    public bool HasIdle(DollFacing facing) => _idle[(int)facing] != null;

    /// <summary>Has it real art at all, rather than the built-in placeholder?</summary>
    public bool HasArt => _stand[0] != null;

    public void Draw(Painter sb, Vector2 feet, DollFacing facing, MobPose pose, float phase, Color color, float scale = 1f)
    {
        int d = (int)facing;
        if (_stand[d] is not { } stand)
        {
            // Placeholder: one side view, turned to match left or right.
            var fx = facing == DollFacing.West ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
            float bob = pose == MobPose.Stand ? 0 : MathF.Round(MathF.Sin(phase * MathF.PI * 4f) * 0.6f);
            sb.Draw(_fallback, feet + new Vector2(0, pose == MobPose.Root ? 1 + bob : bob), null, color, 0, new Vector2(_fallback.Width / 2f, _fallback.Height - 1), scale, fx, 0);
            return;
        }
        var flip = _mirror[d] ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
        var strip = pose switch { MobPose.Walk => _walk[d], MobPose.Root => _root[d], MobPose.Idle => _idle[d], _ => null };
        int size = stand.Height;
        if (strip != null)
        {
            int frames = Math.Max(1, strip.Width / strip.Height);
            int frame = Math.Min((int)(phase * frames), frames - 1);
            sb.Draw(strip, feet, new Rectangle(frame * strip.Height, 0, strip.Height, strip.Height), color, 0, _feet, scale, flip, 0);
        }
        else sb.Draw(stand, feet, new Rectangle(0, 0, size, size), color, 0, _feet, scale, flip, 0);
    }

    /// <summary>The creature's standing shape in one flat colour, for the flash when it is hit.</summary>
    public void DrawFlash(Painter sb, Vector2 feet, DollFacing facing, Color color, float scale = 1f)
    {
        int d = (int)facing;
        if (_mask[d] is { } mask) sb.Draw(mask, feet, null, color, 0, _feet, scale, _mirror[d] ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        else sb.Draw(_fallbackMask, feet, null, color, 0, new Vector2(_fallback.Width / 2f, _fallback.Height - 1), scale, facing == DollFacing.West ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
    }

    static int LowestRow(Texture2D tex)
    {
        int size = tex.Height;
        var data = new Color[tex.Width * tex.Height];
        tex.GetData(data);
        for (int y = size - 1; y >= 0; y--)
            for (int x = 0; x < size; x++)
                if (data[y * tex.Width + x].A > 40) return y;
        return size - 1;
    }

    static Texture2D MakeMask(GraphicsDevice gd, Texture2D tex, int w, int h)
    {
        var src = new Color[tex.Width * tex.Height];
        tex.GetData(src);
        var data = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                data[y * w + x] = src[y * tex.Width + x].A > 40 ? Color.White : Color.Transparent;
        var mask = new Texture2D(gd, w, h);
        mask.SetData(data);
        return mask;
    }

    public void Dispose()
    {
        _fallbackMask.Dispose();
        foreach (var t in _mask) t?.Dispose();
        for (int d = 0; d < 4; d++)
        {
            if (_mirror[d]) continue;
            _stand[d]?.Dispose(); _walk[d]?.Dispose(); _root[d]?.Dispose(); _idle[d]?.Dispose();
        }
    }
}
