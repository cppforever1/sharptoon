using SharpToon.Linq;
using SharpToon.Serialization;

namespace SharpToon.Tests;

public class ToonSerializerTests
{
    private enum Role
    {
        Admin,
        User,
    }

    private sealed class Person
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public Role Role { get; set; }

        public bool Active { get; set; }
    }

    private sealed class Team
    {
        public string Name { get; set; } = string.Empty;

        public List<Person> Members { get; set; } = [];
    }

    private sealed record Point(int X, int Y);

    private sealed class Node
    {
        public string Name { get; set; } = string.Empty;

        public Node? Child { get; set; }
    }

    private sealed class Stats
    {
        public int Age { get; set; }

        public string City { get; set; } = string.Empty;
    }

    private sealed class WithIgnored
    {
        public int Kept { get; set; }

        [ToonIgnore]
        public int Dropped { get; set; }

        [ToonProperty("renamed", Order = -1)]
        public int Original { get; set; }
    }

    private sealed class WithRequired
    {
        [ToonProperty(Required = true)]
        public string Name { get; set; } = string.Empty;
    }

    private sealed class UpperCaseConverter : ToonConverter<string>
    {
        protected override ToonValue WriteToon(string value, ToonSerializer serializer)
            => ToonPrimitive.Create(value.ToUpperInvariant());

        protected override string ReadToon(ToonValue value, ToonSerializer serializer)
            => ((ToonPrimitive)value).StringValue.ToLowerInvariant();
    }

    private sealed class WithConverter
    {
        [ToonConverter(typeof(UpperCaseConverter))]
        public string Name { get; set; } = string.Empty;
    }

    [Fact]
    public void Serializes_a_poco()
    {
        var person = new Person { Id = 1, Name = "Ada", Role = Role.Admin, Active = true };

        Assert.Equal("Id: 1\nName: Ada\nRole: Admin\nActive: true", ToonConvert.SerializeObject(person));
    }

    [Fact]
    public void Round_trips_a_poco()
    {
        var person = new Person { Id = 7, Name = "Bob", Role = Role.User, Active = false };

        string toon = ToonConvert.SerializeObject(person);
        Person? clone = ToonConvert.DeserializeObject<Person>(toon);

        Assert.NotNull(clone);
        Assert.Equal(person.Id, clone.Id);
        Assert.Equal(person.Name, clone.Name);
        Assert.Equal(person.Role, clone.Role);
        Assert.Equal(person.Active, clone.Active);
    }

    [Fact]
    public void Serializes_uniform_collections_in_tabular_form()
    {
        var team = new Team
        {
            Name = "Core",
            Members =
            [
                new Person { Id = 1, Name = "Ada", Role = Role.Admin, Active = true },
                new Person { Id = 2, Name = "Bob", Role = Role.User, Active = false },
            ],
        };

        Assert.Equal(
            "Name: Core\nMembers[2]{Id,Name,Role,Active}:\n  1,Ada,Admin,true\n  2,Bob,User,false",
            ToonConvert.SerializeObject(team));
    }

    [Fact]
    public void Round_trips_collections()
    {
        int[] source = [1, 2, 3];

        string toon = ToonConvert.SerializeObject(new { values = source });
        Assert.Equal("values[3]: 1,2,3", toon);

        List<int>? clone = ToonConvert.DeserializeObject<List<int>>("[3]: 1,2,3");
        Assert.Equal(source, clone);
    }

    [Fact]
    public void Serializes_dictionaries_of_uniform_objects_in_keyed_tabular_form()
    {
        var users = new Dictionary<string, Stats>
        {
            ["alice"] = new Stats { Age = 30, City = "Berlin" },
            ["bob"] = new Stats { Age = 25, City = "Oslo" },
        };

        Assert.Equal(
            "[2:]{Age,City}:\n  alice: 30,Berlin\n  bob: 25,Oslo",
            ToonConvert.SerializeObject(users));
    }

    [Fact]
    public void Round_trips_dictionaries()
    {
        var source = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 };

        string toon = ToonConvert.SerializeObject(source);
        Dictionary<string, int>? clone = ToonConvert.DeserializeObject<Dictionary<string, int>>(toon);

        Assert.NotNull(clone);
        Assert.Equal(2, clone["b"]);
    }

    [Fact]
    public void Deserializes_records_through_the_primary_constructor()
    {
        Point? point = ToonConvert.DeserializeObject<Point>("X: 3\nY: 4");

        Assert.Equal(new Point(3, 4), point);
    }

    [Fact]
    public void Applies_the_camel_case_naming_strategy()
    {
        var settings = new ToonSerializerSettings
        {
            ContractResolver = new DefaultToonContractResolver { NamingStrategy = ToonNamingStrategy.CamelCase },
        };

        var person = new Person { Id = 1, Name = "Ada" };

        Assert.Equal("id: 1\nname: Ada\nrole: Admin\nactive: false", ToonConvert.SerializeObject(person, settings));
    }

    [Fact]
    public void Applies_the_snake_case_naming_strategy()
    {
        var settings = new ToonSerializerSettings
        {
            ContractResolver = new DefaultToonContractResolver { NamingStrategy = ToonNamingStrategy.SnakeCase },
        };

        Assert.Equal("full_name: Ada", ToonConvert.SerializeObject(new { FullName = "Ada" }, settings));
    }

    [Fact]
    public void Honours_null_and_default_value_handling()
    {
        var settings = new ToonSerializerSettings
        {
            NullValueHandling = ToonNullValueHandling.Ignore,
            DefaultValueHandling = ToonDefaultValueHandling.Ignore,
        };

        Assert.Equal("Name: Ada", ToonConvert.SerializeObject(new Node { Name = "Ada" }, settings));
    }

    [Fact]
    public void Emits_enums_as_numbers_when_configured()
    {
        var settings = new ToonSerializerSettings { EnumHandling = ToonEnumHandling.Number };

        Assert.Equal("Id: 0\nName: \"\"\nRole: 1\nActive: false", ToonConvert.SerializeObject(new Person { Role = Role.User }, settings));
    }

    [Fact]
    public void Honours_member_attributes()
    {
        string toon = ToonConvert.SerializeObject(new WithIgnored { Kept = 1, Dropped = 2, Original = 3 });

        Assert.Equal("renamed: 3\nKept: 1", toon);
    }

    [Fact]
    public void Honours_member_converters()
    {
        Assert.Equal("Name: ADA", ToonConvert.SerializeObject(new WithConverter { Name = "Ada" }));
        Assert.Equal("ada", ToonConvert.DeserializeObject<WithConverter>("Name: ADA")!.Name);
    }

    [Fact]
    public void Reports_missing_required_members()
    {
        Assert.Throws<ToonSerializationException>(() => ToonConvert.DeserializeObject<WithRequired>("Other: 1"));
    }

    [Fact]
    public void Reports_unknown_members_when_configured()
    {
        var settings = new ToonSerializerSettings { MissingMemberHandling = ToonMissingMemberHandling.Error };

        Assert.Throws<ToonSerializationException>(() => ToonConvert.DeserializeObject<Person>("Unknown: 1", settings));
    }

    [Fact]
    public void Detects_self_referencing_loops()
    {
        var node = new Node { Name = "root" };
        node.Child = node;

        Assert.Throws<ToonSerializationException>(() => ToonConvert.SerializeObject(node));
    }

    [Fact]
    public void Skips_self_referencing_loops_when_configured()
    {
        var node = new Node { Name = "root" };
        node.Child = node;

        var settings = new ToonSerializerSettings { ReferenceLoopHandling = ToonReferenceLoopHandling.Ignore };

        Assert.Equal("Name: root\nChild: null", ToonConvert.SerializeObject(node, settings));
    }

    [Fact]
    public void Passes_document_object_model_values_through_untouched()
    {
        ToonValue value = ToonConvert.Parse("id: 1\ntags[2]: a,b");

        Assert.Equal("id: 1\ntags[2]: a,b", ToonConvert.SerializeObject(value));
    }

    [Fact]
    public void Round_trips_common_scalar_types()
    {
        var source = new
        {
            guid = Guid.Parse("2f9a3f00-0000-4000-8000-000000000001"),
            date = new DateOnly(2026, 8, 23),
            time = new TimeSpan(1, 2, 3),
            uri = new Uri("https://example.com/a?b=c"),
            bytes = new byte[] { 1, 2, 3 },
        };

        string toon = ToonConvert.SerializeObject(source);
        ToonValue value = ToonConvert.Parse(toon);

        Assert.Equal("2f9a3f00-0000-4000-8000-000000000001", ((ToonPrimitive)value["guid"]).StringValue);
        Assert.Equal("2026-08-23", ((ToonPrimitive)value["date"]).StringValue);
        Assert.Equal("01:02:03", ((ToonPrimitive)value["time"]).StringValue);
        Assert.Equal("https://example.com/a?b=c", ((ToonPrimitive)value["uri"]).StringValue);
        Assert.Equal(Convert.ToBase64String([1, 2, 3]), ((ToonPrimitive)value["bytes"]).StringValue);
    }

    [Fact]
    public void Writes_to_a_text_writer()
    {
        using var writer = new StringWriter();
        ToonConvert.SerializeObject(writer, new { id = 1 });

        Assert.Equal("id: 1", writer.ToString());
    }
}
