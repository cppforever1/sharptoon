using SharpToon.Linq;

namespace SharpToon.Text;

/// <summary>
/// Low level, forward-only TOON writer. It knows how to render headers, keys and primitives, but leaves the
/// choice of form (inline, list, tabular, keyed tabular) to the caller – see <c>ToonEmitter</c>.
/// </summary>
public abstract class ToonWriter : IDisposable
{
    private static readonly string Spaces = new(' ', 64);

    /// <summary>Creates a writer.</summary>
    protected ToonWriter(ToonEmitOptions? options) => Options = options ?? ToonEmitOptions.Default;

    /// <summary>The emit options in effect.</summary>
    public ToonEmitOptions Options { get; }

    /// <summary>The document delimiter character declared by emitted headers.</summary>
    public char Delimiter => Options.Delimiter.ToChar();

    /// <summary>Writes a single character.</summary>
    public abstract void Write(char value);

    /// <summary>Writes a run of characters.</summary>
    public abstract void Write(ReadOnlySpan<char> value);

    /// <summary>Flushes buffered characters to the underlying sink.</summary>
    public abstract void Flush();

    /// <summary>Writes the line separator (always LF, as the specification requires).</summary>
    public void WriteLineBreak() => Write('\n');

    /// <summary>Writes the indentation for <paramref name="depth"/> levels.</summary>
    public void WriteIndent(int depth)
    {
        int total = depth * Options.IndentSize;
        while (total > 0)
        {
            int chunk = Math.Min(total, Spaces.Length);
            Write(Spaces.AsSpan(0, chunk));
            total -= chunk;
        }
    }

    /// <summary>Writes an object key, entry key or field name, quoting it when required (§7.3).</summary>
    public void WriteKey(ReadOnlySpan<char> key)
    {
        ValidateScalarValues(key);
        if (ToonText.IsUnquotedKey(key))
        {
            Write(key);
        }
        else
        {
            WriteQuoted(key);
        }
    }

    /// <summary>Writes a quoted, escaped token (§7.1).</summary>
    public void WriteQuoted(ReadOnlySpan<char> value)
    {
        Span<char> escape = stackalloc char[6];
        escape[0] = '\\';
        escape[1] = 'u';
        Write('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '\\':
                    Write('\\');
                    Write('\\');
                    break;
                case '"':
                    Write('\\');
                    Write('"');
                    break;
                case '\n':
                    Write('\\');
                    Write('n');
                    break;
                case '\r':
                    Write('\\');
                    Write('r');
                    break;
                case '\t':
                    Write('\\');
                    Write('t');
                    break;
                default:
                    if (c <= '\u001f')
                    {
                        escape[2] = Hex((c >> 12) & 0xF);
                        escape[3] = Hex((c >> 8) & 0xF);
                        escape[4] = Hex((c >> 4) & 0xF);
                        escape[5] = Hex(c & 0xF);
                        Write(escape);
                    }
                    else
                    {
                        Write(c);
                    }

                    break;
            }
        }

        Write('"');
    }

    private static char Hex(int nibble) => (char)(nibble < 10 ? '0' + nibble : 'a' + (nibble - 10));

    /// <summary>Writes a string value, applying delimiter-aware quoting against <paramref name="delimiter"/> (§7.2, §11.1).</summary>
    public void WriteString(ReadOnlySpan<char> value, char delimiter)
    {
        ValidateScalarValues(value);
        if (ToonText.RequiresQuoting(value, delimiter))
        {
            WriteQuoted(value);
        }
        else
        {
            Write(value);
        }
    }

    /// <summary>
    /// A host string must be a sequence of Unicode scalar values; an unpaired surrogate is not representable
    /// in TOON and must be reported rather than emitted or replaced (§3).
    /// </summary>
    private static void ValidateScalarValues(ReadOnlySpan<char> value)
    {
        if (!value.ContainsAnyInRange('\ud800', '\udfff'))
        {
            return;
        }

        for (int i = 0; i < value.Length; i++)
        {
            if (!char.IsSurrogate(value[i]))
            {
                continue;
            }

            if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                i++;
                continue;
            }

            throw new ToonWriterException(
                $"The string contains an unpaired surrogate (U+{(int)value[i]:X4}) and is not representable in TOON.");
        }
    }

    /// <summary>Writes a number in canonical form (§2).</summary>
    public void WriteNumber(ToonNumber number)
    {
        if (number.IsInteger && number.TryGetInt64(out long integer))
        {
            Span<char> scratch = stackalloc char[24];
            _ = integer.TryFormat(scratch, out int written, provider: System.Globalization.CultureInfo.InvariantCulture);
            Write(scratch[..written]);
            return;
        }

        Write(number.ToString());
    }

    /// <summary>Writes a primitive value using <paramref name="delimiter"/> for delimiter-aware quoting.</summary>
    public void WritePrimitive(ToonPrimitive value, char delimiter)
    {
        switch (value.Kind)
        {
            case ToonValueKind.Null:
                Write("null");
                break;
            case ToonValueKind.Boolean:
                Write(value.BooleanValue ? "true" : "false");
                break;
            case ToonValueKind.Number:
                WriteNumber(value.NumberValue);
                break;
            default:
                WriteString(value.StringValue, delimiter);
                break;
        }
    }

    /// <summary>
    /// Writes a header: an optional key, the bracket segment, an optional field list and the terminating colon (§6).
    /// </summary>
    public void WriteHeader(string? key, int length, bool keyed, ToonField[]? fields)
    {
        if (key is not null)
        {
            WriteKey(key);
        }

        Write('[');
        Span<char> scratch = stackalloc char[12];
        _ = length.TryFormat(scratch, out int written, provider: System.Globalization.CultureInfo.InvariantCulture);
        Write(scratch[..written]);

        if (keyed)
        {
            Write(':');
        }

        char delimiter = Delimiter;
        if (delimiter != ',')
        {
            Write(delimiter);
        }

        Write(']');

        if (fields is not null)
        {
            WriteFieldList(fields, delimiter);
        }

        Write(':');
    }

    private void WriteFieldList(ToonField[] fields, char delimiter)
    {
        Write('{');
        for (int i = 0; i < fields.Length; i++)
        {
            if (i > 0)
            {
                Write(delimiter);
            }

            WriteKey(fields[i].Name);
            if (fields[i].Children is { } children)
            {
                WriteFieldList(children, delimiter);
            }
        }

        Write('}');
    }

    /// <inheritdoc />
    public virtual void Dispose() => GC.SuppressFinalize(this);
}
