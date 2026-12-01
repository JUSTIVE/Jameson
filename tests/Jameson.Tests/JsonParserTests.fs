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
            test "malformed documents are rejected" {
                for text in
                    [
                        ""
                        "{"
                        "[1,,2]"
                        "[,]"
                        "{\"a\" 1}"
                        "{\"a\":1}}"
                        "{} {}"
                        "01"
                        "1."
                        "-"
                        "tru"
                        "nul"
                        "\"\\x\""
                        "\"\\u12G4\""
                        "\"a\tb\""
                        "\"open"
                        "/* open"
                        "{'a': 1}"
                    ] do
                    match FileType.KeySet.parse (System.ReadOnlyMemory(System.Text.Encoding.UTF8.GetBytes text)) with
                    | Error _ -> ()
                    | Ok keys -> failtest $"accepted {text} with {keys.Count} keys"
            }
            test "the error says where the document stops being json" {
                match
                    FileType.KeySet.parse (System.ReadOnlyMemory(System.Text.Encoding.UTF8.GetBytes "{\n  \"a\": x\n}"))
                with
                | Error reason -> Expect.stringContains reason "line 2, column 8" reason
                | Ok _ -> failtest "accepted invalid json"
            }
            test "numbers, literals and line comments are values" {
                Expect.equal
                    (pathsOf "// head\n{\"a\": -0.5e+3, \"b\": true, \"c\": null, \"d\": 0 // tail\n}")
                    (set [ ":a"; ":b"; ":c"; ":d" ])
                    ""
            }
            test "nesting deeper than 64 levels is fine" {
                let depth = 200
                let text = String.replicate depth "{\"k\":" + "1" + String.replicate depth "}"
                Expect.equal (keysOf text).Count 1 ""
            }
            test "strings, escapes and numbers can straddle 64-byte blocks" {
                for padding in 0..70 do
                    let pad = String.replicate padding " "

                    let text =
                        "{"
                        + pad
                        + "\"k\\\\\\\"ey\": \""
                        + pad
                        + "v\\\\\", \"n\":"
                        + pad
                        + "-12.5e3, \"t\": true}"

                    Expect.equal (pathsOf text) (set [ ":k\\\\\"ey"; ":n"; ":t" ]) $"padding {padding}"
            }
            test "a quote inside a comment does not confuse the string tracking" {
                Expect.equal (pathsOf "{\"a\": 1, // don't \"\n \"b\": 2}") (set [ ":a"; ":b" ]) ""
            }
            test "an error past the first block reports its position" {
                let text = "{\"a\": [" + String.replicate 100 "1, " + "x]}"

                match FileType.KeySet.parse (System.ReadOnlyMemory(System.Text.Encoding.UTF8.GetBytes text)) with
                | Error reason -> Expect.stringContains reason "column 308" reason
                | Ok _ -> failtest "accepted invalid json"
            }
            test "large key sets come back in exact ordinal order (parallel sort)" {
                let random = System.Random 7
                let alphabet = "aAzZ09_-.:!~ 한글é"

                let name () =
                    System.String(Array.init (random.Next(1, 8)) (fun _ -> alphabet.[random.Next alphabet.Length]))

                let entries =
                    [ for i in 0..39999 -> $"\"{name ()}{i}\": {{\"{name ()}\": {i}}}" ]
                    |> String.concat ","

                let paths = FileType.KeySet.sortedPaths (keysOf ("{" + entries + "}"))

                let expected =
                    paths
                    |> List.toArray
                    |> Array.sortWith (fun a b -> System.String.CompareOrdinal(a, b))

                Expect.equal paths.Length 40000 "every key"
                Expect.sequenceEqual paths expected "ordinal order"
            }
            test "segment order matters" {
                Expect.notEqual (keysOf """{"a": {"b": 1}}""") (keysOf """{"b": {"a": 1}}""") ""
            }
            test "keys containing ':' do not collide with nested paths" {
                Expect.notEqual (paths """{"a:b": 1}""") (paths """{"a": {"b": 1}}""") ""
            }
        ]
