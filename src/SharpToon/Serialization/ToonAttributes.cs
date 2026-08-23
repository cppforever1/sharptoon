namespace SharpToon.Serialization;

/// <summary>Overrides the TOON key, ordering and requirements of a member.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false)]
public sealed class ToonPropertyAttribute : Attribute
{
    /// <summary>Creates the attribute using the member's own name.</summary>
    public ToonPropertyAttribute() { }

    /// <summary>Creates the attribute with an explicit TOON key.</summary>
    public ToonPropertyAttribute(string propertyName) => PropertyName = propertyName;

    /// <summary>The TOON key. When <see langword="null"/> the naming strategy applies.</summary>
    public string? PropertyName { get; }

    /// <summary>Explicit ordering. Members without an order keep their declaration order and come first.</summary>
    public int Order { get; set; }

    /// <summary>When set, deserialization fails if the member is missing from the document.</summary>
    public bool Required { get; set; }
}

/// <summary>Excludes a member from serialization and deserialization.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false)]
public sealed class ToonIgnoreAttribute : Attribute;

/// <summary>Assigns a converter to a type or a member.</summary>
[AttributeUsage(
    AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum | AttributeTargets.Property | AttributeTargets.Field,
    AllowMultiple = false)]
public sealed class ToonConverterAttribute : Attribute
{
    /// <summary>Creates the attribute.</summary>
    public ToonConverterAttribute(Type converterType) => ConverterType = converterType;

    /// <summary>The converter type; it must implement <see cref="IToonConverter"/> and have a public parameterless constructor.</summary>
    public Type ConverterType { get; }
}
