using SharpToon.Serialization;

namespace SharpToon;

/// <summary>How <see langword="null"/> members are treated when writing.</summary>
public enum ToonNullValueHandling
{
    /// <summary>Emit <c>null</c>.</summary>
    Include = 0,

    /// <summary>Skip the member entirely.</summary>
    Ignore = 1,
}

/// <summary>How members holding their type's default value are treated when writing.</summary>
public enum ToonDefaultValueHandling
{
    /// <summary>Always emit the member.</summary>
    Include = 0,

    /// <summary>Skip members whose value equals the CLR default.</summary>
    Ignore = 1,
}

/// <summary>How circular references are treated.</summary>
public enum ToonReferenceLoopHandling
{
    /// <summary>Throw a <see cref="ToonSerializationException"/>.</summary>
    Error = 0,

    /// <summary>Skip the member that closes the loop.</summary>
    Ignore = 1,
}

/// <summary>How document keys with no matching member are treated.</summary>
public enum ToonMissingMemberHandling
{
    /// <summary>Silently skip unknown keys.</summary>
    Ignore = 0,

    /// <summary>Throw a <see cref="ToonSerializationException"/>.</summary>
    Error = 1,
}

/// <summary>How enums are represented.</summary>
public enum ToonEnumHandling
{
    /// <summary>Emit the member name as a string.</summary>
    String = 0,

    /// <summary>Emit the underlying numeric value.</summary>
    Number = 1,
}

/// <summary>Configuration for <see cref="ToonSerializer"/>.</summary>
public sealed class ToonSerializerSettings
{
    internal static readonly ToonSerializerSettings Default = new();

    /// <summary>Number of spaces per indentation level when writing.</summary>
    public int IndentSize { get; set; } = 2;

    /// <summary>The document delimiter declared by every emitted header.</summary>
    public ToonDelimiter Delimiter { get; set; } = ToonDelimiter.Comma;

    /// <summary>Appends a trailing line feed to written documents. Off by default, as the specification requires.</summary>
    public bool WriteTrailingNewLine { get; set; }

    /// <summary>Enables strict-mode validation when reading.</summary>
    public bool Strict { get; set; } = true;

    /// <summary>Accepts leading tab characters as indentation when reading in non-strict mode.</summary>
    public bool AllowTabIndentation { get; set; } = true;

    /// <summary>Maximum nesting depth honoured while reading and writing.</summary>
    public int MaxDepth { get; set; } = 256;

    /// <summary>The contract resolver. Defaults to a shared <see cref="DefaultToonContractResolver"/>.</summary>
    public IToonContractResolver ContractResolver { get; set; } = DefaultToonContractResolver.Instance;

    /// <summary>User supplied converters, consulted before the built-in behaviour.</summary>
    public IList<IToonConverter> Converters { get; } = [];

    /// <summary>How <see langword="null"/> members are written.</summary>
    public ToonNullValueHandling NullValueHandling { get; set; } = ToonNullValueHandling.Include;

    /// <summary>How default valued members are written.</summary>
    public ToonDefaultValueHandling DefaultValueHandling { get; set; } = ToonDefaultValueHandling.Include;

    /// <summary>How circular references are handled.</summary>
    public ToonReferenceLoopHandling ReferenceLoopHandling { get; set; } = ToonReferenceLoopHandling.Error;

    /// <summary>How unknown document keys are handled.</summary>
    public ToonMissingMemberHandling MissingMemberHandling { get; set; } = ToonMissingMemberHandling.Ignore;

    /// <summary>How enums are represented.</summary>
    public ToonEnumHandling EnumHandling { get; set; } = ToonEnumHandling.String;

    /// <summary>The format used for <see cref="DateTime"/> and <see cref="DateTimeOffset"/> values. ISO 8601 by default.</summary>
    public string DateTimeFormat { get; set; } = "O";

    internal ToonEmitOptions CreateEmitOptions() => new()
    {
        IndentSize = IndentSize,
        Delimiter = Delimiter,
        WriteTrailingNewLine = WriteTrailingNewLine,
    };

    internal ToonParseOptions CreateParseOptions() => new()
    {
        IndentSize = IndentSize,
        Strict = Strict,
        AllowTabIndentation = AllowTabIndentation,
        MaxDepth = MaxDepth,
    };
}
