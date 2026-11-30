module FileType

open System.IO
open FSharp.Data

/// Why a path could not become a `JsonFile`.
type PathProblem =
    | Missing
    | NotAFile
    | Inaccessible of reason: string

/// A path proven to point at an existing file. Only `JsonFile.parse` can create one.
type JsonFile =
    private
        {
            name: string
            fullPath: string
        }

    member this.Name = this.name
    member this.Path = this.fullPath

module JsonFile =
    let private ofInfo (info: FileInfo) =
        {
            name = info.Name
            fullPath = info.FullName
        }

    let parse (path: string) : Result<JsonFile, PathProblem> =
        try
            if File.Exists path then Ok(ofInfo (FileInfo path))
            elif Directory.Exists path then Error NotAFile
            else Error Missing
        with ex ->
            Error(Inaccessible ex.Message)

    /// The other `*.json` files in the same directory, sorted by path.
    let neighbours (file: JsonFile) : Result<JsonFile list, PathProblem> =
        try
            match Directory.GetParent file.fullPath with
            | null -> Ok []
            | directory ->
                directory.GetFiles "*.json"
                |> Array.toList
                |> List.map ofInfo
                |> List.filter (fun neighbour -> neighbour.fullPath <> file.fullPath)
                |> List.sortBy (fun neighbour -> neighbour.fullPath)
                |> Ok
        with ex ->
            Error(Inaccessible ex.Message)

module PseudoJson =
    /// A leaf of a JSON document. `segments` are the object keys leading to the leaf;
    /// `path` is the printable/comparable form (":a:b"), with ':' and '\' inside keys escaped
    /// so that {"a:b": 1} and {"a": {"b": 1}} never collide.
    type t =
        {
            path: string
            segments: string list
            value: JsonValue
        }

    let private escape (segment: string) =
        segment.Replace("\\", "\\\\").Replace(":", "\\:")

    let pathOf (segments: string list) : string =
        segments |> List.map (fun segment -> ":" + escape segment) |> String.concat ""

    let make (segments: string list) value =
        {
            path = pathOf segments
            segments = segments
            value = value
        }

type FileKeySet = Set<PseudoJson.t>
