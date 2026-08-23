using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using SharpToon.Linq;
using SharpToon.Serialization;

namespace SharpToon;

/// <summary>
/// Maps CLR object graphs to and from the TOON document object model. A serializer instance is thread safe and
/// intended to be cached: contracts and member accessors are compiled once and reused.
/// </summary>
public sealed class ToonSerializer
{
    private static readonly ConcurrentDictionary<Type, (PropertyInfo Key, PropertyInfo Value)> PairAccessors = new();

    /// <summary>A serializer using the default settings.</summary>
    public static ToonSerializer Default { get; } = new();

    /// <summary>Creates a serializer with default settings.</summary>
    public ToonSerializer() : this(null) { }

    /// <summary>Creates a serializer.</summary>
    public ToonSerializer(ToonSerializerSettings? settings)
    {
        Settings = settings ?? ToonSerializerSettings.Default;
        EmitOptions = Settings.CreateEmitOptions();
        ParseOptions = Settings.CreateParseOptions();
    }

    /// <summary>The settings in effect.</summary>
    public ToonSerializerSettings Settings { get; }

    internal ToonEmitOptions EmitOptions { get; }

    internal ToonParseOptions ParseOptions { get; }

    private IToonContractResolver Resolver => Settings.ContractResolver;

    // -------------------------------------------------------------------------------------------------------
    // Public surface
    // -------------------------------------------------------------------------------------------------------

    /// <summary>Projects a CLR value onto the TOON document object model.</summary>
    public ToonValue FromObject(object? value) => WriteValue(value, null, 0);

    /// <summary>Projects a CLR value onto the TOON document object model using a declared type.</summary>
    public ToonValue FromObject(object? value, Type declaredType) => WriteValue(value, declaredType, 0);

    /// <summary>Materializes a CLR value from the TOON document object model.</summary>
    public object? ToObject(ToonValue value, Type type)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(type);
        return ReadValue(value, type, 0);
    }

    /// <summary>Materializes a CLR value from the TOON document object model.</summary>
    public T? ToObject<T>(ToonValue value) => (T?)ToObject(value, typeof(T));

    /// <summary>Serializes a CLR value to a TOON document.</summary>
    public string Serialize(object? value) => FromObject(value).ToToon(EmitOptions);

    /// <summary>Serializes a CLR value to <paramref name="writer"/>.</summary>
    public void Serialize(TextWriter writer, object? value) => FromObject(value).WriteTo(writer, EmitOptions);

    /// <summary>Deserializes a TOON document.</summary>
    public object? Deserialize(string toon, Type type) => ToObject(ToonValue.Parse(toon, ParseOptions), type);

    /// <summary>Deserializes a TOON document.</summary>
    public T? Deserialize<T>(string toon) => (T?)Deserialize(toon, typeof(T));

    /// <summary>Deserializes a TOON document from <paramref name="reader"/>.</summary>
    public T? Deserialize<T>(TextReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return Deserialize<T>(reader.ReadToEnd());
    }

    // -------------------------------------------------------------------------------------------------------
    // Writing
    // -------------------------------------------------------------------------------------------------------

    private ToonValue WriteValue(object? value, Type? declaredType, int depth, HashSet<object>? path = null)
    {
        if (value is null)
        {
            return ToonPrimitive.Null;
        }

        if (value is ToonValue dom)
        {
            return dom;
        }

        if (depth > Settings.MaxDepth)
        {
            throw new ToonSerializationException($"Maximum serialization depth of {Settings.MaxDepth} exceeded.");
        }

        Type type = value.GetType();
        ToonContract contract = Resolver.ResolveContract(type);

        IToonConverter? converter = FindConverter(contract, type);
        if (converter is { CanWrite: true })
        {
            return converter.WriteToon(value, type, this);
        }

        _ = declaredType;

        switch (contract.Kind)
        {
            case ToonContractKind.Primitive:
                return WritePrimitive(value, type);

            case ToonContractKind.Dictionary:
                return WriteDictionary(value, contract, depth, path);

            case ToonContractKind.Enumerable:
                return WriteEnumerable((IEnumerable)value, contract, depth, path);

            default:
                return WriteObject(value, contract, depth, path);
        }
    }

    private ToonValue WritePrimitive(object value, Type type)
    {
        Type underlying = Nullable.GetUnderlyingType(type) ?? type;

        if (underlying.IsEnum)
        {
            return Settings.EnumHandling == ToonEnumHandling.String
                ? ToonPrimitive.Create(value.ToString() ?? string.Empty)
                : ToonPrimitive.Create(Convert.ToInt64(value, CultureInfo.InvariantCulture));
        }

        return value switch
        {
            string s => ToonPrimitive.Create(s),
            bool b => ToonPrimitive.Create(b),
            char c => ToonPrimitive.Create(c.ToString()),
            sbyte or byte or short or ushort or int or uint or long
                => ToonPrimitive.Create(Convert.ToInt64(value, CultureInfo.InvariantCulture)),
            ulong u => u <= long.MaxValue
                ? ToonPrimitive.Create((long)u)
                : ToonPrimitive.Create(ToonNumber.FromRaw(u.ToString(CultureInfo.InvariantCulture))),
            float f => ToonPrimitive.Create((double)f),
            double d => ToonPrimitive.Create(d),
            decimal m => ToonPrimitive.Create(m),
            ToonNumber n => ToonPrimitive.Create(n),
            Guid g => ToonPrimitive.Create(g.ToString("D", CultureInfo.InvariantCulture)),
            DateTime dt => ToonPrimitive.Create(dt.ToString(Settings.DateTimeFormat, CultureInfo.InvariantCulture)),
            DateTimeOffset dto => ToonPrimitive.Create(dto.ToString(Settings.DateTimeFormat, CultureInfo.InvariantCulture)),
            DateOnly date => ToonPrimitive.Create(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            TimeOnly time => ToonPrimitive.Create(time.ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture)),
            TimeSpan span => ToonPrimitive.Create(span.ToString("c", CultureInfo.InvariantCulture)),
            Uri uri => ToonPrimitive.Create(uri.OriginalString),
            Version version => ToonPrimitive.Create(version.ToString()),
            byte[] bytes => ToonPrimitive.Create(Convert.ToBase64String(bytes)),
            _ => ToonPrimitive.Create(value.ToString() ?? string.Empty),
        };
    }

    private ToonValue WriteObject(object value, ToonContract contract, int depth, HashSet<object>? path)
    {
        path = EnterReference(value, path, out bool skip);
        if (skip)
        {
            return ToonPrimitive.Null;
        }

        try
        {
            var obj = new ToonObject(contract.Properties.Length);
            foreach (ToonPropertyContract property in contract.Properties)
            {
                if (property.Getter is null)
                {
                    continue;
                }

                object? member = property.Getter(value);
                if (member is null && Settings.NullValueHandling == ToonNullValueHandling.Ignore)
                {
                    continue;
                }

                if (Settings.DefaultValueHandling == ToonDefaultValueHandling.Ignore && IsDefault(member, property.PropertyType))
                {
                    continue;
                }

                ToonValue written = property.Converter is { CanWrite: true } converter
                    ? converter.WriteToon(member, property.PropertyType, this)
                    : WriteValue(member, property.PropertyType, depth + 1, path);

                obj.Set(property.PropertyName, written);
            }

            return obj;
        }
        finally
        {
            path?.Remove(value);
        }
    }

    private ToonValue WriteDictionary(object value, ToonContract contract, int depth, HashSet<object>? path)
    {
        path = EnterReference(value, path, out bool skip);
        if (skip)
        {
            return ToonPrimitive.Null;
        }

        try
        {
            var obj = new ToonObject();
            if (value is IDictionary nonGeneric)
            {
                foreach (DictionaryEntry entry in nonGeneric)
                {
                    obj.Set(ConvertKeyToString(entry.Key), WriteValue(entry.Value, contract.DictionaryValueType, depth + 1, path));
                }

                return obj;
            }

            Type pairType = typeof(KeyValuePair<,>).MakeGenericType(contract.DictionaryKeyType!, contract.DictionaryValueType!);
            (PropertyInfo keyProperty, PropertyInfo valueProperty) = PairAccessors.GetOrAdd(
                pairType,
                static t => (t.GetProperty("Key")!, t.GetProperty("Value")!));

            foreach (object? entry in (IEnumerable)value)
            {
                if (entry is null)
                {
                    continue;
                }

                object? key = keyProperty.GetValue(entry);
                object? item = valueProperty.GetValue(entry);
                obj.Set(ConvertKeyToString(key), WriteValue(item, contract.DictionaryValueType, depth + 1, path));
            }

            return obj;
        }
        finally
        {
            path?.Remove(value);
        }
    }

    private ToonValue WriteEnumerable(IEnumerable value, ToonContract contract, int depth, HashSet<object>? path)
    {
        path = EnterReference(value, path, out bool skip);
        if (skip)
        {
            return ToonPrimitive.Null;
        }

        try
        {
            var array = new ToonArray();
            foreach (object? item in value)
            {
                array.Add(WriteValue(item, contract.ElementType, depth + 1, path));
            }

            return array;
        }
        finally
        {
            path?.Remove(value);
        }
    }

    private HashSet<object>? EnterReference(object value, HashSet<object>? path, out bool skip)
    {
        skip = false;
        if (value.GetType().IsValueType)
        {
            return path;
        }

        path ??= new HashSet<object>(ReferenceEqualityComparer.Instance);
        if (!path.Add(value))
        {
            if (Settings.ReferenceLoopHandling == ToonReferenceLoopHandling.Error)
            {
                throw new ToonSerializationException(
                    $"Self referencing loop detected for type '{value.GetType()}'.");
            }

            skip = true;
        }

        return path;
    }

    private static bool IsDefault(object? value, Type type)
    {
        if (value is null)
        {
            return true;
        }

        Type underlying = Nullable.GetUnderlyingType(type) ?? type;
        if (!underlying.IsValueType)
        {
            return false;
        }

        object? defaultValue = Activator.CreateInstance(underlying);
        return Equals(value, defaultValue);
    }

    private static string ConvertKeyToString(object? key) => key switch
    {
        null => string.Empty,
        string s => s,
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => key.ToString() ?? string.Empty,
    };

    // -------------------------------------------------------------------------------------------------------
    // Reading
    // -------------------------------------------------------------------------------------------------------

    private object? ReadValue(ToonValue value, Type type, int depth)
    {
        if (depth > Settings.MaxDepth)
        {
            throw new ToonSerializationException($"Maximum deserialization depth of {Settings.MaxDepth} exceeded.");
        }

        if (typeof(ToonValue).IsAssignableFrom(type))
        {
            return type.IsInstanceOfType(value)
                ? value
                : throw new ToonSerializationException($"Cannot convert a {value.Kind} value to '{type}'.");
        }

        Type underlying = Nullable.GetUnderlyingType(type) ?? type;
        if (value.IsNull)
        {
            if (underlying != type || !type.IsValueType)
            {
                return null;
            }

            throw new ToonSerializationException($"Cannot assign null to the non-nullable type '{type}'.");
        }

        if (type == typeof(object))
        {
            return ReadAsObject(value, depth);
        }

        ToonContract contract = Resolver.ResolveContract(underlying);
        IToonConverter? converter = FindConverter(contract, underlying);
        if (converter is { CanRead: true })
        {
            return converter.ReadToon(value, underlying, this);
        }

        return contract.Kind switch
        {
            ToonContractKind.Primitive => ReadPrimitive(value, underlying),
            ToonContractKind.Dictionary => ReadDictionary(value, contract, depth),
            ToonContractKind.Enumerable => ReadEnumerable(value, contract, depth),
            _ => ReadObject(value, contract, depth),
        };
    }

    private object? ReadAsObject(ToonValue value, int depth)
    {
        switch (value)
        {
            case ToonPrimitive primitive:
                return primitive.Kind switch
                {
                    ToonValueKind.String => primitive.StringValue,
                    ToonValueKind.Boolean => primitive.BooleanValue,
                    ToonValueKind.Number => primitive.NumberValue.TryGetInt64(out long l)
                        ? l
                        : primitive.NumberValue.ToDouble(),
                    _ => null,
                };

            case ToonArray array:
            {
                var list = new List<object?>(array.Count);
                foreach (ToonValue item in array)
                {
                    list.Add(ReadAsObject(item, depth + 1));
                }

                return list;
            }

            default:
            {
                var obj = (ToonObject)value;
                var map = new Dictionary<string, object?>(obj.Count, StringComparer.Ordinal);
                for (int i = 0; i < obj.Count; i++)
                {
                    KeyValuePair<string, ToonValue> member = obj.GetAt(i);
                    map[member.Key] = ReadAsObject(member.Value, depth + 1);
                }

                return map;
            }
        }
    }

    private object ReadPrimitive(ToonValue value, Type type)
    {
        if (value is not ToonPrimitive primitive)
        {
            throw new ToonSerializationException($"Cannot convert a {value.Kind} value to '{type}'.");
        }

        if (type == typeof(string))
        {
            return primitive.Kind switch
            {
                ToonValueKind.String => primitive.StringValue,
                ToonValueKind.Boolean => primitive.BooleanValue ? "true" : "false",
                ToonValueKind.Number => primitive.NumberValue.ToString(),
                _ => string.Empty,
            };
        }

        if (type.IsEnum)
        {
            return primitive.Kind == ToonValueKind.Number
                ? Enum.ToObject(type, primitive.NumberValue.TryGetInt64(out long e) ? e : 0L)
                : Enum.Parse(type, primitive.StringValue, ignoreCase: true);
        }

        if (type == typeof(bool))
        {
            return primitive.Kind switch
            {
                ToonValueKind.Boolean => primitive.BooleanValue,
                ToonValueKind.Number => primitive.NumberValue.ToDouble() != 0d,
                _ => bool.Parse(primitive.StringValue),
            };
        }

        if (type == typeof(ToonNumber))
        {
            return primitive.NumberValue;
        }

        if (IsIntegralType(type))
        {
            long integer = primitive.Kind switch
            {
                ToonValueKind.Number => primitive.NumberValue.TryGetInt64(out long l)
                    ? l
                    : (long)primitive.NumberValue.ToDouble(),
                ToonValueKind.Boolean => primitive.BooleanValue ? 1 : 0,
                _ => long.Parse(primitive.StringValue, CultureInfo.InvariantCulture),
            };

            return type == typeof(ulong)
                ? Convert.ToUInt64(integer, CultureInfo.InvariantCulture)
                : Convert.ChangeType(integer, type, CultureInfo.InvariantCulture);
        }

        if (type == typeof(float) || type == typeof(double))
        {
            double d = primitive.Kind == ToonValueKind.Number
                ? primitive.NumberValue.ToDouble()
                : double.Parse(primitive.StringValue, CultureInfo.InvariantCulture);
            return type == typeof(float) ? (float)d : d;
        }

        if (type == typeof(decimal))
        {
            if (primitive.Kind == ToonValueKind.Number && primitive.NumberValue.TryGetDecimal(out decimal m))
            {
                return m;
            }

            return decimal.Parse(primitive.StringValue, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        string text = primitive.Kind == ToonValueKind.String ? primitive.StringValue : primitive.ToString();

        if (type == typeof(char))
        {
            return text.Length > 0 ? text[0] : '\0';
        }

        if (type == typeof(Guid))
        {
            return Guid.Parse(text, CultureInfo.InvariantCulture);
        }

        if (type == typeof(DateTime))
        {
            return DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        }

        if (type == typeof(DateTimeOffset))
        {
            return DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        }

        if (type == typeof(DateOnly))
        {
            return DateOnly.Parse(text, CultureInfo.InvariantCulture);
        }

        if (type == typeof(TimeOnly))
        {
            return TimeOnly.Parse(text, CultureInfo.InvariantCulture);
        }

        if (type == typeof(TimeSpan))
        {
            return TimeSpan.Parse(text, CultureInfo.InvariantCulture);
        }

        if (type == typeof(Uri))
        {
            return new Uri(text, UriKind.RelativeOrAbsolute);
        }

        if (type == typeof(Version))
        {
            return Version.Parse(text);
        }

        if (type == typeof(byte[]))
        {
            return Convert.FromBase64String(text);
        }

        throw new ToonSerializationException($"No conversion from a TOON {primitive.Kind} to '{type}'.");
    }

    private static bool IsIntegralType(Type type)
        => type == typeof(sbyte) || type == typeof(byte) || type == typeof(short) || type == typeof(ushort)
            || type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong);

    private object ReadObject(ToonValue value, ToonContract contract, int depth)
    {
        if (value is not ToonObject source)
        {
            throw new ToonSerializationException($"Cannot convert a {value.Kind} value to '{contract.UnderlyingType}'.");
        }

        object instance;
        var assigned = new HashSet<string>(StringComparer.Ordinal);

        if (contract.DefaultCreator is not null)
        {
            instance = contract.DefaultCreator();
        }
        else if (contract.ParameterizedConstructor is not null && contract.ConstructorParameters is not null)
        {
            ToonParameterContract[] parameters = contract.ConstructorParameters;
            object?[] arguments = new object?[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                ToonParameterContract parameter = parameters[i];
                if (TryFindMember(source, parameter.PropertyName, out ToonValue? member))
                {
                    arguments[parameter.Position] = ReadValue(member, parameter.ParameterType, depth + 1);
                    assigned.Add(parameter.PropertyName);
                }
                else
                {
                    arguments[parameter.Position] = parameter.DefaultValue
                        ?? (parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null);
                }
            }

            instance = contract.ParameterizedConstructor.Invoke(arguments);
        }
        else
        {
            throw new ToonSerializationException($"'{contract.UnderlyingType}' has no usable constructor.");
        }

        for (int i = 0; i < source.Count; i++)
        {
            KeyValuePair<string, ToonValue> member = source.GetAt(i);
            if (assigned.Contains(member.Key))
            {
                continue;
            }

            ToonPropertyContract? property = contract.FindProperty(member.Key);
            if (property is null || property.Setter is null)
            {
                if (property is null && Settings.MissingMemberHandling == ToonMissingMemberHandling.Error)
                {
                    throw new ToonSerializationException(
                        $"The key '{member.Key}' has no matching member on '{contract.UnderlyingType}'.");
                }

                continue;
            }

            object? converted = property.Converter is { CanRead: true } converter
                ? converter.ReadToon(member.Value, property.PropertyType, this)
                : ReadValue(member.Value, property.PropertyType, depth + 1);

            property.Setter(instance, converted);
            assigned.Add(property.PropertyName);
        }

        foreach (ToonPropertyContract property in contract.Properties)
        {
            if (property.Required && !assigned.Contains(property.PropertyName))
            {
                throw new ToonSerializationException(
                    $"Required member '{property.PropertyName}' is missing from the document.");
            }
        }

        return instance;
    }

    private static bool TryFindMember(ToonObject source, string name, out ToonValue member)
    {
        if (source.TryGetValue(name, out ToonValue? found))
        {
            member = found;
            return true;
        }

        for (int i = 0; i < source.Count; i++)
        {
            KeyValuePair<string, ToonValue> candidate = source.GetAt(i);
            if (string.Equals(candidate.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                member = candidate.Value;
                return true;
            }
        }

        member = ToonPrimitive.Null;
        return false;
    }

    private object ReadDictionary(ToonValue value, ToonContract contract, int depth)
    {
        if (value is not ToonObject source)
        {
            throw new ToonSerializationException($"Cannot convert a {value.Kind} value to '{contract.UnderlyingType}'.");
        }

        Type keyType = contract.DictionaryKeyType ?? typeof(string);
        Type valueType = contract.DictionaryValueType ?? typeof(object);
        Type concrete = contract.UnderlyingType.IsInterface || contract.DefaultCreator is null
            ? typeof(Dictionary<,>).MakeGenericType(keyType, valueType)
            : contract.UnderlyingType;

        object instance = contract.UnderlyingType == concrete && contract.DefaultCreator is not null
            ? contract.DefaultCreator()
            : Activator.CreateInstance(concrete)!;

        MethodInfo? add = concrete.GetMethod("Add", [keyType, valueType]);
        for (int i = 0; i < source.Count; i++)
        {
            KeyValuePair<string, ToonValue> member = source.GetAt(i);
            object key = keyType == typeof(string) ? member.Key : ReadPrimitive(ToonPrimitive.Create(member.Key), keyType);
            object? item = ReadValue(member.Value, valueType, depth + 1);

            if (add is not null)
            {
                add.Invoke(instance, [key, item]);
            }
            else if (instance is IDictionary dictionary)
            {
                dictionary[key] = item;
            }
        }

        return instance;
    }

    private object ReadEnumerable(ToonValue value, ToonContract contract, int depth)
    {
        if (value is not ToonArray source)
        {
            throw new ToonSerializationException($"Cannot convert a {value.Kind} value to '{contract.UnderlyingType}'.");
        }

        Type elementType = contract.ElementType ?? typeof(object);

        if (contract.IsArray)
        {
            Array array = Array.CreateInstance(elementType, source.Count);
            for (int i = 0; i < source.Count; i++)
            {
                array.SetValue(ReadValue(source[i], elementType, depth + 1), i);
            }

            return array;
        }

        Type listType = typeof(List<>).MakeGenericType(elementType);
        var list = (IList)Activator.CreateInstance(listType)!;
        for (int i = 0; i < source.Count; i++)
        {
            list.Add(ReadValue(source[i], elementType, depth + 1));
        }

        Type target = contract.UnderlyingType;
        if (target.IsAssignableFrom(listType))
        {
            return list;
        }

        ConstructorInfo? fromEnumerable = target.GetConstructor([typeof(IEnumerable<>).MakeGenericType(elementType)]);
        if (fromEnumerable is not null)
        {
            return fromEnumerable.Invoke([list]);
        }

        if (contract.DefaultCreator is not null)
        {
            object instance = contract.DefaultCreator();
            MethodInfo? add = target.GetMethod("Add", [elementType]);
            if (add is not null)
            {
                foreach (object? item in list)
                {
                    add.Invoke(instance, [item]);
                }

                return instance;
            }
        }

        throw new ToonSerializationException($"Cannot materialize the collection type '{target}'.");
    }

    private IToonConverter? FindConverter(ToonContract contract, Type type)
    {
        if (contract.Converter is not null)
        {
            return contract.Converter;
        }

        IList<IToonConverter> converters = Settings.Converters;
        for (int i = 0; i < converters.Count; i++)
        {
            if (converters[i].CanConvert(type))
            {
                return converters[i];
            }
        }

        return null;
    }
}
