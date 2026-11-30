module Help

open JamesonResult
open JamesonResults
open PrinterUtil
open System

let printUsage () =
    $"usage :

    jameson -t <sourceFilePath> <targetFilePath>\tcompare <sourceFile> with <targetFile>
    jameson -g <sourceFilePath> \t\t\tcompare <sourceFile> with all neighbour files
    jameson -w <sourceFilePath> \t\t\tshow all keys of <sourceFile>

options :

    -c <camel|pascal|upper|lower|snake>\tcheck key naming convention
    --s\t\t\t\t\tcompare strictly. will return 0 only when all the files have same key
    --v\t\t\t\t\tshow log verbosely
    --h\t\t\t\t\tshow help
    -o <outputDirectory>\t\t(not implemented yet) dump diff file to <outputDirectory>
    --f\t\t\t\t\t(not implemented yet) auto generate missing keys
        "
    |> printfn "%s"

let help () : JamesonResult =
    printLogo ()
    printUsage ()
    GOOD
