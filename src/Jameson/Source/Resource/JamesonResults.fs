module JamesonResults

open JamesonResult

let GOOD: JamesonResult =
    {
        message = "good to go"
        errorCode = 0
    }

let NOT_SAME =
    {
        message = "all compared files are not same"
        errorCode = 1
    }

let ARGUMENT_LENGTH_ERROR: JamesonResult =
    {
        message = "argument should be one or two"
        errorCode = 1
    }

let INSUFFICIENT_PATH_ARGUMENT: JamesonResult =
    {
        message = "insufficient path argument given"
        errorCode = 1
    }

let ARGUMENT_ERROR: JamesonResult =
    {
        message = "invalid argument"
        errorCode = 1
    }

let INVALID_ARGUMENT (option: string) : JamesonResult =
    {
        message = $"invalid option : {option}"
        errorCode = 1
    }

let NO_OUTPUT_DIRECTORY_ARGUMENT: JamesonResult =
    {
        message = "output directory not specified"
        errorCode = 1
    }

let FILE_NOT_FOUND (targetFile: string) : JamesonResult =
    {
        message = $"file not found : {targetFile}"
        errorCode = 1
    }

let INVALID_COMPARE_TARGET (x: string) (y: string) : JamesonResult =
    {
        message = $"invalid comparing targets : {x}, {y}"
        errorCode = 1
    }

let INVALID_KEYSET: JamesonResult =
    {
        message = $"invalid keyset combination"
        errorCode = 1
    }

let INVALID_PATH_TYPE path : JamesonResult =
    {
        message = $"invalid path argument : {path}"
        errorCode = 1
    }

let INVALID_RUNNER_TYPE: JamesonResult =
    {
        message = "invalid runner type option"
        errorCode = 1
    }

let INVALID_CHECK_CONVENTION_TYPE (convention: string) : JamesonResult =
    {
        message = $"invalid check convention type : {convention} (expected camel, pascal, upper, lower or snake)"
        errorCode = 1
    }

let MISSING_CHECK_CONVENTION_TYPE: JamesonResult =
    {
        message = "check convention type not specified (expected camel, pascal, upper, lower or snake)"
        errorCode = 1
    }

let INVALID_JSON (path: string) (reason: string) : JamesonResult =
    {
        message = $"invalid json : {path} ({reason})"
        errorCode = 1
    }

let CONVENTION_VIOLATION (convention: string) (filename: string) (paths: string list) : JamesonResult =
    let pathLines = paths |> List.map (fun path -> $"\n\t{path}") |> String.concat ""

    {
        message = $"keys not following {convention} in {filename} :{pathLines}"
        errorCode = 1
    }

let NO_COMPARE_TARGET (path: string) : JamesonResult =
    {
        message = $"no json files to compare with : {path}"
        errorCode = 1
    }

let NO_ARGUMENT: JamesonResult =
    {
        message = "no arguments given"
        errorCode = 1
    }

let DIFFERENT_NON_STRICT: JamesonResult =
    {
        message = "compared files have different keys (use --s to fail on differences)"
        errorCode = 0
    }

let YET_IMPLEMENTED: JamesonResult =
    {
        message =
            "this feature isn't implemented yet.\nHow about considering contribute to this project's repository?\nhttps://github.com/JUSTIVE/Jameson"
        errorCode = 1
    }
