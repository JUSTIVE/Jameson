module Runner

open Diff
open Errors
open Invocation

/// Read and compare files. Only loading can fail here; judging the result is `Verdict`'s job.
let run (command: RunCommand) : JamesonResult<RunOutput> =
    match command with
    | CompareFiles(source, target) -> TargetRunner.run source target
    | CompareNeighbours(source, targets) -> GeneralRunner.run source targets
    | ListKeys source -> ShowRunner.run source
