module ScannerFuzzTests

open System
open System.Collections.Generic
open System.Text
open System.Text.Json
open Expecto

/// The key paths System.Text.Json finds, with the same rules as Jameson (object keys joined by ':', array
/// elements share their parent's path, empty containers count). `None` when it rejects the document.
let private reference (bytes: byte[]) : string list option =
    let options =
        JsonDocumentOptions(AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip, MaxDepth = 1000)

    try
        use document = JsonDocument.Parse(ReadOnlyMemory bytes, options)
        let keys = HashSet<string>()

        let rec collect (path: string) (element: JsonElement) =
            match element.ValueKind with
            | JsonValueKind.Object ->
                let mutable any = false

                for property in element.EnumerateObject() do
                    any <- true
                    collect (path + ":" + FileType.KeyEntry.escape property.Name) property.Value

                if not any then
                    keys.Add path |> ignore
            | JsonValueKind.Array ->
                let mutable any = false

                for item in element.EnumerateArray() do
                    any <- true
                    collect path item

                if not any then
                    keys.Add path |> ignore
            | _ -> keys.Add path |> ignore

        collect "" document.RootElement

        keys
        |> Seq.sortWith (fun a b -> String.CompareOrdinal(a, b))
        |> List.ofSeq
        |> Some
    with :? JsonException ->
        None

let private jameson (bytes: byte[]) : string list option =
    match FileType.KeySet.parse (ReadOnlyMemory bytes) with
    | Ok keys -> Some(FileType.KeySet.sortedPaths keys)
    | Error _ -> None

let private seeds =
    [
        """{"a":1,"b":{"c":[1,2,{"d":null}],"e":{}},"f":[], "gA":"x\ny", "h:i":"\\", "j\\k": -0.5e+10}"""
        """[1, 2, {"a": true, "b": false}, [], {}]"""
        "// c\n{ /* x */ \"a\" : [ \"s\", 1e5, -0, 0.1 ], \"b\": { \"c\": { \"d\": \"\\ud83d\\ude00\" } }, }"
        "\"root\""
        "123"
        "true"
        "{}"
        "[]"
        """{"한국어":"값","a":{"b":{"c":[{"d":1},{"d":2,"e":3}]}}}"""
        // Longer than one 64-byte block: strings, escapes and numbers straddle block boundaries.
        "{\""
        + String.replicate 63 "a"
        + "\":\""
        + String.replicate 72 "b"
        + """\\\\\"x\\\\","n":12345678901234567890.5e-3,"k\\\\":{"x\"y":[true,false,null,{"z":[]}],"한국어 키":"값 é \n"}}"""
        "["
        + String.replicate 6 """{"a\\\\":"\\\\\\\"x","bb":[1,{"c":-0.0}],"한":"글"},"""
        + "{}]"
        "{\"x\":"
        + String.replicate 63 " "
        + "123,\"y\":"
        + String.replicate 61 " "
        + "\"z\",\"w\":"
        + String.replicate 60 " "
        + "true}"
        "[" + String.replicate 40 "\"\\\\\\\\\\\\\\\\\\\\\\\"\"," + "0]"
    ]

let private alphabet =
    Encoding.ASCII.GetBytes "{}[]:,\" \n\\/*-+.0123456789eEtrufalsn abcu"

[<Tests>]
let tests =
    testList
        "Scanner fuzz"
        [
            test "every seed is valid json" {
                for seed in seeds do
                    Expect.isSome (reference (Encoding.UTF8.GetBytes seed)) seed
            }

            // Runs on every CI platform, so the x64 (movemask) and ARM (pairwise add) bit packing are both covered.
            test "mutated documents: same verdict and same keys as System.Text.Json" {
                let random = Random 42
                let mismatches = ResizeArray<string>()
                let mutable accepted = 0

                for seed in seeds do
                    let original = Encoding.UTF8.GetBytes seed

                    for _ in 1..2000 do
                        let bytes = ResizeArray original

                        for _ in 1 .. random.Next(0, 4) do
                            match random.Next 3 with
                            | 0 when bytes.Count > 0 -> bytes.RemoveAt(random.Next bytes.Count)
                            | 1 -> bytes.Insert(random.Next(bytes.Count + 1), alphabet.[random.Next alphabet.Length])
                            | _ when bytes.Count > 0 ->
                                bytes.[random.Next bytes.Count] <- alphabet.[random.Next alphabet.Length]
                            | _ -> ()

                        let candidate = bytes.ToArray()

                        // Neither side validates UTF-8 inside strings, so cut multi-byte characters are out of scope.
                        if Unicode.Utf8.IsValid(ReadOnlySpan candidate) then
                            let expected = reference candidate

                            if expected.IsSome then
                                accepted <- accepted + 1

                            if jameson candidate <> expected then
                                mismatches.Add(Encoding.UTF8.GetString candidate)

                Expect.isEmpty (Seq.truncate 5 mismatches) $"{mismatches.Count} mismatches"
                Expect.isGreaterThan accepted 5000 "enough valid documents were generated"
            }
        ]
