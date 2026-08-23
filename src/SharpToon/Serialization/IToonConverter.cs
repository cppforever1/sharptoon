using SharpToon.Linq;

namespace SharpToon.Serialization;

/// <summary>Converts a CLR type to and from the TOON document object model.</summary>
public interface IToonConverter
{
    /// <summary>Tests whether this converter handles <paramref name="type"/>.</summary>
    bool CanConvert(Type type);

    /// <summary>Whether this converter can produce CLR values.</summary>
    bool CanRead { get; }

    /// <summary>Whether this converter can produce TOON values.</summary>
    bool CanWrite { get; }

    /// <summary>Converts a CLR value to the DOM.</summary>
    ToonValue WriteToon(object? value, Type type, ToonSerializer serializer);

    /// <summary>Converts a DOM value to a CLR value.</summary>
    object? ReadToon(ToonValue value, Type type, ToonSerializer serializer);
}

/// <summary>Convenience base class for converters.</summary>
public abstract class ToonConverter : IToonConverter
{
    /// <inheritdoc />
    public abstract bool CanConvert(Type type);

    /// <inheritdoc />
    public virtual bool CanRead => true;

    /// <inheritdoc />
    public virtual bool CanWrite => true;

    /// <inheritdoc />
    public abstract ToonValue WriteToon(object? value, Type type, ToonSerializer serializer);

    /// <inheritdoc />
    public abstract object? ReadToon(ToonValue value, Type type, ToonSerializer serializer);
}

/// <summary>Strongly typed converter base class.</summary>
/// <typeparam name="T">The convertible type.</typeparam>
public abstract class ToonConverter<T> : ToonConverter
{
    /// <inheritdoc />
    public override bool CanConvert(Type type) => typeof(T).IsAssignableFrom(type);

    /// <inheritdoc />
    public override ToonValue WriteToon(object? value, Type type, ToonSerializer serializer)
        => value is null ? ToonPrimitive.Null : WriteToon((T)value, serializer);

    /// <inheritdoc />
    public override object? ReadToon(ToonValue value, Type type, ToonSerializer serializer)
        => value.IsNull ? default(T) : ReadToon(value, serializer);

    /// <summary>Converts a CLR value to the DOM.</summary>
    protected abstract ToonValue WriteToon(T value, ToonSerializer serializer);

    /// <summary>Converts a DOM value to a CLR value.</summary>
    protected abstract T ReadToon(ToonValue value, ToonSerializer serializer);
}
