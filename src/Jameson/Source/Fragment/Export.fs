/// Side effects requested by `-o` and `--f`. Every write failure comes back as a value.
module Export

open System.Collections.Generic
open System.IO
open System.Text.Json
open System.Text.Json.Nodes
open Railway
open FileType
open Diff
open Errors
open Invocation

/// Paths of `theirs` that `mine` doesn't have, sorted.
let missingPaths (mine: KeySet) (theirs: KeySet) : string list =
    KeySet.missingFrom mine theirs |> List.map (fun entry -> entry.path)

let diffDocument (comparison: Comparison) : JsonNode =
    let paths (list: string list) =
        JsonArray(
            list
            |> List.map (fun path -> JsonValue.Create path :> JsonNode | null)
            |> Array.ofList
        )

    JsonObject(
        [
            KeyValuePair<string, JsonNode | null>("source", JsonValue.Create comparison.source.file.Path)
            KeyValuePair<string, JsonNode | null>("target", JsonValue.Create comparison.target.file.Path)
            KeyValuePair<string, JsonNode | null>(
                "same",
                JsonValue.Create(not (DiffResults.hasDifference comparison.diff))
            )
            KeyValuePair<string, JsonNode | null>(
                "missingInTarget",
                paths (missingPaths comparison.target.keys comparison.source.keys)
            )
            KeyValuePair<string, JsonNode | null>(
                "missingInSource",
                paths (missingPaths comparison.source.keys comparison.target.keys)
            )
        ]
    )

let diffFileName (comparison: Comparison) : string =
    $"{comparison.source.file.Stem}_vs_{comparison.target.file.Stem}.diff.json"

let private clone (node: JsonNode | null) : JsonNode | null =
    match node with
    | null -> null
    | node -> node.DeepClone()

/// Add every key `theirs` has and `mine` lacks, copying their value. Existing values are never touched;
/// neither input is modified.
let rec fill (mine: JsonNode | null) (theirs: JsonNode | null) : JsonNode | null =
    match mine, theirs with
    | (:? JsonObject as myObject), (:? JsonObject as theirObject) ->
        let result = JsonObject()

        for KeyValue(key, value) in myObject do
            let mutable other: JsonNode | null = null

            result.[key] <-
                if theirObject.TryGetPropertyValue(key, &other) then
                    fill value other
                else
                    clone value

        for KeyValue(key, value) in theirObject do
            if not (myObject.ContainsKey key) then
                result.[key] <- clone value

        result
    // Array elements share their parent's path, so an empty array can only gain keys by taking theirs.
    | (:? JsonArray as myArray), (:? JsonArray as theirArray) when myArray.Count = 0 -> clone theirArray
    | (:? JsonArray as myArray), (:? JsonArray as theirArray) ->
        JsonArray(
            myArray
            |> Seq.map (fun item -> Seq.fold fill (clone item) theirArray)
            |> Array.ofSeq
        )
    | _ -> clone mine

let private documentOptions =
    JsonDocumentOptions(AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip)

/// Only `--f` needs a document tree, so it is built here on demand from the raw bytes.
let toNode (loaded: LoadedFile) : JsonNode | null =
    JsonNode.Parse(loaded.content.Span, System.Nullable(), documentOptions)

/// For every file that is missing keys, its content filled from all the files it was compared with.
let fillPlan (comparisons: Comparison list) : (LoadedFile * (JsonNode | null)) list =
    comparisons
    |> List.collect (fun comparison -> [ comparison.source, comparison.target; comparison.target, comparison.source ])
    |> List.filter (fun (mine, theirs) -> not (List.isEmpty (missingPaths mine.keys theirs.keys)))
    |> List.groupBy (fun (mine, _) -> mine.file.Path)
    |> List.map (fun (_, pairs) ->
        let mine = fst pairs.Head

        mine,
        pairs
        |> List.fold (fun json (_, theirs) -> fill json (toNode theirs)) (toNode mine))

let filledPath (file: JsonFile) : string =
    Path.Combine(file.Directory, $"{file.Stem}.filled.json")

let private writeAll (writes: (string * (JsonNode | null)) list) : JamesonResult<string list> =
    writes
    |> Result.traverse (fun (path, json) ->
        JsonWriter.write path json
        |> Result.map (fun () -> path)
        |> Result.mapErrorToList)

/// Perform `-o` / `--f`, returning the paths that were written.
let run (options: RunOptions) (output: RunOutput) : JamesonResult<string list> =
    match output with
    | KeyList _ -> Ok []
    | Compared comparisons ->
        let diffs =
            match options.output with
            | None -> Ok []
            | Some directory ->
                result {
                    do!
                        JamesonError.tryWrite directory.Path (fun () ->
                            Directory.CreateDirectory directory.Path |> ignore)
                        |> Result.mapErrorToList

                    return!
                        comparisons
                        |> List.map (fun c -> Path.Combine(directory.Path, diffFileName c), diffDocument c)
                        |> writeAll
                }

        let filled =
            if options.autoFill then
                fillPlan comparisons
                |> List.map (fun (loaded, json) -> filledPath loaded.file, json)
                |> writeAll
            else
                Ok []

        result {
            let! diffPaths = diffs
            and! filledPaths = filled
            return diffPaths @ filledPaths
        }
