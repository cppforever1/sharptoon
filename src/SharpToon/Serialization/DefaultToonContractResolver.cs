using System.Collections;
using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using SharpToon.Linq;

namespace SharpToon.Serialization;

/// <summary>
/// The reflection based contract resolver. Member access is compiled to delegates once per type and cached, so
/// steady-state serialization performs no reflection at all.
/// </summary>
public class DefaultToonContractResolver : IToonContractResolver
{
    private readonly ConcurrentDictionary<Type, ToonContract> _cache = new();

    /// <summary>A resolver using the default naming strategy.</summary>
    public static DefaultToonContractResolver Instance { get; } = new();

    /// <summary>The naming strategy applied to member names.</summary>
    public ToonNamingStrategy NamingStrategy { get; init; } = ToonNamingStrategy.Default;

    /// <summary>Whether public fields participate in serialization. Defaults to <see langword="true"/>.</summary>
    public bool SerializeFields { get; init; } = true;

    /// <inheritdoc />
    public ToonContract ResolveContract(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return _cache.GetOrAdd(type, CreateContract);
    }

    /// <summary>Creates the contract for a type. Override to customize the plan.</summary>
    protected virtual ToonContract CreateContract(Type type)
    {
        IToonConverter? converter = GetConverter(type.GetCustomAttribute<ToonConverterAttribute>());

        if (typeof(ToonValue).IsAssignableFrom(type))
        {
            return new ToonContract(type, ToonContractKind.Dom, converter, []);
        }

        Type underlying = Nullable.GetUnderlyingType(type) ?? type;
        if (IsPrimitiveLike(underlying))
        {
            return new ToonContract(type, ToonContractKind.Primitive, converter, []);
        }

        if (TryGetDictionaryTypes(type, out Type? keyType, out Type? valueType))
        {
            return new ToonContract(type, ToonContractKind.Dictionary, converter, [])
            {
                DictionaryKeyType = keyType,
                DictionaryValueType = valueType,
                DefaultCreator = CreateDefaultCreator(type),
            };
        }

        if (TryGetElementType(type, out Type? elementType))
        {
            return new ToonContract(type, ToonContractKind.Enumerable, converter, [])
            {
                ElementType = elementType,
                IsArray = type.IsArray,
                DefaultCreator = CreateDefaultCreator(type),
            };
        }

        ToonPropertyContract[] properties = CreateProperties(type);
        ConstructorInfo? constructor = null;
        ToonParameterContract[]? parameters = null;
        Func<object>? creator = CreateDefaultCreator(type);
        if (creator is null)
        {
            constructor = SelectParameterizedConstructor(type);
            if (constructor is not null)
            {
                ParameterInfo[] infos = constructor.GetParameters();
                parameters = new ToonParameterContract[infos.Length];
                for (int i = 0; i < infos.Length; i++)
                {
                    parameters[i] = new ToonParameterContract
                    {
                        PropertyName = NamingStrategy.GetPropertyName(infos[i].Name ?? $"arg{i}"),
                        ParameterType = infos[i].ParameterType,
                        Position = i,
                        DefaultValue = infos[i].HasDefaultValue ? infos[i].DefaultValue : null,
                    };
                }
            }
        }

        return new ToonContract(type, ToonContractKind.Object, converter, properties)
        {
            DefaultCreator = creator,
            ParameterizedConstructor = constructor,
            ConstructorParameters = parameters,
        };
    }

    private ToonPropertyContract[] CreateProperties(Type type)
    {
        var list = new List<ToonPropertyContract>();
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;

        foreach (PropertyInfo property in type.GetProperties(flags))
        {
            if (property.GetIndexParameters().Length > 0 || property.GetMethod is null)
            {
                continue;
            }

            if (property.GetCustomAttribute<ToonIgnoreAttribute>() is not null)
            {
                continue;
            }

            if (string.Equals(property.Name, "EqualityContract", StringComparison.Ordinal))
            {
                continue; // compiler generated on records
            }

            var attribute = property.GetCustomAttribute<ToonPropertyAttribute>();
            list.Add(new ToonPropertyContract
            {
                PropertyName = attribute?.PropertyName ?? NamingStrategy.GetPropertyName(property.Name),
                UnderlyingName = property.Name,
                PropertyType = property.PropertyType,
                Getter = CompileGetter(property),
                Setter = property.SetMethod is { IsPublic: true } ? CompileSetter(property) : null,
                Converter = GetConverter(property.GetCustomAttribute<ToonConverterAttribute>()),
                Order = attribute?.Order ?? 0,
                Required = attribute?.Required ?? false,
            });
        }

        if (SerializeFields)
        {
            foreach (FieldInfo field in type.GetFields(flags))
            {
                if (field.IsInitOnly || field.IsLiteral || field.IsStatic)
                {
                    continue;
                }

                if (field.GetCustomAttribute<ToonIgnoreAttribute>() is not null || field.Name.Contains('<'))
                {
                    continue;
                }

                var attribute = field.GetCustomAttribute<ToonPropertyAttribute>();
                list.Add(new ToonPropertyContract
                {
                    PropertyName = attribute?.PropertyName ?? NamingStrategy.GetPropertyName(field.Name),
                    UnderlyingName = field.Name,
                    PropertyType = field.FieldType,
                    Getter = CompileGetter(field),
                    Setter = CompileSetter(field),
                    Converter = GetConverter(field.GetCustomAttribute<ToonConverterAttribute>()),
                    Order = attribute?.Order ?? 0,
                    Required = attribute?.Required ?? false,
                });
            }
        }

        return [.. list.OrderBy(static p => p.Order)];
    }

    private static ConstructorInfo? SelectParameterizedConstructor(Type type)
    {
        ConstructorInfo? best = null;
        int bestCount = -1;
        foreach (ConstructorInfo constructor in type.GetConstructors(BindingFlags.Public | BindingFlags.Instance))
        {
            int count = constructor.GetParameters().Length;
            if (count > bestCount)
            {
                best = constructor;
                bestCount = count;
            }
        }

        return best;
    }

    private static IToonConverter? GetConverter(ToonConverterAttribute? attribute)
    {
        if (attribute is null)
        {
            return null;
        }

        if (Activator.CreateInstance(attribute.ConverterType) is IToonConverter converter)
        {
            return converter;
        }

        throw new ToonSerializationException($"'{attribute.ConverterType}' does not implement {nameof(IToonConverter)}.");
    }

    // -----------------------------------------------------------------------------------------------------
    // Type classification
    // -----------------------------------------------------------------------------------------------------

    internal static bool IsPrimitiveLike(Type type)
        => type.IsPrimitive
            || type.IsEnum
            || type == typeof(string)
            || type == typeof(decimal)
            || type == typeof(Guid)
            || type == typeof(DateTime)
            || type == typeof(DateTimeOffset)
            || type == typeof(DateOnly)
            || type == typeof(TimeOnly)
            || type == typeof(TimeSpan)
            || type == typeof(Uri)
            || type == typeof(Version)
            || type == typeof(byte[])
            || type == typeof(ToonNumber);

    private static bool TryGetDictionaryTypes(Type type, out Type? keyType, out Type? valueType)
    {
        keyType = null;
        valueType = null;

        foreach (Type contract in EnumerateInterfaces(type))
        {
            if (!contract.IsGenericType)
            {
                continue;
            }

            Type definition = contract.GetGenericTypeDefinition();
            if (definition == typeof(IDictionary<,>) || definition == typeof(IReadOnlyDictionary<,>))
            {
                Type[] arguments = contract.GetGenericArguments();
                keyType = arguments[0];
                valueType = arguments[1];
                return true;
            }
        }

        if (typeof(IDictionary).IsAssignableFrom(type))
        {
            keyType = typeof(string);
            valueType = typeof(object);
            return true;
        }

        return false;
    }

    private static bool TryGetElementType(Type type, out Type? elementType)
    {
        elementType = null;
        if (type == typeof(string))
        {
            return false;
        }

        if (type.IsArray)
        {
            elementType = type.GetElementType();
            return elementType is not null;
        }

        foreach (Type contract in EnumerateInterfaces(type))
        {
            if (contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            {
                elementType = contract.GetGenericArguments()[0];
                return true;
            }
        }

        if (typeof(IEnumerable).IsAssignableFrom(type))
        {
            elementType = typeof(object);
            return true;
        }

        return false;
    }

    private static IEnumerable<Type> EnumerateInterfaces(Type type)
    {
        if (type.IsInterface)
        {
            yield return type;
        }

        foreach (Type contract in type.GetInterfaces())
        {
            yield return contract;
        }
    }

    // -----------------------------------------------------------------------------------------------------
    // Compiled accessors
    // -----------------------------------------------------------------------------------------------------

    internal static Func<object>? CreateDefaultCreator(Type type)
    {
        if (type.IsAbstract || type.IsInterface)
        {
            return null;
        }

        if (type.IsValueType)
        {
            return Expression.Lambda<Func<object>>(Expression.Convert(Expression.New(type), typeof(object))).Compile();
        }

        ConstructorInfo? constructor = type.GetConstructor(BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes);
        return constructor is null
            ? null
            : Expression.Lambda<Func<object>>(Expression.Convert(Expression.New(constructor), typeof(object))).Compile();
    }

    private static Func<object, object?> CompileGetter(PropertyInfo property)
    {
        ParameterExpression instance = Expression.Parameter(typeof(object), "instance");
        Expression access = Expression.Property(Expression.Convert(instance, property.DeclaringType!), property);
        return Expression.Lambda<Func<object, object?>>(Expression.Convert(access, typeof(object)), instance).Compile();
    }

    private static Func<object, object?> CompileGetter(FieldInfo field)
    {
        ParameterExpression instance = Expression.Parameter(typeof(object), "instance");
        Expression access = Expression.Field(Expression.Convert(instance, field.DeclaringType!), field);
        return Expression.Lambda<Func<object, object?>>(Expression.Convert(access, typeof(object)), instance).Compile();
    }

    private static Action<object, object?>? CompileSetter(PropertyInfo property)
    {
        if (property.DeclaringType!.IsValueType)
        {
            return (instance, value) => property.SetValue(instance, value);
        }

        ParameterExpression instance2 = Expression.Parameter(typeof(object), "instance");
        ParameterExpression value2 = Expression.Parameter(typeof(object), "value");
        Expression assign = Expression.Assign(
            Expression.Property(Expression.Convert(instance2, property.DeclaringType!), property),
            Expression.Convert(value2, property.PropertyType));
        return Expression.Lambda<Action<object, object?>>(assign, instance2, value2).Compile();
    }

    private static Action<object, object?> CompileSetter(FieldInfo field)
    {
        if (field.DeclaringType!.IsValueType)
        {
            return (instance, value) => field.SetValue(instance, value);
        }

        ParameterExpression instance = Expression.Parameter(typeof(object), "instance");
        ParameterExpression value = Expression.Parameter(typeof(object), "value");
        Expression assign = Expression.Assign(
            Expression.Field(Expression.Convert(instance, field.DeclaringType!), field),
            Expression.Convert(value, field.FieldType));
        return Expression.Lambda<Action<object, object?>>(assign, instance, value).Compile();
    }
}
