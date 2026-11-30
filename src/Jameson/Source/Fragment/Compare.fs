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
    // The two directions are independent and read-only, so they run side by side.
    let compareeDiff =
        System.Threading.Tasks.Task.Run(fun () -> diffAgainst Added comparee (snd origin))

    let originDiff = diffAgainst Removed origin (snd comparee)
    DiffResults.make originDiff [ compareeDiff.Result ]
