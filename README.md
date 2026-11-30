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

Jameson is packaged as a [.NET tool](https://learn.microsoft.com/dotnet/core/tools/global-tools).

```bash
dotnet pack src/Jameson/Jameson.fsproj -c Release -o artifacts
dotnet tool install --global --add-source ./artifacts Jameson
```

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
|-o \<outputDirectory\>|dump diff file to \<outputDirectory\>|🚫|
|--f|auto generate missing keys|🚫|

`-g` compares the source with every other `*.json` file in the same directory.

## Development

Requires the .NET 10 SDK or newer (see `global.json`).

```bash
dotnet tool restore             # installs Fantomas
dotnet build Jameson.slnx
dotnet test Jameson.slnx        # Expecto tests in tests/Jameson.Tests
dotnet fantomas src tests       # format code
dotnet run --project src/Jameson -- -t example/Wrong/ko.json example/Wrong/en.json --s
```

| Path | Description |
|---|---|
| `src/Jameson` | CLI application |
| `tests/Jameson.Tests` | Unit & integration tests (Expecto) |
| `example` | Sample i18n JSON files |
