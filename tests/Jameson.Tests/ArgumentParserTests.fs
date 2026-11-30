module ArgumentParserTests

open Expecto
open Railway
open Errors
open Invocation
open ArgumentParser
open TestFiles

let private defaultOptions: RunOptions =
    {
        strict = false
        verbose = false
        convention = None
        output = None
        autoFill = false
    }

let private compareGood =
    [| "-t"; examplePath "Good" "ko"; examplePath "Good" "en" |]

let private compareGoodCommand =
    Run(CompareFiles(exampleFile "Good" "ko", exampleFile "Good" "en"))

let private parsesTo name (args: string array) expected =
    test name { Expect.equal (parse args) expected name }

let private optionsOf (args: string array) =
    parse (Array.append compareGood args)
    |> Result.map (fun invocation -> invocation.options)

[<Tests>]
let tests =
    testList
        "ArgumentParser"
        [
            parsesTo "no argument" [||] (Error [ JamesonError.NoArgument ])
            parsesTo "flags without a command" [| "--s" |] (Error [ JamesonError.MissingCommand ])
            parsesTo
                "help needs no command"
                [| "--h"; "--s" |]
                (Ok
                    {
                        command = ShowHelp
                        options = { defaultOptions with strict = true }
                    })
            parsesTo
                "compare two files"
                compareGood
                (Ok
                    {
                        command = compareGoodCommand
                        options = defaultOptions
                    })

            test "boolean flags" {
                Expect.equal (optionsOf [| "--s" |]) (Ok { defaultOptions with strict = true }) "--s"
                Expect.equal (optionsOf [| "--v" |]) (Ok { defaultOptions with verbose = true }) "--v"
            }

            test "check conventions" {
                for value, convention in
                    [
                        "camel", HeadCharConventionType CamelCase
                        "Pascal", HeadCharConventionType PascalCase
                        "upper", SimpleConventionType UpperCase
                        "lower", SimpleConventionType LowerCase
                        "snake", ComplexConventionType SnakeCase
                    ] do
                    Expect.equal
                        (optionsOf [| "-c"; value |])
                        (Ok
                            { defaultOptions with
                                convention = Some convention
                            })
                        value
            }

            parsesTo "missing convention" [| "-c" |] (Error [ JamesonError.MissingCheckConventionType ])
            parsesTo "invalid convention" [| "-c"; "" |] (Error [ JamesonError.InvalidCheckConventionType "" ])
            parsesTo "unknown option" [| "-x" |] (Error [ JamesonError.InvalidArgument "-x" ])
            parsesTo "insufficient paths" [| "-t"; "a.json" |] (Error [ JamesonError.InsufficientPathArgument ])
            test "-o and --f" {
                match optionsOf [| "-o"; "out"; "--f" |] with
                | Ok options ->
                    Expect.isTrue options.autoFill "--f"

                    Expect.equal
                        (options.output |> Option.map (fun d -> d.Path))
                        (Some(System.IO.Path.GetFullPath "out"))
                        "-o"
                | Error e -> failtest $"%A{e}"
            }

            parsesTo "-o needs a directory" [| "-o" |] (Error [ JamesonError.InsufficientPathArgument ])

            parsesTo
                "-o must not be an existing file"
                (Array.append compareGood [| "-o"; examplePath "Good" "en" |])
                (Error [ JamesonError.InvalidPathType(examplePath "Good" "en") ])

            parsesTo
                "-o and --f don't apply to -w"
                [| "-w"; examplePath "Good" "en"; "-o"; "out"; "--f" |]
                (Error
                    [
                        JamesonError.OptionNotApplicable("-o", "-w")
                        JamesonError.OptionNotApplicable("--f", "-w")
                    ])

            parsesTo
                "two commands"
                (Array.append compareGood [| "-w"; examplePath "Good" "en" |])
                (Error [ JamesonError.MultipleCommands ])

            parsesTo
                "every missing file is reported (applicative)"
                [| "-t"; "missing-a.json"; "missing-b.json" |]
                (Error
                    [
                        JamesonError.FileNotFound "missing-a.json"
                        JamesonError.FileNotFound "missing-b.json"
                    ])

            parsesTo
                "a directory is not a file"
                [| "-w"; exampleDir |]
                (Error [ JamesonError.InvalidPathType exampleDir ])

            parsesTo
                "-g finds the neighbouring json files"
                [| "-g"; examplePath "Good" "en" |]
                (Ok
                    {
                        command =
                            Run(
                                CompareNeighbours(
                                    exampleFile "Good" "en",
                                    {
                                        Head = exampleFile "Good" "ko"
                                        Tail = []
                                    }
                                )
                            )
                        options = defaultOptions
                    })

            test "-g without neighbours" {
                withTempJson "{}" (fun path ->
                    Expect.equal (parse [| "-g"; path |]) (Error [ JamesonError.NoCompareTarget path ]) "")
            }
        ]
