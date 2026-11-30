module PipeLine

open JamesonOption.JamesonOption
open JamesonResult
open JamesonResults
open Printer
open PrinterType
open Diff

let Flow jamesonOptionR : Result<JamesonResult, list<JamesonFail.t>> =
    match jamesonOptionR with
    | Ok jamesonOption ->
        printJamesonOption jamesonOption.verbose [ NoneChild ] jamesonOption

        if jamesonOption.help then
            Ok <| Help.help ()
        else
            match Runner.run jamesonOption with
            | Ok(Compared diffResultsList) ->
                diffResultsList
                |> List.iter (fun diffResults ->
                    printDiffFile true [] diffResults.originFile
                    diffResults.compareeFiles |> List.iter (printDiffFile true []))

                if diffResultsList |> List.exists DiffResults.hasDifference then
                    Ok DIFFERENT_NON_STRICT
                else
                    Ok GOOD
            | Ok(KeyList(file, keySet)) ->
                printKeyList true [] file keySet
                Ok GOOD
            | Error jamesonResults -> Error jamesonResults
    | Error jamesonResults -> Error jamesonResults
