module JsonWriter

open System.IO
open System.Text
open System.Text.Encodings.Web
open System.Text.Json
open FSharp.Data
open Errors

let private writerOptions =
    // Relaxed escaping keeps non-ASCII text (e.g. Korean translations) readable.
    JsonWriterOptions(Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping)

let rec private writeValue (writer: Utf8JsonWriter) (value: JsonValue) =
    match value with
    | JsonValue.String text -> writer.WriteStringValue text
    | JsonValue.Number number -> writer.WriteNumberValue number
    | JsonValue.Float number -> writer.WriteNumberValue number
    | JsonValue.Boolean flag -> writer.WriteBooleanValue flag
    | JsonValue.Null -> writer.WriteNullValue()
    | JsonValue.Array items ->
        writer.WriteStartArray()
        items |> Array.iter (writeValue writer)
        writer.WriteEndArray()
    | JsonValue.Record properties ->
        writer.WriteStartObject()

        for key, item in properties do
            writer.WritePropertyName key
            writeValue writer item

        writer.WriteEndObject()

let toText (value: JsonValue) : string =
    use stream = new MemoryStream()

    do
        use writer = new Utf8JsonWriter(stream, writerOptions)
        writeValue writer value

    Encoding.UTF8.GetString(stream.ToArray()) + "\n"

let write (path: string) (value: JsonValue) : Result<unit, JamesonError> =
    JamesonError.tryWrite path (fun () -> File.WriteAllText(path, toText value, UTF8Encoding false))
