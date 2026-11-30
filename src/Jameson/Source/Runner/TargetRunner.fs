module TargetRunner

open Railway
open FileType
open Diff
open Errors

let load (file: JsonFile) : JamesonResult<LoadedFile> =
    JsonLoader.load file
    |> Result.map (fun json ->
        {
            file = file
            json = json
            keys = JsonParser.parse json
        })
    |> Result.mapErrorToList

let compareLoaded (source: LoadedFile) (target: LoadedFile) : Comparison =
    {
        source = source
        target = target
        diff = Compare.compare (source.file, source.keys) (target.file, target.keys)
    }

let run (source: JsonFile) (target: JsonFile) : JamesonResult<RunOutput> =
    result {
        let! source = load source
        and! target = load target
        return Compared [ compareLoaded source target ]
    }
