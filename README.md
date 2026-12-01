# Jameson
<a href="https://gitmoji.dev">
  <img src="https://img.shields.io/badge/gitmoji-%20😜%20😍-FFDD67.svg?style=flat-square" alt="Gitmoji">
</a>  

[![Build](https://github.com/JUSTIVE/Jameson/actions/workflows/dotnet.yml/badge.svg?branch=main)](https://github.com/JUSTIVE/Jameson/actions/workflows/dotnet.yml)

## Jameson `\[/ˈdʒeɪməsən/\]`  
are they same JSON files?

Jameson is yet-another JSON key comparing/validate tool.  
Runs on .NET 10, which means it runs on all major OS platforms.  
Jameson compares only keys, usually for validating i18n files

## Install

Jameson is packaged as a [.NET tool](https://learn.microsoft.com/dotnet/core/tools/global-tools) that runs as
[Native AOT](https://learn.microsoft.com/dotnet/core/tools/rid-specific-tools) on osx-arm64, osx-x64, linux-x64,
linux-arm64 and win-x64 (no JIT, ~5 ms start-up), with a framework-dependent fallback (`any`) everywhere else.
Installing needs the .NET 10 SDK or later.

```bash
# The pointer package plus the native packages this OS can build (on macOS: osx-arm64 and osx-x64) ...
dotnet pack src/Jameson/Jameson.fsproj -c Release -o artifacts
# ... and the framework-dependent fallback.
dotnet pack src/Jameson/Jameson.fsproj -c Release -o artifacts -r any -p:PublishAot=false
dotnet tool install --global --add-source ./artifacts Jameson
```

Native AOT cannot cross-compile between operating systems, so CI builds each native package on its own runner
(`dotnet pack -r <rid>`), installs the result on every platform, and collects all packages in the `nupkg` artifact.

## Usage

    jameson -t <sourceFilePath> <targetFilePath> : compare <sourceFile> with <targetFile>
    jameson -g <sourceFilePath>                  : compare <sourceFile> with all neighbour files
    jameson -w <sourceFilePath>                  : show all keys of <sourceFile>
options : 
|options | descriptions|implemented|
|---|---|---|
|-c \<camel,pascal,upper,lower,snake\>|check key naming convention with given convention type|✅|
|--s|compare strictly. will return 0 only when all the files have same key (without it, differences are printed but exit code is 0)|✅|
|--v|show log verbosely|✅|
|--h|show help|✅|
|-o \<outputDirectory\>|write one `<source>_vs_<target>.diff.json` per comparison to \<outputDirectory\>|✅|
|--f|write `<name>.filled.json` next to each file that is missing keys, copying the values from the other file (originals are never modified)|✅|

`-g` compares the source with every other `*.json` file in the same directory (generated `*.diff.json` / `*.filled.json` files are ignored).
`-o` and `--f` still run when `--s` fails, so CI can upload the diff and the filled files.

### Exit codes

| code | meaning |
|---|---|
| 0 | success (with differing keys too, unless `--s` is given) |
| 1 | check failed: keys differ under `--s`, or keys break the `-c` convention |
| 2 | invalid command line |
| 3 | file problem: missing/unreadable file, invalid JSON, write failure |
| 70 | unexpected internal error |

When several failures happen at once, the highest code is returned.

## Development

Requires the .NET 10 SDK or newer (see `global.json`).

```bash
dotnet tool restore             # installs Fantomas
dotnet build Jameson.slnx
dotnet test Jameson.slnx        # Expecto tests in tests/Jameson.Tests
dotnet fantomas src tests       # format code
dotnet run --project src/Jameson -- -t example/Wrong/ko.json example/Wrong/en.json --s
```

### Design

Jameson follows **Railway Oriented Programming**, **parse, don't validate** and **errors as values**:

- Every failure is a case of `JamesonError` (`src/Jameson/Source/Domain/JamesonError.fs`); exceptions are turned into values at the IO boundary (`JamesonError.tryIO`), and `main` only keeps a last-resort `Unexpected` guard.
- The command line is *parsed* into an `Invocation` (`ArgumentParser.fs`): files become `JsonFile` values that can only be created by a parser that proved the file exists, and `-g` targets are a `NonEmptyList`.
- Steps are chained with the `result { }` builder (`Railway.fs`): `let!` stops at the first failure, `and!` runs independent steps and reports all of their failures together.

### Benchmarks

`bench/Jameson.Benchmarks` compares Jameson with System.Text.Json, FSharp.Data and Newtonsoft.Json key-set
implementations and with the JsonDiffPatch.Net / SystemTextJson.JsonDiffPatch diff libraries.
At 100,000 keys Jameson takes 7.0 ms (5.3 ms end to end with parallel loading), down from 457 ms originally, and
is faster than every library it is compared with: 6.3x a hand-written System.Text.Json + `HashSet`, 26x
Newtonsoft.Json. It reads JSON with its own simdjson-style bitmask scanner instead of `Utf8JsonReader`.
As a command (process start-up included), comparing two 100,000-key files takes about 10 ms and listing all keys
with `-w` about 19 ms with the Native AOT tool, against 100 ms and 505 ms before.
See [bench/RESULTS.md](bench/RESULTS.md).

```bash
dotnet run -c Release --project bench/Jameson.Benchmarks -- --filter '*' --inProcess
```

Timings on a busy machine swing 10-20%, so compare builds by the instructions they execute, which barely move
(about ±1%):

```bash
dotnet run -c Release --project bench/Jameson.Benchmarks -- --write-data /tmp/jameson-data 1000 100000
bench/count.sh -- <jameson binary> -t /tmp/jameson-data/source-100000.json /tmp/jameson-data/target-100000.json
```

CI does the same with valgrind's cachegrind (`.github/workflows/instructions.yml`): it builds the Native AOT tool
for the commit and for its base, counts instructions for three scenarios, and fails on a regression above 5%.

| Path | Description |
|---|---|
| `src/Jameson` | CLI application |
| `tests/Jameson.Tests` | Unit & integration tests (Expecto) |
| `bench/Jameson.Benchmarks` | BenchmarkDotNet comparison with other JSON libraries |
| `verify` | F* proof that the scanner's escape/string bit tricks match a byte-by-byte reading |
| `example` | Sample i18n JSON files |
