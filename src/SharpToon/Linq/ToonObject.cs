using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace SharpToon.Linq;

/// <summary>
/// An ordered mapping from string keys to <see cref="ToonValue"/>. Key insertion order is preserved, which the
/// specification requires for encoders and decoders alike (§2).
/// </summary>
public sealed class ToonObject : ToonValue, IEnumerable<KeyValuePair<string, ToonValue>>
{
    private readonly OrderedDictionary<string, ToonValue> _members;

    /// <summary>Creates an empty object.</summary>
    public ToonObject() => _members = new OrderedDictionary<string, ToonValue>(StringComparer.Ordinal);

    /// <summary>Creates an empty object with a pre-sized backing store.</summary>
    public ToonObject(int capacity) => _members = new OrderedDictionary<string, ToonValue>(capacity, StringComparer.Ordinal);

    /// <inheritdoc />
    public override ToonValueKind Kind => ToonValueKind.Object;

    /// <summary>Gets the number of members.</summary>
    public int Count => _members.Count;

    /// <summary>Gets the member keys in document order.</summary>
    public IReadOnlyList<string> Keys => (IReadOnlyList<string>)_members.Keys;

    /// <summary>Gets the member values in document order.</summary>
    public IReadOnlyList<ToonValue> Values => (IReadOnlyList<ToonValue>)_members.Values;

    /// <inheritdoc />
    public override ToonValue this[string key]
    {
        get => _members.TryGetValue(key, out ToonValue? value)
            ? value
            : throw new KeyNotFoundException($"The object does not contain a member named '{key}'.");
        set => _members[key] = value ?? ToonPrimitive.Null;
    }

    /// <summary>Gets the member at <paramref name="index"/> in document order.</summary>
    public KeyValuePair<string, ToonValue> GetAt(int index) => _members.GetAt(index);

    /// <summary>Adds a member, throwing when the key already exists.</summary>
    public void Add(string key, ToonValue value)
    {
        ArgumentNullException.ThrowIfNull(key);
        _members.Add(key, value ?? ToonPrimitive.Null);
    }

    /// <summary>Adds or replaces a member (deterministic last-write-wins).</summary>
    public void Set(string key, ToonValue value)
    {
        ArgumentNullException.ThrowIfNull(key);
        _members[key] = value ?? ToonPrimitive.Null;
    }

    /// <summary>Removes a member.</summary>
    public bool Remove(string key) => _members.Remove(key);

    /// <summary>Tests whether a member exists.</summary>
    public bool ContainsKey(string key) => _members.ContainsKey(key);

    /// <summary>Attempts to get a member.</summary>
    public bool TryGetValue(string key, [NotNullWhen(true)] out ToonValue? value) => _members.TryGetValue(key, out value);

    /// <inheritdoc />
    public IEnumerator<KeyValuePair<string, ToonValue>> GetEnumerator() => _members.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <inheritdoc />
    public override ToonValue DeepClone()
    {
        var clone = new ToonObject(_members.Count);
        foreach (KeyValuePair<string, ToonValue> member in _members)
        {
            clone._members.Add(member.Key, member.Value.DeepClone());
        }

        return clone;
    }

    /// <inheritdoc />
    public override bool DeepEquals(ToonValue? other)
    {
        if (other is not ToonObject o || o.Count != Count)
        {
            return false;
        }

        for (int i = 0; i < Count; i++)
        {
            KeyValuePair<string, ToonValue> a = _members.GetAt(i);
            KeyValuePair<string, ToonValue> b = o._members.GetAt(i);
            if (!string.Equals(a.Key, b.Key, StringComparison.Ordinal) || !a.Value.DeepEquals(b.Value))
            {
                return false;
            }
        }

        return true;
    }
}
