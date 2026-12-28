using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;
/// <summary>The sky gradient and the cloud layers behind the islands.</summary>
public sealed partial class WorldRenderer
{
    public void DrawSky(SpriteBatch sb, float brightness, double time)
    {
        var dayTop = new Color(84, 140, 210); var dayBottom = new Color(196, 220, 240);
        var nightTop = new Color(4, 5, 12); var nightBottom = new Color(16, 20, 36);
        var top = Color.Lerp(nightTop, dayTop, brightness);
        var bottom = Color.Lerp(nightBottom, dayBottom, brightness);

        // A dungeon area with nothing round it (0.5.1): black, and no clouds.
        if (_world.Surroundings == Driftlanders.Core.Dungeons.Surroundings.Void)
        {
            sb.Begin(samplerState: SamplerState.PointClamp, transformMatrix: ToTarget);
            sb.Draw(_art.Pixel, new Rectangle(0, 0, ViewW, ViewH), Color.Black);
            sb.End();
            return;
        }
        sb.Begin(samplerState: SamplerState.PointClamp, transformMatrix: ToTarget);
        for (int y = 0; y < ViewH; y += 4)
            sb.Draw(_art.Pixel, new Rectangle(0, y, ViewW, 4), Color.Lerp(top, bottom, y / (float)ViewH));
        sb.End();

        // The cloud sea, far below the islands: two layers that move slower
        // than the camera, which sells the height.
        DrawCloudLayer(sb, parallax: 0.35f, cell: new Vector2(150, 70), drift: 4f, time, Color.Lerp(new Color(30, 34, 52), new Color(170, 190, 215), brightness) * 0.9f, salt: 1, scale: 1.4f);
        DrawCloudLayer(sb, parallax: 0.6f, cell: new Vector2(190, 90), drift: 9f, time, Color.Lerp(new Color(40, 44, 64), new Color(230, 238, 248), brightness), salt: 2, scale: 1.8f);
    }

    void DrawCloudLayer(SpriteBatch sb, float parallax, Vector2 cell, float drift, double time, Color color, int salt, float scale)
    {
        var m = DrawMatrix(parallax);
        sb.Begin(samplerState: SamplerState.PointClamp, transformMatrix: m);
        float shift = (float)(time * drift % 100000);
        float halfW = ViewW / 2f / Zoom + 200, halfH = ViewH / 2f / Zoom + 100;
        var c = Camera * parallax;
        int x0 = (int)MathF.Floor((c.X - halfW - shift) / cell.X), x1 = (int)MathF.Ceiling((c.X + halfW - shift) / cell.X);
        int y0 = (int)MathF.Floor((c.Y - halfH) / cell.Y), y1 = (int)MathF.Ceiling((c.Y + halfH) / cell.Y);
        for (int cy = y0; cy <= y1; cy++)
            for (int cx = x0; cx <= x1; cx++)
            {
                if (Hash.Unit(salt, cx, cy, 40) < 0.25f) continue;
                float ox = Hash.Unit(salt, cx, cy, 41) * cell.X, oy = Hash.Unit(salt, cx, cy, 42) * cell.Y;
                float s = scale * (0.7f + Hash.Unit(salt, cx, cy, 43) * 0.8f);
                var pos = new Vector2(cx * cell.X + ox + shift, cy * cell.Y + oy);
                pos = new Vector2(MathF.Round(pos.X), MathF.Round(pos.Y));
                sb.Draw(_art.Cloud, pos, null, color, 0, new Vector2(48, 22), s, SpriteEffects.None, 0);
            }
        sb.End();
    }
}
