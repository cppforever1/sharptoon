# SharpToon — TODO

Targets **TOON specification v4.1**. Items marked `[x]` are implemented and covered by the test suite.

## 1. Project & infrastructure

- [x] `net10.0` class library, pure managed, multi-OS (no platform-specific APIs)
- [x] Solution with `src/SharpToon` and `tests/SharpToon.Tests`
- [x] `Directory.Build.props` with nullable, implicit usings, warnings-as-errors, invariant globalization
- [x] `global.json` pinning the .NET 10 SDK
- [x] NuGet packaging metadata (id, description, tags, license, symbols, README)
- [x] `.gitignore`
- [ ] CI workflow running `dotnet test` on Windows, Linux and macOS
- [ ] Source Link + deterministic CI builds
- [ ] Trim/AOT annotations (`[RequiresUnreferencedCode]`) on the reflection-based surface
- [ ] Optional source-generated contract resolver for full trimming/AOT support

## 2. Layer 1 — Text

- [x] Line index with BOM removal, CRLF tolerance, trailing-space stripping, comment pre-pass
- [x] Indentation model: space multiples, strict validation, optional non-strict tab indentation
- [x] Header grammar (§6): keys, bracket segments, keyed markers, delimiter symbols, field lists
- [x] Nested field groups with recursive parsing and duplicate-name detection
- [x] Quote-aware scanning, delimiter splitting and token trimming
- [x] Escape table (§7.1) both directions, including `\uXXXX` and surrogate rejection
- [x] Encoder quoting rules (§7.2) and key encoding (§7.3)
- [x] Unpaired-surrogate rejection on encode (§3)
- [x] Canonical number formatting (§2), including exponent expansion and trailing-zero trimming
- [x] Normative number grammar (§4) with leading-zero rules
- [x] `ToonWriter` abstraction + pooled `ToonTextWriter`
- [ ] `Stream`/`ReadOnlySequence<byte>` overloads that decode UTF-8 directly, without a `string` round trip
- [ ] Incremental/streaming row emission for very large tabular arrays

## 3. Layer 2 — Document object model

- [x] `ToonValue` base with `Parse`, `ToToon`, `WriteTo`, `DeepClone`, `DeepEquals`
- [x] `ToonObject` on `OrderedDictionary<string, ToonValue>` (order preserving, O(1) lookup)
- [x] `ToonArray`, immutable `ToonPrimitive`, struct `ToonNumber`
- [x] Implicit conversions from CLR primitives
- [ ] Path query helpers (`SelectToken("a.b[0]")`)
- [ ] `IEquatable`/`GetHashCode` for structural comparison in dictionaries

## 4. Form selection (§9)

- [x] Inline primitive arrays and both empty-array spellings
- [x] Arrays of primitive arrays in list form
- [x] Tabular arrays of uniform objects
- [x] Uniform nested-object columns folded into nested field groups
- [x] Keyed tabular objects, including the keyless root form
- [x] Mixed / non-uniform arrays in list form
- [x] Objects as list items, first field on the hyphen line
- [x] Tabular arrays and keyed tabular objects carried on a hyphen line (rows at depth +2)
- [x] Bare hyphen for empty-object list items

## 5. Strict mode (§14)

- [x] Inline, list, tabular and keyed count mismatches
- [x] Row and entry-row width mismatches
- [x] Duplicate sibling keys (error in strict, last-write-wins otherwise)
- [x] Malformed headers, bracket segments, field lists and keyed markers
- [x] Keyless headers outside their valid positions
- [x] Inline content after a fields-bearing header
- [x] Missing colons, invalid escapes, unterminated strings, characters after a closing quote
- [x] Tab indentation, non-multiple indentation, depth jumps, over-indented lines
- [x] Blank lines inside a header span
- [x] Trailing content after a completed root form
- [x] Configurable `MaxDepth`
- [ ] Structured diagnostics: error codes and column numbers alongside line numbers
- [ ] Collect-all-errors validator mode (§13.3) instead of fail-fast

## 6. Layer 3 — Object serialization

- [x] `ToonSerializer` with `FromObject` / `ToObject` / `Serialize` / `Deserialize`
- [x] `ToonSerializerSettings` (indent, delimiter, strict, depth, null/default/loop/missing-member/enum handling)
- [x] `IToonContractResolver` + `DefaultToonContractResolver` with per-type caching
- [x] Compiled getters and setters via expression trees
- [x] Constructor binding for records and immutable types
- [x] Dictionaries, arrays, lists, sets and `ICollection<T>` materialization
- [x] Scalar coverage: numerics, `decimal`, `enum`, `Guid`, `Uri`, `Version`, date/time types, `TimeSpan`, `byte[]`
- [x] `object` deserialization to CLR-native shapes
- [x] `IToonConverter` / `ToonConverter<T>`, type-level and member-level
- [x] `ToonProperty` / `ToonIgnore` / `ToonConverter` attributes
- [x] Naming strategies: default, camelCase, snake_case, kebab-case
- [x] Reference-loop detection
- [ ] `System.Text.Json` attribute interoperability (`[JsonPropertyName]`, `[JsonIgnore]`)
- [ ] `async` overloads for `Stream` and `PipeReader`
- [ ] `IAsyncEnumerable<T>` support
- [ ] Polymorphic serialization with a type discriminator

## 7. Layer 4 — Facade

- [x] `ToonConvert.SerializeObject` / `DeserializeObject` / `Parse` / `ToToon`
- [ ] File helpers (`ToonFile.ReadAllAsync`, `WriteAllAsync`)
- [ ] `ToonSerializer` instance cache keyed by settings

## 8. Testing & quality

- [x] Format tests for every emitted form
- [x] Parser tests for every accepted form, plus byte-for-byte round trips
- [x] Strict-mode error tests
- [x] Number grammar and canonicalization tests
- [x] Serializer tests: POCOs, records, collections, dictionaries, attributes, converters, naming, loops
- [x] Conformance tests for the normative edge cases of §2–§16
- [x] Run the official `toon-format/spec` fixture suite as a data-driven theory (538 cases, vendored under `tests/SharpToon.Tests/SpecFixtures`, refreshed by `fetch-spec-fixtures.ps1`)
- [ ] Property-based round-trip tests (random JSON-model trees)
- [ ] BenchmarkDotNet project comparing encode/decode against `System.Text.Json`
- [ ] Code coverage gate in CI

## 9. Documentation

- [x] README with architecture, performance notes, conformance statement and configuration
- [ ] XML documentation published as a docs site
- [ ] Migration guide for teams coming from Newtonsoft.Json
- [ ] Cookbook: prompt-building examples and token-savings measurements
