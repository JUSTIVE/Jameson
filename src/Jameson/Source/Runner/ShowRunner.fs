module ShowRunner

open JamesonResult
open JamesonOption
open Diff

/// List every key of the source file (`-w`), checking the `-c` convention if requested.
let run jamesonOption (showRunnerOption: ShowRunnerOption) : Result<RunOutput, JamesonFail.t list> =
    match TargetRunner.readKeySet showRunnerOption.source with
    | Error fail -> Error [ fail ]
    | Ok keySet ->
        match TargetRunner.conventionFails jamesonOption showRunnerOption.source keySet with
        | [] -> Ok(KeyList(showRunnerOption.source, keySet))
        | fails -> Error fails
