/// The same job ("which keys does each side lack?") done by Jameson and by other libraries.
/// Every key-set implementation uses Jameson's path semantics: object keys joined with ':'
/// (escaped), array elements sharing their parent's path, empty containers counting as a key.
module Competitors

open System.Collections.Generic
open System.Text.Json
open FSharp.Data
open Newtonsoft.Json.Linq
open FileType
open Diff

let inline private escape (segment: string) =
    segment.Replace("\\", "\\\\").Replace(":", "\\:")

let private missing (mine: HashSet<string>) (theirs: HashSet<string>) =
    let mutable count = 0

    for path in theirs do
        if not (mine.Contains path) then
            count <- count + 1

    count

// ---------------------------------------------------------------- Jameson

/// Jameson's own pipeline on in-memory UTF-8: KeySet.parse (one streaming pass, hashed paths) for both files,
/// then Compare.compare. Sequential, like the other implementations.
let jameson (sourceFile: JsonFile, targetFile: JsonFile) (source: byte array) (target: byte array) : int * int =
    let keysOf (utf8: byte array) =
        match KeySet.parse (System.ReadOnlyMemory utf8) with
        | Ok keys -> keys
        | Error reason -> failwith reason

    let diff = Compare.compare (sourceFile, keysOf source) (targetFile, keysOf target)

    let changed diffFile =
        match diffFile with
        | Different(_, lines) -> lines.Length
        | Same _ -> 0

    changed diff.originFile, diff.compareeFiles |> List.sumBy changed

/// Jameson end to end through its runner, including reading both files from disk.
let jamesonWithIO (sourceFile: JsonFile, targetFile: JsonFile) : int =
    match Runner.run (Invocation.CompareFiles(sourceFile, targetFile)) with
    | Ok(Compared comparisons) -> comparisons.Length
    | other -> failwith $"unexpected: %A{other}"

// ---------------------------------------------------------------- lower bound

let readerScan (utf8: byte array) : int =
    let mutable reader = Utf8JsonReader(System.ReadOnlySpan utf8)
    let mutable tokens = 0

    while reader.Read() do
        tokens <- tokens + 1

    tokens

// ---------------------------------------------------------------- System.Text.Json

let private stjKeys (utf8: byte array) : HashSet<string> =
    use document = JsonDocument.Parse(System.ReadOnlyMemory utf8)
    let keys = HashSet<string>()

    let rec collect (path: string) (element: JsonElement) =
        match element.ValueKind with
        | JsonValueKind.Object ->
            let mutable any = false

            for property in element.EnumerateObject() do
                any <- true
                collect (path + ":" + escape property.Name) property.Value

            if not any then
                keys.Add path |> ignore
        | JsonValueKind.Array when element.GetArrayLength() > 0 ->
            for item in element.EnumerateArray() do
                collect path item
        | _ -> keys.Add path |> ignore

    collect "" document.RootElement
    keys

let systemTextJson (source: byte array) (target: byte array) : int * int =
    let sourceKeys = stjKeys source
    let targetKeys = stjKeys target
    missing targetKeys sourceKeys, missing sourceKeys targetKeys

// ---------------------------------------------------------------- FSharp.Data (Jameson's former parser)

let private fsharpDataKeys (text: string) : HashSet<string> =
    let keys = HashSet<string>()

    let rec collect (path: string) (value: JsonValue) =
        match value with
        | JsonValue.Record [||]
        | JsonValue.Array [||] -> keys.Add path |> ignore
        | JsonValue.Record properties ->
            for name, child in properties do
                collect (path + ":" + escape name) child
        | JsonValue.Array items ->
            for item in items do
                collect path item
        | _ -> keys.Add path |> ignore

    collect "" (JsonValue.Parse text)
    keys

let fsharpData (source: string) (target: string) : int * int =
    let sourceKeys = fsharpDataKeys source
    let targetKeys = fsharpDataKeys target
    missing targetKeys sourceKeys, missing sourceKeys targetKeys

// ---------------------------------------------------------------- Newtonsoft.Json

let private newtonsoftKeys (text: string) : HashSet<string> =
    let keys = HashSet<string>()

    let rec collect (path: string) (token: JToken) =
        match token with
        | :? JObject as record ->
            if record.Count = 0 then
                keys.Add path |> ignore

            for property in record.Properties() do
                collect (path + ":" + escape property.Name) property.Value
        | :? JArray as items when items.Count > 0 ->
            for item in items do
                collect path item
        | _ -> keys.Add path |> ignore

    collect "" (JToken.Parse text)
    keys

let newtonsoft (source: string) (target: string) : int * int =
    let sourceKeys = newtonsoftKeys source
    let targetKeys = newtonsoftKeys target
    missing targetKeys sourceKeys, missing sourceKeys targetKeys

// ---------------------------------------------------------------- JSON diff libraries
// These compute a full structural + value diff (a superset of the key check).

let private jsonDiffPatchNet = JsonDiffPatchDotNet.JsonDiffPatch()

let jsonDiffPatchDotNet (source: string) (target: string) : bool =
    not (isNull (jsonDiffPatchNet.Diff(JToken.Parse source, JToken.Parse target)))

let systemTextJsonDiffPatch (source: string) (target: string) : bool =
    not (isNull (System.Text.Json.JsonDiffPatch.JsonDiffPatcher.Diff(source, target)))
