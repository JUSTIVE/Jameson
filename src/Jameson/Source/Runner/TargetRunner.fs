module TargetRunner

open Railway
open FileType
open Diff
open Errors
open Invocation

let loadKeys (file: JsonFile) : JamesonResult<FileKeySet> =
    JsonLoader.load file |> Result.map JsonParser.parse |> Result.mapErrorToList

/// Fails with every key of `file` that doesn't follow the `-c` convention (succeeds when none is requested).
let requireConvention
    (convention: CheckConventionType option)
    (file: JsonFile)
    (keys: FileKeySet)
    : JamesonResult<unit> =
    match convention with
    | None -> Ok()
    | Some convention ->
        match NameChanger.conventionViolations convention keys with
        | [] -> Ok()
        | paths ->
            Error
                [
                    JamesonError.ConventionViolation(NameChanger.conventionName convention, file.Name, paths)
                ]

/// In strict mode, every differing file is a failure.
let private requireSame (strict: bool) (diffResults: DiffResults.t) : JamesonResult<unit> =
    if strict then
        DiffResults.files diffResults
        |> List.filter isDifferent
        |> List.map JamesonError.NotSame
        |> Result.ofErrors
    else
        Ok()

let compareFiles (options: RunOptions) (source: JsonFile) (target: JsonFile) : JamesonResult<DiffResults.t> =
    result {
        let! sourceKeys = loadKeys source
        and! targetKeys = loadKeys target
        let diffResults = Compare.compare (source, sourceKeys) (target, targetKeys)

        let! () = requireSame options.strict diffResults
        and! () = requireConvention options.convention source sourceKeys
        and! () = requireConvention options.convention target targetKeys

        return diffResults
    }

let run (options: RunOptions) (source: JsonFile) (target: JsonFile) : JamesonResult<RunOutput> =
    compareFiles options source target
    |> Result.map (fun diffResults -> Compared [ diffResults ])
