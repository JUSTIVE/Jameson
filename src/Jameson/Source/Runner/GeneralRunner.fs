module GeneralRunner

open Railway
open FileType
open Diff
open Errors

/// Compare the source with every neighbouring json file (`-g`), reporting the load failures of all of them.
let run (source: JsonFile) (targets: NonEmptyList<JsonFile>) : JamesonResult<RunOutput> =
    result {
        let! source = TargetRunner.load source
        and! targets = NonEmptyList.toList targets |> Result.traverse TargetRunner.load
        return Compared(targets |> List.map (TargetRunner.compareLoaded source))
    }
