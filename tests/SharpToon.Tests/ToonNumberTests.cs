using SharpToon.Linq;

namespace SharpToon.Tests;

public class ToonNumberTests
{
    [Theory]
    [InlineData("42", true)]
    [InlineData("-3.14", true)]
    [InlineData("1e-6", true)]
    [InlineData("-1E+9", true)]
    [InlineData("0.5", true)]
    [InlineData("0e1", true)]
    [InlineData("-0", true)]
    [InlineData("05", false)]
    [InlineData("0001", false)]
    [InlineData("-05", false)]
    [InlineData(".5", false)]
    [InlineData("1.", false)]
    [InlineData("+5", false)]
    [InlineData("Infinity", false)]
    [InlineData("NaN", false)]
    [InlineData("0x10", false)]
    [InlineData("1_000", false)]
    public void Applies_the_normative_number_grammar(string token, bool isNumber)
    {
        Assert.Equal(isNumber, ToonNumber.IsNumberToken(token));

        ToonValue value = ToonValue.Parse($"n: {token}");
        Assert.Equal(isNumber ? ToonValueKind.Number : ToonValueKind.String, value["n"].Kind);
    }

    [Theory]
    [InlineData("1.5000", "1.5")]
    [InlineData("-1E+03", "-1000")]
    [InlineData("-0", "0")]
    [InlineData("1e6", "1000000")]
    [InlineData("1e-6", "0.000001")]
    public void Normalizes_numbers_to_the_canonical_form(string token, string expected)
    {
        Assert.Equal($"n: {expected}", ToonValue.Parse($"n: {token}").ToToon());
    }

    [Fact]
    public void Uses_exponent_form_outside_the_canonical_range()
    {
        string document = ToonValue.Parse("n: 1e-7").ToToon();

        Assert.Contains("e", document, StringComparison.Ordinal);
    }

    [Fact]
    public void Preserves_integers_beyond_the_double_precision_range()
    {
        Assert.Equal("n: 9007199254740993", ToonValue.Parse("n: 9007199254740993").ToToon());
    }

    [Fact]
    public void Preserves_integers_beyond_the_int64_range_losslessly()
    {
        const string huge = "123456789012345678901234567890";

        Assert.Equal($"n: {huge}", ToonValue.Parse($"n: {huge}").ToToon());
    }

    [Fact]
    public void Normalizes_negative_zero_and_non_finite_values()
    {
        Assert.Equal("0", ToonPrimitive.Create(-0d).ToToon());
        Assert.True(ToonPrimitive.Create(double.NaN).IsNull);
        Assert.True(ToonPrimitive.Create(double.PositiveInfinity).IsNull);
    }

    [Fact]
    public void Keeps_decimal_precision()
    {
        Assert.Equal("n: 0.1234567890123456789", ToonConvert.SerializeObject(new { n = 0.1234567890123456789m }));
    }
}
