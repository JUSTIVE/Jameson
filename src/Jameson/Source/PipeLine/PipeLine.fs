module PipeLine

open Railway
open Diff
open Errors
open Invocation
open Printer
open PrinterType

let private report (output: RunOutput) =
    match output with
    | Compared comparisons ->
        comparisons
        |> List.iter (fun comparison -> DiffResults.files comparison.diff |> List.iter (printDiffFile true []))
    | KeyList loaded -> printKeyList true [] loaded.file loaded.keys

/// export (-o, --f) and verdict (--s, -c) of a computed output. Exports happen even when the verdict
/// fails, and the failures of both are reported together.
let private judgeAndExport (options: RunOptions) (output: RunOutput) : JamesonResult<JamesonSuccess> =
    let verdict = Verdict.evaluate options output
    let exported = Export.run options output

    // Failures print their own diffs, so the plain report is only for a passing verdict.
    if Result.isOk verdict then
        report output

    exported |> Result.iter (List.iter (printWrittenFile true []))
    Result.zip verdict exported |> Result.map fst

/// compute -> export -> verdict
let private runCommand (options: RunOptions) (command: RunCommand) : JamesonResult<JamesonSuccess> =
    Runner.run command |> Result.bind (judgeAndExport options)

let Flow (arguments: string array) : JamesonResult<JamesonSuccess> =
    let invocation = ArgumentParser.parse arguments

    match invocation with
    | Error errors when List.contains JamesonError.NoArgument errors -> Help.help () |> ignore
    | _ -> ()

    result {
        let! invocation = invocation
        printInvocation invocation.options.verbose [ NoneChild ] invocation

        match invocation.command with
        | ShowHelp -> return Help.help ()
        | Run command -> return! runCommand invocation.options command
    }
