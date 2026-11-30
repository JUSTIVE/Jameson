module PipeLine

open Railway
open Diff
open Errors
open Invocation
open Printer
open PrinterType

/// Print what a successful run produced and classify it.
let private report (output: RunOutput) : JamesonSuccess =
    match output with
    | Compared diffResultsList ->
        diffResultsList
        |> List.iter (fun diffResults -> DiffResults.files diffResults |> List.iter (printDiffFile true []))

        if diffResultsList |> List.exists DiffResults.hasDifference then
            JamesonSuccess.DifferentKeys
        else
            JamesonSuccess.AllSame
    | KeyList(file, keys) ->
        printKeyList true [] file keys
        JamesonSuccess.KeysListed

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
        | Run command ->
            let! output = Runner.run invocation.options command
            return report output
    }
