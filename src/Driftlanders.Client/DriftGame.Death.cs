using System;
using Driftlanders.Core.Sim;
using Microsoft.Xna.Framework;

namespace Driftlanders.Client;

/// <summary>
/// Dying (Miller, 0.2.4): once you have swooned and fallen face down, the screen reddens, YOU DIED comes up,
/// and you pick where to come back: the origin, the cot you last slept on (if you have one), or save and quit.
/// </summary>
public sealed partial class DriftGame
{
    /// <summary>Seconds after dying when the death screen starts to come up (the fall plays out first), and how long it takes.</summary>
    const float DeathScreenAfter = 1.4f, DeathScreenFade = 0.9f;

    /// <summary>Test aids and housekeeping while playing: drop dead, press a respawn button; the inventory shuts when you die.</summary>
    void UpdateDeath(GameSession session)
    {
        if (_options.DieAt > 0 && _elapsed >= _options.DieAt) { _options.DieAt = 0; session.DebugDie(); }
        if (session.MyState is not { Mode: PlayerMode.Dead } me) return;
        if (_ui != null) _ui.Open = false;
        if (_options.RespawnAt > 0 && _elapsed >= _options.RespawnAt && me.FallTime >= DeathScreenAfter)
        {
            _options.RespawnAt = 0;
            session.Respawn(_options.RespawnAtCot);
        }
    }

    void DrawDeathScreen()
    {
        if (_session?.MyState is not { Mode: PlayerMode.Dead } me || me.FallTime < DeathScreenAfter) return;
        float u = Math.Clamp((me.FallTime - DeathScreenAfter) / DeathScreenFade, 0f, 1f);
        u = u * u * (3 - 2 * u);
        int w = WorldRenderer.ViewW, h = WorldRenderer.ViewH, cx = w / 2;
        _sb.Begin(samplerState: Microsoft.Xna.Framework.Graphics.SamplerState.PointClamp);
        // The world sinks into a dark red.
        _sb.Draw(_art.Pixel, new Rectangle(0, 0, w, h), new Color(46, 0, 6) * (0.7f * u));
        // A darker band behind the words.
        _sb.Draw(_art.Pixel, new Rectangle(0, 52, w, 56), new Color(12, 0, 2) * (0.55f * u));
        const string Title = "YOU DIED";
        int tw = _font.Measure(Title) * 5;
        var at = new Vector2((w - tw) / 2, 60);
        _font.Draw(_sb, Title, at + new Vector2(2, 2), Color.Black * u, 5);
        _font.Draw(_sb, Title, at, new Color(196, 32, 32) * u, 5);
        // The buttons come once the words are up, and not under the Escape menu.
        if (u >= 0.999f && !_menuOpen && !_optionsOpen)
        {
            var session = _session;
            bool cot = session.HasSpawnCot;
            bool host = session.IsHost;
            int y = 222;   // below the body, which lies in the middle of the view
            bool dungeon = session.World is { IsDungeon: true };   // one way back inside (0.5.1): the area's arrival point
            if (dungeon) cot = true;
            Button(new Rectangle(cx - 90, y, 180, 24), dungeon ? "Respawn at Checkpoint" : "Respawn at Origin", () => session.Respawn(false));
            y += 30;
            if (cot && !dungeon) { Button(new Rectangle(cx - 90, y, 180, 24), "Respawn at Cot", () => session.Respawn(true)); y += 30; }
            Button(new Rectangle(cx - 90, y, 180, 24), host ? "Save and Quit" : "Quit to Title", SaveAndExit);
            if (!cot) DrawCentered("Sleep on a cot to respawn there.", y + 32, new Color(230, 180, 170), 1);
            else if (!host) DrawCentered("The host saves the world.", y + 32, new Color(230, 180, 170), 1);
        }
        _sb.End();
    }
}
