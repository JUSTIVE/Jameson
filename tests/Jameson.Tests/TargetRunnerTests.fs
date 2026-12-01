module TargetRunnerTests

open Expecto
open Railway
open Diff
open Errors
open Invocation
open TestFiles

let private defaultOptions: RunOptions =
    {
        strict = false
        verbose = false
        convention = None
        output = None
        autoFill = false
    }

let private compareExample name =
    Runner.run (CompareFiles(exampleFile name "ko", exampleFile name "en"))

let private diffsOf output =
    match output with
    | Ok(Compared comparisons) -> comparisons |> List.map (fun c -> c.diff)
    | other -> failtest $"unexpected result: %A{other}"

let private judgeExample name options =
    compareExample name |> Result.bind (Verdict.evaluate options)

let private changedKeys (diffFile: DiffFile) =
    match diffFile with
    | Different(file, lines) ->
        lines
        |> List.choose (function
            | Added l
            | Removed l -> Some(file.Name, l.path))
    | Same _ -> []

[<Tests>]
let tests =
    testList
        "Runner"
        [
            test "identical key sets are reported as same" {
                for example in [ "Good"; "GoodNested" ] do
                    match diffsOf (compareExample example) with
                    | [ diffResults ] ->
                        Expect.isFalse (DiffResults.hasDifference diffResults) $"{example} should match"
                    | other -> failtest $"unexpected diffs: %A{other}"

                    Expect.equal (judgeExample example defaultOptions) (Ok JamesonSuccess.AllSame) example
            }

            test "differences succeed without --s and each key is attributed to the file that has it" {
                Expect.equal (judgeExample "Wrong" defaultOptions) (Ok JamesonSuccess.DifferentKeys) "non-strict passes"

                match diffsOf (compareExample "Wrong") with
                | [ diffResults ] ->
                    Expect.equal
                        (DiffResults.files diffResults |> List.collect changedKeys |> Set.ofList)
                        (set
                            [
                                "ko.json", ":nested:key"
                                "ko.json", ":newKey"
                                "ko.json", ":newKey2"
                                "en.json", ":nested:key2"
                            ])
                        "changed keys per file"
                | other -> failtest $"unexpected diffs: %A{other}"
            }

            test "differences fail with --s" {
                match judgeExample "Wrong" { defaultOptions with strict = true } with
                | Error errors ->
                    Expect.hasLength errors 2 "both directions are reported"

                    Expect.all
                        errors
                        (function
                        | JamesonError.NotSame(Different _) -> true
                        | _ -> false)
                        "all failures are NotSame with a diff"
                | other -> failtest $"unexpected result: %A{other}"
            }

            test "a large file (over 1 MB, with a BOM) loads every key" {
                let entries =
                    [ for i in 0..39999 -> $"\"key{i}\": \"value {i} 값 {i}\"" ] |> String.concat ","

                let text = "\uFEFF{" + entries + ", \"tail\": [1, {\"x\": {}}]}"
                Expect.isGreaterThan (System.Text.Encoding.UTF8.GetByteCount text) (1 <<< 20) "over 1 MB"

                withTempJson text (fun path ->
                    let file =
                        match FileType.JsonFile.parse path with
                        | Ok file -> file
                        | Error e -> failtest $"%A{e}"

                    match JsonLoader.load file with
                    | Ok loaded ->
                        Expect.equal loaded.keys.Count 40002 "every key, BOM skipped"
                        Expect.equal loaded.content.Span.[0] (byte '{') "content starts after the BOM"

                        Expect.contains (FileType.KeySet.sortedPaths loaded.keys) ":tail:x" "nested key after the bulk"
                    | Error e -> failtest $"%A{e}")
            }

            test "malformed json becomes an InvalidJson value" {
                withTempJson """{"a":""" (fun bad ->
                    let badFile =
                        match FileType.JsonFile.parse bad with
                        | Ok file -> file
                        | Error e -> failtest $"%A{e}"

                    match Runner.run (CompareFiles(badFile, exampleFile "Good" "en")) with
                    | Error [ JamesonError.InvalidJson(path, _) ] -> Expect.equal path badFile.Path ""
                    | other -> failtest $"unexpected result: %A{other}")
            }

            test "-c reports keys that break the convention, together with strict failures" {
                let options =
                    { defaultOptions with
                        strict = true
                        convention = Some(ComplexConventionType SnakeCase)
                    }

                match judgeExample "Wrong" options with
                | Error errors ->
                    let violations =
                        errors
                        |> List.choose (function
                            | JamesonError.ConventionViolation(convention, filename, paths) ->
                                Some(convention, filename, paths)
                            | _ -> None)

                    Expect.equal
                        violations
                        [
                            "Snake Case", "ko.json", [ ":nestedArray:nestedKey"; ":newKey"; ":newKey2" ]
                            "Snake Case", "en.json", [ ":nestedArray:nestedKey" ]
                        ]
                        "convention violations of both files"

                    Expect.hasLength errors 4 "2 NotSame + 2 ConventionViolation, all collected"
                | other -> failtest $"unexpected result: %A{other}"

                Expect.isOk
                    (judgeExample
                        "Good"
                        { defaultOptions with
                            convention = Some(HeadCharConventionType CamelCase)
                        })
                    "Good example is camelCase"
            }

            test "-g compares with every neighbouring json file" {
                let targets =
                    {
                        Head = exampleFile "Good" "ko"
                        Tail = []
                    }

                match diffsOf (Runner.run (CompareNeighbours(exampleFile "Good" "en", targets))) with
                | [ diffResults ] ->
                    match diffResults.compareeFiles with
                    | [ Same file ] -> Expect.equal file.Name "ko.json" ""
                    | other -> failtest $"unexpected comparee: %A{other}"
                | other -> failtest $"unexpected diffs: %A{other}"
            }

            test "-w lists all keys" {
                match Runner.run (ListKeys(exampleFile "GoodNested" "en")) with
                | Ok(KeyList loaded) ->
                    Expect.equal loaded.file.Name "en.json" ""
                    Expect.equal (FileType.KeySet.sortedPaths loaded.keys) [ ":nested:key" ] ""
                | other -> failtest $"unexpected result: %A{other}"
            }

            test "tryIO turns exceptions into values" {
                Expect.equal
                    (JamesonError.tryIO "x" (fun () -> raise (System.IO.FileNotFoundException())))
                    (Error(JamesonError.FileNotFound "x"))
                    "missing file"

                match JamesonError.tryIO "x" (fun () -> raise (System.UnauthorizedAccessException "denied")) with
                | Error(JamesonError.FileAccessFailed("x", "denied")) -> ()
                | other -> failtest $"unexpected: %A{other}"
            }
        ]
