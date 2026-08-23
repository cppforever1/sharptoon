using SharpToon.Linq;

namespace SharpToon.Tests;

/// <summary>Edge cases drawn directly from the normative sections of the TOON specification v4.1.</summary>
public class ToonConformanceTests
{
    private static readonly ToonParseOptions Lenient = new() { Strict = false };

    // §9.1 / §11.2 — empty tokens and the single empty-string cell.

    [Fact]
    public void An_inline_array_can_hold_a_single_empty_string()
    {
        var tags = (ToonArray)ToonValue.Parse("tags[1]: \"\"")["tags"];

        Assert.Single(tags);
        Assert.Equal(string.Empty, ((ToonPrimitive)tags[0]).StringValue);
    }

    [Fact]
    public void Inline_array_splitting_preserves_empty_tokens()
    {
        var tags = (ToonArray)ToonValue.Parse("tags[3]: a, ,b")["tags"];

        Assert.Equal(3, tags.Count);
        Assert.Equal(string.Empty, ((ToonPrimitive)tags[1]).StringValue);
    }

    [Fact]
    public void A_header_with_nothing_after_the_colon_is_list_form_not_one_empty_value()
    {
        // key[1]: with no inline content declares one list item that is absent.
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse("tags[1]:"));
        Assert.Empty((ToonArray)ToonValue.Parse("tags[1]:", Lenient)["tags"]);
    }

    // §9.3 / §9.5 — the empty-array form does not apply inside rows or entry rows.

    [Fact]
    public void A_bracket_literal_inside_a_row_cell_decodes_as_a_string()
    {
        var items = (ToonArray)ToonValue.Parse("items[1]{a,b}:\n  [],x")["items"];

        Assert.Equal("[]", ((ToonPrimitive)items[0]["a"]).StringValue);
    }

    [Fact]
    public void A_bracket_literal_inside_an_entry_row_decodes_as_a_string()
    {
        var users = (ToonObject)ToonValue.Parse("users[1:]{a}:\n  alice: []")["users"];

        Assert.Equal("[]", ((ToonPrimitive)users["alice"]["a"]).StringValue);
    }

    [Fact]
    public void A_bare_entry_key_has_zero_cells_and_is_a_width_error()
    {
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse("users[1:]{a}:\n  alice:"));
    }

    // §9.2 — the bare empty inner array item.

    [Fact]
    public void Accepts_the_bare_empty_inner_array_item()
    {
        var pairs = (ToonArray)ToonValue.Parse("pairs[2]:\n  - []\n  - [2]: 1,2")["pairs"];

        Assert.Empty((ToonArray)pairs[0]);
        Assert.Equal(2, ((ToonArray)pairs[1]).Count);
    }

    [Fact]
    public void Never_emits_the_bare_empty_inner_array_item()
    {
        var pairs = new ToonArray { new ToonArray(), new ToonArray { 1 } };
        var root = new ToonObject { { "pairs", pairs } };

        Assert.Equal("pairs[2]:\n  - [0]:\n  - [1]: 1", root.ToToon());
    }

    [Fact]
    public void Never_emits_the_legacy_empty_array_header()
    {
        Assert.Equal("tags: []", new ToonObject { { "tags", new ToonArray() } }.ToToon());
        Assert.Equal("[]", new ToonArray().ToToon());
    }

    // §7.4 — decoders accept tokens an encoder would have had to quote.

    [Fact]
    public void Decodes_unquoted_tokens_that_an_encoder_would_have_quoted()
    {
        Assert.Equal("-x", ((ToonPrimitive)ToonValue.Parse("key: -x")["key"]).StringValue);
    }

    [Fact]
    public void Accepts_any_unquoted_key_token_as_a_literal_key()
    {
        Assert.True(((ToonObject)ToonValue.Parse("foo-bar: 1")).ContainsKey("foo-bar"));
        Assert.True(((ToonObject)ToonValue.Parse("foo-bar[2]: 1,2")).ContainsKey("foo-bar"));

        var items = (ToonArray)ToonValue.Parse("items[1]{2key}:\n  7")["items"];
        Assert.True(((ToonObject)items[0]).ContainsKey("2key"));
    }

    // §5.2 / §6 — header versus key-value classification.

    [Fact]
    public void A_colon_before_the_first_bracket_makes_the_line_a_key_value_line()
    {
        ToonValue value = ToonValue.Parse("a:b[2]: x");

        Assert.Equal("b[2]: x", ((ToonPrimitive)value["a"]).StringValue);
    }

    [Fact]
    public void A_quoted_key_containing_a_colon_can_still_open_a_header()
    {
        var value = (ToonObject)ToonValue.Parse("\"a:b\"[2]: 1,2");

        Assert.Equal(2, ((ToonArray)value["a:b"]).Count);
    }

    [Theory]
    [InlineData("items[]: 1")]
    [InlineData("items[2 :]:")]
    [InlineData("items[2|:]:")]
    [InlineData("items[2:,]:")]
    [InlineData("items[03:]{a}:")]
    [InlineData("items[2]extra: 1,2")]
    [InlineData("items[1][bar]: 1")]
    [InlineData("items[2]{a{}}:\n  1,2\n  3,4")]
    [InlineData("items[2]{a,b:\n  1,2\n  3,4")]
    [InlineData("items[2|]{a,b}:\n  1|2\n  3|4")]
    public void Rejects_malformed_header_shapes(string document)
    {
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse(document));
    }

    [Fact]
    public void Field_names_repeated_at_different_nesting_levels_are_not_duplicates()
    {
        var items = (ToonArray)ToonValue.Parse("items[1]{x,n{x}}:\n  1,2")["items"];

        Assert.Equal(1L, ((ToonPrimitive)items[0]["x"]).NumberValue.ToDouble());
        Assert.Equal(2L, ((ToonPrimitive)items[0]["n"]["x"]).NumberValue.ToDouble());
    }

    [Fact]
    public void Rejects_a_keyless_fields_bearing_header_as_a_list_item()
    {
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse("items[1]:\n  - [2]{a}:\n      1\n      2"));
    }

    [Fact]
    public void Rejects_a_keyless_keyed_header_outside_the_root()
    {
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse("a: 1\n[2:]{x}:\n  p: 1\n  q: 2"));
    }

    // §5.1 — comment removal must not terminate a scope.

    [Fact]
    public void A_comment_between_rows_does_not_end_the_rows()
    {
        var items = (ToonArray)ToonValue.Parse("items[2]{id}:\n  1\n      # note\n  2")["items"];

        Assert.Equal(2, items.Count);
    }

    // §9.5 — the colon-before-delimiter rule does not apply at entry depth.

    [Fact]
    public void Every_line_at_entry_depth_with_a_colon_is_an_entry_row()
    {
        var users = (ToonObject)ToonValue.Parse("users[2:]{age}:\n  alice: 30\n  bob: 25")["users"];

        Assert.Equal(2, users.Count);
    }

    // §9.3 — a colon before the delimiter ends the rows.

    [Fact]
    public void A_key_value_line_at_row_depth_ends_the_rows()
    {
        Assert.Throws<ToonReaderException>(() => ToonValue.Parse("items[2]{a,b}:\n  1,2\n  status: ok"));
    }

    // §11 — delimiter scoping.

    [Fact]
    public void A_nested_header_may_declare_its_own_delimiter()
    {
        var outer = (ToonArray)ToonValue.Parse("outer[2|]:\n  - [2]: a,b\n  - [2|]: c|d")["outer"];

        Assert.Equal("a", ((ToonPrimitive)((ToonArray)outer[0])[0]).StringValue);
        Assert.Equal("d", ((ToonPrimitive)((ToonArray)outer[1])[1]).StringValue);
    }

    [Fact]
    public void Round_trips_a_tab_delimited_tabular_array()
    {
        const string document = "items[2\t]{sku\tname}:\n  A1\tWidget\n  B2\tGadget";

        Assert.Equal(document, ToonValue.Parse(document).ToToon(new ToonEmitOptions { Delimiter = ToonDelimiter.Tab }));
    }

    // §16 — internationalization.

    [Fact]
    public void Emits_unicode_and_emoji_unquoted_but_quotes_non_ascii_keys()
    {
        var root = new ToonObject
        {
            { "message", "Hello 世界 👋" },
            { "tags", new ToonArray { "🎉", "🎊" } },
            { "ключ", 1 },
        };

        Assert.Equal("message: Hello 世界 👋\ntags[2]: 🎉,🎊\n\"ключ\": 1", root.ToToon());
    }

    // §2 / §3 — numeric and string normalization.

    [Fact]
    public void Round_trips_the_specification_edge_case_numbers()
    {
        const string document = "bignum: 9007199254740992\ndecimal: 0.3333333333333333";

        Assert.Equal(document, ToonValue.Parse(document).ToToon());
    }

    [Fact]
    public void Rejects_host_strings_that_contain_an_unpaired_surrogate()
    {
        var root = new ToonObject { { "bad", "a\ud800b" } };

        Assert.Throws<ToonWriterException>(() => root.ToToon());
    }

    [Fact]
    public void Emits_surrogate_pairs_as_literal_text()
    {
        var root = new ToonObject { { "ok", "a\ud83d\ude00b" } };

        Assert.Equal("ok: a\ud83d\ude00b", root.ToToon());
    }

    // §15 — prototype-key safety.

    [Fact]
    public void Materializes_prototype_keys_as_ordinary_members()
    {
        var value = (ToonObject)ToonValue.Parse("__proto__: 1\nconstructor: 2\nprototype: 3");

        Assert.Equal(3, value.Count);
        Assert.Equal(1L, ((ToonPrimitive)value["__proto__"]).NumberValue.ToDouble());
    }

    // §12 — whitespace handling.

    [Fact]
    public void Trailing_spaces_are_not_content()
    {
        var items = (ToonArray)ToonValue.Parse("items[2]:\n  -   \n  - a")["items"];

        Assert.Equal(ToonValueKind.Object, items[0].Kind);
        Assert.Empty((ToonObject)items[0]);
    }

    [Fact]
    public void Accepts_a_trailing_newline()
    {
        Assert.Equal(1, ((ToonObject)ToonValue.Parse("id: 1\n")).Count);
    }

    [Fact]
    public void Only_u0020_is_trimmed_around_tokens()
    {
        var value = (ToonObject)ToonValue.Parse("k: \u00a0x");

        Assert.Equal("\u00a0x", ((ToonPrimitive)value["k"]).StringValue);
    }
}
