module Runner

open JamesonResult
open JamesonResults
open JamesonOption
open Diff

let run (option: JamesonOption.t) : Result<RunOutput, list<JamesonFail.t>> =
    match option.runnerType with
    | TargetRunnerOption targetRunnerOption -> TargetRunner.run option targetRunnerOption
    | GeneralRunnerOption generalRunnerOption -> GeneralRunner.run option generalRunnerOption
    | ShowRunnerOption showRunnerOption -> ShowRunner.run option showRunnerOption
    | NoRunner -> Error [ JamesonFail.make INVALID_RUNNER_TYPE None ]
