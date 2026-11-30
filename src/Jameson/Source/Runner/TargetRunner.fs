module TargetRunner

open System.Threading.Tasks
open Railway
open FileType
open Diff
open Errors

let load (file: JsonFile) : JamesonResult<LoadedFile> =
    JsonLoader.load file |> Result.mapErrorToList

/// Load `other` on another thread while `first` loads here; the failures of both are reported together.
let loadAlongside (first: unit -> JamesonResult<'a>) (other: unit -> JamesonResult<'b>) : JamesonResult<'a * 'b> =
    let otherTask = Task.Run(fun () -> other ())
    let firstResult = first ()
    Result.zip firstResult otherTask.Result

let compareLoaded (source: LoadedFile) (target: LoadedFile) : Comparison =
    {
        source = source
        target = target
        diff = Compare.compare (source.file, source.keys) (target.file, target.keys)
    }

let run (source: JsonFile) (target: JsonFile) : JamesonResult<RunOutput> =
    loadAlongside (fun () -> load source) (fun () -> load target)
    |> Result.map (fun (source, target) -> Compared [ compareLoaded source target ])
