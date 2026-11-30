module Invocation

open Railway
open FileType

type SimpleConventionType =
    | LowerCase
    | UpperCase

type HeadCharConventionType =
    | PascalCase
    | CamelCase

type ComplexConventionType = | SnakeCase

type CheckConventionType =
    | SimpleConventionType of SimpleConventionType
    | HeadCharConventionType of HeadCharConventionType
    | ComplexConventionType of ComplexConventionType

/// Work that reads files. Every file in here has already been proven to exist.
type RunCommand =
    /// `-t <source> <target>`
    | CompareFiles of source: JsonFile * target: JsonFile
    /// `-g <source>`: compare with every neighbouring json file (at least one).
    | CompareNeighbours of source: JsonFile * targets: NonEmptyList<JsonFile>
    /// `-w <source>`
    | ListKeys of source: JsonFile

type Command =
    | ShowHelp
    | Run of RunCommand

type RunOptions =
    {
        strict: bool
        verbose: bool
        convention: CheckConventionType option
        /// `-o <dir>`: write one `<source>_vs_<target>.diff.json` per comparison.
        output: OutputDirectory option
        /// `--f`: write `<name>.filled.json` next to every file that is missing keys.
        autoFill: bool
    }

/// A fully parsed command line.
type Invocation =
    {
        command: Command
        options: RunOptions
    }
