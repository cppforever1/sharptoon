using System.Globalization;
using System.Runtime.CompilerServices;

namespace SharpToon;

/// <summary>
/// A number in the TOON data model. Integral values are kept as <see cref="long"/>, fractional values as
/// <see cref="double"/>, and values outside the implementation's numeric domain are preserved losslessly as
/// their original decimal text (lossless-first policy, §4).
/// </summary>
public readonly struct ToonNumber : IEquatable<ToonNumber>
{
    private enum Kind : byte
    {
        Integer = 0,
        Double = 1,
        Raw = 2,
    }

    private readonly Kind _kind;
    private readonly long _integer;
    private readonly double _double;
    private readonly string? _raw;

    private ToonNumber(Kind kind, long integer, double value, string? raw)
    {
        _kind = kind;
        _integer = integer;
        _double = value;
        _raw = raw;
    }

    /// <summary>Zero.</summary>
    public static ToonNumber Zero => default;

    /// <summary>Creates a number from a 64-bit integer.</summary>
    public static ToonNumber FromInt64(long value) => new(Kind.Integer, value, value, null);

    /// <summary>
    /// Creates a number from a double. Non-finite values are rejected; encoders normalize them to <c>null</c> (§3).
    /// </summary>
    public static ToonNumber FromDouble(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ToonWriterException("NaN and Infinity are not representable in TOON; normalize them to null.");
        }

        if (value == 0d)
        {
            return FromInt64(0); // -0 normalizes to 0 (§2).
        }

        if (IsIntegral(value))
        {
            return FromInt64((long)value);
        }

        return new ToonNumber(Kind.Double, 0, value, null);
    }

    /// <summary>Creates a number from a decimal, preserving the exact decimal text.</summary>
    public static ToonNumber FromDecimal(decimal value)
    {
        if (decimal.Truncate(value) == value && value >= long.MinValue && value <= long.MaxValue)
        {
            return FromInt64((long)value);
        }

        return FromRaw(Canonicalize(value.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>Creates a number that keeps its original decimal text (used for out-of-domain literals).</summary>
    public static ToonNumber FromRaw(string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        return new ToonNumber(Kind.Raw, 0, 0, text);
    }

    /// <summary>Gets a value indicating whether the number is an exact 64-bit integer.</summary>
    public bool IsInteger => _kind == Kind.Integer;

    /// <summary>Gets a value indicating whether the number is preserved as raw decimal text.</summary>
    public bool IsRaw => _kind == Kind.Raw;

    /// <summary>Gets the value as a <see cref="double"/>, which may lose precision for raw numbers.</summary>
    public double ToDouble() => _kind switch
    {
        Kind.Integer => _integer,
        Kind.Double => _double,
        _ => double.Parse(_raw!, NumberStyles.Float, CultureInfo.InvariantCulture),
    };

    /// <summary>Gets the value as a <see cref="long"/> when it is exactly representable.</summary>
    public bool TryGetInt64(out long value)
    {
        switch (_kind)
        {
            case Kind.Integer:
                value = _integer;
                return true;
            case Kind.Double when IsIntegral(_double) && _double is >= -9.2233720368547758E18 and <= 9.2233720368547758E18:
                value = (long)_double;
                return true;
            case Kind.Raw:
                return long.TryParse(_raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
            default:
                value = 0;
                return false;
        }
    }

    /// <summary>Gets the value as a <see cref="decimal"/> when it is exactly representable.</summary>
    public bool TryGetDecimal(out decimal value)
    {
        switch (_kind)
        {
            case Kind.Integer:
                value = _integer;
                return true;
            case Kind.Double:
                try
                {
                    value = (decimal)_double;
                    return true;
                }
                catch (OverflowException)
                {
                    value = 0;
                    return false;
                }

            default:
                return decimal.TryParse(_raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }
    }

    /// <summary>
    /// Parses a token using the normative TOON number grammar (§4). Tokens that do not match – including tokens
    /// with forbidden leading zeros – are not numbers and must be decoded as strings.
    /// </summary>
    public static bool TryParse(ReadOnlySpan<char> token, out ToonNumber number)
    {
        number = default;
        if (!IsNumberToken(token, out bool hasFraction, out bool hasExponent, out int intDigits, out bool negative))
        {
            return false;
        }

        _ = intDigits;
        _ = negative;

        if (!hasFraction && !hasExponent)
        {
            if (long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l))
            {
                number = FromInt64(l);
                return true;
            }

            // Outside the 64-bit domain: preserve the literal losslessly.
            number = FromRaw(token.ToString());
            return true;
        }

        if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) || !double.IsFinite(d))
        {
            number = FromRaw(token.ToString());
            return true;
        }

        number = FromDouble(d);
        return true;
    }

    /// <summary>
    /// Tests whether <paramref name="token"/> matches the normative number grammar
    /// <c>/^-?[0-9]+(?:\.[0-9]+)?(?:e[+-]?[0-9]+)?$/i</c> without forbidden leading zeros.
    /// </summary>
    public static bool IsNumberToken(ReadOnlySpan<char> token) => IsNumberToken(token, out _, out _, out _, out _);

    private static bool IsNumberToken(
        ReadOnlySpan<char> token,
        out bool hasFraction,
        out bool hasExponent,
        out int integerDigits,
        out bool negative)
    {
        hasFraction = false;
        hasExponent = false;
        integerDigits = 0;
        negative = false;

        int i = 0;
        if (token.Length == 0)
        {
            return false;
        }

        if (token[0] == '-')
        {
            negative = true;
            i = 1;
        }

        int intStart = i;
        while (i < token.Length && IsAsciiDigit(token[i]))
        {
            i++;
        }

        integerDigits = i - intStart;
        if (integerDigits == 0)
        {
            return false;
        }

        if (i < token.Length && token[i] == '.')
        {
            i++;
            int fracStart = i;
            while (i < token.Length && IsAsciiDigit(token[i]))
            {
                i++;
            }

            if (i == fracStart)
            {
                return false;
            }

            hasFraction = true;
        }

        if (i < token.Length && (token[i] is 'e' or 'E'))
        {
            i++;
            if (i < token.Length && (token[i] is '+' or '-'))
            {
                i++;
            }

            int expStart = i;
            while (i < token.Length && IsAsciiDigit(token[i]))
            {
                i++;
            }

            if (i == expStart)
            {
                return false;
            }

            hasExponent = true;
        }

        if (i != token.Length)
        {
            return false;
        }

        // Forbidden leading zeros in the integer part (a lone "0" before a fraction or exponent is fine).
        return integerDigits <= 1 || token[intStart] != '0';
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsAsciiDigit(char c) => (uint)(c - '0') <= 9;

    private static bool IsIntegral(double value)
        => Math.Floor(value) == value && value is > -9.007199254740992E15 and < 9.007199254740992E15;

    /// <summary>Renders the number in the canonical TOON form (§2).</summary>
    public override string ToString() => _kind switch
    {
        Kind.Integer => _integer.ToString(CultureInfo.InvariantCulture),
        Kind.Raw => _raw!,
        _ => FormatDouble(_double),
    };

    private static string FormatDouble(double value)
    {
        string round = value.ToString("R", CultureInfo.InvariantCulture);
        double abs = Math.Abs(value);

        // Canonical range: no exponent notation allowed.
        if (abs >= 1e-6 && abs < 1e21)
        {
            return round.IndexOf('E') >= 0 ? ExpandExponent(round) : round;
        }

        // Outside the canonical range JSON exponent form is permitted; normalize to lowercase with a signed exponent.
        int e = round.IndexOf('E');
        if (e < 0)
        {
            return round;
        }

        string mantissa = round[..e];
        string exponent = round[(e + 1)..];
        char sign = exponent[0] is '+' or '-' ? '\0' : '+';
        return sign == '\0' ? $"{mantissa}e{exponent}" : $"{mantissa}e+{exponent}";
    }

    private static string ExpandExponent(string text)
    {
        int e = text.IndexOf('E');
        bool negative = text[0] == '-';
        ReadOnlySpan<char> mantissa = text.AsSpan(negative ? 1 : 0, e - (negative ? 1 : 0));
        int exponent = int.Parse(text.AsSpan(e + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

        Span<char> digits = stackalloc char[mantissa.Length];
        int digitCount;
        int integerLength;
        int dot = mantissa.IndexOf('.');
        if (dot < 0)
        {
            mantissa.CopyTo(digits);
            digitCount = mantissa.Length;
            integerLength = mantissa.Length;
        }
        else
        {
            mantissa[..dot].CopyTo(digits);
            digitCount = dot;
            mantissa[(dot + 1)..].CopyTo(digits[digitCount..]);
            digitCount += mantissa.Length - dot - 1;
            integerLength = dot;
        }

        int point = integerLength + exponent;
        var builder = new Text.ValueStringBuilder(stackalloc char[64]);
        if (negative)
        {
            builder.Append('-');
        }

        if (point <= 0)
        {
            builder.Append('0');
            builder.Append('.');
            builder.Append('0', -point);
            builder.Append(digits[..digitCount]);
        }
        else if (point >= digitCount)
        {
            builder.Append(digits[..digitCount]);
            builder.Append('0', point - digitCount);
        }
        else
        {
            builder.Append(digits[..point]);
            builder.Append('.');
            builder.Append(digits[point..digitCount]);
        }

        return Canonicalize(builder.ToString());
    }

    private static string Canonicalize(string text)
    {
        if (text.IndexOf('.') < 0)
        {
            return text;
        }

        int end = text.Length;
        while (end > 0 && text[end - 1] == '0')
        {
            end--;
        }

        if (end > 0 && text[end - 1] == '.')
        {
            end--;
        }

        return end == text.Length ? text : text[..end];
    }

    /// <inheritdoc />
    public bool Equals(ToonNumber other)
    {
        if (_kind == Kind.Integer && other._kind == Kind.Integer)
        {
            return _integer == other._integer;
        }

        if (_kind == Kind.Raw || other._kind == Kind.Raw)
        {
            return string.Equals(ToString(), other.ToString(), StringComparison.Ordinal);
        }

        return ToDouble().Equals(other.ToDouble());
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is ToonNumber other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => _kind == Kind.Integer ? _integer.GetHashCode() : ToDouble().GetHashCode();

    /// <summary>Equality operator.</summary>
    public static bool operator ==(ToonNumber left, ToonNumber right) => left.Equals(right);

    /// <summary>Inequality operator.</summary>
    public static bool operator !=(ToonNumber left, ToonNumber right) => !left.Equals(right);
}
