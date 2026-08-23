namespace SharpToon;

/// <summary>Base type for every error raised by SharpToon.</summary>
public class ToonException : Exception
{
    /// <summary>Creates a new instance.</summary>
    public ToonException() { }

    /// <summary>Creates a new instance.</summary>
    public ToonException(string message) : base(message) { }

    /// <summary>Creates a new instance.</summary>
    public ToonException(string message, Exception? innerException) : base(message, innerException) { }
}

/// <summary>Raised when a TOON document cannot be read.</summary>
public sealed class ToonReaderException : ToonException
{
    /// <summary>1-based line number the error was detected on, or 0 when unknown.</summary>
    public int LineNumber { get; }

    /// <summary>Creates a new instance.</summary>
    public ToonReaderException(string message, int lineNumber = 0)
        : base(lineNumber > 0 ? $"{message} (line {lineNumber})" : message)
        => LineNumber = lineNumber;
}

/// <summary>Raised when a value cannot be written as TOON.</summary>
public sealed class ToonWriterException : ToonException
{
    /// <summary>Creates a new instance.</summary>
    public ToonWriterException(string message) : base(message) { }
}

/// <summary>Raised when the object serializer cannot map between CLR types and the TOON data model.</summary>
public sealed class ToonSerializationException : ToonException
{
    /// <summary>Creates a new instance.</summary>
    public ToonSerializationException(string message) : base(message) { }

    /// <summary>Creates a new instance.</summary>
    public ToonSerializationException(string message, Exception? innerException) : base(message, innerException) { }
}
