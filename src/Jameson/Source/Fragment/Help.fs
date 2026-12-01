module Help

open Errors
open PrinterUtil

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
    -o <outputDirectory>\t\tdump <source>_vs_<target>.diff.json files to <outputDirectory>
    --f\t\t\t\t\tauto generate missing keys into <name>.filled.json (values copied from the other file)
        "
    |> System.Console.Out.WriteLine

let help () : JamesonSuccess =
    printLogo ()
    printUsage ()
    JamesonSuccess.HelpShown
