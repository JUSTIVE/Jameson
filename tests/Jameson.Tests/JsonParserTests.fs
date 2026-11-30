module JsonParserTests

open Expecto
open FSharp.Data

let private paths (json: string) =
    JsonParser.parse (JsonValue.Parse json)
    |> Seq.map (fun pseudoJson -> pseudoJson.path)
    |> Set.ofSeq

[<Tests>]
let tests =
    testList
        "JsonParser"
        [
            test "nested records produce colon separated paths" {
                Expect.equal (paths """{"a": {"b": 1}, "c": [1, 2]}""") (set [ ":a:b"; ":c" ]) ""
            }
            test "empty object and array still define a key" {
                Expect.equal (paths """{"x": {}, "y": []}""") (set [ ":x"; ":y" ]) ""
            }
            test "keys containing ':' do not collide with nested paths" {
                Expect.notEqual (paths """{"a:b": 1}""") (paths """{"a": {"b": 1}}""") ""
            }
        ]
