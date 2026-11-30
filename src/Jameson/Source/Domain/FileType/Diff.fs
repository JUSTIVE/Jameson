module Diff

open System
open FileType

/// A key one side lacks: `Removed` from the origin, or `Added` by the comparee.
type ChangedLine =
    | Added of KeyEntry
    | Removed of KeyEntry

module ChangedLine =
    let entry (line: ChangedLine) : KeyEntry =
        match line with
        | Added entry
        | Removed entry -> entry

type DiffFile =
    | Same of JsonFile
    /// Only the changed keys, sorted by path.
    | Different of JsonFile * ChangedLine list

let isDifferent (x: DiffFile) : bool =
    match x with
    | Different _ -> true
    | Same _ -> false

module DiffResults =
    type t =
        {
            originFile: DiffFile
            compareeFiles: list<DiffFile>
        }

    let make x y : t = { originFile = x; compareeFiles = y }

    let files (x: t) : DiffFile list = x.originFile :: x.compareeFiles

    let hasDifference (x: t) : bool = files x |> List.exists isDifferent

/// A file that was read and parsed.
type LoadedFile =
    {
        file: JsonFile
        /// The raw UTF-8 document; `keys` points into it.
        content: ReadOnlyMemory<byte>
        keys: KeySet
    }

/// The result of comparing one source with one target.
type Comparison =
    {
        source: LoadedFile
        target: LoadedFile
        diff: DiffResults.t
    }

/// What a runner produced on success.
type RunOutput =
    /// One entry per compared source/target pair.
    | Compared of Comparison list
    /// All keys of a single file (`-w`).
    | KeyList of LoadedFile
