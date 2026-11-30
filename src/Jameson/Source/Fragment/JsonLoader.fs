module JsonLoader

open System
open System.IO
open System.Text.Json
open FileType
open Errors

let private documentOptions =
    // Hand-edited i18n files often carry comments or trailing commas.
    JsonDocumentOptions(AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip)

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

let private parseJson (file: JsonFile) (bytes: byte array) : Result<JsonElement, JamesonError> =
    try
        use document = JsonDocument.Parse(withoutBom bytes, documentOptions)
        // Clone detaches the element from the pooled document so it can outlive it.
        Ok(document.RootElement.Clone())
    with :? JsonException as ex ->
        Error(JamesonError.InvalidJson(file.Path, ex.Message))

/// Read and parse `file`. IO and syntax failures come back as values, never as exceptions.
let load (file: JsonFile) : Result<JsonElement, JamesonError> =
    JamesonError.tryIO file.Path (fun () -> File.ReadAllBytes file.Path)
    |> Result.bind (parseJson file)
