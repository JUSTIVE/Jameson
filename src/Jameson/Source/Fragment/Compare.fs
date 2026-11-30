module Compare

open Diff
open FileType

let private diffAgainst
    (changedLine: KeyEntry -> ChangedLine)
    (file: JsonFile, keys: KeySet)
    (otherKeys: KeySet)
    : DiffFile =
    match KeySet.missingFrom otherKeys keys with
    | [] -> Same file
    | missing -> Different(file, missing |> List.map changedLine)

/// Compare both ways: keys missing from the comparee are `Removed` from the origin,
/// keys only the comparee has are `Added` and reported under the comparee's own name.
let compare (origin: JsonFile * KeySet) (comparee: JsonFile * KeySet) : DiffResults.t =
    let originDiff = diffAgainst Removed origin (snd comparee)
    let compareeDiff = diffAgainst Added comparee (snd origin)
    DiffResults.make originDiff [ compareeDiff ]
