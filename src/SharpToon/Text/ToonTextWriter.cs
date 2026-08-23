using System.Buffers;

namespace SharpToon.Text;

/// <summary>
/// A <see cref="ToonWriter"/> that buffers into a pooled character array and flushes to a <see cref="TextWriter"/>.
/// </summary>
public sealed class ToonTextWriter : ToonWriter
{
    private const int DefaultBufferSize = 1024;

    private readonly TextWriter? _output;
    private char[] _buffer;
    private int _count;

    /// <summary>Creates a writer that emits to <paramref name="output"/>.</summary>
    public ToonTextWriter(TextWriter output, ToonEmitOptions? options = null)
        : base(options)
    {
        ArgumentNullException.ThrowIfNull(output);
        _output = output;
        _buffer = ArrayPool<char>.Shared.Rent(DefaultBufferSize);
    }

    private ToonTextWriter(ToonEmitOptions? options, int capacity)
        : base(options)
    {
        _output = null;
        _buffer = ArrayPool<char>.Shared.Rent(capacity);
    }

    internal static ToonTextWriter CreateBuffered(ToonEmitOptions? options, int capacity = DefaultBufferSize)
        => new(options, capacity);

    /// <inheritdoc />
    public override void Write(char value)
    {
        if (_count == _buffer.Length)
        {
            Drain(1);
        }

        _buffer[_count++] = value;
    }

    /// <inheritdoc />
    public override void Write(ReadOnlySpan<char> value)
    {
        if (value.Length > _buffer.Length - _count)
        {
            Drain(value.Length);
        }

        value.CopyTo(_buffer.AsSpan(_count));
        _count += value.Length;
    }

    private void Drain(int required)
    {
        if (_output is not null)
        {
            _output.Write(_buffer, 0, _count);
            _count = 0;
            if (required <= _buffer.Length)
            {
                return;
            }
        }

        int newSize = Math.Max(_buffer.Length * 2, _count + required);
        char[] replacement = ArrayPool<char>.Shared.Rent(newSize);
        _buffer.AsSpan(0, _count).CopyTo(replacement);
        ArrayPool<char>.Shared.Return(_buffer);
        _buffer = replacement;
    }

    /// <inheritdoc />
    public override void Flush()
    {
        if (_output is not null && _count > 0)
        {
            _output.Write(_buffer, 0, _count);
            _count = 0;
            _output.Flush();
        }
    }

    internal string ConsumeString()
    {
        string result = new(_buffer, 0, _count);
        _count = 0;
        return result;
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        if (_buffer.Length > 0)
        {
            Flush();
            ArrayPool<char>.Shared.Return(_buffer);
            _buffer = [];
        }

        base.Dispose();
    }
}
