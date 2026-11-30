module Diff

open FSharp.Data
open FileType

type ChangedLine =
    | Added of PseudoJson.t
    | Removed of PseudoJson.t

type DiffLine =
    | Changed of ChangedLine
    | NotChanged of PseudoJson.t

let isChangedLine (x: DiffLine) : bool =
    match x with
    | Changed _ -> true
    | NotChanged _ -> false

type DiffFile =
    | Same of JsonFile
    | Different of JsonFile * list<DiffLine>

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
        json: JsonValue
        keys: FileKeySet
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
