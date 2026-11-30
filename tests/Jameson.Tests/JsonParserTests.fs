module JsonParserTests

open Expecto
open TestFiles

let private paths = pathsOf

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
            test "array elements share their parent's path and are counted once" {
                Expect.equal (keysOf """{"a": ["x", "y", "z"]}""").Count 1 ""
            }
            test "segments are kept from root to leaf" {
                let entry = (keysOf """{"a": {"b:c": 1}}""").Entries |> Seq.exactlyOne
                Expect.equal entry.Segments [ "a"; "b:c" ] ""
                Expect.equal entry.path ":a:b\\:c" "':' inside a key is escaped"
            }
            test "keys containing ':' do not collide with nested paths" {
                Expect.notEqual (paths """{"a:b": 1}""") (paths """{"a": {"b": 1}}""") ""
            }
        ]
