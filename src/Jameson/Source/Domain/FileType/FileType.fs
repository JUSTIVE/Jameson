module FileType

open System
open System.Collections.Generic
open System.IO
open System.IO.Hashing
open System.Text
open System.Buffers
open System.Numerics
open System.Runtime.CompilerServices
open System.Runtime.Intrinsics
open System.Runtime.Intrinsics.Arm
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
/// Built in a single streaming pass over the UTF-8 bytes: each key is identified by a 64-bit hash of its
/// segments (XxHash3 of each name, seeded with its parent's hash), and its path is kept as a chain of `PathNode`s pointing into the document. Path strings are
/// only materialised for the keys someone asks for (usually just the missing ones).
[<CustomEquality; NoComparison>]
type KeySet =
    private
        {
            utf8: ReadOnlyMemory<byte>
            nodes: ResizeArray<PathNode>
            /// path hash -> index of the leaf's last `PathNode` (-1 for the document root)
            leaves: Dictionary<uint64, int>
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

    let private rootHash = 0UL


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

        static member IsHex(b: byte) =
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
        let nodes = ResizeArray<PathNode>(max 16 (capacity / 64))
        let leaves = Dictionary<uint64, int>(max 16 (capacity / 64))
        let mutable hashes = Array.zeroCreate<uint64> 64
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

        /// XxHash3 of the name, seeded with the parent's hash, so a path's hash depends on every segment and their
        /// order. 64 bits: two different keys among 100,000 collide with a probability of about 3e-10.
        static member private ChildHash(parent: uint64, name: ReadOnlySpan<byte>) : uint64 =
            XxHash3.HashToUInt64(name, int64 parent)

        /// Path of the value being read: the document root, the enclosing array, or the pending property.
        [<MethodImpl(MethodImplOptions.AggressiveInlining)>]
        member private _.ValuePath() : struct (uint64 * int) =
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

        [<MethodImpl(MethodImplOptions.AggressiveInlining)>]
        member _.Pop() =
            depth <- depth - 1

            if isEmpty.[depth] then
                leaves.TryAdd(hashes.[depth], nodeOfFrame.[depth]) |> ignore

        [<MethodImpl(MethodImplOptions.AggressiveInlining)>]
        member this.Leaf() =
            let struct (hash, node) = this.ValuePath()
            leaves.TryAdd(hash, node) |> ignore

        [<MethodImpl(MethodImplOptions.AggressiveInlining)>]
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

    /// Byte classes of one 64-byte block, one bit per byte (bit k = byte k).
    [<Struct>]
    type private Classes =
        {
            quote: uint64
            backslash: uint64
            space: uint64
            operator: uint64 // { } [ ] : ,
            slash: uint64
            control: uint64 // < 0x20
        }

    type private Bits =
        /// Pack four 16-byte compare results (each byte 0x00 or 0xFF) into 64 bits. On ARM this is simdjson's
        /// weight-and-pairwise-add, since NEON has no single-instruction movemask.
        [<MethodImpl(MethodImplOptions.AggressiveInlining)>]
        static member Pack(a: Vector128<byte>, b: Vector128<byte>, c: Vector128<byte>, d: Vector128<byte>) : uint64 =
            if AdvSimd.Arm64.IsSupported then
                // Bit weights 1, 2, 4 .. 128 in each half. A constant, so it stays in a register (a static
                // property here was 12% of the profile under Native AOT).
                let w = Vector128.Create(0x8040201008040201UL).AsByte()
                let ab = AdvSimd.Arm64.AddPairwise(a &&& w, b &&& w)
                let cd = AdvSimd.Arm64.AddPairwise(c &&& w, d &&& w)
                let abcd = AdvSimd.Arm64.AddPairwise(ab, cd)
                AdvSimd.Arm64.AddPairwise(abcd, abcd).AsUInt64().ToScalar()
            else
                uint64 (a.ExtractMostSignificantBits())
                ||| (uint64 (b.ExtractMostSignificantBits()) <<< 16)
                ||| (uint64 (c.ExtractMostSignificantBits()) <<< 32)
                ||| (uint64 (d.ExtractMostSignificantBits()) <<< 48)

        [<MethodImpl(MethodImplOptions.AggressiveInlining)>]
        static member Equal(v0, v1, v2, v3, value: byte) =
            let x = Vector128.Create value

            Bits.Pack(
                Vector128.Equals(v0, x),
                Vector128.Equals(v1, x),
                Vector128.Equals(v2, x),
                Vector128.Equals(v3, x)
            )

        [<MethodImpl(MethodImplOptions.AggressiveInlining)>]
        static member IsSpace(v: Vector128<byte>) =
            Vector128.Equals(v, Vector128.Create ' 'B)
            ||| Vector128.Equals(v, Vector128.Create '\n'B)
            ||| Vector128.Equals(v, Vector128.Create '\r'B)
            ||| Vector128.Equals(v, Vector128.Create '\t'B)

        [<MethodImpl(MethodImplOptions.AggressiveInlining)>]
        static member IsOperator(v: Vector128<byte>) =
            // '[' | 0x20 = '{' and ']' | 0x20 = '}', so two compares find all four brackets.
            let folded = v ||| Vector128.Create 0x20uy

            Vector128.Equals(folded, Vector128.Create '{'B)
            ||| Vector128.Equals(folded, Vector128.Create '}'B)
            ||| Vector128.Equals(v, Vector128.Create ':'B)
            ||| Vector128.Equals(v, Vector128.Create ','B)

        [<MethodImpl(MethodImplOptions.AggressiveInlining)>]
        static member IsControl(v: Vector128<byte>) =
            Vector128.LessThan(v, Vector128.Create 0x20uy)

        [<MethodImpl(MethodImplOptions.AggressiveInlining)>]
        static member Classify(block: ReadOnlySpan<byte>) : Classes =
            let v0 = Vector128.Create<byte>(block.Slice(0, 16))
            let v1 = Vector128.Create<byte>(block.Slice(16, 16))
            let v2 = Vector128.Create<byte>(block.Slice(32, 16))
            let v3 = Vector128.Create<byte>(block.Slice(48, 16))

            {
                quote = Bits.Equal(v0, v1, v2, v3, '"'B)
                backslash = Bits.Equal(v0, v1, v2, v3, '\\'B)
                space = Bits.Pack(Bits.IsSpace v0, Bits.IsSpace v1, Bits.IsSpace v2, Bits.IsSpace v3)
                operator = Bits.Pack(Bits.IsOperator v0, Bits.IsOperator v1, Bits.IsOperator v2, Bits.IsOperator v3)
                slash = Bits.Equal(v0, v1, v2, v3, '/'B)
                control = Bits.Pack(Bits.IsControl v0, Bits.IsControl v1, Bits.IsControl v2, Bits.IsControl v3)
            }

        /// Bit k = XOR of bits 0..k: turns quote positions into "inside a string" ranges.
        [<MethodImpl(MethodImplOptions.AggressiveInlining)>]
        static member PrefixXor(x: uint64) =
            let x = x ^^^ (x <<< 1)
            let x = x ^^^ (x <<< 2)
            let x = x ^^^ (x <<< 4)
            let x = x ^^^ (x <<< 8)
            let x = x ^^^ (x <<< 16)
            x ^^^ (x <<< 32)

    let private evenBits = 0x5555555555555555UL

    /// The simdjson approach: classify 64 bytes at a time into bitmasks, work out which bytes are inside strings
    /// with carry-less arithmetic, and visit only the structural positions (brackets, ':', ',', quotes and the
    /// first byte of each number/literal). Returns false when the document has comments; `walk` handles those.
    let private walkBlocks (utf8: ReadOnlySpan<byte>) (walker: Walker) : bool =
        let n = utf8.Length
        let tail = Array.create 64 ' 'B
        let mutable escapedCarry = 0UL // 1 when the next block's first byte follows an odd backslash run
        let mutable inStringCarry = 0UL // all ones when the previous block ended inside a string
        let mutable scalarCarry = 0UL // 1 when the previous block ended inside a number/literal
        let mutable expect = Value
        let mutable stringStart = -1
        let mutable comments = false
        let mutable blockStart = 0

        let afterValue () =
            if walker.Depth = 0 then Finished else CommaOrClose

        let isDelimiter (b: byte) =
            match b with
            | ' 'B
            | '\n'B
            | '\r'B
            | '\t'B
            | '{'B
            | '}'B
            | '['B
            | ']'B
            | ':'B
            | ','B
            | '"'B
            | '/'B -> true
            | _ -> false

        while not comments && blockStart < n do
            let block =
                if blockStart + 64 <= n then
                    utf8.Slice(blockStart, 64)
                else
                    Array.Fill(tail, ' 'B)
                    utf8.Slice(blockStart).CopyTo(Span tail)
                    ReadOnlySpan tail

            let c = Bits.Classify block

            // Bytes preceded by an odd run of backslashes (simdjson's find_escaped).
            let escaped =
                if c.backslash = 0UL then
                    let e = escapedCarry
                    escapedCarry <- 0UL
                    e
                else
                    let backslash = c.backslash &&& ~~~escapedCarry
                    let followsEscape = (backslash <<< 1) ||| escapedCarry
                    let oddStarts = backslash &&& ~~~evenBits &&& ~~~followsEscape
                    let sequencesOnEven = oddStarts + backslash
                    escapedCarry <- if sequencesOnEven < oddStarts then 1UL else 0UL
                    (evenBits ^^^ (sequencesOnEven <<< 1)) &&& followsEscape

            let quotes = c.quote &&& ~~~escaped
            let inString = Bits.PrefixXor quotes ^^^ inStringCarry
            inStringCarry <- uint64 (int64 inString >>> 63)
            let outside = ~~~inString &&& ~~~quotes

            if c.slash &&& outside <> 0UL then
                comments <- true
            else
                let controlInString = c.control &&& inString

                if controlInString <> 0UL then
                    Scan.Fail(
                        utf8,
                        blockStart + BitOperations.TrailingZeroCount controlInString,
                        "control character in string"
                    )

                let mutable escapes = escaped

                while escapes <> 0UL do
                    let at = blockStart + BitOperations.TrailingZeroCount escapes
                    escapes <- escapes &&& (escapes - 1UL)

                    let valid =
                        at < n
                        && match utf8.[at] with
                           | '"'B
                           | '\\'B
                           | '/'B
                           | 'b'B
                           | 'f'B
                           | 'n'B
                           | 'r'B
                           | 't'B -> true
                           | 'u'B ->
                               at + 4 < n
                               && Scan.IsHex utf8.[at + 1]
                               && Scan.IsHex utf8.[at + 2]
                               && Scan.IsHex utf8.[at + 3]
                               && Scan.IsHex utf8.[at + 4]
                           | _ -> false

                    if not valid then
                        Scan.Fail(utf8, at - 1, "invalid escape sequence")

                let scalar = outside &&& ~~~(c.space ||| c.operator)
                let scalarStarts = scalar &&& ~~~((scalar <<< 1) ||| scalarCarry)
                scalarCarry <- scalar >>> 63
                let mutable structurals = (c.operator &&& outside) ||| quotes ||| scalarStarts

                while structurals <> 0UL do
                    let at = blockStart + BitOperations.TrailingZeroCount structurals
                    structurals <- structurals &&& (structurals - 1UL)
                    let b = utf8.[at]

                    match b with
                    | '"'B when stringStart < 0 ->
                        if expect = Value || expect = ValueOrClose || expect = NameOrClose then
                            stringStart <- at
                        else
                            Scan.Fail(utf8, at, Scan.Describe(utf8, at) + ", expected ',' or a closing bracket")
                    | '"'B ->
                        if expect = NameOrClose then
                            let name = utf8.Slice(stringStart + 1, at - stringStart - 1)

                            // Escapes are rare: answer from this block's backslash mask when the whole name is in it.
                            let escaped =
                                if stringStart >= blockStart then
                                    let after = (1UL <<< (stringStart - blockStart + 1)) - 1UL
                                    let before = (1UL <<< (at - blockStart)) - 1UL
                                    c.backslash &&& before &&& ~~~after <> 0UL
                                else
                                    name.Contains '\\'B

                            if escaped then
                                let decoded = Scan.Unescape(utf8.Slice(stringStart, at - stringStart + 1))
                                walker.Property(0, ReadOnlySpan(Encoding.UTF8.GetBytes decoded), decoded)
                            else
                                walker.Property(stringStart + 1, name, null)

                            expect <- Colon
                        else
                            walker.Leaf()
                            expect <- afterValue ()

                        stringStart <- -1
                    | '{'B
                    | '['B when expect = Value || expect = ValueOrClose ->
                        let array = b = '['B
                        walker.Push array
                        expect <- if array then ValueOrClose else NameOrClose
                    | ']'B when expect = ValueOrClose || (expect = CommaOrClose && walker.InArray) ->
                        walker.Pop()
                        expect <- afterValue ()
                    | '}'B when expect = NameOrClose || (expect = CommaOrClose && not walker.InArray) ->
                        walker.Pop()
                        expect <- afterValue ()
                    | ':'B when expect = Colon -> expect <- Value
                    | ','B when expect = CommaOrClose -> expect <- if walker.InArray then ValueOrClose else NameOrClose
                    | _ when
                        (expect = Value || expect = ValueOrClose)
                        && (b = 't'B || b = 'f'B || b = 'n'B || b = '-'B || (b >= '0'B && b <= '9'B))
                        ->
                        let mutable i = at

                        match b with
                        | 't'B -> Scan.Literal(utf8, &i, "true"B)
                        | 'f'B -> Scan.Literal(utf8, &i, "false"B)
                        | 'n'B -> Scan.Literal(utf8, &i, "null"B)
                        | _ -> Scan.Number(utf8, &i)

                        if i < n && not (isDelimiter utf8.[i]) then
                            Scan.Fail(utf8, i, Scan.Describe(utf8, i))

                        walker.Leaf()
                        expect <- afterValue ()
                    | _ ->
                        let hint =
                            match expect with
                            | NameOrClose -> ", expected a property name"
                            | Colon -> ", expected ':'"
                            | CommaOrClose -> ", expected ',' or a closing bracket"
                            | Finished -> " after the end of the document"
                            | _ -> ""

                        Scan.Fail(utf8, at, Scan.Describe(utf8, at) + hint)

                blockStart <- blockStart + 64

        if comments then
            false
        else
            if inStringCarry <> 0UL then
                Scan.Fail(utf8, stringStart, "unterminated string")

            if expect <> Finished then
                Scan.Fail(utf8, n, "unexpected end of input")

            true

    /// Read every key of a UTF-8 JSON document in one pass. Array elements share their parent's path; empty
    /// objects/arrays still define a key. Invalid JSON comes back as an error message, not an exception.
    let parse (utf8: ReadOnlyMemory<byte>) : Result<KeySet, string> =
        try
            let walker =
                let blocks = Walker(utf8.Length)

                if walkBlocks utf8.Span blocks then
                    blocks
                else
                    // Comments: the byte-by-byte scanner skips them.
                    let bytes = Walker(utf8.Length)
                    walk utf8.Span bytes
                    bytes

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

    /// Writes a key's path straight from the document's bytes (":" + escaped name per level) and decodes it
    /// once, instead of decoding, escaping and concatenating every segment. ':' and '\' are ASCII and never part
    /// of a multi-byte UTF-8 sequence, so escaping bytes is the same as escaping characters.
    type private PathWriter(keys: KeySet) =
        let mutable buffer = Array.zeroCreate<byte> 256
        let mutable length = 0
        let chain = ResizeArray<int>(16)

        member private _.Segment(name: ReadOnlySpan<byte>) =
            if length + 1 + 2 * name.Length > buffer.Length then
                Array.Resize(&buffer, max (buffer.Length * 2) (length + 1 + 2 * name.Length))

            buffer.[length] <- ':'B
            length <- length + 1

            for i in 0 .. name.Length - 1 do
                let b = name.[i]

                if b = ':'B || b = '\\'B then
                    buffer.[length] <- '\\'B
                    length <- length + 1

                buffer.[length] <- b
                length <- length + 1

        /// The path of a leaf, or null when a segment had JSON escapes (those keep the decoded-string route).
        member this.TryPath(leafNode: int) : string | null =
            length <- 0
            chain.Clear()
            let mutable index = leafNode
            let mutable plain = true

            while plain && index >= 0 do
                let node = keys.nodes.[index]
                plain <- isNull node.escapedName
                chain.Add index
                index <- node.parent

            if not plain then
                null
            else
                let utf8 = keys.utf8.Span

                for i in chain.Count - 1 .. -1 .. 0 do
                    let node = keys.nodes.[chain.[i]]
                    this.Segment(utf8.Slice(node.nameStart, node.nameLength))

                Encoding.UTF8.GetString(buffer, 0, length)

    /// Merge the sorted runs src[lo..mid) and src[mid..hi) into dst[lo..hi).
    let private mergeRuns (src: string[]) (dst: string[]) lo mid hi =
        let mutable left = lo
        let mutable right = mid

        for target in lo .. hi - 1 do
            if
                right >= hi
                || (left < mid && String.CompareOrdinal(src.[left], src.[right]) <= 0)
            then
                dst.[target] <- src.[left]
                left <- left + 1
            else
                dst.[target] <- src.[right]
                right <- right + 1

    /// Ordinal sort. Sorting 100,000 paths is most of `-w`, so large arrays are sorted in chunks on several cores
    /// and merged pairwise (each round of merges also in parallel). The order is exactly `Array.Sort`'s.
    let private sortOrdinal (paths: string[]) : string[] =
        let chunks = min Environment.ProcessorCount 8

        if paths.Length < 16384 || chunks < 2 then
            Array.Sort(paths, StringComparer.Ordinal)
            paths
        else
            let size = (paths.Length + chunks - 1) / chunks

            let first =
                Array.init chunks (fun c -> struct (c * size, min paths.Length ((c + 1) * size)))

            Threading.Tasks.Parallel.For(
                0,
                chunks,
                fun c ->
                    let struct (lo, hi) = first.[c]
                    Array.Sort(paths, lo, hi - lo, StringComparer.Ordinal)
            )
            |> ignore

            let mutable src = paths
            let mutable dst = Array.zeroCreate<string> paths.Length
            let mutable runs = first

            while runs.Length > 1 do
                let from, into, current = src, dst, runs
                let pairs = (current.Length + 1) / 2

                let merged =
                    Array.init pairs (fun p ->
                        let struct (lo, _) = current.[2 * p]
                        let struct (_, hi) = current.[min (2 * p + 1) (current.Length - 1)]
                        struct (lo, hi))

                Threading.Tasks.Parallel.For(
                    0,
                    pairs,
                    fun p ->
                        let struct (lo, mid) = current.[2 * p]

                        if 2 * p + 1 < current.Length then
                            let struct (_, hi) = current.[2 * p + 1]
                            mergeRuns from into lo mid hi
                        else
                            Array.Copy(from, lo, into, lo, mid - lo)
                )
                |> ignore

                src <- into
                dst <- from
                runs <- merged

            src

    let sortedPaths (keys: KeySet) : string list =
        let writer = PathWriter keys
        let paths = Array.zeroCreate<string> keys.leaves.Count
        let mutable i = 0

        for node in keys.leaves.Values do
            paths.[i] <-
                match writer.TryPath node with
                | null -> (entryAt keys node).path
                | path -> path

            i <- i + 1

        sortOrdinal paths |> List.ofArray

    /// Keys of `theirs` that `mine` lacks, sorted by path. Only these paths are materialised.
    let missingFrom (mine: KeySet) (theirs: KeySet) : KeyEntry list =
        let missing = ResizeArray<KeyEntry>()

        for KeyValue(hash, node) in theirs.leaves do
            if not (mine.leaves.ContainsKey hash) then
                missing.Add(entryAt theirs node)

        byPath missing
