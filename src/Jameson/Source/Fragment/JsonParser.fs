module JsonParser

open System.Text.Json
open FileType

/// Every key of the document. Array elements share their parent's path;
/// empty objects/arrays still define a key, so `"x": {}` is not the same as a missing `x`.
let parse (root: JsonElement) : KeySet =
    KeySet.build (fun add ->
        let rec walk (path: string) (reversedSegments: string list) (element: JsonElement) =
            match element.ValueKind with
            | JsonValueKind.Object ->
                let mutable empty = true

                for property in element.EnumerateObject() do
                    empty <- false
                    let name = property.Name
                    walk (path + ":" + KeyEntry.escape name) (name :: reversedSegments) property.Value

                if empty then
                    add
                        {
                            path = path
                            reversedSegments = reversedSegments
                        }
            | JsonValueKind.Array when element.GetArrayLength() > 0 ->
                for item in element.EnumerateArray() do
                    walk path reversedSegments item
            | _ ->
                add
                    {
                        path = path
                        reversedSegments = reversedSegments
                    }

        walk "" [] root)
