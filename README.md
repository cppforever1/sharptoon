# SharpToon

**A portable, high-performance TOON (Token-Oriented Object Notation) serializer for .NET 10.**

TOON is a line-oriented, indentation-based encoding of the JSON data model, designed for LLM prompts and
contexts where every token costs. Arrays declare their length and field list once, objects use indentation
instead of braces, and strings are quoted only when required.

SharpToon targets **[TOON specification v4.1](https://github.com/toon-format/spec)** and is written in pure
managed C# with no platform-specific APIs — it runs on Windows, Linux, macOS, Android, iOS, WASM and any other
runtime that supports `net10.0`.

```
users[2]{id,name,role}:
  1,Ada,admin
  2,Bob,user
```

---

## Install

```bash
dotnet add package SharpToon
```

## Quick start

```csharp
using SharpToon;

var team = new
{
    name = "Core",
    members = new[]
    {
        new { id = 1, name = "Ada", role = "admin" },
        new { id = 2, name = "Bob", role = "user" },
    },
};

string toon = ToonConvert.SerializeObject(team);
// name: Core
// members[2]{id,name,role}:
//   1,Ada,admin
//   2,Bob,user

Team? clone = ToonConvert.DeserializeObject<Team>(toon);
```

Reading and writing the document object model directly:

```csharp
using SharpToon.Linq;

ToonValue document = ToonConvert.Parse(toon);
string name = ((ToonPrimitive)document["name"]).StringValue;
int count  = ((ToonArray)document["members"]).Count;

string text = document.ToToon(new ToonEmitOptions { Delimiter = ToonDelimiter.Pipe, IndentSize = 4 });
```

### Demo: a random list of structs, round-tripped

```csharp
using SharpToon;

public readonly record struct SensorReading(int Id, string Sensor, double Celsius, bool Faulty);

var random = new Random(42);
string[] sensors = ["intake", "exhaust", "ambient"];

List<SensorReading> readings =
[
    .. Enumerable.Range(1, 4).Select(i => new SensorReading(
        Id: i,
        Sensor: sensors[random.Next(sensors.Length)],
        Celsius: Math.Round(random.NextDouble() * 100, 2),
        Faulty: random.Next(5) == 0)),
];

// Serialize — the list is uniform, so it collapses to one header plus one row per element (§9.3).
string toon = ToonConvert.SerializeObject(readings);
Console.WriteLine(toon);

// Deserialize back into the same struct type.
List<SensorReading> clone = ToonConvert.DeserializeObject<List<SensorReading>>(toon)!;
Console.WriteLine(readings.SequenceEqual(clone)); // True
```

Output — the field names are declared once instead of on every element:

```
[4]{Id,Sensor,Celsius,Faulty}:
  1,ambient,14.09,true
  2,exhaust,16.84,false
  3,ambient,51.29,true
  4,ambient,23.46,false
```

Structs, `record struct`s and immutable types work without attributes: read-only members are bound through the
constructor with the most parameters, and `init` accessors are honoured. Switch the delimiter or the key casing
without touching the model:

```csharp
var settings = new ToonSerializerSettings
{
    Delimiter = ToonDelimiter.Pipe,
    ContractResolver = new DefaultToonContractResolver { NamingStrategy = ToonNamingStrategy.SnakeCase },
};

// [4|]{id|sensor|celsius|faulty}:
//   1|ambient|14.09|true
//   ...
string piped = ToonConvert.SerializeObject(readings, settings);
```

---

## Architecture

SharpToon is layered the same way Newtonsoft.Json is: a low-level text layer, a document object model, an
object serializer built on top of the DOM, and a thin static facade. Each layer is usable on its own.

```mermaid
graph TD
    A["ToonConvert<br/><i>static facade</i>"] --> B["ToonSerializer<br/><i>object mapping</i>"]
    B --> C["IToonContractResolver<br/>IToonConverter<br/>ToonNamingStrategy"]
    B --> D["SharpToon.Linq<br/>ToonValue / ToonObject / ToonArray / ToonPrimitive"]
    D --> E["ToonParser<br/><i>text ➜ DOM</i>"]
    D --> F["ToonEmitter<br/><i>DOM ➜ text</i>"]
    E --> G["ToonHeaderParser · ToonText · ToonNumber"]
    F --> H["ToonWriter / ToonTextWriter"]
    H --> G
```

| Layer | Types | Responsibility |
| --- | --- | --- |
| 4 — Facade | `ToonConvert` | One-line serialize/deserialize/parse, mirroring `JsonConvert`. |
| 3 — Serialization | `ToonSerializer`, `ToonSerializerSettings`, `IToonContractResolver`, `DefaultToonContractResolver`, `IToonConverter`, `ToonConverter<T>`, `ToonNamingStrategy`, attributes | Maps CLR object graphs to and from the DOM. Contracts and member accessors are compiled once per type and cached. |
| 2 — Document model | `ToonValue`, `ToonObject`, `ToonArray`, `ToonPrimitive`, `ToonNumber` | An exact, ordered representation of the JSON data model. |
| 1 — Text | `ToonParser`, `ToonEmitter`, `ToonWriter`, `ToonTextWriter`, `ToonHeaderParser`, `ToonField` | Lexing, header grammar, quoting/escaping, canonical numbers, form selection. |

Every layer is replaceable: implement `IToonContractResolver` to change how types are described, implement
`IToonConverter` to take over a single type, or derive from `ToonWriter` to emit into a custom sink.

---

## Performance

The library is written for low latency and low allocation on the hot path:

- **Single-pass line index.** The parser scans the document once, recording `(offset, length, depth)` per line.
  Structural work is done on `ReadOnlySpan<char>` slices of the original string — no substrings are allocated
  for keys, headers, delimiters or row cells that are not part of the result.
- **Pooled buffers.** `ValueStringBuilder` and `ToonTextWriter` rent from `ArrayPool<char>.Shared` and return
  on dispose, so encoding a document allocates little more than the result string.
- **No regular expressions.** The number grammar, the numeric-like quoting test and the unquoted-key pattern are
  hand-written character scanners.
- **Compiled member access.** `DefaultToonContractResolver` compiles getters and setters to delegates with
  expression trees and caches them in a `ConcurrentDictionary`. Steady-state serialization performs no
  reflection.
- **Ordered hash lookups.** `ToonObject` is backed by `OrderedDictionary<string, ToonValue>`: O(1) lookup with
  document order preserved, which the specification requires.
- **Cheap primitives.** `ToonPrimitive` is immutable with shared `Null` / `True` / `False` / empty-string
  instances; `ToonNumber` is a struct that avoids boxing.
- **Reusable serializers.** `ToonSerializer` is thread safe. Hold one instance instead of passing
  `ToonSerializerSettings` to `ToonConvert` on every call — that path builds a fresh serializer.

```csharp
// Preferred for repeated work.
private static readonly ToonSerializer Serializer = new(new ToonSerializerSettings { Delimiter = ToonDelimiter.Tab });

string toon = Serializer.Serialize(value);
```

---

## Supported forms

All four TOON forms are produced automatically from the value's shape and position — never from preference,
exactly as §9 of the specification requires.

| Form | Example |
| --- | --- |
| Inline (§9.1) | `tags[3]: admin,ops,dev` |
| List (§9.2, §9.4) | `items[3]:` followed by `- ` items |
| Tabular (§9.3) | `items[2]{sku,qty}:` followed by rows |
| Nested field groups (§9.3) | `orders[2]{id,customer{name,country},total}:` |
| Keyed tabular (§9.5) | `users[2:]{age,city}:` followed by `alice: 30,Berlin` |

Also supported: comma / tab / pipe delimiters, comment lines, CRLF input, byte-order marks, quoted keys,
dotted keys, empty arrays in both spellings, objects as list items with the first field on the hyphen line, and
tabular arrays carried on a hyphen line.

---

## Conformance

`toon-spec: 4.1`

The official [toon-format/spec fixture suite](https://github.com/toon-format/spec/tree/main/tests/fixtures) is
vendored under `tests/SharpToon.Tests/SpecFixtures` and executed as a data-driven theory: **538/538 encode and
decode cases pass**, alongside the library's own unit and conformance tests.

**Encoder.** LF line endings, configurable indentation (2 spaces by default, never tabs), the normative escape
table, delimiter-aware quoting, quoted keys and field names outside `^[A-Za-z_][A-Za-z0-9_.]*$`, canonical
numbers, `-0` normalized to `0`, `NaN`/`±Infinity` normalized to `null`, lowercase `true`/`false`/`null`,
declared lengths that match the emitted content, preserved key order, unpaired surrogates reported as an error
rather than emitted or replaced, no trailing spaces, no trailing newline, no comment lines.

**Decoder.** Comment removal in a lexical pre-pass, CRLF tolerance, full header grammar including keyed markers
and nested field groups, both empty-array spellings, delimiter-scoped splitting, the normative number grammar
(so `05`, `+5`, `.5`, `1_000`, `NaN` all decode as strings), any unquoted token accepted as a literal key, and
the complete strict-mode checklist of §14 — count and width mismatches, malformed headers and bracket
segments, duplicate sibling keys, invalid escapes, tab indentation, indentation that is not a multiple of the
indent size, depth jumps, over-indented lines, blank lines inside a header span, and trailing content after a
completed root form.

**Documented policies** (required by the specification):

- *Numeric domain.* Lossless-first. Integers that fit in `Int64` decode to `Int64`; integers outside that range
  keep their exact decimal text; values with a fraction or exponent decode to `Double`. Encoding a `decimal`
  preserves its exact decimal representation.
- *Key order.* `ToonObject` preserves document order for all keys, including `__proto__`, `constructor` and
  `prototype`, which have no special meaning.
- *Host-type normalization.* `DateTime`/`DateTimeOffset` → ISO 8601 (`"O"`, configurable), `DateOnly` →
  `yyyy-MM-dd`, `TimeOnly` → `HH:mm:ss.FFFFFFF`, `TimeSpan` → `c`, `Guid` → `D`, `Uri` → original string,
  `byte[]` → Base64, `enum` → member name (configurable), `IDictionary` → object, `IEnumerable` → array.
- *Non-strict tab indentation.* In non-strict mode each leading tab counts as one depth level, and the tab is
  removed from the line's content before classification. Disable with `AllowTabIndentation = false`. Strict mode
  always rejects tab indentation.
- *Depth limit.* `MaxDepth` (256 by default) is enforced while reading and writing to protect the host stack.

---

## Configuration

```csharp
var settings = new ToonSerializerSettings
{
    // Text layer
    IndentSize = 2,
    Delimiter = ToonDelimiter.Comma,
    Strict = true,
    MaxDepth = 256,

    // Object layer
    ContractResolver = new DefaultToonContractResolver { NamingStrategy = ToonNamingStrategy.CamelCase },
    NullValueHandling = ToonNullValueHandling.Ignore,
    DefaultValueHandling = ToonDefaultValueHandling.Include,
    ReferenceLoopHandling = ToonReferenceLoopHandling.Error,
    MissingMemberHandling = ToonMissingMemberHandling.Ignore,
    EnumHandling = ToonEnumHandling.String,
    DateTimeFormat = "O",
};

settings.Converters.Add(new MyConverter());
```

### Attributes

```csharp
public sealed class Order
{
    [ToonProperty("order_id", Order = -1, Required = true)]
    public int Id { get; set; }

    [ToonIgnore]
    public string? Scratch { get; set; }

    [ToonConverter(typeof(MoneyConverter))]
    public decimal Total { get; set; }
}
```

### Custom converters

```csharp
public sealed class MoneyConverter : ToonConverter<decimal>
{
    protected override ToonValue WriteToon(decimal value, ToonSerializer serializer)
        => ToonPrimitive.Create(value.ToString("F2", CultureInfo.InvariantCulture));

    protected override decimal ReadToon(ToonValue value, ToonSerializer serializer)
        => decimal.Parse(((ToonPrimitive)value).StringValue, CultureInfo.InvariantCulture);
}
```

### Naming strategies

`ToonNamingStrategy.Default`, `.CamelCase`, `.SnakeCase`, `.KebabCase` — or derive your own.

---

## Type support

Records and immutable types (bound through the constructor with the most parameters), classes and structs,
public properties and fields, `Nullable<T>`, all built-in numeric types, `string`, `char`, `bool`, `enum`,
`Guid`, `Uri`, `Version`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan`, `byte[]`, arrays,
`List<T>`, `HashSet<T>`, any `ICollection<T>`, `IEnumerable<T>` interfaces, `Dictionary<TKey, TValue>`,
`IDictionary`, `object` (materialized as `string` / `long` / `double` / `bool` / `List<object?>` /
`Dictionary<string, object?>`), and the DOM types themselves, which pass through untouched.

---

## Repository layout

```
sharptoon.slnx
build-debug.ps1           Debug build + tests
build-release.ps1         Release build + tests + NuGet package
run-tests.ps1             tests only (incremental build)
fetch-spec-fixtures.ps1   refresh the vendored toon-format/spec fixtures
src/SharpToon/            the library
  Linq/                   document object model
  Serialization/          contracts, converters, naming, attributes
  Text/                   parser, emitter, writers, lexical helpers
tests/SharpToon.Tests/    xUnit suite
  SpecFixtures/           official toon-format/spec fixtures (encode + decode)
TODO.md                   roadmap
```

## Building

```bash
./build-debug.ps1          # dotnet build -c Debug   + dotnet test
./build-release.ps1        # dotnet build -c Release + dotnet test + dotnet pack -o artifacts
./run-tests.ps1            # tests only; rebuilds only what changed
./fetch-spec-fixtures.ps1  # re-download the spec fixture suite
```

Both build scripts are cross-platform PowerShell and accept `-NoRestore` and `-SkipTests`; the release script
also accepts `-SkipPack` and `-OutputPath`. `run-tests.ps1` accepts `-Configuration`, `-Filter` and `-Coverage`.
Plain `dotnet build` / `dotnet test` work as well.

## License

MIT. The TOON specification is © Johann Schopplich and is also MIT licensed.
