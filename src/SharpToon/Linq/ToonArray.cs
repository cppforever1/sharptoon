using System.Collections;

namespace SharpToon.Linq;

/// <summary>An ordered sequence of <see cref="ToonValue"/>.</summary>
public sealed class ToonArray : ToonValue, IReadOnlyList<ToonValue>
{
    private readonly List<ToonValue> _items;

    /// <summary>Creates an empty array.</summary>
    public ToonArray() => _items = [];

    /// <summary>Creates an empty array with a pre-sized backing store.</summary>
    public ToonArray(int capacity) => _items = new List<ToonValue>(capacity);

    /// <summary>Creates an array from an existing sequence.</summary>
    public ToonArray(IEnumerable<ToonValue> items) => _items = [.. items];

    /// <inheritdoc />
    public override ToonValueKind Kind => ToonValueKind.Array;

    /// <summary>Gets the number of elements.</summary>
    public int Count => _items.Count;

    /// <inheritdoc />
    public override ToonValue this[int index]
    {
        get => _items[index];
        set => _items[index] = value ?? ToonPrimitive.Null;
    }

    /// <summary>Appends an element.</summary>
    public void Add(ToonValue value) => _items.Add(value ?? ToonPrimitive.Null);

    /// <summary>Inserts an element.</summary>
    public void Insert(int index, ToonValue value) => _items.Insert(index, value ?? ToonPrimitive.Null);

    /// <summary>Removes the element at <paramref name="index"/>.</summary>
    public void RemoveAt(int index) => _items.RemoveAt(index);

    /// <summary>Removes every element.</summary>
    public void Clear() => _items.Clear();

    /// <inheritdoc />
    public IEnumerator<ToonValue> GetEnumerator() => _items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <inheritdoc />
    public override ToonValue DeepClone()
    {
        var clone = new ToonArray(_items.Count);
        foreach (ToonValue item in _items)
        {
            clone._items.Add(item.DeepClone());
        }

        return clone;
    }

    /// <inheritdoc />
    public override bool DeepEquals(ToonValue? other)
    {
        if (other is not ToonArray a || a.Count != Count)
        {
            return false;
        }

        for (int i = 0; i < _items.Count; i++)
        {
            if (!_items[i].DeepEquals(a._items[i]))
            {
                return false;
            }
        }

        return true;
    }
}
