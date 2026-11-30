module ShowRunner

open Railway
open FileType
open Diff
open Errors
open Invocation

/// List every key of the source file (`-w`), checking the `-c` convention if requested.
let run (options: RunOptions) (source: JsonFile) : JamesonResult<RunOutput> =
    result {
        let! keys = TargetRunner.loadKeys source
        do! TargetRunner.requireConvention options.convention source keys
        return KeyList(source, keys)
    }
