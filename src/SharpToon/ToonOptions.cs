namespace SharpToon;

/// <summary>Options controlling how a TOON document is produced.</summary>
public sealed class ToonEmitOptions
{
    internal static readonly ToonEmitOptions Default = new();

    private int _indentSize = 2;

    /// <summary>Number of spaces per indentation level. Defaults to <c>2</c>. Tabs are never used.</summary>
    public int IndentSize
    {
        get => _indentSize;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 16);
            _indentSize = value;
        }
    }

    /// <summary>The document delimiter declared by every emitted header. Defaults to <see cref="ToonDelimiter.Comma"/>.</summary>
    public ToonDelimiter Delimiter { get; set; } = ToonDelimiter.Comma;

    /// <summary>
    /// When <see langword="true"/> a trailing line feed is appended to the document.
    /// The specification forbids it for conforming encoders, so the default is <see langword="false"/>.
    /// </summary>
    public bool WriteTrailingNewLine { get; set; }

    internal ToonEmitOptions Clone() => new()
    {
        IndentSize = IndentSize,
        Delimiter = Delimiter,
        WriteTrailingNewLine = WriteTrailingNewLine,
    };
}

/// <summary>Options controlling how a TOON document is consumed.</summary>
public sealed class ToonParseOptions
{
    internal static readonly ToonParseOptions Default = new();
    internal static readonly ToonParseOptions Lenient = new() { Strict = false };

    private int _indentSize = 2;
    private int _maxDepth = 256;

    /// <summary>Number of spaces per indentation level. Defaults to <c>2</c>.</summary>
    public int IndentSize
    {
        get => _indentSize;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 16);
            _indentSize = value;
        }
    }

    /// <summary>Enables the strict-mode validation of the specification (§14). Defaults to <see langword="true"/>.</summary>
    public bool Strict { get; set; } = true;

    /// <summary>
    /// Accepts leading tab characters as indentation in non-strict mode; each tab counts as one depth level.
    /// Ignored when <see cref="Strict"/> is <see langword="true"/>, where tab indentation is always an error.
    /// </summary>
    public bool AllowTabIndentation { get; set; } = true;

    /// <summary>Maximum nesting depth accepted before the parser fails. Guards against stack exhaustion.</summary>
    public int MaxDepth
    {
        get => _maxDepth;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxDepth = value;
        }
    }

    internal ToonParseOptions Clone() => new()
    {
        IndentSize = IndentSize,
        Strict = Strict,
        AllowTabIndentation = AllowTabIndentation,
        MaxDepth = MaxDepth,
    };
}
