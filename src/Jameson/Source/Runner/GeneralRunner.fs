module GeneralRunner

open Railway
open FileType
open Diff
open Errors
open Invocation

/// Compare the source with every neighbouring json file (`-g`), reporting the failures of all of them.
let run (options: RunOptions) (source: JsonFile) (targets: NonEmptyList<JsonFile>) : JamesonResult<RunOutput> =
    NonEmptyList.toList targets
    |> Result.traverse (TargetRunner.compareFiles options source)
    // The source's own failures (e.g. convention violations) show up once per target.
    |> Result.mapError List.distinct
    |> Result.map Compared
