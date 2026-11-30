module NameChanger

open System
open JamesonOption
open FileType

let conventionName (convention: CheckConventionType) : string =
    match convention with
    | NoConvention -> "No Convention"
    | SimpleConventionType LowerCase -> "Lower Case"
    | SimpleConventionType UpperCase -> "Upper Case"
    | HeadCharConventionType CamelCase -> "Camel Case"
    | HeadCharConventionType PascalCase -> "Pascal Case"
    | ComplexConventionType SnakeCase -> "Snake Case"

let setNameConvention namingConventionType (value: string) : string =
    let simpleConvention simpleConvention (value: string) =
        let handleChunk (value: string) =
            match simpleConvention with
            | SimpleConventionType.UpperCase -> value.ToUpper()
            | SimpleConventionType.LowerCase -> value.ToLower()

        String.Join("", value.Split("_") |> Array.map handleChunk)

    let headCharConvention headCharConvention (value: string) =
        let handleChunk index (chunk: string) =
            if String.IsNullOrEmpty chunk then
                // Empty chunks come from leading/trailing/double underscores.
                chunk
            else
                let head =
                    match headCharConvention with
                    | HeadCharConventionType.PascalCase -> Char.ToUpper chunk.[0]
                    | HeadCharConventionType.CamelCase when index = 0 -> Char.ToLower chunk.[0]
                    | HeadCharConventionType.CamelCase -> Char.ToUpper chunk.[0]

                string head + chunk.[1..]

        String.Join("", value.Split("_") |> Array.mapi handleChunk)

    let complexConvention complexConvention (value: string) =
        let capitalToSnake index (value: char) : string =
            match value with
            | x when Char.IsUpper x && index <> 0 -> $"_{Char.ToLower x}"
            | y when Char.IsLetter y -> $"{Char.ToLower y}"
            | z -> $"{z}"

        match complexConvention with
        | ComplexConventionType.SnakeCase -> String.Join("", Seq.mapi capitalToSnake value)

    match namingConventionType with
    | NoConvention -> value
    | SimpleConventionType convention -> simpleConvention convention value
    | HeadCharConventionType convention -> headCharConvention convention value
    | ComplexConventionType convention -> complexConvention convention value

let pathConvention targetNamingConvention (path: string) : string =
    (":", path.Split(":") |> Seq.map (setNameConvention targetNamingConvention))
    |> String.Join

let pseudoJsonConvention targetNamingConvention (pseudoJson: PseudoJson.t) =
    PseudoJson.make (pseudoJson.segments |> List.map (setNameConvention targetNamingConvention)) pseudoJson.value

let FileKeySetConvention targetnamingConvention (fileKeySet: FileKeySet) =
    Set.map (pseudoJsonConvention targetnamingConvention) fileKeySet

/// Paths of every key in `fileKeySet` that would change when converted to `convention`.
let conventionViolations (convention: CheckConventionType) (fileKeySet: FileKeySet) : string list =
    fileKeySet
    |> Seq.filter (fun pseudoJson ->
        pseudoJson.segments
        |> List.exists (fun segment -> setNameConvention convention segment <> segment))
    |> Seq.map (fun pseudoJson -> pseudoJson.path)
    |> Seq.distinct
    |> Seq.sort
    |> List.ofSeq

let run (targetNamingConvention: CheckConventionType) ((fileArgument, fileType, fileKeySet): FileData) : FileData =
    (fileArgument, fileType, FileKeySetConvention targetNamingConvention fileKeySet)
