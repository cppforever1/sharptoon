namespace SharpToon.Linq;

/// <summary>
/// Base class of the TOON document object model. The DOM mirrors the JSON data model exactly and is the
/// exchange currency between the text layer (parser/emitter) and the object serializer.
/// </summary>
public abstract class ToonValue
{
    /// <summary>Gets the kind of this value.</summary>
    public abstract ToonValueKind Kind { get; }

    /// <summary>Gets a value indicating whether this value is the <c>null</c> literal.</summary>
    public bool IsNull => Kind == ToonValueKind.Null;

    /// <summary>Gets or sets a member of an object value.</summary>
    public virtual ToonValue this[string key]
    {
        get => throw new ToonException($"Cannot index a {Kind} value with a string key.");
        set => throw new ToonException($"Cannot index a {Kind} value with a string key.");
    }

    /// <summary>Gets or sets an element of an array value.</summary>
    public virtual ToonValue this[int index]
    {
        get => throw new ToonException($"Cannot index a {Kind} value with an integer index.");
        set => throw new ToonException($"Cannot index a {Kind} value with an integer index.");
    }

    /// <summary>Parses a TOON document into the DOM.</summary>
    public static ToonValue Parse(string toon, ToonParseOptions? options = null)
        => new Text.ToonParser(toon, options).ParseDocument();

    /// <summary>Parses a TOON document into the DOM.</summary>
    public static ToonValue Parse(ReadOnlySpan<char> toon, ToonParseOptions? options = null)
        => new Text.ToonParser(toon.ToString(), options).ParseDocument();

    /// <summary>Renders this value as a TOON document.</summary>
    public string ToToon(ToonEmitOptions? options = null) => Text.ToonEmitter.Emit(this, options);

    /// <summary>Writes this value as a TOON document to <paramref name="writer"/>.</summary>
    public void WriteTo(TextWriter writer, ToonEmitOptions? options = null)
        => Text.ToonEmitter.Emit(this, writer, options);

    /// <summary>Creates a deep, independent copy of this value.</summary>
    public abstract ToonValue DeepClone();

    /// <summary>Structural equality following the JSON-model equality rules of §2.</summary>
    public abstract bool DeepEquals(ToonValue? other);

    /// <inheritdoc />
    public override string ToString() => ToToon();

    /// <summary>Creates a <see cref="ToonPrimitive"/> from a string.</summary>
    public static implicit operator ToonValue(string? value) => ToonPrimitive.Create(value);

    /// <summary>Creates a <see cref="ToonPrimitive"/> from a boolean.</summary>
    public static implicit operator ToonValue(bool value) => ToonPrimitive.Create(value);

    /// <summary>Creates a <see cref="ToonPrimitive"/> from an integer.</summary>
    public static implicit operator ToonValue(int value) => ToonPrimitive.Create(value);

    /// <summary>Creates a <see cref="ToonPrimitive"/> from a long.</summary>
    public static implicit operator ToonValue(long value) => ToonPrimitive.Create(value);

    /// <summary>Creates a <see cref="ToonPrimitive"/> from a double.</summary>
    public static implicit operator ToonValue(double value) => ToonPrimitive.Create(value);

    /// <summary>Creates a <see cref="ToonPrimitive"/> from a decimal.</summary>
    public static implicit operator ToonValue(decimal value) => ToonPrimitive.Create(value);
}
