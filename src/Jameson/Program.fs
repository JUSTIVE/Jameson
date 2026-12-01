open Errors
open Printer
open PrinterType
open PrinterUtil

[<EntryPoint>]
let main (argv: string[]) : int =
    withBufferedOutput (fun () ->
        // Every anticipated failure is already a `JamesonError` value; this only guards against the unanticipated.
        let outcome =
            try
                PipeLine.Flow argv
            with ex ->
                Error [ JamesonError.Unexpected ex.Message ]

        match outcome with
        | Ok success -> printJamesonResult true [ NoneChild ] success
        | Error errors -> printJamesonFails true [ NoneChild ] errors)
