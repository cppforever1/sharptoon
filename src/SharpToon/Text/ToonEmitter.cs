using SharpToon.Linq;

namespace SharpToon.Text;

/// <summary>
/// Renders a <see cref="ToonValue"/> tree as a TOON document. Form selection (inline, list, tabular, keyed
/// tabular) follows from the value's shape and position, exactly as §9 requires – never from preference.
/// </summary>
internal sealed class ToonEmitter
{
    private readonly ToonWriter _writer;
    private readonly char _delimiter;
    private bool _anyLine;

    private ToonEmitter(ToonWriter writer)
    {
        _writer = writer;
        _delimiter = writer.Delimiter;
    }

    public static string Emit(ToonValue value, ToonEmitOptions? options)
    {
        ArgumentNullException.ThrowIfNull(value);
        using ToonTextWriter writer = ToonTextWriter.CreateBuffered(options);
        new ToonEmitter(writer).EmitRoot(value);
        return writer.ConsumeString();
    }

    public static void Emit(ToonValue value, TextWriter output, ToonEmitOptions? options)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(output);
        using var writer = new ToonTextWriter(output, options);
        new ToonEmitter(writer).EmitRoot(value);
        writer.Flush();
    }

    private void EmitRoot(ToonValue value)
    {
        switch (value)
        {
            case ToonObject obj:
                if (TryGetKeyedFields(obj, out ToonField[]? rootFields))
                {
                    BeginLine(0);
                    _writer.WriteHeader(null, obj.Count, true, rootFields);
                    WriteEntryRows(obj, rootFields!, 1);
                }
                else
                {
                    WriteObjectBody(obj, 0);
                }

                break;

            case ToonArray array:
                BeginLine(0);
                WriteArrayFromHeaderPosition(null, array, 0);
                break;

            default:
                BeginLine(0);
                _writer.WritePrimitive((ToonPrimitive)value, _delimiter);
                break;
        }

        if (_writer.Options.WriteTrailingNewLine && _anyLine)
        {
            _writer.WriteLineBreak();
        }
    }

    private void BeginLine(int depth)
    {
        if (_anyLine)
        {
            _writer.WriteLineBreak();
        }

        _anyLine = true;
        _writer.WriteIndent(depth);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Objects
    // ---------------------------------------------------------------------------------------------------------

    private void WriteObjectBody(ToonObject obj, int depth)
    {
        for (int i = 0; i < obj.Count; i++)
        {
            KeyValuePair<string, ToonValue> member = obj.GetAt(i);
            WriteMember(member.Key, member.Value, depth, inline: false);
        }
    }

    /// <summary>
    /// Writes a single object member. <paramref name="fieldDepth"/> is the depth the field itself stands at;
    /// any scope it opens has its content at <c>fieldDepth + 1</c>. When <paramref name="inline"/> is set the
    /// caller has already opened the line (used for the first field on a list-item hyphen line, §10).
    /// </summary>
    private void WriteMember(string key, ToonValue value, int fieldDepth, bool inline)
    {
        if (!inline)
        {
            BeginLine(fieldDepth);
        }

        switch (value)
        {
            case ToonPrimitive primitive:
                _writer.WriteKey(key);
                _writer.Write(':');
                _writer.Write(' ');
                _writer.WritePrimitive(primitive, _delimiter);
                break;

            case ToonArray array:
                WriteArrayFromHeaderPosition(key, array, fieldDepth);
                break;

            case ToonObject nested:
                if (TryGetKeyedFields(nested, out ToonField[]? keyedFields))
                {
                    _writer.WriteHeader(key, nested.Count, true, keyedFields);
                    WriteEntryRows(nested, keyedFields!, fieldDepth + 1);
                }
                else
                {
                    _writer.WriteKey(key);
                    _writer.Write(':');
                    if (nested.Count > 0)
                    {
                        WriteObjectBody(nested, fieldDepth + 1);
                    }
                }

                break;
        }
    }

    private void WriteEntryRows(ToonObject obj, ToonField[] fields, int entryDepth)
    {
        for (int i = 0; i < obj.Count; i++)
        {
            KeyValuePair<string, ToonValue> entry = obj.GetAt(i);
            BeginLine(entryDepth);
            _writer.WriteKey(entry.Key);
            _writer.Write(':');
            _writer.Write(' ');
            bool first = true;
            WriteRowCells((ToonObject)entry.Value, fields, ref first);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Arrays
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Writes an array where a header may stand: an object field (keyed) or the document root (keyless).</summary>
    private void WriteArrayFromHeaderPosition(string? key, ToonArray array, int headerDepth)
    {
        if (array.Count == 0)
        {
            if (key is null)
            {
                _writer.Write("[]");
            }
            else
            {
                _writer.WriteKey(key);
                _writer.Write(':');
                _writer.Write(' ');
                _writer.Write("[]");
            }

            return;
        }

        if (AllPrimitives(array))
        {
            _writer.WriteHeader(key, array.Count, keyed: false, null);
            _writer.Write(' ');
            WriteInlineValues(array);
            return;
        }

        if (TryGetTabularFields(array, out ToonField[]? fields))
        {
            _writer.WriteHeader(key, array.Count, keyed: false, fields);
            WriteRows(array, fields!, headerDepth + 1);
            return;
        }

        _writer.WriteHeader(key, array.Count, keyed: false, null);
        WriteListItems(array, headerDepth + 1);
    }

    private void WriteInlineValues(ToonArray array)
    {
        for (int i = 0; i < array.Count; i++)
        {
            if (i > 0)
            {
                _writer.Write(_delimiter);
            }

            _writer.WritePrimitive((ToonPrimitive)array[i], _delimiter);
        }
    }

    private void WriteRows(ToonArray array, ToonField[] fields, int rowDepth)
    {
        for (int i = 0; i < array.Count; i++)
        {
            BeginLine(rowDepth);
            bool first = true;
            WriteRowCells((ToonObject)array[i], fields, ref first);
        }
    }

    private void WriteRowCells(ToonObject obj, ToonField[] fields, ref bool first)
    {
        foreach (ToonField field in fields)
        {
            ToonValue value = obj[field.Name];
            if (field.Children is null)
            {
                if (!first)
                {
                    _writer.Write(_delimiter);
                }

                first = false;
                _writer.WritePrimitive((ToonPrimitive)value, _delimiter);
            }
            else
            {
                WriteRowCells((ToonObject)value, field.Children, ref first);
            }
        }
    }

    private void WriteListItems(ToonArray array, int itemDepth)
    {
        for (int i = 0; i < array.Count; i++)
        {
            ToonValue element = array[i];
            switch (element)
            {
                case ToonPrimitive primitive:
                    BeginLine(itemDepth);
                    _writer.Write("- ");
                    _writer.WritePrimitive(primitive, _delimiter);
                    break;

                case ToonArray inner:
                    BeginLine(itemDepth);
                    _writer.Write("- ");
                    if (inner.Count == 0)
                    {
                        _writer.WriteHeader(null, 0, keyed: false, null);
                    }
                    else if (AllPrimitives(inner))
                    {
                        _writer.WriteHeader(null, inner.Count, keyed: false, null);
                        _writer.Write(' ');
                        WriteInlineValues(inner);
                    }
                    else
                    {
                        // Tabular form is unavailable in this position (§9.4): use list form.
                        _writer.WriteHeader(null, inner.Count, keyed: false, null);
                        WriteListItems(inner, itemDepth + 1);
                    }

                    break;

                case ToonObject obj:
                    WriteObjectListItem(obj, itemDepth);
                    break;
            }
        }
    }

    private void WriteObjectListItem(ToonObject obj, int hyphenDepth)
    {
        BeginLine(hyphenDepth);
        if (obj.Count == 0)
        {
            _writer.Write('-');
            return;
        }

        _writer.Write("- ");
        KeyValuePair<string, ToonValue> first = obj.GetAt(0);
        WriteMember(first.Key, first.Value, hyphenDepth + 1, inline: true);

        for (int i = 1; i < obj.Count; i++)
        {
            KeyValuePair<string, ToonValue> member = obj.GetAt(i);
            WriteMember(member.Key, member.Value, hyphenDepth + 1, inline: false);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Shape detection (§9.3, §9.5)
    // ---------------------------------------------------------------------------------------------------------

    private static bool AllPrimitives(ToonArray array)
    {
        for (int i = 0; i < array.Count; i++)
        {
            if (array[i] is not ToonPrimitive)
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryGetTabularFields(ToonArray array, out ToonField[]? fields)
    {
        fields = null;
        if (array.Count == 0)
        {
            return false;
        }

        var objects = new List<ToonObject>(array.Count);
        for (int i = 0; i < array.Count; i++)
        {
            if (array[i] is not ToonObject obj || obj.Count == 0)
            {
                return false;
            }

            objects.Add(obj);
        }

        return TryBuildFields(objects, out fields);
    }

    private static bool TryGetKeyedFields(ToonObject obj, out ToonField[]? fields)
    {
        fields = null;
        if (obj.Count < 2)
        {
            return false;
        }

        var values = new List<ToonObject>(obj.Count);
        for (int i = 0; i < obj.Count; i++)
        {
            if (obj.GetAt(i).Value is not ToonObject value || value.Count == 0)
            {
                return false;
            }

            values.Add(value);
        }

        return TryBuildFields(values, out fields);
    }

    private static bool TryBuildFields(List<ToonObject> objects, out ToonField[]? fields)
    {
        fields = null;
        ToonObject template = objects[0];
        int count = template.Count;
        if (count == 0)
        {
            return false;
        }

        for (int i = 1; i < objects.Count; i++)
        {
            ToonObject candidate = objects[i];
            if (candidate.Count != count)
            {
                return false;
            }

            for (int k = 0; k < count; k++)
            {
                if (!candidate.ContainsKey(template.GetAt(k).Key))
                {
                    return false;
                }
            }
        }

        var result = new ToonField[count];
        for (int k = 0; k < count; k++)
        {
            string key = template.GetAt(k).Key;
            bool allPrimitive = true;
            bool allObject = true;

            foreach (ToonObject candidate in objects)
            {
                ToonValue value = candidate[key];
                if (value is not ToonPrimitive)
                {
                    allPrimitive = false;
                }

                if (value is not ToonObject nested || nested.Count == 0)
                {
                    allObject = false;
                }

                if (!allPrimitive && !allObject)
                {
                    return false;
                }
            }

            if (allPrimitive)
            {
                result[k] = new ToonField(key);
                continue;
            }

            var children = new List<ToonObject>(objects.Count);
            foreach (ToonObject candidate in objects)
            {
                children.Add((ToonObject)candidate[key]);
            }

            if (!TryBuildFields(children, out ToonField[]? nestedFields))
            {
                return false;
            }

            result[k] = new ToonField(key, nestedFields!);
        }

        fields = result;
        return true;
    }
}
