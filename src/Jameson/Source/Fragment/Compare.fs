module Compare

open Diff
open FileType

let private diffAgainst
    (changedLine: PseudoJson.t -> ChangedLine)
    (file: JsonFile, keys: FileKeySet)
    (otherKeys: FileKeySet)
    : DiffFile =
    let otherPaths = otherKeys |> Set.map (fun x -> x.path)

    let diffLines =
        keys
        |> Set.toList
        |> List.map (fun line ->
            if Set.contains line.path otherPaths then
                NotChanged line
            else
                Changed(changedLine line))

    if diffLines |> List.exists isChangedLine then
        Different(file, diffLines)
    else
        Same file

/// Compare both ways: keys missing from the comparee are `Removed` from the origin,
/// keys only the comparee has are `Added` and reported under the comparee's own name.
let compare (origin: JsonFile * FileKeySet) (comparee: JsonFile * FileKeySet) : DiffResults.t =
    let originDiff = diffAgainst Removed origin (snd comparee)
    let compareeDiff = diffAgainst Added comparee (snd origin)
    DiffResults.make originDiff [ compareeDiff ]
