module TargetRunner

open JsonLoader
open JsonParser
open JamesonOption
open FileType
open JamesonResult
open JamesonResults
open Compare
open Diff
open State

let readKeySet (file: FileArgument) : Result<FileKeySet, JamesonFail.t> =
    readJSONFile file.path
    |> Result.map parse
    |> Result.mapError JamesonFail.Default

/// Failures for keys of `file` that don't follow the `-c` convention (none when no convention is requested).
let conventionFails (option: JamesonOption.t) (file: FileArgument) (keySet: FileKeySet) : JamesonFail.t list =
    match option.checkConvention with
    | NoConvention -> []
    | convention ->
        match NameChanger.conventionViolations convention keySet with
        | [] -> []
        | paths ->
            [
                JamesonFail.Default(CONVENTION_VIOLATION (NameChanger.conventionName convention) file.filename paths)
            ]

let private strictFails (diffResults: DiffResults.t) : JamesonFail.t list =
    diffResults.originFile :: diffResults.compareeFiles
    |> List.filter isDifferent
    |> List.map (fun diffFile -> JamesonFail.make NOT_SAME (Some diffFile))

/// Compare `source` with `target`. Key differences only fail when `--s` (strict) is set.
let compareFiles
    (option: JamesonOption.t)
    (source: FileArgument)
    (target: FileArgument)
    : Result<DiffResults.t, JamesonFail.t list> =
    match readKeySet source, readKeySet target with
    | Ok sourceKeys, Ok targetKeys ->
        let originResult =
            compare (source, OriginFile, sourceKeys) (target, CompareeFile, targetKeys)

        let compareeResult =
            compare (target, CompareeFile, targetKeys) (source, OriginFile, sourceKeys)

        HandleResultTuple (originResult, compareeResult) (fun originFile compareeFile ->
            let diffResults = DiffResults.make originFile [ compareeFile ]

            let fails =
                (if option.strict then strictFails diffResults else [])
                @ conventionFails option source sourceKeys
                @ conventionFails option target targetKeys

            if List.isEmpty fails then Ok diffResults else Error fails)
    | sourceResult, targetResult ->
        [ sourceResult; targetResult ]
        |> List.choose (function
            | Error e -> Some e
            | Ok _ -> None)
        |> Error

let run jamesonOption (targetRunnerOption: TargetRunnerOption) : Result<RunOutput, JamesonFail.t list> =
    compareFiles jamesonOption targetRunnerOption.source targetRunnerOption.target
    |> Result.map (fun diffResults -> Compared [ diffResults ])
