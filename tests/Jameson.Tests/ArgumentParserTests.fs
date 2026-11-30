module ArgumentParserTests

open Expecto
open ArgumentParser
open JamesonOption
open JamesonResults
open JamesonResult

let private defaultOption: JamesonOption.t =
    {
        runnerType = NoRunner
        writeToFile = None
        strict = false
        verbose = false
        help = false
        autoFill = false
        checkConvention = NoConvention
    }

let private parsesTo name (args: string array) expected =
    test name { Expect.equal (parse args) expected name }

[<Tests>]
let tests =
    testList
        "ArgumentParser"
        [
            parsesTo "Test_Parse_None" [||] (Ok defaultOption)
            parsesTo "Test_Parse_Strict" [| "--s" |] (Ok { defaultOption with strict = true })
            parsesTo "Test_Parse_Verbose" [| "--v" |] (Ok { defaultOption with verbose = true })
            parsesTo "Test_Parse_Help" [| "--h" |] (Ok { defaultOption with help = true })
            parsesTo "Test_Parse_AutoFill" [| "--f" |] (Ok { defaultOption with autoFill = true })
            parsesTo
                "Test_Parse_CheckConvention_Camel"
                [| "-c"; "camel" |]
                (Ok
                    { defaultOption with
                        checkConvention = HeadCharConventionType CamelCase
                    })
            parsesTo
                "Test_Parse_CheckConvention_Pascal"
                [| "-c"; "pascal" |]
                (Ok
                    { defaultOption with
                        checkConvention = HeadCharConventionType PascalCase
                    })
            parsesTo
                "Test_Parse_CheckConvention_Upper"
                [| "-c"; "upper" |]
                (Ok
                    { defaultOption with
                        checkConvention = SimpleConventionType UpperCase
                    })
            parsesTo
                "Test_Parse_CheckConvention_Lower"
                [| "-c"; "lower" |]
                (Ok
                    { defaultOption with
                        checkConvention = SimpleConventionType LowerCase
                    })
            parsesTo
                "Test_Parse_CheckConvention_Snake"
                [| "-c"; "snake" |]
                (Ok
                    { defaultOption with
                        checkConvention = ComplexConventionType SnakeCase
                    })
            parsesTo
                "Test_Parse_CheckConvention_insufficient_argument"
                [| "-c" |]
                (Error [ JamesonFail.Default MISSING_CHECK_CONVENTION_TYPE ])
            parsesTo
                "Test_Parse_CheckConvention_invalid_argument"
                [| "-c"; "" |]
                (Error [ JamesonFail.Default(INVALID_CHECK_CONVENTION_TYPE "") ])
            test "Test_Parse_MissingFile" {
                match parse [| "-t"; "does-not-exist.json"; "also-missing.json" |] with
                | Error fails ->
                    Expect.equal
                        (fails |> List.map (fun f -> f.result))
                        [ FILE_NOT_FOUND "does-not-exist.json"; FILE_NOT_FOUND "also-missing.json" ]
                        "both missing files are reported"
                | Ok _ -> failtest "missing files must not parse"
            }
            test "Test_Parse_General_MissingFile_ReportedOnce" {
                Expect.equal
                    (parse [| "-g"; "does-not-exist.json" |])
                    (Error [ JamesonFail.Default(FILE_NOT_FOUND "does-not-exist.json") ])
                    "a single error for a single path"
            }
        ]
