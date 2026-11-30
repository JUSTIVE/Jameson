module JsonLoader

open System
open System.IO
open FileType
open Diff
open Errors

let private withoutBom (bytes: byte array) : ReadOnlyMemory<byte> =
    if
        bytes.Length >= 3
        && bytes.[0] = 0xEFuy
        && bytes.[1] = 0xBBuy
        && bytes.[2] = 0xBFuy
    then
        ReadOnlyMemory(bytes, 3, bytes.Length - 3)
    else
        ReadOnlyMemory bytes

/// Read `file` and index its keys in a single streaming pass.
/// IO and syntax failures come back as values, never as exceptions.
let load (file: JsonFile) : Result<LoadedFile, JamesonError> =
    JamesonError.tryIO file.Path (fun () -> File.ReadAllBytes file.Path)
    |> Result.bind (fun bytes ->
        let content = withoutBom bytes

        KeySet.parse content
        |> Result.map (fun keys ->
            {
                file = file
                content = content
                keys = keys
            })
        |> Result.mapError (fun reason -> JamesonError.InvalidJson(file.Path, reason)))
