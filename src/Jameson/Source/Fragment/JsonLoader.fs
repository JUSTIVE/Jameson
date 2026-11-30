module JsonLoader

open System.IO
open JamesonResult
open JamesonResults
open FSharp.Data

let readJSONFile (path: string) : Result<JsonValue, JamesonResult> =
    try
        Ok(JsonValue.Load(path))
    with
    | :? FileNotFoundException
    | :? DirectoryNotFoundException -> Error(FILE_NOT_FOUND path)
    | ex ->
        // FSharp.Data appends a multi-line snippet of the document; the first line is the useful part.
        let reason = ex.Message.Split('\n').[0].Replace(", snippet =", "").Trim()
        Error(INVALID_JSON path reason)
