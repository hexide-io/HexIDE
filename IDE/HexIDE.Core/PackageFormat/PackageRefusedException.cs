namespace HexIDE.PackageFormat;

/// <summary>Why HexIDE won't take a package. The message is for the person installing it, or the publisher making it.</summary>
/// <param name="isIncompatible">Whether nothing is wrong with the package but that this HexIDE is too old for it, or too new.</param>
public sealed class PackageRefusedException(string message, bool isIncompatible = false) : Exception(message)
{
    public bool IsIncompatible { get; } = isIncompatible;

    /// <summary><paramref name="text"/> from a package, as a message may show it: short, and in characters that can't hide or
    /// reorder what's around them.</summary>
    internal static string Shown(string text)
    {
        const int most = 60;
        var shown = new System.Text.StringBuilder();
        foreach (var c in text.Length > most ? text[..most] : text)
            shown.Append(c is >= ' ' and <= '~' ? c : $"\\u{(int)c:X4}");
        return text.Length > most ? shown + "..." : shown.ToString();
    }
}
