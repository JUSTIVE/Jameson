module GeneralRunner

open JamesonResult
open JamesonResults
open JamesonOption
open Diff

/// Compare the source with every neighbouring json file (`-g`).
let run jamesonOption (generalRunnerOption: GeneralRunnerOption) : Result<RunOutput, JamesonFail.t list> =
    match generalRunnerOption.targetList with
    | [] -> Error [ JamesonFail.Default(NO_COMPARE_TARGET generalRunnerOption.source.path) ]
    | targets ->
        let results =
            targets
            |> List.map (TargetRunner.compareFiles jamesonOption generalRunnerOption.source)

        let fails =
            results
            |> List.collect (function
                | Error fails -> fails
                | Ok _ -> [])
            // The source's own convention violations show up once per target.
            |> List.distinct

        match fails with
        | [] ->
            results
            |> List.choose (function
                | Ok diffResults -> Some diffResults
                | Error _ -> None)
            |> Compared
            |> Ok
        | fails -> Error fails
