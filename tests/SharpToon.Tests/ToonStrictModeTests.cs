using SharpToon.Linq;

namespace SharpToon.Tests;

public class ToonStrictModeTests
{
    private static readonly ToonParseOptions Lenient = new() { Strict = false };

    [Theory]
    [InlineData("tags[5]: a,b,c")]
    [InlineData("items[3]{id,name}:\n  1,Ada\n  2,Bob")]
    [InlineData("items[2]{id,name}:\n  1,Ada,extra\n  2,Bob,extra")]
    [InlineData("items[1]:\n  - a\n  - b")]
    [InlineData("users[2:]{age,city}:\n  alice: 30,Berlin")]
    public void Rejects_count_and_width_mismatches(string document)
    {
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse(document));
    }

    [Fact]
    public void Accepts_count_mismatches_in_non_strict_mode()
    {
        var tags = (ToonArray)ToonValue.Parse("tags[5]: a,b,c", Lenient)["tags"];

        Assert.Equal(3, tags.Count);
    }

    [Fact]
    public void Rejects_duplicate_sibling_keys()
    {
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse("a: 1\na: 2"));
    }

    [Fact]
    public void Applies_last_write_wins_in_non_strict_mode()
    {
        ToonValue value = ToonValue.Parse("a: 1\na: 2", Lenient);

        Assert.Equal(2L, ((ToonPrimitive)value["a"]).NumberValue.ToDouble());
    }

    [Fact]
    public void Rejects_tab_indentation()
    {
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse("user:\n\tid: 1"));
    }

    [Fact]
    public void Rejects_indentation_that_is_not_a_multiple_of_the_indent_size()
    {
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse("user:\n   id: 1"));
    }

    [Fact]
    public void Rejects_indentation_depth_jumps()
    {
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse("user:\n    id: 1"));
    }

    [Fact]
    public void Rejects_a_missing_colon()
    {
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse("user:\n  key value"));
    }

    [Fact]
    public void Rejects_invalid_escape_sequences()
    {
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse("name: \"bad\\xescape\""));
    }

    [Fact]
    public void Rejects_surrogate_escapes()
    {
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse("name: \"\\ud800\""));
    }

    [Fact]
    public void Rejects_characters_after_a_closing_quote()
    {
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse("name: \"Ada\"x"));
    }

    [Fact]
    public void Rejects_trailing_content_after_a_completed_root_array()
    {
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse("[2]: 1,2\nextra: 1"));
    }

    [Fact]
    public void Rejects_a_blank_line_inside_a_header_span()
    {
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse("items[2]{id}:\n  1\n\n  2"));
    }

    [Fact]
    public void Rejects_malformed_headers()
    {
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse("items[03]: 1,2,3"));
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse("items[2]{}:"));
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse("items[2]{a,a}:\n  1,2\n  3,4"));
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse("items[2:]:\n  a: 1\n  b: 2"));
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse("items[2]{a,b}: 1,2"));
    }

    [Fact]
    public void Falls_back_to_key_value_parsing_for_malformed_headers_in_non_strict_mode()
    {
        ToonValue value = ToonValue.Parse("foo [2]: bar", Lenient);

        Assert.Equal("bar", ((ToonPrimitive)value["foo [2]"]).StringValue);
    }

    [Fact]
    public void Rejects_a_keyless_header_in_object_field_position()
    {
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse("a: 1\n[2]: x,y"));
    }

    [Fact]
    public void Honours_the_maximum_nesting_depth()
    {
        string document = string.Concat(Enumerable.Range(0, 40).Select(i => new string(' ', i * 2) + $"k{i}:\n"));

        Assert.Throws<ToonReaderException>(() => ToonValue.Parse(document, new ToonParseOptions { MaxDepth = 8 }));
    }
}
