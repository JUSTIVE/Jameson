/// Deterministic synthetic i18n files.
/// The target is the source with ~0.5% of keys removed and ~0.5% added; every shared key has the
/// same value, so value-diffing libraries only see the structural difference Jameson looks for.
module TestData

open System.Collections.Generic
open System.IO
open System.Text
open System.Text.Encodings.Web
open System.Text.Json

type Pair =
    {
        Source: string
        Target: string
        /// Keys the target lacks / keys the source lacks (Jameson path syntax).
        MissingInTarget: int
        MissingInSource: int
    }

let private sectionCount keyCount = max 1 (keyCount / 200)

/// (segments, value) for the i-th key; every 50th value is an array.
let private entry (keyCount: int) (i: int) (prefix: string) : string list * obj =
    let sections = sectionCount keyCount

    let path =
        [ $"section{i % sections}"; $"group{(i / sections) % 10}"; $"{prefix}{i}" ]

    let value: obj =
        if i % 50 = 0 then
            [| $"값 {i}"; $"value {i}" |] :> obj
        else
            $"번역된 문장 {i} / translated sentence {i}" :> obj

    path, value

let private toJson (entries: (string list * obj) seq) : string =
    let root = Dictionary<string, obj>()

    for segments, value in entries do
        let rec insert (node: Dictionary<string, obj>) segments =
            match segments with
            | [ last ] -> node.[last] <- value
            | head :: rest ->
                let child =
                    match node.TryGetValue head with
                    | true, (:? Dictionary<string, obj> as existing) -> existing
                    | _ ->
                        let created = Dictionary<string, obj>()
                        node.[head] <- created
                        created

                insert child rest
            | [] -> ()

        insert root segments

    let options =
        JsonWriterOptions(Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping)

    use stream = new MemoryStream()

    do
        use writer = new Utf8JsonWriter(stream, options)

        let rec write (value: obj) =
            match value with
            | :? Dictionary<string, obj> as node ->
                writer.WriteStartObject()

                for KeyValue(key, child) in node do
                    writer.WritePropertyName key
                    write child

                writer.WriteEndObject()
            | :? (string array) as items ->
                writer.WriteStartArray()
                items |> Array.iter writer.WriteStringValue
                writer.WriteEndArray()
            | :? string as text -> writer.WriteStringValue text
            | _ -> writer.WriteNullValue()

        write root

    Encoding.UTF8.GetString(stream.ToArray())

let generate (keyCount: int) : Pair =
    let isRemoved i = i % 200 = 7
    let isAdded i = i % 200 = 13

    let sourceEntries = [ for i in 0 .. keyCount - 1 -> entry keyCount i "key" ]

    let targetEntries =
        [
            for i in 0 .. keyCount - 1 do
                if not (isRemoved i) then
                    entry keyCount i "key"

                if isAdded i then
                    entry keyCount i "extra"
        ]

    {
        Source = toJson sourceEntries
        Target = toJson targetEntries
        MissingInTarget = [ 0 .. keyCount - 1 ] |> List.filter isRemoved |> List.length
        MissingInSource = [ 0 .. keyCount - 1 ] |> List.filter isAdded |> List.length
    }
