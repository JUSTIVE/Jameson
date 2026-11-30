module ExportTests

open System.IO
open Expecto
open System.Text.Json.Nodes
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

let private paths (node: JsonNode | null) = pathsOf (JsonWriter.toText node)

let private parse (json: string) : JsonNode | null = JsonNode.Parse json

let private valueOf<'a> (node: JsonNode | null) : 'a =
    match node with
    | null -> failtest "unexpected null"
    | node -> node.GetValue<'a>()

let private wrongOutput () =
    match Runner.run (CompareFiles(exampleFile "Wrong" "ko", exampleFile "Wrong" "en")) with
    | Ok output -> output
    | Error e -> failtest $"%A{e}"

let private withCopyOf (example: string) (action: string -> unit) =
    let directory = Directory.CreateTempSubdirectory("jameson-export-")

    try
        for file in Directory.GetFiles(Path.Combine(exampleDir, example)) do
            File.Copy(file, Path.Combine(directory.FullName, Path.GetFileName file))

        action directory.FullName
    finally
        directory.Delete(true)

[<Tests>]
let tests =
    testList
        "Export"
        [
            test "fill adds missing keys with their value and keeps existing ones" {
                let mine = parse """{"a": "mine", "n": {"x": 1}, "arr": [], "objs": [{"p": 1}]}"""

                let theirs =
                    parse """{"a": "theirs", "b": "new", "n": {"y": 2}, "arr": ["v"], "objs": [{"q": 2}]}"""

                let filled = Export.fill mine theirs

                let expected =
                    parse
                        """{"a": "mine", "n": {"x": 1, "y": 2}, "arr": ["v"], "objs": [{"p": 1, "q": 2}], "b": "new"}"""

                Expect.isTrue (JsonNode.DeepEquals(filled, expected)) $"filled: {JsonWriter.toText filled}"

                Expect.isTrue
                    (JsonNode.DeepEquals(mine, parse """{"a": "mine", "n": {"x": 1}, "arr": [], "objs": [{"p": 1}]}"""))
                    "inputs untouched"

                Expect.isTrue (Set.isSubset (paths theirs) (paths filled)) "every key of theirs exists after filling"
            }

            test "diff document lists missing keys per side" {
                match wrongOutput () with
                | Compared [ comparison ] ->
                    let document = Export.diffDocument comparison

                    let strings (name: string) =
                        match document.[name] with
                        | :? JsonArray as items -> items |> Seq.map valueOf<string> |> List.ofSeq
                        | other -> failtest $"%A{other}"

                    Expect.equal (Export.diffFileName comparison) "ko_vs_en.diff.json" ""
                    Expect.isFalse (valueOf<bool> document.["same"]) ""
                    Expect.equal (strings "missingInTarget") [ ":nested:key"; ":newKey"; ":newKey2" ] ""
                    Expect.equal (strings "missingInSource") [ ":nested:key2" ] ""
                | other -> failtest $"%A{other}"
            }

            test "-o and --f write files that make both sides identical" {
                withCopyOf "Wrong" (fun directory ->
                    let file name =
                        match FileType.JsonFile.parse (Path.Combine(directory, name)) with
                        | Ok file -> file
                        | Error e -> failtest $"%A{e}"

                    let outputDirectory =
                        match FileType.OutputDirectory.parse (Path.Combine(directory, "out")) with
                        | Ok dir -> dir
                        | Error e -> failtest $"%A{e}"

                    let options =
                        { defaultOptions with
                            output = Some outputDirectory
                            autoFill = true
                        }

                    let output =
                        match Runner.run (CompareFiles(file "ko.json", file "en.json")) with
                        | Ok output -> output
                        | Error e -> failtest $"%A{e}"

                    match Export.run options output with
                    | Ok written ->
                        Expect.equal
                            (written |> List.map Path.GetFileName |> Set.ofList)
                            (set [ "ko_vs_en.diff.json"; "ko.filled.json"; "en.filled.json" ])
                            "written files"
                    | Error e -> failtest $"%A{e}"

                    let filled name =
                        parse (File.ReadAllText(Path.Combine(directory, name)))

                    Expect.equal (paths (filled "ko.filled.json")) (paths (filled "en.filled.json")) "same keys"

                    Expect.stringContains
                        (File.ReadAllText(Path.Combine(directory, "ko.filled.json")))
                        "밸류"
                        "unicode kept"

                    match FileType.JsonFile.neighbours (file "ko.json") with
                    | Ok neighbours ->
                        Expect.equal
                            (neighbours |> List.map (fun f -> f.Name))
                            [ "en.json" ]
                            "generated files are not neighbours"
                    | Error e -> failtest $"%A{e}")
            }

            test "write failures come back as values" {
                withCopyOf "Good" (fun directory ->
                    // A file where the output directory should be makes CreateDirectory fail.
                    let blocker = Path.Combine(directory, "blocked")
                    File.WriteAllText(blocker, "")

                    let output =
                        match FileType.OutputDirectory.parse (Path.Combine(blocker, "out")) with
                        | Ok dir -> dir
                        | Error e -> failtest $"%A{e}"

                    match
                        Export.run
                            { defaultOptions with
                                output = Some output
                            }
                            (wrongOutput ())
                    with
                    | Error [ JamesonError.FileWriteFailed _ ] -> ()
                    | other -> failtest $"unexpected: %A{other}")
            }
        ]
