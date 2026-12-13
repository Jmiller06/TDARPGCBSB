using System.Text;

namespace Driftlanders.Core.Sim;

/// <summary>Chat between the players of a world, and the commands typed into it (a line that starts with a slash).</summary>
public static class Chat
{
    /// <summary>The longest line a player can send.</summary>
    public const int MaxLength = 200;

    /// <summary>A line as it is sent: no control characters, no space at the ends, at most <see cref="MaxLength"/> long.</summary>
    public static string Clean(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        var sb = new StringBuilder();
        foreach (char c in raw)
        {
            if (sb.Length >= MaxLength) break;
            if (c is '\t' or '\n') sb.Append(' ');
            else if (!char.IsControl(c)) sb.Append(c);
        }
        return sb.ToString().Trim();
    }
}
