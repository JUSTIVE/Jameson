module ShowRunner

open FileType
open Diff
open Errors

/// Load the source file so its keys can be listed (`-w`).
let run (source: JsonFile) : JamesonResult<RunOutput> =
    TargetRunner.load source |> Result.map KeyList
