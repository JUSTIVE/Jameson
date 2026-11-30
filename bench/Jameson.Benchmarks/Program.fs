open BenchmarkDotNet.Running

[<EntryPoint>]
let main argv =
    BenchmarkSwitcher.FromAssembly(typeof<KeyComparisonBenchmarks.KeyComparison>.Assembly).Run(argv)
    |> ignore

    0
