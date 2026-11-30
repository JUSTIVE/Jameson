module JsonParser

open FSharp.Data
open FileType

let rec private keySet (parent: string list) (jsonValue: JsonValue) : FileKeySet =
    match jsonValue with
    // Empty containers still define a key; otherwise `"x": {}` would be indistinguishable from a missing `x`.
    | JsonValue.Array [||]
    | JsonValue.Record [||] -> Set.singleton (PseudoJson.make parent jsonValue)
    | JsonValue.Array elements -> elements |> Seq.map (keySet parent) |> Set.unionMany
    | JsonValue.Record properties ->
        properties
        |> Seq.map (fun (key, value) -> keySet (parent @ [ key ]) value)
        |> Set.unionMany
    | leaf -> Set.singleton (PseudoJson.make parent leaf)

let parse (jsonValue: JsonValue) : FileKeySet = keySet [] jsonValue
