module JamesonOption

open FileType
open JamesonResult
//string(path)->JsonValue->Set<string>->list<diffline>


type GeneralRunnerOption =
    {
        source: FileArgument
        targetList: list<FileArgument>
    }

type TargetRunnerOption =
    {
        source: FileArgument
        target: FileArgument
    }

type ShowRunnerOption = { source: FileArgument }

type RunnerTypeOption =
    | GeneralRunnerOption of GeneralRunnerOption
    | TargetRunnerOption of TargetRunnerOption
    | ShowRunnerOption of ShowRunnerOption
    | NoRunner

type SimpleConventionType =
    | LowerCase
    | UpperCase

type HeadCharConventionType =
    | PascalCase
    | CamelCase

type ComplexConventionType = | SnakeCase

type CheckConventionType =
    | NoConvention
    | SimpleConventionType of SimpleConventionType
    | HeadCharConventionType of HeadCharConventionType
    | ComplexConventionType of ComplexConventionType

module JamesonOption =
    type t =
        {
            runnerType: RunnerTypeOption
            writeToFile: option<string>
            strict: bool
            verbose: bool
            help: bool
            autoFill: bool
            checkConvention: CheckConventionType
        }

    let setRunnerTypeLens runnerTypeOption (state: t) : t =
        { state with
            runnerType = runnerTypeOption
        }

    let setCheckConventionLens checkConvention (state: t) : t =
        { state with
            checkConvention = checkConvention
        }

    let setBoolFlag key (state: t) : t =
        match key with
        | "verbose" -> { state with verbose = true }
        | "help" -> { state with help = true }
        | "strict" -> { state with strict = true }
        | "autoFill" -> { state with autoFill = true }
        | _ -> state

type ArgumentOption =
    {
        name: string
        keyString: string
        argumentLength: int
    }
