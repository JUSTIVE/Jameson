module Runner

open Diff
open Errors
open Invocation

let run (options: RunOptions) (command: RunCommand) : JamesonResult<RunOutput> =
    match command with
    | CompareFiles(source, target) -> TargetRunner.run options source target
    | CompareNeighbours(source, targets) -> GeneralRunner.run options source targets
    | ListKeys source -> ShowRunner.run options source
