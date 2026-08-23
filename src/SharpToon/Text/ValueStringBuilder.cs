using System.Buffers;
using System.Runtime.CompilerServices;

namespace SharpToon.Text;

/// <summary>
/// A stack-allocated, pooled-growth string builder. Avoids the intermediate allocations of
/// <see cref="System.Text.StringBuilder"/> on the hot encoding path.
/// </summary>
internal ref struct ValueStringBuilder
{
    private char[]? _arrayToReturnToPool;
    private Span<char> _chars;
    private int _pos;

    public ValueStringBuilder(Span<char> initialBuffer)
    {
        _arrayToReturnToPool = null;
        _chars = initialBuffer;
        _pos = 0;
    }

    public ValueStringBuilder(int initialCapacity)
    {
        _arrayToReturnToPool = ArrayPool<char>.Shared.Rent(initialCapacity);
        _chars = _arrayToReturnToPool;
        _pos = 0;
    }

    public int Length
    {
        readonly get => _pos;
        set => _pos = value;
    }

    public readonly ReadOnlySpan<char> AsSpan() => _chars[.._pos];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Append(char c)
    {
        if ((uint)_pos < (uint)_chars.Length)
        {
            _chars[_pos++] = c;
        }
        else
        {
            GrowAndAppend(c);
        }
    }

    public void Append(ReadOnlySpan<char> value)
    {
        if (value.Length > _chars.Length - _pos)
        {
            Grow(value.Length);
        }

        value.CopyTo(_chars[_pos..]);
        _pos += value.Length;
    }

    public void Append(char c, int count)
    {
        if (count <= 0)
        {
            return;
        }

        if (count > _chars.Length - _pos)
        {
            Grow(count);
        }

        _chars.Slice(_pos, count).Fill(c);
        _pos += count;
    }

    public Span<char> AppendSpan(int length)
    {
        if (length > _chars.Length - _pos)
        {
            Grow(length);
        }

        Span<char> span = _chars.Slice(_pos, length);
        _pos += length;
        return span;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void GrowAndAppend(char c)
    {
        Grow(1);
        _chars[_pos++] = c;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Grow(int additionalCapacityBeyondPos)
    {
        int newCapacity = Math.Max(_pos + additionalCapacityBeyondPos, Math.Min(_chars.Length * 2, int.MaxValue / 2));
        char[] poolArray = ArrayPool<char>.Shared.Rent(Math.Max(newCapacity, 256));

        _chars[.._pos].CopyTo(poolArray);

        char[]? toReturn = _arrayToReturnToPool;
        _chars = _arrayToReturnToPool = poolArray;
        if (toReturn is not null)
        {
            ArrayPool<char>.Shared.Return(toReturn);
        }
    }

    public override string ToString()
    {
        string s = _chars[.._pos].ToString();
        Dispose();
        return s;
    }

    public void Dispose()
    {
        char[]? toReturn = _arrayToReturnToPool;
        this = default;
        if (toReturn is not null)
        {
            ArrayPool<char>.Shared.Return(toReturn);
        }
    }
}
