/// Turns raw command line arguments into an `Invocation` in two parsing stages:
/// 1. syntax: tokens -> `RawArguments` (strings, flags)
/// 2. semantics: paths -> proven `JsonFile`s, runner -> `Command`
/// Each stage returns every problem it can find as `JamesonError` values.
module ArgumentParser

open Railway
open FileType
open Errors
open Invocation

type private RunnerSpec =
    | TargetSpec of source: string * target: string
    | GeneralSpec of source: string
    | ShowSpec of source: string

type private RawArguments =
    {
        runner: RunnerSpec option
        help: bool
        options: RunOptions
    }

let private emptyArguments =
    {
        runner = None
        help = false
        options =
            {
                strict = false
                verbose = false
                convention = None
            }
    }

let parseConvention (value: string) : Result<CheckConventionType, JamesonError> =
    match value.ToLowerInvariant() with
    | "camel" -> Ok(HeadCharConventionType CamelCase)
    | "pascal" -> Ok(HeadCharConventionType PascalCase)
    | "upper" -> Ok(SimpleConventionType UpperCase)
    | "lower" -> Ok(SimpleConventionType LowerCase)
    | "snake" -> Ok(ComplexConventionType SnakeCase)
    | _ -> Error(JamesonError.InvalidCheckConventionType value)

let rec private tokenize (raw: RawArguments) (args: string list) : JamesonResult<RawArguments> =
    let withRunner spec rest =
        match raw.runner with
        | Some _ -> Error [ JamesonError.MultipleCommands ]
        | None -> tokenize { raw with runner = Some spec } rest

    let withOptions update rest =
        tokenize
            { raw with
                options = update raw.options
            }
            rest

    match args with
    | [] -> Ok raw
    | "-t" :: source :: target :: rest -> withRunner (TargetSpec(source, target)) rest
    | "-g" :: source :: rest -> withRunner (GeneralSpec source) rest
    | "-w" :: source :: rest -> withRunner (ShowSpec source) rest
    | ("-t" | "-g" | "-w") :: _ -> Error [ JamesonError.InsufficientPathArgument ]
    | [ "-c" ] -> Error [ JamesonError.MissingCheckConventionType ]
    | "-c" :: value :: rest ->
        parseConvention value
        |> Result.mapErrorToList
        |> Result.bind (fun convention -> withOptions (fun o -> { o with convention = Some convention }) rest)
    | "--s" :: rest -> withOptions (fun o -> { o with strict = true }) rest
    | "--v" :: rest -> withOptions (fun o -> { o with verbose = true }) rest
    | "--h" :: rest -> tokenize { raw with help = true } rest
    | ("-o" | "--f") as feature :: _ -> Error [ JamesonError.NotImplemented feature ]
    | unknown :: _ -> Error [ JamesonError.InvalidArgument unknown ]

let private parseFile (path: string) : JamesonResult<JsonFile> =
    JsonFile.parse path
    |> Result.mapError (JamesonError.ofPathProblem path)
    |> Result.mapErrorToList

let private parseNeighbours (source: JsonFile) (path: string) : JamesonResult<NonEmptyList<JsonFile>> =
    JsonFile.neighbours source
    |> Result.mapError (JamesonError.ofPathProblem path)
    |> Result.mapErrorToList
    |> Result.bind (fun neighbours ->
        match NonEmptyList.ofList neighbours with
        | Some targets -> Ok targets
        | None -> Error [ JamesonError.NoCompareTarget path ])

let private parseRunCommand (spec: RunnerSpec) : JamesonResult<RunCommand> =
    match spec with
    | TargetSpec(sourcePath, targetPath) ->
        result {
            let! source = parseFile sourcePath
            and! target = parseFile targetPath
            return CompareFiles(source, target)
        }
    | GeneralSpec sourcePath ->
        result {
            let! source = parseFile sourcePath
            let! targets = parseNeighbours source sourcePath
            return CompareNeighbours(source, targets)
        }
    | ShowSpec sourcePath -> parseFile sourcePath |> Result.map ListKeys

let private parseCommand (raw: RawArguments) : JamesonResult<Command> =
    match raw.help, raw.runner with
    | true, _ -> Ok ShowHelp
    | false, Some spec -> parseRunCommand spec |> Result.map Run
    | false, None -> Error [ JamesonError.MissingCommand ]

let parse (arguments: string array) : JamesonResult<Invocation> =
    match List.ofArray arguments with
    | [] -> Error [ JamesonError.NoArgument ]
    | args ->
        result {
            let! raw = tokenize emptyArguments args
            let! command = parseCommand raw

            return
                {
                    command = command
                    options = raw.options
                }
        }
