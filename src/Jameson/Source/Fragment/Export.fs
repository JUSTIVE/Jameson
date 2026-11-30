/// Side effects requested by `-o` and `--f`. Every write failure comes back as a value.
module Export

open System.IO
open FSharp.Data
open Railway
open FileType
open Diff
open Errors
open Invocation

/// Paths of `theirs` that `mine` doesn't have, sorted.
let missingPaths (mine: FileKeySet) (theirs: FileKeySet) : string list =
    let paths keys =
        keys |> Seq.map (fun (k: PseudoJson.t) -> k.path) |> Set.ofSeq

    Set.difference (paths theirs) (paths mine) |> Set.toList

let diffDocument (comparison: Comparison) : JsonValue =
    let paths list =
        list |> List.map JsonValue.String |> Array.ofList |> JsonValue.Array

    JsonValue.Record
        [|
            "source", JsonValue.String comparison.source.file.Path
            "target", JsonValue.String comparison.target.file.Path
            "same", JsonValue.Boolean(not (DiffResults.hasDifference comparison.diff))
            "missingInTarget", paths (missingPaths comparison.target.keys comparison.source.keys)
            "missingInSource", paths (missingPaths comparison.source.keys comparison.target.keys)
        |]

let diffFileName (comparison: Comparison) : string =
    $"{comparison.source.file.Stem}_vs_{comparison.target.file.Stem}.diff.json"

/// Add every key `theirs` has and `mine` lacks, copying their value. Existing values are never touched.
let rec fill (mine: JsonValue) (theirs: JsonValue) : JsonValue =
    match mine, theirs with
    | JsonValue.Record myProperties, JsonValue.Record theirProperties ->
        let theirValue key =
            theirProperties |> Array.tryFind (fun (k, _) -> k = key) |> Option.map snd

        let kept =
            myProperties
            |> Array.map (fun (key, value) ->
                match theirValue key with
                | Some other -> key, fill value other
                | None -> key, value)

        let added =
            theirProperties
            |> Array.filter (fun (key, _) -> not (myProperties |> Array.exists (fun (k, _) -> k = key)))

        JsonValue.Record(Array.append kept added)
    // Array elements share their parent's path, so an empty array can only gain keys by taking theirs.
    | JsonValue.Array [||], JsonValue.Array _ -> theirs
    | JsonValue.Array myItems, JsonValue.Array theirItems ->
        myItems
        |> Array.map (fun item -> Array.fold fill item theirItems)
        |> JsonValue.Array
    | _ -> mine

/// For every file that is missing keys, its content filled from all the files it was compared with.
let fillPlan (comparisons: Comparison list) : (LoadedFile * JsonValue) list =
    comparisons
    |> List.collect (fun comparison -> [ comparison.source, comparison.target; comparison.target, comparison.source ])
    |> List.filter (fun (mine, theirs) -> not (List.isEmpty (missingPaths mine.keys theirs.keys)))
    |> List.groupBy (fun (mine, _) -> mine.file.Path)
    |> List.map (fun (_, pairs) ->
        let mine = fst pairs.Head
        mine, pairs |> List.fold (fun json (_, theirs) -> fill json theirs.json) mine.json)

let filledPath (file: JsonFile) : string =
    Path.Combine(file.Directory, $"{file.Stem}.filled.json")

let private writeAll (writes: (string * JsonValue) list) : JamesonResult<string list> =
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
