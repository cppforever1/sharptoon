using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using SharpToon.Linq;

namespace SharpToon.Tests;

/// <summary>
/// Runs the official language-agnostic fixture suite from
/// <see href="https://github.com/toon-format/spec/tree/main/tests/fixtures"/>.
/// The fixtures are vendored under <c>SpecFixtures/</c>; refresh them with <c>fetch-spec-fixtures.ps1</c>.
/// </summary>
public class SpecFixtureTests
{
    private const int TargetMajor = 4;
    private const int TargetMinor = 1;

    private static readonly string FixtureRoot = Path.Combine(AppContext.BaseDirectory, "SpecFixtures");
    private static readonly ConcurrentDictionary<string, JsonDocument> Documents = new();

    public static TheoryData<string, int> EncodeCases { get; } = Discover("encode");

    public static TheoryData<string, int> DecodeCases { get; } = Discover("decode");

    [Theory]
    [MemberData(nameof(EncodeCases))]
    public void Encode(string fixture, int index)
    {
        JsonElement test = GetTest(fixture, index);
        ToonValue input = ToToon(test.GetProperty("input"));
        ToonEmitOptions options = ReadEmitOptions(test);

        if (ShouldError(test))
        {
            Assert.ThrowsAny<ToonException>(() => input.ToToon(options));
            return;
        }

        Assert.Equal(test.GetProperty("expected").GetString(), input.ToToon(options));
    }

    [Theory]
    [MemberData(nameof(DecodeCases))]
    public void Decode(string fixture, int index)
    {
        JsonElement test = GetTest(fixture, index);
        string input = test.GetProperty("input").GetString()!;
        ToonParseOptions options = ReadParseOptions(test);

        if (ShouldError(test))
        {
            Assert.ThrowsAny<ToonException>(() => ToonValue.Parse(input, options));
            return;
        }

        AssertEquivalent(test.GetProperty("expected"), ToonValue.Parse(input, options), "$");
    }

    // -------------------------------------------------------------------------------------------------------
    // Fixture discovery
    // -------------------------------------------------------------------------------------------------------

    private static TheoryData<string, int> Discover(string category)
    {
        var data = new TheoryData<string, int>();
        string directory = Path.Combine(FixtureRoot, category);
        if (!Directory.Exists(directory))
        {
            return data;
        }

        foreach (string path in Directory.EnumerateFiles(directory, "*.json").OrderBy(p => p, StringComparer.Ordinal))
        {
            string fixture = $"{category}/{Path.GetFileName(path)}";
            JsonElement tests = GetDocument(fixture).RootElement.GetProperty("tests");
            for (int i = 0; i < tests.GetArrayLength(); i++)
            {
                if (IsApplicable(tests[i]))
                {
                    data.Add(fixture, i);
                }
            }
        }

        return data;
    }

    private static bool IsApplicable(JsonElement test)
    {
        if (!test.TryGetProperty("minSpecVersion", out JsonElement version) || version.ValueKind != JsonValueKind.String)
        {
            return true;
        }

        string[] parts = version.GetString()!.Split('.');
        int major = int.Parse(parts[0], CultureInfo.InvariantCulture);
        int minor = parts.Length > 1 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : 0;
        return major < TargetMajor || (major == TargetMajor && minor <= TargetMinor);
    }

    private static JsonDocument GetDocument(string fixture) => Documents.GetOrAdd(
        fixture,
        static key => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(FixtureRoot, key.Replace('/', Path.DirectorySeparatorChar)))));

    private static JsonElement GetTest(string fixture, int index) => GetDocument(fixture).RootElement.GetProperty("tests")[index];

    private static bool ShouldError(JsonElement test)
        => test.TryGetProperty("shouldError", out JsonElement flag) && flag.ValueKind == JsonValueKind.True;

    private static ToonEmitOptions ReadEmitOptions(JsonElement test)
    {
        var options = new ToonEmitOptions();
        if (!test.TryGetProperty("options", out JsonElement raw) || raw.ValueKind != JsonValueKind.Object)
        {
            return options;
        }

        if (raw.TryGetProperty("indentSize", out JsonElement indent))
        {
            options.IndentSize = indent.GetInt32();
        }

        if (raw.TryGetProperty("delimiter", out JsonElement delimiter) && delimiter.GetString() is { Length: 1 } text)
        {
            options.Delimiter = ToonDelimiterExtensions.FromChar(text[0]);
        }

        return options;
    }

    private static ToonParseOptions ReadParseOptions(JsonElement test)
    {
        var options = new ToonParseOptions();
        if (!test.TryGetProperty("options", out JsonElement raw) || raw.ValueKind != JsonValueKind.Object)
        {
            return options;
        }

        if (raw.TryGetProperty("indentSize", out JsonElement indent))
        {
            options.IndentSize = indent.GetInt32();
        }

        if (raw.TryGetProperty("strict", out JsonElement strict))
        {
            options.Strict = strict.GetBoolean();
        }

        return options;
    }

    // -------------------------------------------------------------------------------------------------------
    // JSON data model bridge
    // -------------------------------------------------------------------------------------------------------

    private static ToonValue ToToon(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
            {
                var obj = new ToonObject();
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    obj.Set(property.Name, ToToon(property.Value));
                }

                return obj;
            }

            case JsonValueKind.Array:
            {
                var array = new ToonArray(element.GetArrayLength());
                foreach (JsonElement item in element.EnumerateArray())
                {
                    array.Add(ToToon(item));
                }

                return array;
            }

            case JsonValueKind.String:
                return ToonPrimitive.Create(element.GetString());

            case JsonValueKind.Number:
                return ToonPrimitive.Create(ToNumber(element));

            case JsonValueKind.True:
                return ToonPrimitive.True;

            case JsonValueKind.False:
                return ToonPrimitive.False;

            default:
                return ToonPrimitive.Null;
        }
    }

    private static ToonNumber ToNumber(JsonElement element)
    {
        string raw = element.GetRawText();
        return ToonNumber.TryParse(raw, out ToonNumber number) ? number : ToonNumber.FromRaw(raw);
    }

    /// <summary>Compares against the JSON-model equality rules of §2, with key order significant.</summary>
    private static void AssertEquivalent(JsonElement expected, ToonValue actual, string path)
    {
        switch (expected.ValueKind)
        {
            case JsonValueKind.Object:
            {
                var obj = Assert.IsType<ToonObject>(actual);
                JsonProperty[] properties = [.. expected.EnumerateObject()];
                Assert.True(
                    properties.Length == obj.Count,
                    $"{path}: expected {properties.Length} member(s) but found {obj.Count}.");

                for (int i = 0; i < properties.Length; i++)
                {
                    KeyValuePair<string, ToonValue> member = obj.GetAt(i);
                    Assert.True(
                        properties[i].Name == member.Key,
                        $"{path}: expected key '{properties[i].Name}' at position {i} but found '{member.Key}'.");
                    AssertEquivalent(properties[i].Value, member.Value, $"{path}.{member.Key}");
                }

                break;
            }

            case JsonValueKind.Array:
            {
                var array = Assert.IsType<ToonArray>(actual);
                JsonElement[] items = [.. expected.EnumerateArray()];
                Assert.True(items.Length == array.Count, $"{path}: expected {items.Length} element(s) but found {array.Count}.");

                for (int i = 0; i < items.Length; i++)
                {
                    AssertEquivalent(items[i], array[i], $"{path}[{i}]");
                }

                break;
            }

            case JsonValueKind.String:
            {
                var primitive = Assert.IsType<ToonPrimitive>(actual);
                Assert.True(
                    primitive.Kind == ToonValueKind.String,
                    $"{path}: expected a string but found a {primitive.Kind}.");
                Assert.Equal(expected.GetString(), primitive.StringValue);
                break;
            }

            case JsonValueKind.Number:
            {
                var primitive = Assert.IsType<ToonPrimitive>(actual);
                Assert.True(
                    primitive.Kind == ToonValueKind.Number,
                    $"{path}: expected a number but found a {primitive.Kind}.");
                Assert.Equal(ToNumber(expected).ToString(), primitive.NumberValue.ToString());
                break;
            }

            case JsonValueKind.True:
            case JsonValueKind.False:
            {
                var primitive = Assert.IsType<ToonPrimitive>(actual);
                Assert.True(
                    primitive.Kind == ToonValueKind.Boolean,
                    $"{path}: expected a boolean but found a {primitive.Kind}.");
                Assert.Equal(expected.ValueKind == JsonValueKind.True, primitive.BooleanValue);
                break;
            }

            default:
                Assert.True(actual.IsNull, $"{path}: expected null but found a {actual.Kind}.");
                break;
        }
    }
}
