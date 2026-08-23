using SharpToon.Linq;

namespace SharpToon.Text;

/// <summary>
/// The document reader. Turns TOON text into the <see cref="ToonValue"/> document object model in a single
/// forward pass over a pre-scanned line index, with no substring allocations for structural tokens.
/// </summary>
public sealed class ToonParser
{
    /// <summary>
    /// An open header scope. Its span runs from the first item, row or entry line through the last line of the
    /// scope's content, which may be a deeper line inside the last item (§12).
    /// </summary>
    private struct HeaderSpan
    {
        public int ContentDepth;
        public bool Started;
    }

    private readonly struct Line
    {
        public Line(int start, int length, int depth, int number, bool blank)
        {
            Start = start;
            Length = length;
            Depth = depth;
            Number = number;
            IsBlank = blank;
        }

        public int Start { get; }

        public int Length { get; }

        public int Depth { get; }

        public int Number { get; }

        public bool IsBlank { get; }
    }

    private readonly string _source;
    private readonly ToonParseOptions _options;
    private readonly List<Range> _cells = [];
    private readonly List<HeaderSpan> _spans = [];
    private Line[] _lines = [];
    private int _lineCount;
    private int _pos;
    private int _depthGuard;

    /// <summary>Creates a parser over a TOON document.</summary>
    public ToonParser(string source, ToonParseOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
        _options = options ?? ToonParseOptions.Default;
    }

    private bool Strict => _options.Strict;

    /// <summary>Reads the whole document and returns the root value.</summary>
    public ToonValue ParseDocument()
    {
        BuildLineIndex();
        _pos = 0;
        SkipBlanks();

        if (_pos >= _lineCount)
        {
            return new ToonObject();
        }

        Line line = _lines[_pos];
        ReadOnlySpan<char> content = ContentOf(line);

        if (line.Depth == 0)
        {
            if (content.SequenceEqual("[]"))
            {
                _pos++;
                EnsureNoTrailingContent();
                return new ToonArray();
            }

            HeaderParseResult result = ToonHeaderParser.TryParse(content, line.Number, out ToonHeader header, out int rest, out string? error);
            if (result == HeaderParseResult.Header && !header.HasKey)
            {
                _pos++;
                ToonValue root = ReadHeaderScope(header, content, rest, 0, line.Number);
                EnsureNoTrailingContent();
                return root;
            }

            if (result == HeaderParseResult.Malformed && Strict)
            {
                throw new ToonReaderException(error!, line.Number);
            }

            if (result != HeaderParseResult.Header &&
                ToonText.IndexOfUnquoted(content, ':') < 0 &&
                IsOnlyRemainingContentLine())
            {
                _pos++;
                return ParsePrimitive(content, line.Number);
            }
        }

        return ParseObject(0);
    }

    private bool IsOnlyRemainingContentLine()
    {
        for (int i = _pos + 1; i < _lineCount; i++)
        {
            if (!_lines[i].IsBlank)
            {
                return false;
            }
        }

        return true;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Line index (§5.1 comment stripping, §12 indentation and whitespace)
    // ---------------------------------------------------------------------------------------------------------

    private void BuildLineIndex()
    {
        string source = _source;
        int position = source.Length > 0 && source[0] == '\uFEFF' ? 1 : 0;
        int lineNumber = 0;
        var lines = new List<Line>(EstimateLineCount(source.Length));

        while (position <= source.Length)
        {
            lineNumber++;
            int newline = source.IndexOf('\n', position);
            int end = newline < 0 ? source.Length : newline;
            int next = newline < 0 ? source.Length + 1 : newline + 1;

            int contentEnd = end;
            if (contentEnd > position && source[contentEnd - 1] == '\r')
            {
                contentEnd--;
            }

            while (contentEnd > position && source[contentEnd - 1] == ' ')
            {
                contentEnd--;
            }

            int i = position;
            int spaces = 0;
            bool tabSeen = false;
            while (i < contentEnd)
            {
                char c = source[i];
                if (c == ' ')
                {
                    spaces++;
                    i++;
                }
                else if (c == '\t')
                {
                    tabSeen = true;
                    i++;
                }
                else
                {
                    break;
                }
            }

            int length = contentEnd - i;
            if (length == 0)
            {
                lines.Add(new Line(i, 0, 0, lineNumber, true));
            }
            else if (source[i] == '#' && !tabSeen)
            {
                // Comment line: removed in a lexical pre-pass, never affects structure.
            }
            else
            {
                if (tabSeen)
                {
                    if (Strict)
                    {
                        throw new ToonReaderException("Tabs must not be used for indentation.", lineNumber);
                    }

                    if (!_options.AllowTabIndentation)
                    {
                        tabSeen = false;
                    }
                }

                if (Strict && spaces % _options.IndentSize != 0)
                {
                    throw new ToonReaderException(
                        $"Indentation of {spaces} spaces is not a multiple of the indent size ({_options.IndentSize}).",
                        lineNumber);
                }

                int depth = spaces / _options.IndentSize;
                if (tabSeen)
                {
                    depth += CountLeadingTabs(source, position, i);
                }

                lines.Add(new Line(i, length, depth, lineNumber, false));
            }

            position = next;
        }

        _lines = [.. lines];
        _lineCount = _lines.Length;
    }

    private static int CountLeadingTabs(string source, int start, int end)
    {
        int tabs = 0;
        for (int i = start; i < end; i++)
        {
            if (source[i] == '\t')
            {
                tabs++;
            }
        }

        return tabs;
    }

    private static int EstimateLineCount(int characters) => Math.Clamp(characters / 24, 4, 8192);

    private ReadOnlySpan<char> ContentOf(in Line line) => _source.AsSpan(line.Start, line.Length);

    private void SkipBlanks()
    {
        if (_pos >= _lineCount || !_lines[_pos].IsBlank)
        {
            return;
        }

        int firstBlank = _pos;
        while (_pos < _lineCount && _lines[_pos].IsBlank)
        {
            _pos++;
        }

        if (!Strict || _pos >= _lineCount)
        {
            return;
        }

        int depth = _lines[_pos].Depth;
        foreach (HeaderSpan span in _spans)
        {
            if (span.Started && span.ContentDepth <= depth)
            {
                throw new ToonReaderException(
                    "A blank line must not appear inside a header span.",
                    _lines[firstBlank].Number);
            }
        }
    }

    private void PushSpan(int contentDepth) => _spans.Add(new HeaderSpan { ContentDepth = contentDepth });

    private void MarkSpanStarted()
    {
        HeaderSpan span = _spans[^1];
        span.Started = true;
        _spans[^1] = span;
    }

    private void PopSpan() => _spans.RemoveAt(_spans.Count - 1);

    /// <summary>A scalar line is valid only as a root primitive; anywhere else it is an error in any mode (§5.2).</summary>
    private static void RejectScalarLine(ReadOnlySpan<char> content, int lineNumber)
    {
        if (content.Length == 0 ||
            (content[0] == '-' && (content.Length == 1 || content[1] == ' ')) ||
            ToonText.IndexOfUnquoted(content, ':') >= 0)
        {
            return;
        }

        throw new ToonReaderException("A scalar line is only valid as the document's root primitive.", lineNumber);
    }

    private void EnsureNoTrailingContent()
    {
        SkipBlanks();
        if (_pos < _lineCount)
        {
            if (Strict)
            {
                throw new ToonReaderException("Unexpected content after the root value.", _lines[_pos].Number);
            }

            _pos = _lineCount;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Objects (§8)
    // ---------------------------------------------------------------------------------------------------------

    private ToonObject ParseObject(int depth)
    {
        var obj = new ToonObject();
        ParseObjectInto(obj, depth);
        return obj;
    }

    private void ParseObjectInto(ToonObject obj, int depth)
    {
        EnterDepth();
        try
        {
            while (true)
            {
                SkipBlanks();
                if (_pos >= _lineCount)
                {
                    return;
                }

                Line line = _lines[_pos];
                if (line.Depth < depth)
                {
                    return;
                }

                if (line.Depth > depth)
                {
                    if (Strict)
                    {
                        throw new ToonReaderException("Line is indented deeper than its enclosing scope.", line.Number);
                    }

                    RejectScalarLine(ContentOf(line), line.Number);
                    _pos++;
                    continue;
                }

                ReadOnlySpan<char> content = ContentOf(line);
                if (content[0] == '-' && (content.Length == 1 || content[1] == ' '))
                {
                    if (Strict)
                    {
                        throw new ToonReaderException("A list item is not valid outside an array scope.", line.Number);
                    }

                    return;
                }

                _pos++;
                ParseMember(obj, content, depth, line.Number);
            }
        }
        finally
        {
            _depthGuard--;
        }
    }

    private void ParseMember(ToonObject obj, ReadOnlySpan<char> content, int lineDepth, int lineNumber)
    {
        HeaderParseResult result = ToonHeaderParser.TryParse(content, lineNumber, out ToonHeader header, out int rest, out string? error);
        if (result == HeaderParseResult.Header)
        {
            if (header.HasKey)
            {
                ToonValue value = ReadHeaderScope(header, content, rest, lineDepth, lineNumber);
                SetMember(obj, header.Key!, value, lineNumber);
                return;
            }

            if (Strict)
            {
                throw new ToonReaderException("A keyless header is only valid at the document root or as a list item.", lineNumber);
            }
        }
        else if (result == HeaderParseResult.Malformed && Strict)
        {
            throw new ToonReaderException(error!, lineNumber);
        }

        int colon = ToonText.IndexOfUnquoted(content, ':');
        if (colon < 0)
        {
            throw new ToonReaderException("Expected 'key: value'; the line has no unquoted colon.", lineNumber);
        }

        string key = DecodeKey(content[..colon].TrimEnd(' '), lineNumber);
        ReadOnlySpan<char> value1 = content[(colon + 1)..].Trim(' ');

        ToonValue memberValue;
        if (value1.IsEmpty)
        {
            memberValue = ReadNestedObject(lineDepth);
        }
        else if (value1.SequenceEqual("[]"))
        {
            memberValue = new ToonArray();
        }
        else
        {
            memberValue = ParsePrimitive(value1, lineNumber);
        }

        SetMember(obj, key, memberValue, lineNumber);
    }

    private ToonValue ReadNestedObject(int parentDepth)
    {
        SkipBlanks();
        if (_pos >= _lineCount || _lines[_pos].Depth <= parentDepth)
        {
            return new ToonObject();
        }

        Line line = _lines[_pos];
        if (Strict && line.Depth != parentDepth + 1)
        {
            throw new ToonReaderException("Indentation increases by more than one level.", line.Number);
        }

        return ParseObject(Strict ? parentDepth + 1 : line.Depth);
    }

    private void SetMember(ToonObject obj, string key, ToonValue value, int lineNumber)
    {
        if (obj.ContainsKey(key))
        {
            if (Strict)
            {
                throw new ToonReaderException($"Duplicate sibling key '{key}'.", lineNumber);
            }

            obj.Set(key, value); // last-write-wins
            return;
        }

        obj.Add(key, value);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Headers and their scopes (§9)
    // ---------------------------------------------------------------------------------------------------------

    private ToonValue ReadHeaderScope(in ToonHeader header, ReadOnlySpan<char> content, int restIndex, int headerDepth, int lineNumber)
    {
        ReadOnlySpan<char> rest = content[restIndex..].Trim(' ');

        if (header.Fields is not null)
        {
            if (header.HasDuplicateFields && Strict)
            {
                throw new ToonReaderException("A field name is repeated inside a header field list.", lineNumber);
            }

            if (!rest.IsEmpty && Strict)
            {
                throw new ToonReaderException("A header carrying a field list must not be followed by inline content.", lineNumber);
            }

            return header.IsKeyed
                ? ReadKeyedEntryRows(header, headerDepth, lineNumber)
                : ReadTabularRows(header, headerDepth, lineNumber);
        }

        return rest.IsEmpty
            ? ReadListItems(header, headerDepth, lineNumber)
            : ReadInlineArray(header, rest, lineNumber);
    }

    private ToonArray ReadInlineArray(in ToonHeader header, ReadOnlySpan<char> values, int lineNumber)
    {
        ToonText.SplitDelimited(values, header.Delimiter, _cells);
        var array = new ToonArray(_cells.Count);
        for (int i = 0; i < _cells.Count; i++)
        {
            array.Add(ParsePrimitive(values[_cells[i]], lineNumber));
        }

        if (Strict && array.Count != header.Length)
        {
            throw new ToonReaderException(
                $"Inline array declares {header.Length} value(s) but contains {array.Count}.",
                lineNumber);
        }

        return array;
    }

    private ToonArray ReadListItems(in ToonHeader header, int headerDepth, int lineNumber)
    {
        EnterDepth();
        PushSpan(headerDepth + 1);
        try
        {
            int itemDepth = headerDepth + 1;
            var array = new ToonArray();

            while (true)
            {
                SkipBlanks();
                if (_pos >= _lineCount)
                {
                    break;
                }

                Line line = _lines[_pos];
                if (line.Depth != itemDepth)
                {
                    if (line.Depth > itemDepth)
                    {
                        if (Strict)
                        {
                            throw new ToonReaderException("Line is indented deeper than the enclosing list scope.", line.Number);
                        }

                        RejectScalarLine(ContentOf(line), line.Number);
                        _pos++;
                        continue;
                    }

                    break;
                }

                ReadOnlySpan<char> content = ContentOf(line);
                bool isItem = content[0] == '-' && (content.Length == 1 || content[1] == ' ');
                if (!isItem)
                {
                    break;
                }

                _pos++;
                MarkSpanStarted();
                array.Add(ParseListItem(content, itemDepth, line.Number));
            }

            if (Strict && array.Count != header.Length)
            {
                throw new ToonReaderException(
                    $"Array declares {header.Length} item(s) but contains {array.Count}.",
                    lineNumber);
            }

            return array;
        }
        finally
        {
            PopSpan();
            _depthGuard--;
        }
    }

    private ToonValue ParseListItem(ReadOnlySpan<char> content, int hyphenDepth, int lineNumber)
    {
        if (content.Length == 1)
        {
            return new ToonObject();
        }

        ReadOnlySpan<char> rest = content[2..].TrimStart(' ');
        if (rest.IsEmpty)
        {
            return new ToonObject();
        }

        if (rest.SequenceEqual("[]"))
        {
            return new ToonArray();
        }

        HeaderParseResult result = ToonHeaderParser.TryParse(rest, lineNumber, out ToonHeader header, out int restIndex, out string? error);
        if (result == HeaderParseResult.Header)
        {
            if (!header.HasKey)
            {
                if (header.Fields is not null && Strict)
                {
                    throw new ToonReaderException("A keyless header carrying a field list is only valid at the document root.", lineNumber);
                }

                return ReadHeaderScope(header, rest, restIndex, hyphenDepth, lineNumber);
            }

            var itemObject = new ToonObject();
            ToonValue first = ReadHeaderScope(header, rest, restIndex, hyphenDepth + 1, lineNumber);
            SetMember(itemObject, header.Key!, first, lineNumber);
            ParseObjectInto(itemObject, hyphenDepth + 1);
            return itemObject;
        }

        if (result == HeaderParseResult.Malformed && Strict)
        {
            throw new ToonReaderException(error!, lineNumber);
        }

        if (ToonText.IndexOfUnquoted(rest, ':') < 0)
        {
            return ParsePrimitive(rest, lineNumber);
        }

        var obj = new ToonObject();
        ParseMember(obj, rest, hyphenDepth + 1, lineNumber);
        ParseObjectInto(obj, hyphenDepth + 1);
        return obj;
    }

    private ToonArray ReadTabularRows(in ToonHeader header, int headerDepth, int lineNumber)
    {
        EnterDepth();
        PushSpan(headerDepth + 1);
        try
        {
            int rowDepth = headerDepth + 1;
            char delimiter = header.Delimiter;
            ToonField[] fields = header.Fields!;
            var array = new ToonArray(Math.Min(header.Length, 1024));

            while (true)
            {
                SkipBlanks();
                if (_pos >= _lineCount)
                {
                    break;
                }

                Line line = _lines[_pos];
                if (line.Depth != rowDepth)
                {
                    if (line.Depth > rowDepth)
                    {
                        if (Strict)
                        {
                            throw new ToonReaderException("Line is indented deeper than the enclosing tabular scope.", line.Number);
                        }

                        RejectScalarLine(ContentOf(line), line.Number);
                        _pos++;
                        continue;
                    }

                    break;
                }

                ReadOnlySpan<char> content = ContentOf(line);
                int delimiterIndex = ToonText.IndexOfUnquoted(content, delimiter);
                int colonIndex = ToonText.IndexOfUnquoted(content, ':');
                if (colonIndex >= 0 && (delimiterIndex < 0 || colonIndex < delimiterIndex))
                {
                    break; // key-value line terminates the rows (§9.3)
                }

                _pos++;
                MarkSpanStarted();
                ToonText.SplitDelimited(content, delimiter, _cells);
                if (Strict && _cells.Count != header.LeafCount)
                {
                    throw new ToonReaderException(
                        $"Row declares {_cells.Count} cell(s) but the header declares {header.LeafCount} leaf field(s).",
                        line.Number);
                }

                int cursor = 0;
                array.Add(BuildRow(fields, content, ref cursor, line.Number));
            }

            if (Strict && array.Count != header.Length)
            {
                throw new ToonReaderException(
                    $"Tabular array declares {header.Length} row(s) but contains {array.Count}.",
                    lineNumber);
            }

            return array;
        }
        finally
        {
            PopSpan();
            _depthGuard--;
        }
    }

    private ToonObject ReadKeyedEntryRows(in ToonHeader header, int headerDepth, int lineNumber)
    {
        EnterDepth();
        PushSpan(headerDepth + 1);
        try
        {
            int entryDepth = headerDepth + 1;
            char delimiter = header.Delimiter;
            ToonField[] fields = header.Fields!;
            var obj = new ToonObject();
            int rows = 0;

            while (true)
            {
                SkipBlanks();
                if (_pos >= _lineCount)
                {
                    break;
                }

                Line line = _lines[_pos];
                if (line.Depth != entryDepth)
                {
                    if (line.Depth > entryDepth)
                    {
                        if (Strict)
                        {
                            throw new ToonReaderException("Line is indented deeper than the enclosing keyed scope.", line.Number);
                        }

                        RejectScalarLine(ContentOf(line), line.Number);
                        _pos++;
                        continue;
                    }

                    break;
                }

                ReadOnlySpan<char> content = ContentOf(line);
                int colon = ToonText.IndexOfUnquoted(content, ':');
                if (colon < 0)
                {
                    if (Strict)
                    {
                        throw new ToonReaderException("A line at entry depth must contain an unquoted colon.", line.Number);
                    }

                    _pos++;
                    continue;
                }

                _pos++;
                MarkSpanStarted();
                string key = DecodeKey(content[..colon].TrimEnd(' '), line.Number);
                ReadOnlySpan<char> cells = content[(colon + 1)..].Trim(' ');
                if (cells.IsEmpty)
                {
                    _cells.Clear();
                }
                else
                {
                    ToonText.SplitDelimited(cells, delimiter, _cells);
                }

                if (Strict && _cells.Count != header.LeafCount)
                {
                    throw new ToonReaderException(
                        $"Entry row declares {_cells.Count} cell(s) but the header declares {header.LeafCount} leaf field(s).",
                        line.Number);
                }

                int cursor = 0;
                SetMember(obj, key, BuildRow(fields, cells, ref cursor, line.Number), line.Number);
                rows++;
            }

            if (Strict && rows != header.Length)
            {
                throw new ToonReaderException(
                    $"Keyed tabular object declares {header.Length} entry row(s) but contains {rows}.",
                    lineNumber);
            }

            return obj;
        }
        finally
        {
            PopSpan();
            _depthGuard--;
        }
    }

    private ToonObject BuildRow(ToonField[] fields, ReadOnlySpan<char> content, ref int cursor, int lineNumber)
    {
        var obj = new ToonObject(fields.Length);
        foreach (ToonField field in fields)
        {
            if (field.Children is null)
            {
                if (cursor < _cells.Count)
                {
                    obj.Set(field.Name, ParsePrimitive(content[_cells[cursor++]], lineNumber));
                }
                else
                {
                    cursor++; // surplus leaf field with no cell: absent from the decoded object (non-strict)
                }
            }
            else
            {
                obj.Set(field.Name, BuildRow(field.Children, content, ref cursor, lineNumber));
            }
        }

        return obj;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Tokens (§4, §7.4)
    // ---------------------------------------------------------------------------------------------------------

    private string DecodeKey(ReadOnlySpan<char> token, int lineNumber)
    {
        if (token.Length > 0 && token[0] == '"')
        {
            int closing = FindClosingQuote(token);
            if (closing != token.Length - 1)
            {
                throw new ToonReaderException("Malformed quoted key.", lineNumber);
            }

            return ToonText.Unescape(token[1..^1], lineNumber);
        }

        return token.ToString();
    }

    private static ToonPrimitive ParsePrimitiveCore(ReadOnlySpan<char> token, int lineNumber)
    {
        if (token.IsEmpty)
        {
            return ToonPrimitive.EmptyString;
        }

        if (token[0] == '"')
        {
            int closing = FindClosingQuote(token);
            if (closing < 0)
            {
                throw new ToonReaderException("Unterminated quoted string.", lineNumber);
            }

            if (closing != token.Length - 1)
            {
                throw new ToonReaderException("Unexpected characters after a quoted token.", lineNumber);
            }

            return ToonPrimitive.Create(ToonText.Unescape(token[1..^1], lineNumber));
        }

        if (token.SequenceEqual("true"))
        {
            return ToonPrimitive.True;
        }

        if (token.SequenceEqual("false"))
        {
            return ToonPrimitive.False;
        }

        if (token.SequenceEqual("null"))
        {
            return ToonPrimitive.Null;
        }

        if (ToonNumber.TryParse(token, out ToonNumber number))
        {
            return ToonPrimitive.Create(number);
        }

        return ToonPrimitive.Create(token.ToString());
    }

    private ToonPrimitive ParsePrimitive(ReadOnlySpan<char> token, int lineNumber) => ParsePrimitiveCore(token, lineNumber);

    private static int FindClosingQuote(ReadOnlySpan<char> token)
    {
        for (int i = 1; i < token.Length; i++)
        {
            char c = token[i];
            if (c == '\\')
            {
                i++;
            }
            else if (c == '"')
            {
                return i;
            }
        }

        return -1;
    }

    private void EnterDepth()
    {
        if (++_depthGuard > _options.MaxDepth)
        {
            throw new ToonReaderException($"Maximum nesting depth of {_options.MaxDepth} exceeded.");
        }
    }
}
