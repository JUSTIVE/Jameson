module JsonWriter

open System.IO
open System.Text
open System.Text.Encodings.Web
open System.Text.Json
open System.Text.Json.Nodes
open Errors

let private writerOptions =
    // Relaxed escaping keeps non-ASCII text (e.g. Korean translations) readable.
    JsonWriterOptions(Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping)

let toText (node: JsonNode | null) : string =
    use stream = new MemoryStream()

    do
        use writer = new Utf8JsonWriter(stream, writerOptions)

        match node with
        | null -> writer.WriteNullValue()
        | node -> node.WriteTo writer

    Encoding.UTF8.GetString(stream.ToArray()) + "\n"

let write (path: string) (node: JsonNode | null) : Result<unit, JamesonError> =
    JamesonError.tryWrite path (fun () -> File.WriteAllText(path, toText node, UTF8Encoding false))
