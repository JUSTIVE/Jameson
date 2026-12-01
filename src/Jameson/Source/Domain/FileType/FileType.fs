module FileType

open System
open System.Collections.Generic
open System.IO
open System.IO.Hashing
open System.Text
open System.Buffers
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
            nodes: ResizeArray<PathNode>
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
    exception private JsonSyntaxError of string

    let private rootHash = UInt128.Zero

    // An odd 128-bit constant (golden ratio), so multiplying by it is invertible.
    let private hashMultiplier = UInt128(0x9E3779B97F4A7C15UL, 0xF39CC0605CEDC835UL)

    /// Bytes that end the fast skip inside a string: the closing quote, an escape, or a control character.
    let private stringStops =
        SearchValues.Create(ReadOnlySpan(Array.append [| '"'B; '\\'B |] [| 0uy .. 0x1Fuy |]))

    /// A hand-written scanner for the subset of work Jameson needs. Strings are skipped with a vectorised
    /// search, everything else is checked byte by byte. It accepts exactly RFC 8259 JSON plus `//` and
    /// `/* */` comments and trailing commas, and reports where the input stops being JSON.
    type private Scan =
        static member Fail(utf8: ReadOnlySpan<byte>, at: int, what: string) : 'a =
            let before = utf8.Slice(0, min at utf8.Length)
            let line = before.Count '\n'B + 1
            let column = at - before.LastIndexOf '\n'B
            raise (JsonSyntaxError $"{what} at line {line}, column {column}")

        static member Describe(utf8: ReadOnlySpan<byte>, at: int) =
            if at >= utf8.Length then
                "unexpected end of input"
            elif utf8.[at] >= 0x20uy && utf8.[at] < 0x7Fuy then
                $"unexpected '{char utf8.[at]}'"
            else
                $"unexpected byte 0x{utf8.[at]:X2}"

        /// Whitespace and comments.
        static member Trivia(utf8: ReadOnlySpan<byte>, i: byref<int>) =
            let mutable go = true

            while go && i < utf8.Length do
                match utf8.[i] with
                | ' 'B
                | '\n'B
                | '\r'B
                | '\t'B -> i <- i + 1
                | '/'B when i + 1 < utf8.Length && utf8.[i + 1] = '/'B ->
                    let lineEnd = utf8.Slice(i + 2).IndexOfAny('\n'B, '\r'B)
                    i <- if lineEnd < 0 then utf8.Length else i + 2 + lineEnd
                | '/'B when i + 1 < utf8.Length && utf8.[i + 1] = '*'B ->
                    let close = utf8.Slice(i + 2).IndexOf("*/"B)

                    if close < 0 then
                        Scan.Fail(utf8, i, "unterminated comment")

                    i <- i + 2 + close + 2
                | _ -> go <- false

        static member private IsHex(b: byte) =
            (b >= '0'B && b <= '9'B) || (b >= 'a'B && b <= 'f'B) || (b >= 'A'B && b <= 'F'B)

        /// `i` is on the opening quote; afterwards it is past the closing one. Returns whether the string
        /// contains escapes.
        static member String(utf8: ReadOnlySpan<byte>, i: byref<int>) : bool =
            let opening = i
            let mutable j = i + 1
            let mutable escaped = false
            let mutable closed = false

            while not closed do
                let skip = utf8.Slice(j).IndexOfAny(stringStops)

                if skip < 0 then
                    Scan.Fail(utf8, opening, "unterminated string")

                j <- j + skip

                match utf8.[j] with
                | '"'B -> closed <- true
                | '\\'B ->
                    escaped <- true

                    match (if j + 1 < utf8.Length then utf8.[j + 1] else 0uy) with
                    | '"'B
                    | '\\'B
                    | '/'B
                    | 'b'B
                    | 'f'B
                    | 'n'B
                    | 'r'B
                    | 't'B -> j <- j + 2
                    | 'u'B when
                        j + 5 < utf8.Length
                        && Scan.IsHex utf8.[j + 2]
                        && Scan.IsHex utf8.[j + 3]
                        && Scan.IsHex utf8.[j + 4]
                        && Scan.IsHex utf8.[j + 5]
                        ->
                        j <- j + 6
                    | _ -> Scan.Fail(utf8, j, "invalid escape sequence")
                | _ -> Scan.Fail(utf8, j, "control character in string")

            i <- j + 1
            escaped

        static member private Digits(utf8: ReadOnlySpan<byte>, i: byref<int>) =
            let first = i

            while i < utf8.Length && utf8.[i] >= '0'B && utf8.[i] <= '9'B do
                i <- i + 1

            if i = first then
                Scan.Fail(utf8, i, "expected a digit")

        /// -?(0|[1-9][0-9]*)(.[0-9]+)?([eE][+-]?[0-9]+)?
        static member Number(utf8: ReadOnlySpan<byte>, i: byref<int>) =
            if utf8.[i] = '-'B then
                i <- i + 1

            if i < utf8.Length && utf8.[i] = '0'B then
                i <- i + 1
            else
                Scan.Digits(utf8, &i)

            if i < utf8.Length && utf8.[i] = '.'B then
                i <- i + 1
                Scan.Digits(utf8, &i)

            if i < utf8.Length && (utf8.[i] = 'e'B || utf8.[i] = 'E'B) then
                i <- i + 1

                if i < utf8.Length && (utf8.[i] = '+'B || utf8.[i] = '-'B) then
                    i <- i + 1

                Scan.Digits(utf8, &i)

        static member Literal(utf8: ReadOnlySpan<byte>, i: byref<int>, word: ReadOnlySpan<byte>) =
            if not (utf8.Slice(i).StartsWith word) then
                Scan.Fail(utf8, i, Scan.Describe(utf8, i))

            i <- i + word.Length

        /// Decode a property name that contains escapes. Rare, so the framework does it.
        static member Unescape(quoted: ReadOnlySpan<byte>) : string =
            let mutable reader = Utf8JsonReader(quoted)
            reader.Read() |> ignore
            reader.GetString() |> nonNull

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
        member _.Depth = depth
        member _.InArray = isArray.[depth - 1]

        /// The name's 128-bit XxHash3, XOR-ed onto a multiply-rotate mix of the parent's hash. The mix is a
        /// bijection, so different parents never cancel out and the order of segments matters.
        static member private ChildHash(parent: UInt128, name: ReadOnlySpan<byte>) : UInt128 =
            UInt128.RotateLeft(parent * hashMultiplier, 31) ^^^ XxHash128.HashToUInt128 name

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

    // What the scanner accepts next.
    [<Literal>]
    let private Value = 0 // any value (document root, after ':')

    [<Literal>]
    let private ValueOrClose = 1 // a value or ']' (after '[' or ',' in an array)

    [<Literal>]
    let private NameOrClose = 2 // a property name or '}' (after '{' or ',' in an object)

    [<Literal>]
    let private Colon = 3

    [<Literal>]
    let private CommaOrClose = 4 // after a value inside a container

    [<Literal>]
    let private Finished = 5 // after the root value: only trivia

    let private walk (utf8: ReadOnlySpan<byte>) (walker: Walker) =
        let mutable i = 0
        let mutable expect = Value

        let afterValue () =
            if walker.Depth = 0 then Finished else CommaOrClose

        Scan.Trivia(utf8, &i)

        while i < utf8.Length || expect <> Finished do
            if i >= utf8.Length then
                Scan.Fail(utf8, i, "unexpected end of input")

            let b = utf8.[i]

            match expect with
            | Value
            | ValueOrClose ->
                match b with
                | '{'B ->
                    walker.Push false
                    i <- i + 1
                    expect <- NameOrClose
                | '['B ->
                    walker.Push true
                    i <- i + 1
                    expect <- ValueOrClose
                | ']'B when expect = ValueOrClose ->
                    walker.Pop()
                    i <- i + 1
                    expect <- afterValue ()
                | _ ->
                    match b with
                    | '"'B -> Scan.String(utf8, &i) |> ignore
                    | 't'B -> Scan.Literal(utf8, &i, "true"B)
                    | 'f'B -> Scan.Literal(utf8, &i, "false"B)
                    | 'n'B -> Scan.Literal(utf8, &i, "null"B)
                    | _ when b = '-'B || (b >= '0'B && b <= '9'B) -> Scan.Number(utf8, &i)
                    | _ -> Scan.Fail(utf8, i, Scan.Describe(utf8, i))

                    walker.Leaf()
                    expect <- afterValue ()
            | NameOrClose ->
                match b with
                | '"'B ->
                    let opening = i
                    let escaped = Scan.String(utf8, &i)

                    if escaped then
                        let name = Scan.Unescape(utf8.Slice(opening, i - opening))
                        walker.Property(0, ReadOnlySpan(Encoding.UTF8.GetBytes name), name)
                    else
                        walker.Property(opening + 1, utf8.Slice(opening + 1, i - opening - 2), null)

                    expect <- Colon
                | '}'B ->
                    walker.Pop()
                    i <- i + 1
                    expect <- afterValue ()
                | _ -> Scan.Fail(utf8, i, Scan.Describe(utf8, i) + ", expected a property name")
            | Colon ->
                if b <> ':'B then
                    Scan.Fail(utf8, i, Scan.Describe(utf8, i) + ", expected ':'")

                i <- i + 1
                expect <- Value
            | CommaOrClose ->
                match b with
                | ','B ->
                    i <- i + 1
                    expect <- if walker.InArray then ValueOrClose else NameOrClose
                | ']'B when walker.InArray ->
                    walker.Pop()
                    i <- i + 1
                    expect <- afterValue ()
                | '}'B when not walker.InArray ->
                    walker.Pop()
                    i <- i + 1
                    expect <- afterValue ()
                | _ -> Scan.Fail(utf8, i, Scan.Describe(utf8, i) + ", expected ',' or a closing bracket")
            | _ -> Scan.Fail(utf8, i, Scan.Describe(utf8, i) + " after the end of the document")

            Scan.Trivia(utf8, &i)

    /// Read every key of a UTF-8 JSON document in one pass. Array elements share their parent's path; empty
    /// objects/arrays still define a key. Invalid JSON comes back as an error message, not an exception.
    let parse (utf8: ReadOnlyMemory<byte>) : Result<KeySet, string> =
        let walker = Walker(utf8.Length)

        try
            walk utf8.Span walker

            Ok
                {
                    utf8 = utf8
                    nodes = walker.Nodes
                    leaves = walker.Leaves
                }
        with JsonSyntaxError reason ->
            Error reason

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
