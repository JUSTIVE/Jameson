module GeneralRunner

open Railway
open FileType
open Diff
open Errors

/// Compare the source with every neighbouring json file (`-g`). All files load in parallel and the load
/// failures of all of them are reported together.
let run (source: JsonFile) (targets: NonEmptyList<JsonFile>) : JamesonResult<RunOutput> =
    let loadTargets () =
        NonEmptyList.toList targets
        |> Array.ofList
        |> Array.Parallel.map TargetRunner.load
        |> List.ofArray
        |> Result.traverse id

    TargetRunner.loadAlongside (fun () -> TargetRunner.load source) loadTargets
    |> Result.map (fun (source, targets) -> Compared(targets |> List.map (TargetRunner.compareLoaded source)))
