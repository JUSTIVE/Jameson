module Printer

open System
open Railway
open FileType
open Diff
open Errors
open Invocation
open PrinterType
open PrinterUtil

let private mid = ColorableIndent(MidChild, ConsoleColor.White)
let private last = ColorableIndent(LastChild, ConsoleColor.White)

let printDiffLines show indent difflines =
    let printDiffLine indent diffline =
        match diffline with
        | Changed(Added line) -> print show indent ConsoleColor.Green true $"Added :\t\t{line.path}"
        | Changed(Removed line) -> print show indent ConsoleColor.Red true $"Removed :\t{line.path}"
        | NotChanged _ -> ()

    (fun () -> difflines |> List.iter (printDiffLine indent)) |> showPrint show

let private printFileHeader show indent (file: JsonFile) =
    print show indent ConsoleColor.White true $"Filename  : {file.Name}"
    print show (last :: indent) ConsoleColor.DarkGray true $"Path  : {file.Path}"

let printDiffFile show indent (diffFile: DiffFile) =
    let innerPrint () =
        match diffFile with
        | Same file ->
            printType show indent $"DiffFile : Same"
            printFileHeader show indent file
        | Different(file, difflines) ->
            printType show indent $"DiffFile : Different"
            printFileHeader show indent file
            printDiffLines show (EmptyChild :: indent) difflines

    innerPrint |> showPrint show

let printKeyList show indent (file: JsonFile) (keys: FileKeySet) =
    let innerPrint () =
        printType show indent "KeyList"
        printFileHeader show indent file

        keys
        |> Seq.map (fun pseudoJson -> pseudoJson.path)
        |> Seq.distinct
        |> Seq.sort
        |> Seq.iter (fun path -> print show (EmptyChild :: indent) ConsoleColor.Gray true $"Key :\t{path}")

    innerPrint |> showPrint show

let printWrittenFile show indent (path: string) =
    print show indent ConsoleColor.Cyan true $"Written : {path}"

let private printOutcome show indent typeName (message: string) (errorCode: int) =
    let innerPrint () =
        printEmptyLine ()
        printType show indent typeName

        let messageColor =
            if errorCode = 0 then
                ConsoleColor.DarkGreen
            else
                ConsoleColor.Red

        printWithOptionName show (mid :: indent) messageColor "message" print message
        printWithOptionName show (last :: indent) ConsoleColor.Gray "errorCode" print errorCode

    innerPrint |> showPrint show

/// Print a success and return its exit code.
let printJamesonResult show indent (success: JamesonSuccess) : int =
    let errorCode = JamesonSuccess.errorCode success
    printOutcome show indent "JamesonResult" (JamesonSuccess.message success) errorCode
    errorCode

/// Print a failure (with the diff that explains it, if any) and return its exit code.
let printJamesonFail show indent (error: JamesonError) : int =
    let errorCode = JamesonError.errorCode error
    printOutcome show indent "JamesonFail" (JamesonError.message error) errorCode

    match JamesonError.diff error with
    | Some diffFile -> printDiffFile show (EmptyChild :: indent) diffFile
    | None -> ()

    errorCode

/// Print every failure and return the highest exit code (a file problem outranks a failed check).
let printJamesonFails show indent (errors: JamesonError list) : int =
    errors |> List.map (printJamesonFail show indent) |> List.fold max 0

let private describeCommand (command: Command) : string list =
    let describe (file: JsonFile) = $"{file.Name} ({file.Path})"

    match command with
    | ShowHelp -> [ "ShowHelp" ]
    | Run(CompareFiles(source, target)) ->
        [ "CompareFiles"; $"source : {describe source}"; $"target : {describe target}" ]
    | Run(CompareNeighbours(source, targets)) ->
        "CompareNeighbours"
        :: $"source : {describe source}"
        :: (NonEmptyList.toList targets
            |> List.map (fun target -> $"target : {describe target}"))
    | Run(ListKeys source) -> [ "ListKeys"; $"source : {describe source}" ]

let printInvocation show indent (invocation: Invocation) =
    let innerPrint () =
        printType show indent "Invocation"

        match describeCommand invocation.command with
        | name :: details ->
            printWithOptionName show (mid :: indent) ConsoleColor.White "command" print name

            details
            |> List.iter (fun detail -> print show (EmptyChild :: mid :: indent) ConsoleColor.Gray true detail)
        | [] -> ()

        let convention =
            invocation.options.convention
            |> Option.map NameChanger.conventionName
            |> Option.defaultValue "None"

        printWithOptionName show (mid :: indent) ConsoleColor.White "strict" printBool invocation.options.strict
        printWithOptionName show (mid :: indent) ConsoleColor.White "verbose" printBool invocation.options.verbose
        printWithOptionName show (mid :: indent) ConsoleColor.White "autoFill" printBool invocation.options.autoFill

        let output =
            invocation.options.output
            |> Option.map (fun directory -> directory.Path)
            |> Option.defaultValue "None"

        printWithOptionName show (mid :: indent) ConsoleColor.White "output" print output
        printWithOptionName show (last :: indent) ConsoleColor.White "checkConvention" print convention

    innerPrint |> showPrint show
