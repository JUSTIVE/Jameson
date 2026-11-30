module TargetRunnerTests

open System.IO
open Expecto
open ArgumentParser
open JamesonOption

let private exampleDir = Path.Combine(__SOURCE_DIRECTORY__, "..", "..", "example")

let private runExample name =
    let file lang =
        Path.Combine(exampleDir, name, $"{lang}.json")

    match parse [| "-t"; file "ko"; file "en" |] with
    | Ok option ->
        match option.runnerType with
        | TargetRunnerOption targetOption -> TargetRunner.run option targetOption
        | other -> failtest $"unexpected runner type: %A{other}"
    | Error e -> failtest $"argument parsing failed: %A{e}"

[<Tests>]
let tests =
    testList
        "TargetRunner"
        [
            test "identical key sets are reported as same" {
                for example in [ "Good"; "GoodNested" ] do
                    Expect.isOk (runExample example) $"{example} should have matching keys"
            }

            test "missing and extra keys are reported per file" {
                match runExample "Wrong" with
                | Ok _ -> failtest "Wrong example should differ"
                | Error fails ->
                    Expect.hasLength fails 2 "both directions should report a difference"

                    let changedPaths =
                        fails
                        |> List.collect (fun f ->
                            match f.reason with
                            | Some(Diff.Different(_, lines)) ->
                                lines
                                |> List.choose (function
                                    | Diff.Changed(Diff.Added l)
                                    | Diff.Changed(Diff.Removed l) -> Some l.path
                                    | Diff.NotChanged _ -> None)
                            | _ -> [])
                        |> Set.ofList

                    Expect.equal
                        changedPaths
                        (set [ ":nested:key"; ":newKey"; ":newKey2"; ":nested:key2" ])
                        "changed key paths"
            }
        ]
