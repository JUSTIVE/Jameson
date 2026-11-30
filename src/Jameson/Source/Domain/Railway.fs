/// Railway Oriented Programming primitives: every fallible step returns a `Result`,
/// `let!` stays on the success track, `and!` runs steps side by side and collects all failures.
module Railway

type NonEmptyList<'a> = { Head: 'a; Tail: 'a list }

module NonEmptyList =
    let ofList (list: 'a list) : NonEmptyList<'a> option =
        match list with
        | head :: tail -> Some { Head = head; Tail = tail }
        | [] -> None

    let toList (list: NonEmptyList<'a>) : 'a list = list.Head :: list.Tail

[<RequireQualifiedAccess>]
module Result =
    /// Lift a single error onto the error-list track.
    let mapErrorToList (result: Result<'a, 'e>) : Result<'a, 'e list> = Result.mapError List.singleton result

    /// Combine two results, keeping the errors of both when both fail.
    let zip (a: Result<'a, 'e list>) (b: Result<'b, 'e list>) : Result<'a * 'b, 'e list> =
        match a, b with
        | Ok a, Ok b -> Ok(a, b)
        | Error e1, Error e2 -> Error(e1 @ e2)
        | Error e, Ok _
        | Ok _, Error e -> Error e

    /// Apply `f` to every item, collecting every error instead of stopping at the first one.
    let traverse (f: 'a -> Result<'b, 'e list>) (items: 'a list) : Result<'b list, 'e list> =
        List.foldBack (fun item state -> zip (f item) state |> Result.map (fun (x, xs) -> x :: xs)) items (Ok [])

    /// `Ok ()` when there are no errors, otherwise `Error errors`.
    let ofErrors (errors: 'e list) : Result<unit, 'e list> =
        match errors with
        | [] -> Ok()
        | errors -> Error errors

type ResultBuilder() =
    member _.Return(value) = Ok value
    member _.ReturnFrom(result: Result<_, _>) = result
    member _.Zero() = Ok()
    member _.Bind(result, binder) = Result.bind binder result
    member _.BindReturn(result, mapping) = Result.map mapping result
    /// Enables applicative `and!`, accumulating errors from every source.
    member _.MergeSources(a, b) = Result.zip a b

let result = ResultBuilder()
