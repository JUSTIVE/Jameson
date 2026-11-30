module Errors

open System.IO
open FileType
open Diff

/// Every way a Jameson run can fail. Nothing outside this type is allowed to escape to the user.
[<RequireQualifiedAccess>]
type JamesonError =
    // command line
    | NoArgument
    | MissingCommand
    | MultipleCommands
    | InvalidArgument of argument: string
    | InsufficientPathArgument
    | MissingCheckConventionType
    | InvalidCheckConventionType of value: string
    | OptionNotApplicable of option: string * command: string
    // file system
    | FileNotFound of path: string
    | InvalidPathType of path: string
    | NoCompareTarget of path: string
    | FileAccessFailed of path: string * reason: string
    | FileWriteFailed of path: string * reason: string
    // file content
    | InvalidJson of path: string * reason: string
    // comparison
    | NotSame of diff: DiffFile
    | ConventionViolation of convention: string * filename: string * paths: string list
    /// Last-resort wrapper for an exception nothing else anticipated.
    | Unexpected of reason: string

/// Every way a Jameson run can succeed.
[<RequireQualifiedAccess>]
type JamesonSuccess =
    | AllSame
    /// Keys differ, but `--s` was not given.
    | DifferentKeys
    | HelpShown
    | KeysListed

type JamesonResult<'a> = Result<'a, JamesonError list>

module JamesonError =
    let private conventionHint = "expected camel, pascal, upper, lower or snake"

    let message (error: JamesonError) : string =
        match error with
        | JamesonError.NoArgument -> "no arguments given"
        | JamesonError.MissingCommand -> "no command given (use -t, -g, -w or --h)"
        | JamesonError.MultipleCommands -> "only one of -t, -g or -w can be given"
        | JamesonError.InvalidArgument argument -> $"invalid option : {argument}"
        | JamesonError.InsufficientPathArgument -> "insufficient path argument given"
        | JamesonError.MissingCheckConventionType -> $"check convention type not specified ({conventionHint})"
        | JamesonError.InvalidCheckConventionType value -> $"invalid check convention type : {value} ({conventionHint})"
        | JamesonError.OptionNotApplicable(option, command) -> $"{option} can't be used with {command}"
        | JamesonError.FileNotFound path -> $"file not found : {path}"
        | JamesonError.InvalidPathType path -> $"invalid path argument : {path}"
        | JamesonError.NoCompareTarget path -> $"no json files to compare with : {path}"
        | JamesonError.FileAccessFailed(path, reason) -> $"cannot access : {path} ({reason})"
        | JamesonError.FileWriteFailed(path, reason) -> $"cannot write : {path} ({reason})"
        | JamesonError.InvalidJson(path, reason) -> $"invalid json : {path} ({reason})"
        | JamesonError.NotSame _ -> "all compared files are not same"
        | JamesonError.ConventionViolation(convention, filename, paths) ->
            let pathLines = paths |> List.map (fun path -> $"\n\t{path}") |> String.concat ""
            $"keys not following {convention} in {filename} :{pathLines}"
        | JamesonError.Unexpected reason -> $"unexpected error : {reason}"

    /// Exit codes by category, so scripts can tell a failed check from a misuse of the tool:
    /// 1 = keys/conventions don't match, 2 = invalid command line, 3 = file problem, 70 = bug.
    /// The match is exhaustive on purpose: a new error case must choose its category.
    let errorCode (error: JamesonError) : int =
        match error with
        | JamesonError.NotSame _
        | JamesonError.ConventionViolation _ -> 1
        | JamesonError.NoArgument
        | JamesonError.MissingCommand
        | JamesonError.MultipleCommands
        | JamesonError.InvalidArgument _
        | JamesonError.InsufficientPathArgument
        | JamesonError.MissingCheckConventionType
        | JamesonError.InvalidCheckConventionType _
        | JamesonError.OptionNotApplicable _ -> 2
        | JamesonError.FileNotFound _
        | JamesonError.InvalidPathType _
        | JamesonError.NoCompareTarget _
        | JamesonError.FileAccessFailed _
        | JamesonError.FileWriteFailed _
        | JamesonError.InvalidJson _ -> 3
        | JamesonError.Unexpected _ -> 70

    /// The diff that explains the failure, if any.
    let diff (error: JamesonError) : DiffFile option =
        match error with
        | JamesonError.NotSame diffFile -> Some diffFile
        | _ -> None

    let ofPathProblem (path: string) (problem: PathProblem) : JamesonError =
        match problem with
        | Missing -> JamesonError.FileNotFound path
        | NotAFile
        | NotADirectory -> JamesonError.InvalidPathType path
        | Inaccessible reason -> JamesonError.FileAccessFailed(path, reason)

    /// Run a file system action, turning any exception into a `JamesonError` about `path`.
    let tryIO (path: string) (action: unit -> 'a) : Result<'a, JamesonError> =
        try
            Ok(action ())
        with
        | :? FileNotFoundException
        | :? DirectoryNotFoundException -> Error(JamesonError.FileNotFound path)
        | ex -> Error(JamesonError.FileAccessFailed(path, ex.Message))

    /// Run a write action, turning any exception into `FileWriteFailed` for `path`.
    let tryWrite (path: string) (action: unit -> unit) : Result<unit, JamesonError> =
        try
            Ok(action ())
        with ex ->
            Error(JamesonError.FileWriteFailed(path, ex.Message))

module JamesonSuccess =
    let message (success: JamesonSuccess) : string =
        match success with
        | JamesonSuccess.AllSame
        | JamesonSuccess.HelpShown
        | JamesonSuccess.KeysListed -> "good to go"
        | JamesonSuccess.DifferentKeys -> "compared files have different keys (use --s to fail on differences)"

    let errorCode (_: JamesonSuccess) : int = 0
