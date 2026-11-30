module TargetRunnerTests

open System.IO
open Expecto
open ArgumentParser
open JamesonOption
open JamesonResult
open JamesonResults
open Diff

let private exampleDir = Path.Combine(__SOURCE_DIRECTORY__, "..", "..", "example")

let private exampleFile name lang =
    Path.Combine(exampleDir, name, $"{lang}.json")

let private run (args: string array) =
    match parse args with
    | Ok option -> Runner.run option
    | Error e -> failtest $"argument parsing failed: %A{e}"

let private compareExample name (extra: string array) =
    run (Array.append [| "-t"; exampleFile name "ko"; exampleFile name "en" |] extra)

let private withTempJson (content: string) (action: string -> unit) =
    let path = Path.ChangeExtension(Path.GetTempFileName(), ".json")
    File.WriteAllText(path, content)

    try
        action path
    finally
        File.Delete path

let private changedKeys (diffFile: DiffFile) =
    match diffFile with
    | Different(file, lines) ->
        lines
        |> List.choose (function
            | Changed(Added l)
            | Changed(Removed l) -> Some(file.filename, l.path)
            | NotChanged _ -> None)
    | Same _ -> []

[<Tests>]
let tests =
    testList
        "Runner"
        [
            test "identical key sets are reported as same" {
                for example in [ "Good"; "GoodNested" ] do
                    match compareExample example [||] with
                    | Ok(Compared [ diffResults ]) ->
                        Expect.isFalse (DiffResults.hasDifference diffResults) $"{example} should match"
                    | other -> failtest $"unexpected result: %A{other}"
            }

            test "differences succeed without --s and each key is attributed to the file that has it" {
                match compareExample "Wrong" [||] with
                | Ok(Compared [ diffResults ]) ->
                    let keys =
                        diffResults.originFile :: diffResults.compareeFiles
                        |> List.collect changedKeys
                        |> Set.ofList

                    Expect.equal
                        keys
                        (set
                            [
                                "ko.json", ":nested:key"
                                "ko.json", ":newKey"
                                "ko.json", ":newKey2"
                                "en.json", ":nested:key2"
                            ])
                        "changed keys per file"
                | other -> failtest $"unexpected result: %A{other}"
            }

            test "differences fail with --s" {
                match compareExample "Wrong" [| "--s" |] with
                | Error fails ->
                    Expect.hasLength fails 2 "both directions are reported"
                    Expect.all fails (fun f -> f.result = NOT_SAME) "all failures are NOT_SAME"
                | other -> failtest $"unexpected result: %A{other}"
            }

            test "malformed json is reported instead of crashing" {
                withTempJson """{"a":""" (fun bad ->
                    match run [| "-t"; bad; exampleFile "Good" "en" |] with
                    | Error [ fail ] -> Expect.stringStarts fail.result.message $"invalid json : {bad}" ""
                    | other -> failtest $"unexpected result: %A{other}")
            }

            test "-c reports keys that break the convention" {
                match compareExample "Good" [| "-c"; "snake" |] with
                | Error fails ->
                    Expect.equal
                        (fails |> List.map (fun f -> f.result))
                        [
                            CONVENTION_VIOLATION "Snake Case" "ko.json" [ ":nestedArray:nestedKey" ]
                            CONVENTION_VIOLATION "Snake Case" "en.json" [ ":nestedArray:nestedKey" ]
                        ]
                        ""
                | other -> failtest $"unexpected result: %A{other}"

                Expect.isOk (compareExample "Good" [| "-c"; "camel" |]) "Good example is camelCase"
            }

            test "-g compares with every neighbouring json file" {
                match run [| "-g"; exampleFile "Good" "en" |] with
                | Ok(Compared [ diffResults ]) ->
                    match diffResults.compareeFiles with
                    | [ Same file ] -> Expect.equal file.filename "ko.json" ""
                    | other -> failtest $"unexpected comparee: %A{other}"
                | other -> failtest $"unexpected result: %A{other}"
            }

            test "-w lists all keys" {
                match run [| "-w"; exampleFile "GoodNested" "en" |] with
                | Ok(KeyList(file, keys)) ->
                    Expect.equal file.filename "en.json" ""
                    Expect.equal (keys |> Seq.map (fun k -> k.path) |> List.ofSeq) [ ":nested:key" ] ""
                | other -> failtest $"unexpected result: %A{other}"
            }
        ]
