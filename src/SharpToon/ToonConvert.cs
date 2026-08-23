using SharpToon.Linq;

namespace SharpToon;

/// <summary>
/// The convenience entry point of the library – the TOON equivalent of a <c>Convert</c> facade.
/// For repeated work prefer holding a <see cref="ToonSerializer"/>, which caches contracts and accessors.
/// </summary>
public static class ToonConvert
{
    /// <summary>Serializes <paramref name="value"/> to a TOON document.</summary>
    public static string SerializeObject(object? value, ToonSerializerSettings? settings = null)
        => GetSerializer(settings).Serialize(value);

    /// <summary>Serializes <paramref name="value"/> to <paramref name="writer"/>.</summary>
    public static void SerializeObject(TextWriter writer, object? value, ToonSerializerSettings? settings = null)
        => GetSerializer(settings).Serialize(writer, value);

    /// <summary>Deserializes a TOON document.</summary>
    public static T? DeserializeObject<T>(string toon, ToonSerializerSettings? settings = null)
        => GetSerializer(settings).Deserialize<T>(toon);

    /// <summary>Deserializes a TOON document.</summary>
    public static object? DeserializeObject(string toon, Type type, ToonSerializerSettings? settings = null)
        => GetSerializer(settings).Deserialize(toon, type);

    /// <summary>Parses a TOON document into the document object model.</summary>
    public static ToonValue Parse(string toon, ToonParseOptions? options = null)
        => ToonValue.Parse(toon, options);

    /// <summary>Renders a document object model value as TOON.</summary>
    public static string ToToon(ToonValue value, ToonEmitOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.ToToon(options);
    }

    private static ToonSerializer GetSerializer(ToonSerializerSettings? settings)
        => settings is null ? ToonSerializer.Default : new ToonSerializer(settings);
}
