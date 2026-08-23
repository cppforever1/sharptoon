namespace SharpToon;

/// <summary>
/// The active delimiter used by TOON headers, inline arrays, tabular rows and keyed entry rows.
/// </summary>
public enum ToonDelimiter
{
    /// <summary>Comma (<c>,</c>). The default; never spelled out in a bracket segment.</summary>
    Comma = 0,

    /// <summary>Horizontal tab (U+0009).</summary>
    Tab = 1,

    /// <summary>Pipe (<c>|</c>).</summary>
    Pipe = 2,
}

/// <summary>Extension helpers for <see cref="ToonDelimiter"/>.</summary>
public static class ToonDelimiterExtensions
{
    /// <summary>Gets the character that represents the delimiter in a document.</summary>
    public static char ToChar(this ToonDelimiter delimiter) => delimiter switch
    {
        ToonDelimiter.Comma => ',',
        ToonDelimiter.Tab => '\t',
        ToonDelimiter.Pipe => '|',
        _ => throw new ArgumentOutOfRangeException(nameof(delimiter)),
    };

    /// <summary>Maps a delimiter character back to its enumeration value.</summary>
    public static ToonDelimiter FromChar(char c) => c switch
    {
        ',' => ToonDelimiter.Comma,
        '\t' => ToonDelimiter.Tab,
        '|' => ToonDelimiter.Pipe,
        _ => throw new ArgumentOutOfRangeException(nameof(c)),
    };
}
