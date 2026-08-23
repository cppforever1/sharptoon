namespace SharpToon.Linq;

/// <summary>An immutable primitive value: string, number, boolean or null.</summary>
public sealed class ToonPrimitive : ToonValue
{
    /// <summary>The <c>null</c> literal.</summary>
    public static readonly ToonPrimitive Null = new();

    /// <summary>The <c>true</c> literal.</summary>
    public static readonly ToonPrimitive True = new(true);

    /// <summary>The <c>false</c> literal.</summary>
    public static readonly ToonPrimitive False = new(false);

    /// <summary>The empty string.</summary>
    public static readonly ToonPrimitive EmptyString = new(string.Empty);

    private readonly ToonValueKind _kind;
    private readonly string? _string;
    private readonly ToonNumber _number;
    private readonly bool _boolean;

    private ToonPrimitive() => _kind = ToonValueKind.Null;

    private ToonPrimitive(string value)
    {
        _kind = ToonValueKind.String;
        _string = value;
    }

    private ToonPrimitive(bool value)
    {
        _kind = ToonValueKind.Boolean;
        _boolean = value;
    }

    private ToonPrimitive(ToonNumber value)
    {
        _kind = ToonValueKind.Number;
        _number = value;
    }

    /// <inheritdoc />
    public override ToonValueKind Kind => _kind;

    /// <summary>Creates a string primitive; <see langword="null"/> yields <see cref="Null"/>.</summary>
    public static ToonPrimitive Create(string? value)
        => value is null ? Null : value.Length == 0 ? EmptyString : new ToonPrimitive(value);

    /// <summary>Creates a boolean primitive.</summary>
    public static ToonPrimitive Create(bool value) => value ? True : False;

    /// <summary>Creates a number primitive.</summary>
    public static ToonPrimitive Create(ToonNumber value) => new(value);

    /// <summary>Creates a number primitive.</summary>
    public static ToonPrimitive Create(long value) => new(ToonNumber.FromInt64(value));

    /// <summary>Creates a number primitive. NaN and infinities normalize to <see cref="Null"/> (§3).</summary>
    public static ToonPrimitive Create(double value)
        => double.IsFinite(value) ? new ToonPrimitive(ToonNumber.FromDouble(value)) : Null;

    /// <summary>Creates a number primitive.</summary>
    public static ToonPrimitive Create(decimal value) => new(ToonNumber.FromDecimal(value));

    /// <summary>Gets the string payload. Only valid when <see cref="Kind"/> is <see cref="ToonValueKind.String"/>.</summary>
    public string StringValue => _kind == ToonValueKind.String
        ? _string!
        : throw new ToonException($"Value is a {_kind}, not a string.");

    /// <summary>Gets the numeric payload. Only valid when <see cref="Kind"/> is <see cref="ToonValueKind.Number"/>.</summary>
    public ToonNumber NumberValue => _kind == ToonValueKind.Number
        ? _number
        : throw new ToonException($"Value is a {_kind}, not a number.");

    /// <summary>Gets the boolean payload. Only valid when <see cref="Kind"/> is <see cref="ToonValueKind.Boolean"/>.</summary>
    public bool BooleanValue => _kind == ToonValueKind.Boolean
        ? _boolean
        : throw new ToonException($"Value is a {_kind}, not a boolean.");

    /// <summary>Gets the payload boxed as a CLR object (<see langword="null"/>, <see cref="string"/>, <see cref="ToonNumber"/> or <see cref="bool"/>).</summary>
    public object? Value => _kind switch
    {
        ToonValueKind.String => _string,
        ToonValueKind.Number => _number,
        ToonValueKind.Boolean => _boolean,
        _ => null,
    };

    /// <inheritdoc />
    public override ToonValue DeepClone() => this; // immutable

    /// <inheritdoc />
    public override bool DeepEquals(ToonValue? other)
    {
        if (other is not ToonPrimitive p || p._kind != _kind)
        {
            return false;
        }

        return _kind switch
        {
            ToonValueKind.Null => true,
            ToonValueKind.String => string.Equals(_string, p._string, StringComparison.Ordinal),
            ToonValueKind.Boolean => _boolean == p._boolean,
            _ => _number.Equals(p._number),
        };
    }
}
