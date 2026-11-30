/// Decides whether a run's output is a success, applying `--s` and `-c`. Collects every failure.
module Verdict

open Railway
open Diff
open Errors
open Invocation

/// Fails with every key of the file that doesn't follow the `-c` convention (succeeds when none is requested).
let requireConvention (convention: CheckConventionType option) (loaded: LoadedFile) : JamesonResult<unit> =
    match convention with
    | None -> Ok()
    | Some convention ->
        match NameChanger.conventionViolations convention loaded.keys with
        | [] -> Ok()
        | paths ->
            Error
                [
                    JamesonError.ConventionViolation(NameChanger.conventionName convention, loaded.file.Name, paths)
                ]

/// In strict mode, every differing file is a failure.
let private requireSame (strict: bool) (comparison: Comparison) : JamesonResult<unit> =
    if strict then
        DiffResults.files comparison.diff
        |> List.filter isDifferent
        |> List.map JamesonError.NotSame
        |> Result.ofErrors
    else
        Ok()

let private ignoreAll (result: JamesonResult<unit list>) : JamesonResult<unit> = Result.map ignore result

let evaluate (options: RunOptions) (output: RunOutput) : JamesonResult<JamesonSuccess> =
    match output with
    | Compared comparisons ->
        let files =
            comparisons
            |> List.collect (fun comparison -> [ comparison.source; comparison.target ])
            |> List.distinctBy (fun loaded -> loaded.file.Path)

        result {
            let! () = comparisons |> Result.traverse (requireSame options.strict) |> ignoreAll

            and! () =
                files |> Result.traverse (requireConvention options.convention) |> ignoreAll

            return
                if
                    comparisons
                    |> List.exists (fun comparison -> DiffResults.hasDifference comparison.diff)
                then
                    JamesonSuccess.DifferentKeys
                else
                    JamesonSuccess.AllSame
        }
    | KeyList loaded ->
        requireConvention options.convention loaded
        |> Result.map (fun () -> JamesonSuccess.KeysListed)
