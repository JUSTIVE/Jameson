module FileType

open System
open System.Collections.Generic
open System.IO
open System.IO.Hashing
open System.Text
open System.Text.Json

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

/// A property name on a key path: a slice of the original UTF-8 document, or the decoded text when the
/// name contains JSON escapes.
[<Struct>]
type private PathNode =
    {
        parent: int
        nameStart: int
        nameLength: int
        escapedName: string | null
    }

/// Every key of a document, unique by path. Only `KeySet.parse` can create one.
///
/// Built in a single streaming pass over the UTF-8 bytes: each key is identified by a 128-bit hash of its
/// segments (two XxHash3 lanes chained from the root), and its path is kept as a chain of `PathNode`s pointing into the document. Path strings are
/// only materialised for the keys someone asks for (usually just the missing ones).
[<CustomEquality; NoComparison>]
type KeySet =
    private
        {
            utf8: ReadOnlyMemory<byte>
            nodes: PathNode[]
            /// path hash -> index of the leaf's last `PathNode` (-1 for the document root)
            leaves: Dictionary<UInt128, int>
        }

    member this.Count = this.leaves.Count

    override this.Equals(other) =
        match other with
        | :? KeySet as other ->
            this.leaves.Count = other.leaves.Count
            && this.leaves.Keys |> Seq.forall other.leaves.ContainsKey
        | _ -> false

    override this.GetHashCode() = this.leaves.Count

module KeySet =
    let private readerOptions =
        // Hand-edited i18n files often carry comments or trailing commas.
        JsonReaderOptions(AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip)

    let private rootHash = UInt128.Zero

    /// Mutable state of one streaming pass. One frame per open container: its path hash, its last node,
    /// whether it is an array and whether anything was seen inside it.
    type private Walker(capacity: int) =
        let nodes = ResizeArray<PathNode>(max 16 (capacity / 32))
        let leaves = Dictionary<UInt128, int>(max 16 (capacity / 48))
        let mutable hashes = Array.zeroCreate<UInt128> 64
        let mutable nodeOfFrame = Array.zeroCreate<int> 64
        let mutable isArray = Array.zeroCreate<bool> 64
        let mutable isEmpty = Array.zeroCreate<bool> 64
        let mutable depth = 0
        // Path of the value that comes next inside an object: the property just read.
        let mutable pendingHash = rootHash
        let mutable pendingNode = -1

        member _.Nodes = nodes
        member _.Leaves = leaves

        /// Two independent 64-bit XxHash3 lanes, each seeded with the matching lane of the parent's hash.
        static member private ChildHash(parent: UInt128, name: ReadOnlySpan<byte>) : UInt128 =
            let upper = XxHash3.HashToUInt64(name, int64 (uint64 (parent >>> 64)))

            let lower =
                XxHash3.HashToUInt64(name, int64 (uint64 parent ^^^ 0x9E3779B97F4A7C15UL))

            UInt128(upper, lower)

        /// Path of the value being read: the document root, the enclosing array, or the pending property.
        member private _.ValuePath() : struct (UInt128 * int) =
            if depth = 0 then
                struct (rootHash, -1)
            elif isArray.[depth - 1] then
                isEmpty.[depth - 1] <- false
                struct (hashes.[depth - 1], nodeOfFrame.[depth - 1])
            else
                struct (pendingHash, pendingNode)

        member this.Push(array: bool) =
            let struct (hash, node) = this.ValuePath()

            if depth = hashes.Length then
                Array.Resize(&hashes, depth * 2)
                Array.Resize(&nodeOfFrame, depth * 2)
                Array.Resize(&isArray, depth * 2)
                Array.Resize(&isEmpty, depth * 2)

            hashes.[depth] <- hash
            nodeOfFrame.[depth] <- node
            isArray.[depth] <- array
            isEmpty.[depth] <- true
            depth <- depth + 1

        member _.Pop() =
            depth <- depth - 1

            if isEmpty.[depth] then
                leaves.TryAdd(hashes.[depth], nodeOfFrame.[depth]) |> ignore

        member this.Leaf() =
            let struct (hash, node) = this.ValuePath()
            leaves.TryAdd(hash, node) |> ignore

        member this.Property(start: int, name: ReadOnlySpan<byte>, escapedName: string | null) =
            let frame = depth - 1
            isEmpty.[frame] <- false

            nodes.Add
                {
                    parent = nodeOfFrame.[frame]
                    nameStart = start
                    nameLength = name.Length
                    escapedName = escapedName
                }

            pendingHash <- Walker.ChildHash(hashes.[frame], name)
            pendingNode <- nodes.Count - 1

    /// Read every key of a UTF-8 JSON document in one pass. Array elements share their parent's path; empty
    /// objects/arrays still define a key. Invalid JSON comes back as an error message, not an exception.
    let parse (utf8: ReadOnlyMemory<byte>) : Result<KeySet, string> =
        let walker = Walker(utf8.Length)

        try
            let mutable reader = Utf8JsonReader(utf8.Span, readerOptions)

            while reader.Read() do
                match reader.TokenType with
                | JsonTokenType.StartObject -> walker.Push false
                | JsonTokenType.StartArray -> walker.Push true
                | JsonTokenType.EndObject
                | JsonTokenType.EndArray -> walker.Pop()
                | JsonTokenType.PropertyName when reader.ValueIsEscaped ->
                    let name = reader.GetString() |> nonNull
                    walker.Property(0, ReadOnlySpan(Encoding.UTF8.GetBytes name), name)
                | JsonTokenType.PropertyName ->
                    // TokenStartIndex is the opening quote; the unescaped name follows it.
                    walker.Property(int reader.TokenStartIndex + 1, reader.ValueSpan, null)
                | _ -> walker.Leaf() // String, Number, True, False, Null

            Ok
                {
                    utf8 = utf8
                    nodes = walker.Nodes.ToArray()
                    leaves = walker.Leaves
                }
        with :? JsonException as ex ->
            Error ex.Message

    let private nameOf (keys: KeySet) (node: PathNode) : string =
        match node.escapedName with
        | null -> Encoding.UTF8.GetString(keys.utf8.Span.Slice(node.nameStart, node.nameLength))
        | name -> name

    let private entryAt (keys: KeySet) (leafNode: int) : KeyEntry =
        // Walking parent links from the leaf and prepending yields the segments root -> leaf.
        let mutable segments = []
        let mutable index = leafNode

        while index >= 0 do
            let node = keys.nodes.[index]
            segments <- nameOf keys node :: segments
            index <- node.parent

        {
            path =
                segments
                |> List.map (fun segment -> ":" + KeyEntry.escape segment)
                |> String.concat ""
            reversedSegments = List.rev segments
        }

    let private byPath (entries: KeyEntry seq) : KeyEntry list =
        entries
        |> Seq.sortWith (fun a b -> String.CompareOrdinal(a.path, b.path))
        |> List.ofSeq

    /// Every key, sorted by path. Materialises all paths, so only use it when they are all needed.
    let entries (keys: KeySet) : KeyEntry list =
        keys.leaves.Values |> Seq.map (entryAt keys) |> byPath

    let sortedPaths (keys: KeySet) : string list =
        entries keys |> List.map (fun entry -> entry.path)

    /// Keys of `theirs` that `mine` lacks, sorted by path. Only these paths are materialised.
    let missingFrom (mine: KeySet) (theirs: KeySet) : KeyEntry list =
        let missing = ResizeArray<KeyEntry>()

        for KeyValue(hash, node) in theirs.leaves do
            if not (mine.leaves.ContainsKey hash) then
                missing.Add(entryAt theirs node)

        byPath missing
