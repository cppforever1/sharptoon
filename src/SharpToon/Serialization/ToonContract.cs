using System.Reflection;

namespace SharpToon.Serialization;

/// <summary>The role a type plays in the TOON data model.</summary>
public enum ToonContractKind
{
    /// <summary>The type is part of the document object model and passes through untouched.</summary>
    Dom,

    /// <summary>The type maps to a TOON primitive.</summary>
    Primitive,

    /// <summary>The type maps to a TOON object built from its members.</summary>
    Object,

    /// <summary>The type maps to a TOON object built from key/value pairs.</summary>
    Dictionary,

    /// <summary>The type maps to a TOON array.</summary>
    Enumerable,
}

/// <summary>Describes one serializable member of a type.</summary>
public sealed class ToonPropertyContract
{
    /// <summary>The TOON key.</summary>
    public required string PropertyName { get; init; }

    /// <summary>The CLR member name.</summary>
    public required string UnderlyingName { get; init; }

    /// <summary>The member type.</summary>
    public required Type PropertyType { get; init; }

    /// <summary>Compiled getter, or <see langword="null"/> for write-only members.</summary>
    public Func<object, object?>? Getter { get; init; }

    /// <summary>Compiled setter, or <see langword="null"/> for read-only members.</summary>
    public Action<object, object?>? Setter { get; init; }

    /// <summary>Member-level converter.</summary>
    public IToonConverter? Converter { get; init; }

    /// <summary>Explicit emit order.</summary>
    public int Order { get; init; }

    /// <summary>Whether the member must be present when deserializing.</summary>
    public bool Required { get; init; }
}

/// <summary>Describes a constructor parameter used for immutable types and records.</summary>
public sealed class ToonParameterContract
{
    /// <summary>The TOON key matched against this parameter.</summary>
    public required string PropertyName { get; init; }

    /// <summary>The parameter type.</summary>
    public required Type ParameterType { get; init; }

    /// <summary>The parameter position.</summary>
    public required int Position { get; init; }

    /// <summary>The default used when the key is absent.</summary>
    public object? DefaultValue { get; init; }
}

/// <summary>The cached serialization plan for a CLR type.</summary>
public sealed class ToonContract
{
    private readonly Dictionary<string, ToonPropertyContract> _byName;
    private readonly Dictionary<string, ToonPropertyContract> _byNameIgnoreCase;

    internal ToonContract(Type type, ToonContractKind kind, IToonConverter? converter, ToonPropertyContract[] properties)
    {
        UnderlyingType = type;
        Kind = kind;
        Converter = converter;
        Properties = properties;

        _byName = new Dictionary<string, ToonPropertyContract>(properties.Length, StringComparer.Ordinal);
        _byNameIgnoreCase = new Dictionary<string, ToonPropertyContract>(properties.Length, StringComparer.OrdinalIgnoreCase);
        foreach (ToonPropertyContract property in properties)
        {
            _byName[property.PropertyName] = property;
            _byNameIgnoreCase[property.PropertyName] = property;
        }
    }

    /// <summary>The described type.</summary>
    public Type UnderlyingType { get; }

    /// <summary>The role the type plays.</summary>
    public ToonContractKind Kind { get; }

    /// <summary>A type-level converter, if any.</summary>
    public IToonConverter? Converter { get; }

    /// <summary>The serializable members in emit order.</summary>
    public ToonPropertyContract[] Properties { get; }

    /// <summary>Compiled parameterless factory, if the type has an accessible parameterless constructor.</summary>
    public Func<object>? DefaultCreator { get; init; }

    /// <summary>The constructor used for immutable types and records.</summary>
    public ConstructorInfo? ParameterizedConstructor { get; init; }

    /// <summary>The parameters of <see cref="ParameterizedConstructor"/>.</summary>
    public ToonParameterContract[]? ConstructorParameters { get; init; }

    /// <summary>The value type of a dictionary contract.</summary>
    public Type? DictionaryValueType { get; init; }

    /// <summary>The key type of a dictionary contract.</summary>
    public Type? DictionaryKeyType { get; init; }

    /// <summary>The element type of an enumerable contract.</summary>
    public Type? ElementType { get; init; }

    /// <summary>Whether the enumerable contract describes an array.</summary>
    public bool IsArray { get; init; }

    /// <summary>Finds a member by TOON key, falling back to a case-insensitive match.</summary>
    public ToonPropertyContract? FindProperty(string name)
    {
        if (_byName.TryGetValue(name, out ToonPropertyContract? property))
        {
            return property;
        }

        return _byNameIgnoreCase.TryGetValue(name, out property) ? property : null;
    }
}

/// <summary>Produces <see cref="ToonContract"/> instances. Implementations must be thread safe.</summary>
public interface IToonContractResolver
{
    /// <summary>Resolves (and typically caches) the contract for <paramref name="type"/>.</summary>
    ToonContract ResolveContract(Type type);
}
