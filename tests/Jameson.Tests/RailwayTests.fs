module RailwayTests

open Expecto
open Railway

[<Tests>]
let tests =
    testList
        "Railway"
        [
            test "and! collects the errors of every failing source" {
                let combined =
                    result {
                        let! a = Error [ "a" ]
                        and! b = Ok 2
                        and! c = Error [ "c" ]
                        return a + b + c
                    }

                Expect.equal combined (Error [ "a"; "c" ]) ""
            }

            test "let! stops at the first failure" {
                let mutable reached = false

                let combined =
                    result {
                        let! _ = Error [ "first" ]
                        reached <- true
                        return ()
                    }

                Expect.equal combined (Error [ "first" ]) ""
                Expect.isFalse reached "later steps don't run"
            }

            test "traverse keeps order and every error" {
                let check x = if x % 2 = 0 then Ok x else Error [ x ]
                Expect.equal (Result.traverse check [ 2; 4 ]) (Ok [ 2; 4 ]) "all ok"
                Expect.equal (Result.traverse check [ 1; 2; 3 ]) (Error [ 1; 3 ]) "errors collected"
            }
        ]
