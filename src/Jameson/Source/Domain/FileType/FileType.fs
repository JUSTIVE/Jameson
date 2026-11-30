module FileType

open FSharp.Data

type FileArgument = { filename: string; path: string }

let FileArgument_ filename path : FileArgument = { filename = filename; path = path }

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

type FileType =
    | OriginFile
    | CompareeFile

type FileData = FileArgument * FileType * FileKeySet
