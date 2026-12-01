module PrinterUtil

open System
open PrinterType

let showPrint show action =
    match show with
    | true -> action ()
    | false -> ()

/// Colours only reach a terminal; skipping the calls otherwise also keeps redirected output fast.
let private colorsEnabled = not Console.IsOutputRedirected

let initializeColor () =
    if colorsEnabled then
        Console.ResetColor()

/// Run `body` with stdout buffered when it is redirected to a file or pipe. Console writes auto-flush, so
/// printing many keys would otherwise cost a system call per fragment. Colours are only emitted to a terminal,
/// which stays unbuffered so colour changes and text cannot get out of order.
let withBufferedOutput (body: unit -> 'a) : 'a =
    if Console.IsOutputRedirected then
        let original = Console.Out

        use buffered =
            new IO.StreamWriter(Console.OpenStandardOutput(), Console.OutputEncoding, 1 <<< 16, AutoFlush = false)

        Console.SetOut buffered

        try
            body ()
        finally
            buffered.Flush()
            Console.SetOut original
    else
        body ()

let private colorize color =
    if colorsEnabled then
        Console.ForegroundColor <- color

let private write (text: string) = Console.Out.Write text

let printLogo () =
    $"
    d8,                                                         
  `8P                                                          
                                                                
  d88   d888b8b    88bd8b,d88b  d8888b .d888b,d8888b   88bd88b 
  ?88  d8P' ?88    88P'`?8P'?8bd8b_,dP ?8b,  d8P' ?88  88P' ?8b
    88b 88b  ,88b  d88  d88  88P88b       `?8b88b  d88 d88   88P
    `88b`?88P'`88bd88' d88'  88b`?888P'`?888P'`?8888P'd88'   88b
     )88                                                        
    ,88P                                                        
`?888P                                                         
"
    |> Console.Out.WriteLine

let printIndentItem (indentItem: IndentItem) =
    match indentItem with
    | ColorableIndent(colorableIndent, color) ->
        colorize color

        match colorableIndent with
        | OngoingChild -> "│   "
        | MidChild -> "├─  "
        | LastChild -> "└─  "
        |> write

        initializeColor ()
    | EmptyChild -> write "    "
    | NoneChild -> ()

let printIndent (indent: Indent) =
    let midToOngoing indentItem =
        match indentItem with
        | ColorableIndent(colorableIndent, color) ->
            match colorableIndent with
            | MidChild -> ColorableIndent(OngoingChild, color)
            | _ -> ColorableIndent(colorableIndent, color)
        | _ -> indentItem

    match indent with
    | h :: t -> h :: (List.map midToOngoing t)
    | _ -> []
    |> List.rev
    |> List.iter printIndentItem

let print show (indent: Indent) color newline content =
    if show then
        printIndent indent
        colorize color
        write (string content)
        initializeColor ()
        if newline then write "\n" else ()
    else
        ()

let printInline show indent color content = print show indent color false content

let printBool show indent color newline bool =
    print
        show
        indent
        (if bool then
             ConsoleColor.DarkGreen
         else
             ConsoleColor.DarkRed)
        newline
        bool

let printWithOptionName show indent color name printFunction content =
    print show indent ConsoleColor.White false $"{name} : "
    printFunction show [] color true content

let printType show indent typeName =
    print show indent ConsoleColor.White false $"Type Name : "
    print show [] ConsoleColor.DarkYellow true $"{typeName}"

let printEmptyLine () = Console.Out.WriteLine()
