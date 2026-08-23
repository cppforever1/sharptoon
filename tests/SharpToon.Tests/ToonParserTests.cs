using SharpToon.Linq;

namespace SharpToon.Tests;

public class ToonParserTests
{
    private static ToonObject ParseObject(string toon) => Assert.IsType<ToonObject>(ToonValue.Parse(toon));

    [Fact]
    public void Reads_a_flat_object()
    {
        ToonObject value = ParseObject("id: 123\nname: Ada\nactive: true");

        Assert.Equal(3, value.Count);
        Assert.Equal(123L, ((ToonPrimitive)value["id"]).NumberValue.ToDouble());
        Assert.Equal("Ada", ((ToonPrimitive)value["name"]).StringValue);
        Assert.True(((ToonPrimitive)value["active"]).BooleanValue);
    }

    [Fact]
    public void Reads_nested_objects_by_indentation()
    {
        ToonObject value = ParseObject("user:\n  id: 123\n  name: Ada");
        var user = (ToonObject)value["user"];

        Assert.Equal(2, user.Count);
        Assert.Equal("Ada", ((ToonPrimitive)user["name"]).StringValue);
    }

    [Fact]
    public void Reads_a_bare_key_as_an_empty_object()
    {
        ToonObject value = ParseObject("user:");

        Assert.Equal(ToonValueKind.Object, value["user"].Kind);
        Assert.Empty((ToonObject)value["user"]);
    }

    [Fact]
    public void Reads_inline_primitive_arrays()
    {
        var tags = (ToonArray)ParseObject("tags[3]: admin,ops,dev")["tags"];

        Assert.Equal(3, tags.Count);
        Assert.Equal("dev", ((ToonPrimitive)tags[2]).StringValue);
    }

    [Fact]
    public void Reads_both_empty_array_forms()
    {
        Assert.Empty((ToonArray)ParseObject("tags: []")["tags"]);
        Assert.Empty((ToonArray)ParseObject("tags[0]:")["tags"]);
        Assert.Empty((ToonArray)ToonValue.Parse("[]"));
    }

    [Fact]
    public void Reads_tabular_rows()
    {
        var items = (ToonArray)ParseObject("items[2]{sku,qty}:\n  A1,2\n  B2,1")["items"];

        Assert.Equal(2, items.Count);
        Assert.Equal("A1", ((ToonPrimitive)items[0]["sku"]).StringValue);
        Assert.Equal(1L, ((ToonPrimitive)items[1]["qty"]).NumberValue.ToDouble());
    }

    [Fact]
    public void Reads_nested_field_groups_from_flat_rows()
    {
        var orders = (ToonArray)ParseObject(
            "orders[2]{id,customer{name,country},total}:\n  1,Ada,DK,99\n  2,Bob,UK,149")["orders"];

        var customer = (ToonObject)orders[0]["customer"];
        Assert.Equal("Ada", ((ToonPrimitive)customer["name"]).StringValue);
        Assert.Equal("DK", ((ToonPrimitive)customer["country"]).StringValue);
        Assert.Equal(149L, ((ToonPrimitive)orders[1]["total"]).NumberValue.ToDouble());
    }

    [Fact]
    public void Reads_keyed_tabular_entry_rows()
    {
        var users = (ToonObject)ParseObject("users[2:]{age,city}:\n  alice: 30,Berlin\n  bob: 25,Oslo")["users"];

        Assert.Equal(2, users.Count);
        Assert.Equal("Berlin", ((ToonPrimitive)users["alice"]["city"]).StringValue);
        Assert.Equal("bob", users.GetAt(1).Key);
    }

    [Fact]
    public void Reads_a_keyed_tabular_root()
    {
        var root = (ToonObject)ToonValue.Parse("[2:]{age}:\n  alice: 30\n  bob: 25");

        Assert.Equal(2, root.Count);
        Assert.Equal(25L, ((ToonPrimitive)root["bob"]["age"]).NumberValue.ToDouble());
    }

    [Fact]
    public void Reads_mixed_arrays_in_list_form()
    {
        var items = (ToonArray)ParseObject("items[3]:\n  - 1\n  - a: 1\n  - text")["items"];

        Assert.Equal(ToonValueKind.Number, items[0].Kind);
        Assert.Equal(ToonValueKind.Object, items[1].Kind);
        Assert.Equal("text", ((ToonPrimitive)items[2]).StringValue);
    }

    [Fact]
    public void Reads_objects_as_list_items()
    {
        var items = (ToonArray)ParseObject(
            "items[2]:\n  - id: 1\n    name: First\n  - id: 2\n    name: Second\n    extra: true")["items"];

        Assert.Equal(2, items.Count);
        Assert.Equal(3, ((ToonObject)items[1]).Count);
        Assert.Equal("First", ((ToonPrimitive)items[0]["name"]).StringValue);
    }

    [Fact]
    public void Reads_a_tabular_array_carried_on_a_hyphen_line()
    {
        var items = (ToonArray)ParseObject(
            "items[1]:\n  - users[2]{id,name}:\n      1,Ada\n      2,Bob\n    status: active")["items"];

        var item = (ToonObject)items[0];
        Assert.Equal(2, ((ToonArray)item["users"]).Count);
        Assert.Equal("active", ((ToonPrimitive)item["status"]).StringValue);
    }

    [Fact]
    public void Reads_a_root_array()
    {
        var array = (ToonArray)ToonValue.Parse("[2]{id,name}:\n  1,Ada\n  2,Bob");

        Assert.Equal(2, array.Count);
        Assert.Equal("Bob", ((ToonPrimitive)array[1]["name"]).StringValue);
    }

    [Fact]
    public void Reads_a_root_primitive()
    {
        Assert.Equal("hello", ((ToonPrimitive)ToonValue.Parse("hello")).StringValue);
        Assert.Equal(42L, ((ToonPrimitive)ToonValue.Parse("42")).NumberValue.ToDouble());
        Assert.True(((ToonPrimitive)ToonValue.Parse("true")).BooleanValue);
    }

    [Fact]
    public void Reads_an_empty_document_as_an_empty_object()
    {
        Assert.Empty((ToonObject)ToonValue.Parse(string.Empty));
        Assert.Empty((ToonObject)ToonValue.Parse("# only a comment\n\n"));
    }

    [Theory]
    [InlineData(ToonDelimiter.Tab, "tags[3\t]: a\tb\tc")]
    [InlineData(ToonDelimiter.Pipe, "tags[3|]: a|b|c")]
    public void Splits_rows_on_the_declared_delimiter_only(ToonDelimiter delimiter, string document)
    {
        _ = delimiter;
        var tags = (ToonArray)ParseObject(document)["tags"];

        Assert.Equal(3, tags.Count);
        Assert.Equal("b", ((ToonPrimitive)tags[1]).StringValue);
    }

    [Fact]
    public void Keeps_non_active_delimiters_as_literal_data()
    {
        var tags = (ToonArray)ParseObject("tags[2|]: a,b|c")["tags"];

        Assert.Equal("a,b", ((ToonPrimitive)tags[0]).StringValue);
    }

    [Fact]
    public void Keeps_quoted_colons_inside_row_cells()
    {
        var links = (ToonArray)ParseObject("links[2]{id,url}:\n  1,\"http://a:b\"\n  2,\"https://example.com?q=a:b\"")["links"];

        Assert.Equal(2, links.Count);
        Assert.Equal("http://a:b", ((ToonPrimitive)links[0]["url"]).StringValue);
    }

    [Fact]
    public void Accepts_crlf_line_endings_a_bom_and_comment_lines()
    {
        ToonObject value = ParseObject("\uFEFF# leading comment\r\nid: 1\r\n# another\r\nname: Ada");

        Assert.Equal(2, value.Count);
        Assert.Equal("Ada", ((ToonPrimitive)value["name"]).StringValue);
    }

    [Fact]
    public void Decodes_escapes_in_quoted_tokens()
    {
        ToonObject value = ParseObject("text: \"a\\\"b\\\\c\\nd\\te\\u0001\"");

        Assert.Equal("a\"b\\c\nd\te\u0001", ((ToonPrimitive)value["text"]).StringValue);
    }

    [Fact]
    public void Keeps_quoted_primitives_as_strings()
    {
        ToonObject value = ParseObject("version: \"123\"\nenabled: \"true\"");

        Assert.Equal(ToonValueKind.String, value["version"].Kind);
        Assert.Equal(ToonValueKind.String, value["enabled"].Kind);
    }

    [Fact]
    public void Treats_dotted_keys_as_literal_keys()
    {
        ToonObject value = ParseObject("data.meta.items[2]{id,name}:\n  1,a\n  2,b");

        Assert.True(value.ContainsKey("data.meta.items"));
    }

    [Theory]
    [InlineData("id: 1\nname: Ada\ntags[3]: a,b,c")]
    [InlineData("items[2]{sku,qty}:\n  A1,2\n  B2,1")]
    [InlineData("orders[2]{id,customer{name,country}}:\n  1,Ada,DK\n  2,Bob,UK")]
    [InlineData("users[2:]{age,city}:\n  alice: 30,Berlin\n  bob: 25,Oslo")]
    [InlineData("items[1]:\n  - users[2]{id,name}:\n      1,Ada\n      2,Bob\n    status: active")]
    [InlineData("pairs[2]:\n  - [2]: 1,2\n  - [2]: 3,4")]
    [InlineData("items[3]:\n  - 1\n  - a: 1\n  - text")]
    public void Round_trips_documents_byte_for_byte(string document)
    {
        Assert.Equal(document, ToonValue.Parse(document).ToToon());
    }

    [Fact]
    public void Normalizes_a_uniform_list_of_objects_to_tabular_form()
    {
        const string document = "items[2]:\n  - id: 1\n    name: First\n  - id: 2\n    name: Second";

        Assert.Equal("items[2]{id,name}:\n  1,First\n  2,Second", ToonValue.Parse(document).ToToon());
        Assert.True(ToonValue.Parse(document).DeepEquals(ToonValue.Parse(ToonValue.Parse(document).ToToon())));
    }
}
