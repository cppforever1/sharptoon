namespace SharpToon.Text;

/// <summary>A field entry of a tabular or keyed header. Leaf fields have no <see cref="Children"/>.</summary>
public sealed class ToonField
{
    /// <summary>Creates a leaf field.</summary>
    public ToonField(string name) => Name = name;

    /// <summary>Creates a nested field group.</summary>
    public ToonField(string name, ToonField[] children)
    {
        Name = name;
        Children = children;
    }

    /// <summary>The decoded field name.</summary>
    public string Name { get; }

    /// <summary>The nested field group, or <see langword="null"/> for a leaf field.</summary>
    public ToonField[]? Children { get; }

    /// <summary>Gets a value indicating whether this entry is a leaf field.</summary>
    public bool IsLeaf => Children is null;

    /// <summary>Counts the leaf fields of a field list in depth-first pre-order.</summary>
    public static int CountLeaves(ToonField[] fields)
    {
        int count = 0;
        foreach (ToonField field in fields)
        {
            count += field.Children is null ? 1 : CountLeaves(field.Children);
        }

        return count;
    }
}

/// <summary>The parsed form of an array header or keyed header (§6).</summary>
internal readonly struct ToonHeader
{
    public ToonHeader(string? key, int length, bool keyed, char delimiter, ToonField[]? fields, bool duplicateFields)
    {
        Key = key;
        Length = length;
        IsKeyed = keyed;
        Delimiter = delimiter;
        Fields = fields;
        HasDuplicateFields = duplicateFields;
        LeafCount = fields is null ? 0 : ToonField.CountLeaves(fields);
    }

    /// <summary>The header key, or <see langword="null"/> for a keyless header.</summary>
    public string? Key { get; }

    /// <summary>Declared length (array length, or entry count for a keyed header).</summary>
    public int Length { get; }

    /// <summary>Whether this is a keyed tabular header (<c>[N:]</c>).</summary>
    public bool IsKeyed { get; }

    /// <summary>The active delimiter declared by the bracket segment.</summary>
    public char Delimiter { get; }

    /// <summary>The field list, or <see langword="null"/> when the header carries none.</summary>
    public ToonField[]? Fields { get; }

    /// <summary>Number of leaf fields in <see cref="Fields"/>.</summary>
    public int LeafCount { get; }

    /// <summary>
    /// Whether a field name is repeated inside one field list. A strict-mode error (§14.2); non-strict decoders
    /// materialize the duplicates and resolve them with last-write-wins (§9.3, §14.3).
    /// </summary>
    public bool HasDuplicateFields { get; }

    public bool HasKey => Key is not null;
}

internal enum HeaderParseResult
{
    /// <summary>The line is not a header at all; classify it with the remaining line classes.</summary>
    NotHeader,

    /// <summary>A well-formed header.</summary>
    Header,

    /// <summary>Header-shaped but malformed: a strict-mode error, otherwise a key-value line.</summary>
    Malformed,
}

internal static class ToonHeaderParser
{
    public static HeaderParseResult TryParse(
        ReadOnlySpan<char> content,
        int lineNumber,
        out ToonHeader header,
        out int restIndex,
        out string? error)
    {
        header = default;
        restIndex = -1;
        error = null;

        int bracket = -1;
        int colon = -1;
        bool inQuotes = false;
        for (int i = 0; i < content.Length && (bracket < 0 || colon < 0); i++)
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
            else if (c == '[' && bracket < 0)
            {
                bracket = i;
            }
            else if (c == ':' && colon < 0)
            {
                colon = i;
            }
        }

        if (bracket < 0)
        {
            return HeaderParseResult.NotHeader;
        }

        if (colon >= 0 && colon < bracket)
        {
            // "A line whose first unquoted colon precedes its first unquoted '[' is never a header."
            return HeaderParseResult.NotHeader;
        }

        ReadOnlySpan<char> keyPart = content[..bracket];
        string? key = null;
        if (keyPart.Length > 0)
        {
            if (keyPart[0] == '"')
            {
                if (keyPart.Length < 2 || keyPart[^1] != '"')
                {
                    error = "Malformed quoted key before a bracket segment.";
                    return HeaderParseResult.Malformed;
                }

                key = ToonText.Unescape(keyPart[1..^1], lineNumber);
            }
            else
            {
                if (keyPart.IndexOfAny(' ', '\t') >= 0)
                {
                    error = "Whitespace is not allowed between a key and its bracket segment.";
                    return HeaderParseResult.Malformed;
                }

                key = keyPart.ToString();
            }
        }

        int pos = bracket + 1;
        int digitStart = pos;
        while (pos < content.Length && char.IsAsciiDigit(content[pos]))
        {
            pos++;
        }

        int digits = pos - digitStart;
        if (digits == 0)
        {
            error = "A bracket segment requires a non-negative length.";
            return HeaderParseResult.Malformed;
        }

        if (digits > 1 && content[digitStart] == '0')
        {
            error = "A declared length must not carry leading zeros.";
            return HeaderParseResult.Malformed;
        }

        if (!int.TryParse(content.Slice(digitStart, digits), out int length))
        {
            error = "The declared length is out of range.";
            return HeaderParseResult.Malformed;
        }

        bool keyed = false;
        if (pos < content.Length && content[pos] == ':')
        {
            keyed = true;
            pos++;
        }

        char delimiter = ',';
        if (pos < content.Length && (content[pos] is '\t' or '|'))
        {
            delimiter = content[pos];
            pos++;
        }

        if (pos >= content.Length || content[pos] != ']')
        {
            error = "Malformed bracket segment.";
            return HeaderParseResult.Malformed;
        }

        pos++;

        ToonField[]? fields = null;
        bool duplicateFields = false;
        if (pos < content.Length && content[pos] == '{')
        {
            if (!TryParseFieldList(content, ref pos, delimiter, lineNumber, out fields, ref duplicateFields, out error))
            {
                return HeaderParseResult.Malformed;
            }
        }

        if (pos >= content.Length || content[pos] != ':')
        {
            error = "A header must terminate with a colon.";
            return HeaderParseResult.Malformed;
        }

        pos++;

        if (keyed && fields is null)
        {
            error = "A keyed header requires a field list.";
            return HeaderParseResult.Malformed;
        }

        header = new ToonHeader(key, length, keyed, delimiter, fields, duplicateFields);
        restIndex = pos;
        return HeaderParseResult.Header;
    }

    private static bool TryParseFieldList(
        ReadOnlySpan<char> content,
        ref int pos,
        char delimiter,
        int lineNumber,
        out ToonField[]? fields,
        ref bool duplicateFields,
        out string? error)
    {
        fields = null;
        error = null;
        pos++; // consume '{'

        List<ToonField> list = [];
        while (true)
        {
            if (pos >= content.Length)
            {
                error = "Unmatched '{' in a header field list.";
                return false;
            }

            if (content[pos] == '}')
            {
                error = "A header field list must contain at least one field entry.";
                return false;
            }

            if (!TryParseFieldName(content, ref pos, delimiter, lineNumber, out string? name, out error))
            {
                return false;
            }

            ToonField[]? children = null;
            if (pos < content.Length && content[pos] == '{')
            {
                if (!TryParseFieldList(content, ref pos, delimiter, lineNumber, out children, ref duplicateFields, out error))
                {
                    return false;
                }
            }

            var field = children is null ? new ToonField(name!) : new ToonField(name!, children);
            foreach (ToonField existing in list)
            {
                if (string.Equals(existing.Name, field.Name, StringComparison.Ordinal))
                {
                    duplicateFields = true;
                    break;
                }
            }

            list.Add(field);

            if (pos >= content.Length)
            {
                error = "Unmatched '{' in a header field list.";
                return false;
            }

            if (content[pos] == delimiter)
            {
                pos++;
                continue;
            }

            if (content[pos] == '}')
            {
                pos++;
                fields = [.. list];
                return true;
            }

            error = "Unexpected character in a header field list; the declared delimiter must separate field entries.";
            return false;
        }
    }

    private static bool TryParseFieldName(
        ReadOnlySpan<char> content,
        ref int pos,
        char delimiter,
        int lineNumber,
        out string? name,
        out string? error)
    {
        name = null;
        error = null;

        if (content[pos] == '"')
        {
            int i = pos + 1;
            while (i < content.Length)
            {
                if (content[i] == '\\')
                {
                    i++;
                }
                else if (content[i] == '"')
                {
                    break;
                }

                i++;
            }

            if (i >= content.Length)
            {
                error = "Unterminated quoted field name.";
                return false;
            }

            name = ToonText.Unescape(content[(pos + 1)..i], lineNumber);
            pos = i + 1;
            return true;
        }

        int start = pos;
        while (pos < content.Length && content[pos] != delimiter && content[pos] != '{' && content[pos] != '}')
        {
            pos++;
        }

        ReadOnlySpan<char> raw = content[start..pos];
        if (raw.Length == 0)
        {
            error = "Empty field name in a header field list.";
            return false;
        }

        if (raw.IndexOfAny(',', '\t', '|') >= 0)
        {
            error = "The header field list uses a delimiter other than the one declared by the bracket segment.";
            return false;
        }

        name = raw.ToString();
        return true;
    }
}
