module ErrorTests

open Expecto
open Errors
open TestFiles

let private exitCodeOf (args: string array) =
    match PipeLine.Flow args with
    | Ok success -> JamesonSuccess.errorCode success
    | Error errors -> errors |> List.map JamesonError.errorCode |> List.max

[<Tests>]
let tests =
    testList
        "Exit codes"
        [
            test "each failure category has its own exit code" {
                Expect.equal (exitCodeOf [| "-t"; examplePath "Good" "ko"; examplePath "Good" "en" |]) 0 "same keys"

                Expect.equal
                    (exitCodeOf [| "-t"; examplePath "Wrong" "ko"; examplePath "Wrong" "en" |])
                    0
                    "different, non-strict"

                Expect.equal
                    (exitCodeOf [| "-t"; examplePath "Wrong" "ko"; examplePath "Wrong" "en"; "--s" |])
                    1
                    "different, strict"

                Expect.equal
                    (exitCodeOf [| "-t"; examplePath "Good" "ko"; examplePath "Good" "en"; "-c"; "snake" |])
                    1
                    "convention violation"

                Expect.equal (exitCodeOf [| "-x" |]) 2 "unknown option"
                Expect.equal (exitCodeOf [| "--s" |]) 2 "missing command"
                Expect.equal (exitCodeOf [| "-t"; "missing.json"; examplePath "Good" "en" |]) 3 "missing file"
            }

            test "unexpected errors use 70" {
                Expect.equal (JamesonError.errorCode (JamesonError.Unexpected "bug")) 70 ""
            }
        ]
