module KeyComparisonBenchmarks

open System.IO
open BenchmarkDotNet.Attributes
open BenchmarkDotNet.Configs
open FileType

[<MemoryDiagnoser>]
[<GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByParams)>]
type KeyComparison() =
    let mutable pair = Unchecked.defaultof<TestData.Pair>
    let mutable sourceUtf8: byte array = [||]
    let mutable targetUtf8: byte array = [||]
    let mutable files = Unchecked.defaultof<JsonFile * JsonFile>
    let mutable directory = ""

    /// Number of leaf keys in the source file.
    [<Params(1_000, 10_000, 100_000)>]
    member val Keys = 0 with get, set

    [<GlobalSetup>]
    member this.Setup() =
        pair <- TestData.generate this.Keys
        sourceUtf8 <- System.Text.Encoding.UTF8.GetBytes pair.Source
        targetUtf8 <- System.Text.Encoding.UTF8.GetBytes pair.Target
        directory <- Directory.CreateTempSubdirectory("jameson-bench-").FullName

        let write name (text: string) =
            let path = Path.Combine(directory, name)
            File.WriteAllText(path, text)

            match JsonFile.parse path with
            | Ok file -> file
            | Error problem -> failwith $"%A{problem}"

        files <- write "source.json" pair.Source, write "target.json" pair.Target

        // Every key-set implementation must agree before anything is measured.
        let expected = pair.MissingInTarget, pair.MissingInSource

        for name, actual in
            [
                "Jameson", Competitors.jameson files sourceUtf8 targetUtf8
                "System.Text.Json", Competitors.systemTextJson sourceUtf8 targetUtf8
                "FSharp.Data", Competitors.fsharpData pair.Source pair.Target
                "Newtonsoft.Json", Competitors.newtonsoft pair.Source pair.Target
            ] do
            if actual <> expected then
                failwith $"{name} found {actual}, expected {expected}"

        if
            not (Competitors.jsonDiffPatchDotNet pair.Source pair.Target)
            || not (Competitors.systemTextJsonDiffPatch pair.Source pair.Target)
        then
            failwith "diff libraries found no difference"

    [<GlobalCleanup>]
    member _.Cleanup() = Directory.Delete(directory, true)

    [<Benchmark(Baseline = true, Description = "Jameson")>]
    member _.Jameson() =
        Competitors.jameson files sourceUtf8 targetUtf8

    [<Benchmark(Description = "Jameson end-to-end (file IO, parallel load)")>]
    member _.JamesonWithIO() = Competitors.jamesonWithIO files

    [<Benchmark(Description = "System.Text.Json (UTF-8) + HashSet")>]
    member _.SystemTextJson() =
        Competitors.systemTextJson sourceUtf8 targetUtf8

    /// Reference point: tokenising both documents once with Utf8JsonReader and doing nothing else.
    /// Jameson no longer uses Utf8JsonReader, so this is not a lower bound for it.
    [<Benchmark(Description = "Reference: Utf8JsonReader scan only")>]
    member _.ReaderFloor() =
        Competitors.readerScan sourceUtf8 + Competitors.readerScan targetUtf8

    [<Benchmark(Description = "FSharp.Data + HashSet")>]
    member _.FSharpData() =
        Competitors.fsharpData pair.Source pair.Target

    [<Benchmark(Description = "Newtonsoft.Json + HashSet")>]
    member _.Newtonsoft() =
        Competitors.newtonsoft pair.Source pair.Target

    [<Benchmark(Description = "JsonDiffPatch.Net (full diff)")>]
    member _.JsonDiffPatchNet() =
        Competitors.jsonDiffPatchDotNet pair.Source pair.Target

    [<Benchmark(Description = "SystemTextJson.JsonDiffPatch (full diff)")>]
    member _.SystemTextJsonDiffPatch() =
        Competitors.systemTextJsonDiffPatch pair.Source pair.Target
