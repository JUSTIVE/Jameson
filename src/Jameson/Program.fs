open System
open Help
open Printer
open ArgumentParser
open PrinterType
open PipeLine

[<EntryPoint>]
let main (argv: string[]) : int =
    match Array.toList argv with
    | [] ->
        // Missing arguments is a usage error: show help, then exit non-zero (explicit `--h` exits 0).
        help () |> ignore
        printJamesonResult true [ NoneChild ] JamesonResults.NO_ARGUMENT
    | _ ->
        match Flow <| parse argv with
        | Ok goodResult -> printJamesonResult true [ NoneChild ] goodResult
        | Error failedResults -> printJamesonFails true [ NoneChild ] failedResults
