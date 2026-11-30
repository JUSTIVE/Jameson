module FileType

open System
open System.Collections.Generic
open System.IO

/// Why a path could not become a `JsonFile`.
type PathProblem =
    | Missing
    | NotAFile
    | NotADirectory
    | Inaccessible of reason: string

/// A path proven to point at an existing file. Only `JsonFile.parse` can create one.
type JsonFile =
    private
        {
            name: string
            fullPath: string
        }

    member this.Name = this.name
    member this.Path = this.fullPath
    /// File name without extension, e.g. "ko" for "ko.json".
    member this.Stem = Path.GetFileNameWithoutExtension this.name

    member this.Directory =
        match Path.GetDirectoryName this.fullPath with
        | null -> ""
        | directory -> directory

/// Files Jameson itself writes; they are never picked up as comparison targets.
let isGeneratedFile (name: string) =
    name.EndsWith(".filled.json") || name.EndsWith(".diff.json")

module JsonFile =
    let private ofInfo (info: FileInfo) =
        {
            name = info.Name
            fullPath = info.FullName
        }

    let parse (path: string) : Result<JsonFile, PathProblem> =
        try
            if File.Exists path then Ok(ofInfo (FileInfo path))
            elif Directory.Exists path then Error NotAFile
            else Error Missing
        with ex ->
            Error(Inaccessible ex.Message)

    /// The other `*.json` files in the same directory, sorted by path.
    let neighbours (file: JsonFile) : Result<JsonFile list, PathProblem> =
        try
            match Directory.GetParent file.fullPath with
            | null -> Ok []
            | directory ->
                directory.GetFiles "*.json"
                |> Array.toList
                |> List.map ofInfo
                |> List.filter (fun neighbour ->
                    neighbour.fullPath <> file.fullPath && not (isGeneratedFile neighbour.name))
                |> List.sortBy (fun neighbour -> neighbour.fullPath)
                |> Ok
        with ex ->
            Error(Inaccessible ex.Message)

/// A directory to write into: anything but an existing file. It is created when first written to.
type OutputDirectory =
    private
        {
            directoryPath: string
        }

    member this.Path = this.directoryPath

module OutputDirectory =
    let parse (path: string) : Result<OutputDirectory, PathProblem> =
        try
            if File.Exists path then
                Error NotADirectory
            else
                Ok
                    {
                        directoryPath = Path.GetFullPath path
                    }
        with ex ->
            Error(Inaccessible ex.Message)

/// One key of a JSON document: the object keys leading to a leaf (or to an empty object/array).
type KeyEntry =
    {
        /// Printable/comparable form (":a:b"), with ':' and '\' inside keys escaped
        /// so that {"a:b": 1} and {"a": {"b": 1}} never collide.
        path: string
        /// The keys from leaf to root. Reversed so that siblings share their parent's list.
        reversedSegments: string list
    }

    member this.Segments = List.rev this.reversedSegments

module KeyEntry =
    let private needsEscape = [| ':'; '\\' |]

    let escape (segment: string) : string =
        if segment.IndexOfAny needsEscape < 0 then
            segment
        else
            segment.Replace("\\", "\\\\").Replace(":", "\\:")

/// Every key of a document, unique by path. Only `KeySet.build` can create one.
[<CustomEquality; NoComparison>]
type KeySet =
    private
        {
            entries: Dictionary<string, KeyEntry>
        }

    member this.Count = this.entries.Count
    member this.Contains(path: string) = this.entries.ContainsKey path
    member this.Entries: seq<KeyEntry> = this.entries.Values

    override this.Equals(other) =
        match other with
        | :? KeySet as other ->
            this.entries.Count = other.entries.Count
            && this.entries.Keys |> Seq.forall other.entries.ContainsKey
        | _ -> false

    override this.GetHashCode() = this.entries.Count

module KeySet =
    /// Collect keys through `fill`; adding a path twice keeps the first entry.
    let build (fill: (KeyEntry -> unit) -> unit) : KeySet =
        let entries = Dictionary<string, KeyEntry>(StringComparer.Ordinal)
        fill (fun entry -> entries.TryAdd(entry.path, entry) |> ignore)
        { entries = entries }

    /// Paths sorted ordinally, for deterministic output.
    let sortedPaths (keys: KeySet) : string list =
        keys.entries.Keys
        |> Seq.sortWith (fun a b -> String.CompareOrdinal(a, b))
        |> List.ofSeq

    /// Entries of `theirs` that `mine` lacks, sorted by path.
    let missingFrom (mine: KeySet) (theirs: KeySet) : KeyEntry list =
        theirs.entries.Values
        |> Seq.filter (fun entry -> not (mine.entries.ContainsKey entry.path))
        |> Seq.sortWith (fun a b -> String.CompareOrdinal(a.path, b.path))
        |> List.ofSeq
