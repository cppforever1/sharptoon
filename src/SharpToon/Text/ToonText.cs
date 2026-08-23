using System.Runtime.CompilerServices;

namespace SharpToon.Text;

/// <summary>
/// Low level lexical helpers: quoting (§7.2), key encoding (§7.3), escaping (§7.1) and quote-aware scanning.
/// </summary>
internal static class ToonText
{
    /// <summary>Tests the encoder's unquoted-key pattern <c>^[A-Za-z_][A-Za-z0-9_.]*$</c> (§7.3).</summary>
    public static bool IsUnquotedKey(ReadOnlySpan<char> key)
    {
        if (key.Length == 0)
        {
            return false;
        }

        char first = key[0];
        if (!(char.IsAsciiLetter(first) || first == '_'))
        {
            return false;
        }

        for (int i = 1; i < key.Length; i++)
        {
            char c = key[i];
            if (!(char.IsAsciiLetterOrDigit(c) || c == '_' || c == '.'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Tests the numeric-like pattern used by the encoder quoting rules (§7.2).</summary>
    public static bool IsNumericLike(ReadOnlySpan<char> value)
    {
        int i = 0;
        if (i < value.Length && (value[i] is '+' or '-'))
        {
            i++;
        }

        int digits = 0;
        while (i < value.Length && char.IsAsciiDigit(value[i]))
        {
            i++;
            digits++;
        }

        if (digits == 0)
        {
            return false;
        }

        if (i < value.Length && value[i] == '.')
        {
            i++;
            int frac = 0;
            while (i < value.Length && char.IsAsciiDigit(value[i]))
            {
                i++;
                frac++;
            }

            if (frac == 0)
            {
                return false;
            }
        }

        if (i < value.Length && (value[i] is 'e' or 'E'))
        {
            i++;
            if (i < value.Length && (value[i] is '+' or '-'))
            {
                i++;
            }

            int exp = 0;
            while (i < value.Length && char.IsAsciiDigit(value[i]))
            {
                i++;
                exp++;
            }

            if (exp == 0)
            {
                return false;
            }
        }

        return i == value.Length;
    }

    /// <summary>Applies the encoder quoting rules for string values (§7.2).</summary>
    public static bool RequiresQuoting(ReadOnlySpan<char> value, char delimiter)
    {
        if (value.Length == 0)
        {
            return true;
        }

        char first = value[0];
        char last = value[^1];
        if (first is ' ' or '\t' || last is ' ' or '\t')
        {
            return true;
        }

        if (first is '-' or '#')
        {
            return true;
        }

        if (value.SequenceEqual("true") || value.SequenceEqual("false") || value.SequenceEqual("null"))
        {
            return true;
        }

        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c == delimiter)
            {
                return true;
            }

            switch (c)
            {
                case ':':
                case '"':
                case '\\':
                case '[':
                case ']':
                case '{':
                case '}':
                    return true;
            }

            if (c <= '\u001f')
            {
                return true;
            }
        }

        return IsNumericLike(value);
    }

    /// <summary>Writes a string value applying delimiter-aware quoting.</summary>
    public static void AppendValue(ref ValueStringBuilder builder, ReadOnlySpan<char> value, char delimiter)
    {
        if (RequiresQuoting(value, delimiter))
        {
            AppendQuoted(ref builder, value);
        }
        else
        {
            builder.Append(value);
        }
    }

    /// <summary>Writes a key or field name, quoting when it does not match the unquoted-key pattern (§7.3).</summary>
    public static void AppendKey(ref ValueStringBuilder builder, ReadOnlySpan<char> key)
    {
        if (IsUnquotedKey(key))
        {
            builder.Append(key);
        }
        else
        {
            AppendQuoted(ref builder, key);
        }
    }

    /// <summary>Writes a quoted, escaped token following the normative escape table (§7.1).</summary>
    public static void AppendQuoted(ref ValueStringBuilder builder, ReadOnlySpan<char> value)
    {
        builder.Append('"');
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            switch (c)
            {
                case '\\':
                    builder.Append('\\');
                    builder.Append('\\');
                    break;
                case '"':
                    builder.Append('\\');
                    builder.Append('"');
                    break;
                case '\n':
                    builder.Append('\\');
                    builder.Append('n');
                    break;
                case '\r':
                    builder.Append('\\');
                    builder.Append('r');
                    break;
                case '\t':
                    builder.Append('\\');
                    builder.Append('t');
                    break;
                default:
                    if (c <= '\u001f')
                    {
                        builder.Append('\\');
                        builder.Append('u');
                        Span<char> hex = builder.AppendSpan(4);
                        hex[0] = ToHex((c >> 12) & 0xF);
                        hex[1] = ToHex((c >> 8) & 0xF);
                        hex[2] = ToHex((c >> 4) & 0xF);
                        hex[3] = ToHex(c & 0xF);
                    }
                    else
                    {
                        builder.Append(c);
                    }

                    break;
            }
        }

        builder.Append('"');
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static char ToHex(int nibble) => (char)(nibble < 10 ? '0' + nibble : 'a' + (nibble - 10));

    /// <summary>
    /// Unescapes the body of a quoted token (without the surrounding quotes) per §7.1.
    /// </summary>
    public static string Unescape(ReadOnlySpan<char> body, int lineNumber)
    {
        if (body.IndexOf('\\') < 0)
        {
            return body.ToString();
        }

        var builder = new ValueStringBuilder(stackalloc char[128]);
        try
        {
            for (int i = 0; i < body.Length; i++)
            {
                char c = body[i];
                if (c != '\\')
                {
                    builder.Append(c);
                    continue;
                }

                i++;
                if (i >= body.Length)
                {
                    throw new ToonReaderException("Unterminated escape sequence in quoted token.", lineNumber);
                }

                switch (body[i])
                {
                    case '\\':
                        builder.Append('\\');
                        break;
                    case '"':
                        builder.Append('"');
                        break;
                    case 'n':
                        builder.Append('\n');
                        break;
                    case 'r':
                        builder.Append('\r');
                        break;
                    case 't':
                        builder.Append('\t');
                        break;
                    case 'u':
                    {
                        if (i + 4 >= body.Length)
                        {
                            throw new ToonReaderException("'\\u' escape requires four hexadecimal digits.", lineNumber);
                        }

                        int value = 0;
                        for (int k = 1; k <= 4; k++)
                        {
                            int digit = HexValue(body[i + k]);
                            if (digit < 0)
                            {
                                throw new ToonReaderException("'\\u' escape requires four hexadecimal digits.", lineNumber);
                            }

                            value = (value << 4) | digit;
                        }

                        if (value is >= 0xD800 and <= 0xDFFF)
                        {
                            throw new ToonReaderException("Surrogate '\\u' escapes are not allowed.", lineNumber);
                        }

                        builder.Append((char)value);
                        i += 4;
                        break;
                    }

                    default:
                        throw new ToonReaderException($"Invalid escape sequence '\\{body[i]}'.", lineNumber);
                }
            }

            return builder.ToString();
        }
        catch
        {
            builder.Dispose();
            throw;
        }
    }

    private static int HexValue(char c)
    {
        if (char.IsAsciiDigit(c))
        {
            return c - '0';
        }

        if (c is >= 'a' and <= 'f')
        {
            return c - 'a' + 10;
        }

        if (c is >= 'A' and <= 'F')
        {
            return c - 'A' + 10;
        }

        return -1;
    }

    /// <summary>
    /// Finds the first occurrence of <paramref name="target"/> that is not inside a quoted token.
    /// Returns <c>-1</c> when the character does not occur unquoted.
    /// </summary>
    public static int IndexOfUnquoted(ReadOnlySpan<char> content, char target)
    {
        bool inQuotes = false;
        for (int i = 0; i < content.Length; i++)
        {
            char c = content[i];
            if (inQuotes)
            {
                if (c == '\\')
                {
                    i++;
                }
                else if (c == '"')
                {
                    inQuotes = false;
                }

                continue;
            }

            if (c == '"')
            {
                inQuotes = true;
            }
            else if (c == target)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Splits a delimiter-separated cell sequence, honouring quoted tokens and trimming U+0020 around each token (§B.3).
    /// Ranges are appended to <paramref name="ranges"/> and index into <paramref name="content"/>.
    /// </summary>
    public static void SplitDelimited(ReadOnlySpan<char> content, char delimiter, List<Range> ranges)
    {
        ranges.Clear();
        if (content.Length == 0)
        {
            return;
        }

        bool inQuotes = false;
        int start = 0;
        for (int i = 0; i < content.Length; i++)
        {
            char c = content[i];
            if (inQuotes)
            {
                if (c == '\\')
                {
                    i++;
                }
                else if (c == '"')
                {
                    inQuotes = false;
                }

                continue;
            }

            if (c == '"')
            {
                inQuotes = true;
            }
            else if (c == delimiter)
            {
                ranges.Add(TrimRange(content, start, i));
                start = i + 1;
            }
        }

        ranges.Add(TrimRange(content, start, content.Length));
    }

    private static Range TrimRange(ReadOnlySpan<char> content, int start, int end)
    {
        while (start < end && content[start] == ' ')
        {
            start++;
        }

        while (end > start && content[end - 1] == ' ')
        {
            end--;
        }

        return new Range(start, end);
    }
}
