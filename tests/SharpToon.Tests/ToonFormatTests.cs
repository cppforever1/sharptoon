using SharpToon;
using SharpToon.Linq;

namespace SharpToon.Tests;

public class ToonFormatTests
{
    private static ToonObject Obj(params (string Key, ToonValue Value)[] members)
    {
        var obj = new ToonObject();
        foreach ((string key, ToonValue value) in members)
        {
            obj.Add(key, value);
        }

        return obj;
    }

    [Fact]
    public void Writes_flat_object()
    {
        ToonObject value = Obj(("id", 123), ("name", "Ada"), ("active", true));

        Assert.Equal("id: 123\nname: Ada\nactive: true", value.ToToon());
    }

    [Fact]
    public void Writes_nested_object()
    {
        ToonObject value = Obj(("user", Obj(("id", 123), ("name", "Ada"))));

        Assert.Equal("user:\n  id: 123\n  name: Ada", value.ToToon());
    }

    [Fact]
    public void Writes_empty_object_as_bare_key()
    {
        Assert.Equal("user:", Obj(("user", new ToonObject())).ToToon());
    }

    [Fact]
    public void Writes_empty_document_for_empty_root_object()
    {
        Assert.Equal(string.Empty, new ToonObject().ToToon());
    }

    [Fact]
    public void Writes_primitive_array_inline()
    {
        ToonObject value = Obj(("tags", new ToonArray { "admin", "ops", "dev" }));

        Assert.Equal("tags[3]: admin,ops,dev", value.ToToon());
    }

    [Fact]
    public void Writes_empty_array_with_the_bracket_literal()
    {
        Assert.Equal("tags: []", Obj(("tags", new ToonArray())).ToToon());
    }

    [Fact]
    public void Writes_array_of_primitive_arrays_in_list_form()
    {
        var pairs = new ToonArray
        {
            new ToonArray { 1, 2 },
            new ToonArray { 3, 4 },
        };

        Assert.Equal("pairs[2]:\n  - [2]: 1,2\n  - [2]: 3,4", Obj(("pairs", pairs)).ToToon());
    }

    [Fact]
    public void Writes_uniform_object_arrays_in_tabular_form()
    {
        var items = new ToonArray
        {
            Obj(("sku", "A1"), ("qty", 2), ("price", 9.99)),
            Obj(("sku", "B2"), ("qty", 1), ("price", 14.5)),
        };

        Assert.Equal("items[2]{sku,qty,price}:\n  A1,2,9.99\n  B2,1,14.5", Obj(("items", items)).ToToon());
    }

    [Fact]
    public void Folds_uniform_nested_object_columns_into_the_header()
    {
        var orders = new ToonArray
        {
            Obj(("id", 1), ("customer", Obj(("name", "Ada"), ("country", "DK"))), ("total", 99)),
            Obj(("id", 2), ("customer", Obj(("name", "Bob"), ("country", "UK"))), ("total", 149)),
        };

        Assert.Equal(
            "orders[2]{id,customer{name,country},total}:\n  1,Ada,DK,99\n  2,Bob,UK,149",
            Obj(("orders", orders)).ToToon());
    }

    [Fact]
    public void Writes_objects_of_uniform_objects_in_keyed_tabular_form()
    {
        ToonObject users = Obj(
            ("alice", Obj(("age", 30), ("city", "Berlin"))),
            ("bob", Obj(("age", 25), ("city", "Oslo"))));

        Assert.Equal("users[2:]{age,city}:\n  alice: 30,Berlin\n  bob: 25,Oslo", Obj(("users", users)).ToToon());
    }

    [Fact]
    public void Omits_the_key_for_a_keyed_tabular_root()
    {
        ToonObject users = Obj(
            ("alice", Obj(("age", 30))),
            ("bob", Obj(("age", 25))));

        Assert.Equal("[2:]{age}:\n  alice: 30\n  bob: 25", users.ToToon());
    }

    [Fact]
    public void Writes_mixed_arrays_in_list_form()
    {
        var items = new ToonArray { 1, Obj(("a", 1)), "text" };

        Assert.Equal("items[3]:\n  - 1\n  - a: 1\n  - text", Obj(("items", items)).ToToon());
    }

    [Fact]
    public void Writes_objects_as_list_items_with_the_first_field_on_the_hyphen_line()
    {
        var items = new ToonArray
        {
            Obj(("id", 1), ("name", "First")),
            Obj(("id", 2), ("name", "Second"), ("extra", true)),
        };

        Assert.Equal(
            "items[2]:\n  - id: 1\n    name: First\n  - id: 2\n    name: Second\n    extra: true",
            Obj(("items", items)).ToToon());
    }

    [Fact]
    public void Writes_a_nested_tabular_array_inside_a_list_item()
    {
        var users = new ToonArray
        {
            Obj(("id", 1), ("name", "Ada")),
            Obj(("id", 2), ("name", "Bob")),
        };

        var items = new ToonArray { Obj(("users", users), ("status", "active")) };

        Assert.Equal(
            "items[1]:\n  - users[2]{id,name}:\n      1,Ada\n      2,Bob\n    status: active",
            Obj(("items", items)).ToToon());
    }

    [Fact]
    public void Writes_a_bare_hyphen_for_an_empty_object_list_item()
    {
        var items = new ToonArray { new ToonObject(), new ToonObject() };

        Assert.Equal("items[2]:\n  -\n  -", Obj(("items", items)).ToToon());
    }

    [Theory]
    [InlineData(ToonDelimiter.Tab, "tags[3\t]: a\tb\tc")]
    [InlineData(ToonDelimiter.Pipe, "tags[3|]: a|b|c")]
    public void Honours_the_document_delimiter(ToonDelimiter delimiter, string expected)
    {
        ToonObject value = Obj(("tags", new ToonArray { "a", "b", "c" }));

        Assert.Equal(expected, value.ToToon(new ToonEmitOptions { Delimiter = delimiter }));
    }

    [Fact]
    public void Quotes_values_that_would_otherwise_be_ambiguous()
    {
        ToonObject value = Obj(
            ("empty", string.Empty),
            ("numeric", "123"),
            ("boolish", "true"),
            ("colon", "a:b"),
            ("leadingDash", "-x"),
            ("hash", "#tag"),
            ("padded", " x "));

        Assert.Equal(
            "empty: \"\"\nnumeric: \"123\"\nboolish: \"true\"\ncolon: \"a:b\"\nleadingDash: \"-x\"\nhash: \"#tag\"\npadded: \" x \"",
            value.ToToon());
    }

    [Fact]
    public void Quotes_keys_that_do_not_match_the_unquoted_key_pattern()
    {
        ToonObject value = Obj(("my-key", new ToonArray { 1, 2, 3 }));

        Assert.Equal("\"my-key\"[3]: 1,2,3", value.ToToon());
    }

    [Fact]
    public void Escapes_control_characters_and_quotes()
    {
        ToonObject value = Obj(("text", "a\"b\\c\nd\te\u0001"));

        Assert.Equal("text: \"a\\\"b\\\\c\\nd\\te\\u0001\"", value.ToToon());
    }

    [Fact]
    public void Uses_the_configured_indent_size()
    {
        ToonObject value = Obj(("user", Obj(("id", 1))));

        Assert.Equal("user:\n    id: 1", value.ToToon(new ToonEmitOptions { IndentSize = 4 }));
    }
}
