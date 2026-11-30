module TestFiles

open System.IO
open Expecto
open FileType

let exampleDir = Path.Combine(__SOURCE_DIRECTORY__, "..", "..", "example")

let examplePath name lang =
    Path.Combine(exampleDir, name, $"{lang}.json")

/// Proven `JsonFile` for an example (the constructor is private, so tests parse like the app does).
let exampleFile name lang =
    match JsonFile.parse (examplePath name lang) with
    | Ok file -> file
    | Error problem -> failtest $"example {name}/{lang} unavailable: %A{problem}"

let withTempJson (content: string) (action: string -> unit) =
    let directory = Directory.CreateTempSubdirectory("jameson-")

    try
        let path = Path.Combine(directory.FullName, "temp.json")
        File.WriteAllText(path, content)
        action path
    finally
        directory.Delete(true)
