open System.IO
open BenchmarkDotNet.Running

/// `--write-data <directory> <keys>...` writes source-<keys>.json / target-<keys>.json for measuring the CLI
/// itself (bench/count.sh, the instruction-count CI job). Anything else goes to BenchmarkDotNet.
[<EntryPoint>]
let main argv =
    match List.ofArray argv with
    | "--write-data" :: directory :: (_ :: _ as sizes) ->
        Directory.CreateDirectory directory |> ignore

        for size in sizes do
            let keys = int size
            let pair = TestData.generate keys
            File.WriteAllText(Path.Combine(directory, $"source-{keys}.json"), pair.Source)
            File.WriteAllText(Path.Combine(directory, $"target-{keys}.json"), pair.Target)

        0
    | _ ->
        BenchmarkSwitcher.FromAssembly(typeof<KeyComparisonBenchmarks.KeyComparison>.Assembly).Run(argv)
        |> ignore

        0
