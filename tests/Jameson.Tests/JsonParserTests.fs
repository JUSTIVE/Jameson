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
                let entry =
                    FileType.KeySet.entries (keysOf """{"a": {"b:c": 1}}""") |> List.exactlyOne

                Expect.equal entry.Segments [ "a"; "b:c" ] ""
                Expect.equal entry.path ":a:b\\:c" "':' inside a key is escaped"
            }
            test "escaped property names are decoded" {
                Expect.equal (pathsOf """{"a\u0062": {"\u00e9": 1}}""") (set [ ":ab:é" ]) ""
            }
            test "comments, trailing commas and duplicate keys" {
                Expect.equal (pathsOf """{"a": 1, /* note */ "b": [1, 2,], "a": 2,}""") (set [ ":a"; ":b" ]) ""
            }
            test "a primitive root is the empty path" { Expect.equal (pathsOf "42") (set [ "" ]) "" }
            test "invalid json is an error value" {
                match FileType.KeySet.parse (System.ReadOnlyMemory(System.Text.Encoding.UTF8.GetBytes "{\"a\":")) with
                | Error _ -> ()
                | Ok keys -> failtest $"parsed {keys.Count} keys"
            }
            test "keys containing ':' do not collide with nested paths" {
                Expect.notEqual (paths """{"a:b": 1}""") (paths """{"a": {"b": 1}}""") ""
            }
        ]
