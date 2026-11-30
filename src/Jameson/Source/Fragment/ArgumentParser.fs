module ArgumentParser

open System
open JamesonOption
open JamesonResult
open JamesonResults
open FileType
open System.IO

let private JSON_PATTERN = "*.json"

type MassageTarget =
    | FileT
    | DirectoryT

type MassageResult =
    | FileR of FileArgument
    | DirectoryR of list<FileArgument>

let rec parse_ state argument =
    let subParser x =
        match x with
        | "-g" -> Some parseGeneralRunnerOption
        | "-t" -> Some parseTargetRunnerOption
        | "-w" -> Some parseShowRunnerOption
        | "-c" -> Some parseCheckConvention
        | "--v" -> Some parseVerboseOption
        | "--s" -> Some parseStrictOption
        | "--h" -> Some parseHelpOption
        | "--f" -> Some parseAutoFillOption
        | _ -> None

    match argument with
    | h :: t ->
        subParser h
        |> Option.map (fun func -> func state t |> Result.bind (fun (option, restArg) -> parse_ option restArg))
        |> Option.defaultWith (fun () -> Error [ JamesonFail.Default(INVALID_ARGUMENT h) ])
    | _ -> Ok state

and pathToFileArgument path =
    {
        filename = IO.FileInfo(path).Name
        path = FileInfo(path).FullName
    }

and massagePath massageTarget (path: string) : Result<MassageResult, JamesonFail.t> =
    let jsonFilesIn (directory: DirectoryInfo) =
        directory.GetFiles(JSON_PATTERN)
        |> Array.toList
        |> List.sortBy (fun file -> file.FullName)
        |> List.map (fun file -> pathToFileArgument file.FullName)

    if File.Exists path then
        let file = pathToFileArgument path

        match massageTarget with
        | FileT -> Ok(FileR file)
        | DirectoryT ->
            match IO.Directory.GetParent(file.path) with
            | null -> Ok(DirectoryR [])
            | parent ->
                jsonFilesIn parent
                |> List.filter (fun x -> x.path <> file.path)
                |> DirectoryR
                |> Ok
    elif Directory.Exists path then
        match massageTarget with
        | FileT -> Error <| JamesonFail.Default(INVALID_PATH_TYPE path)
        | DirectoryT -> Ok(DirectoryR(jsonFilesIn (DirectoryInfo path)))
    else
        Error <| JamesonFail.Default(FILE_NOT_FOUND path)

and parseCheckConvention state argument =
    match argument with
    | g :: t ->
        let OkValue x =
            Ok(JamesonOption.setCheckConventionLens x state, t)

        match g.ToLower() with
        | "camel" -> OkValue(HeadCharConventionType CamelCase)
        | "pascal" -> OkValue(HeadCharConventionType PascalCase)
        | "upper" -> OkValue(SimpleConventionType UpperCase)
        | "lower" -> OkValue(SimpleConventionType LowerCase)
        | "snake" -> OkValue(ComplexConventionType SnakeCase)
        | _ -> Error [ JamesonFail.Default(INVALID_CHECK_CONVENTION_TYPE g) ]
    | _ -> Error [ JamesonFail.Default MISSING_CHECK_CONVENTION_TYPE ]

and parseShowRunnerOption state argument =
    match argument with
    | g :: t ->
        let sourcePathResolveResult = massagePath FileT g

        match sourcePathResolveResult with
        | Ok(FileR sourceFileArgument) ->
            let newOption =
                state
                |> JamesonOption.setRunnerTypeLens (ShowRunnerOption { source = sourceFileArgument })

            Ok(newOption, t)
        | Ok _ -> Error [ JamesonFail.Default(INVALID_PATH_TYPE g) ]
        | Error e -> Error [ e ]
    | _ -> Error [ JamesonFail.Default INSUFFICIENT_PATH_ARGUMENT ]

and parseGeneralRunnerOption
    (state: JamesonOption.t)
    (argument: list<string>)
    : Result<JamesonOption.t * list<string>, list<JamesonFail.t>> =
    match argument with
    | g :: t ->
        let sourcePathResolveResult = massagePath FileT g
        let targetPathResolveResult = massagePath DirectoryT g

        match (sourcePathResolveResult, targetPathResolveResult) with
        | Ok(FileR _), Ok(DirectoryR []) -> Error [ JamesonFail.Default(NO_COMPARE_TARGET g) ]
        | Ok(FileR(sourceFileArgument)), Ok(DirectoryR(neighbourFiles)) ->
            Ok(
                (JamesonOption.setRunnerTypeLens
                    (GeneralRunnerOption
                        {
                            source = sourceFileArgument
                            targetList = neighbourFiles
                        })
                    state),
                t
            )
        | Ok _, Ok _ -> Error [ JamesonFail.Default(INVALID_PATH_TYPE g) ]
        // Both results describe the same path, so report its error only once.
        | Error e1, _
        | _, Error e1 -> Error [ e1 ]
    | _ -> Error [ JamesonFail.Default INSUFFICIENT_PATH_ARGUMENT ]

and parseTargetRunnerOption
    (state: JamesonOption.t)
    (argument: list<string>)
    : Result<JamesonOption.t * list<string>, list<JamesonFail.t>> =
    match argument with
    | t1 :: t ->
        match t with
        | t2 :: t_ ->
            let sourcePathResolveResult = massagePath FileT t1
            let targetPathResolveResult = massagePath FileT t2

            match (sourcePathResolveResult, targetPathResolveResult) with
            | Ok(FileR(sourcePath)), Ok(FileR(targetPath)) ->
                Ok(
                    JamesonOption.setRunnerTypeLens
                        (TargetRunnerOption(
                            {
                                source = sourcePath
                                target = targetPath
                            }
                        ))
                        state,
                    t_
                )
            | Ok(FileR(_)), Ok(DirectoryR(_)) -> Error [ JamesonFail.Default(INVALID_PATH_TYPE t2) ]
            | Ok(DirectoryR(_)), Ok(FileR(_)) -> Error [ JamesonFail.Default(INVALID_PATH_TYPE t1) ]
            | Ok(DirectoryR(_)), Ok(DirectoryR(_)) ->
                Error
                    [
                        JamesonFail.Default(INVALID_PATH_TYPE t1)
                        JamesonFail.Default(INVALID_PATH_TYPE t2)
                    ]
            | Ok(_), Error(e1) -> Error [ e1 ]
            | Error(e1), Ok(_) -> Error [ e1 ]
            | Error(e1), Error(e2) -> Error [ e1; e2 ]
        | _ -> Error [ JamesonFail.Default INSUFFICIENT_PATH_ARGUMENT ]
    | _ -> Error [ JamesonFail.Default INSUFFICIENT_PATH_ARGUMENT ]

and parseBooleanOption state argument key =
    Ok(JamesonOption.setBoolFlag key state, argument)

and parseStrictOption state argument =
    parseBooleanOption state argument "strict"

and parseVerboseOption state argument =
    parseBooleanOption state argument "verbose"

and parseHelpOption state argument =
    parseBooleanOption state argument "help"

and parseAutoFillOption state argument =
    parseBooleanOption state argument "autoFill"

let parse arguments =
    parse_ JamesonOptions.OptionDefault (Array.toList arguments)
