module JsonLoader

open System.IO
open FSharp.Data
open FileType
open Errors

let private parseJson (file: JsonFile) (text: string) : Result<JsonValue, JamesonError> =
    try
        Ok(JsonValue.Parse text)
    with ex ->
        // FSharp.Data appends a multi-line snippet of the document; the first line is the useful part.
        let reason = ex.Message.Split('\n').[0].Replace(", snippet =", "").Trim()
        Error(JamesonError.InvalidJson(file.Path, reason))

/// Read and parse `file`. IO and syntax failures come back as values, never as exceptions.
let load (file: JsonFile) : Result<JsonValue, JamesonError> =
    JamesonError.tryIO file.Path (fun () -> File.ReadAllText file.Path)
    |> Result.bind (parseJson file)
