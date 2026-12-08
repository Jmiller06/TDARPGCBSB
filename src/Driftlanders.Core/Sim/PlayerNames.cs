namespace Driftlanders.Core.Sim;

/// <summary>The rules for display names, shared by the options screen and the host.</summary>
public static class PlayerNames
{
    public const int MaxLength = 16;

    /// <summary>Letters, digits, spaces and a few marks, at most MaxLength long.</summary>
    public static string Clean(string raw)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in raw)
            if (IsNameChar(c) && sb.Length < MaxLength) sb.Append(c);
        return sb.ToString().Trim();
    }

    public static bool IsNameChar(char c) => c < 128 && (char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.' or '\'' or '!');
}
