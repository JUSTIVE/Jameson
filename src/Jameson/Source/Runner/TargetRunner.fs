module TargetRunner

open JsonLoader
open JsonParser
open JamesonOption
open FileType
open JamesonResult
open JamesonResults
open Compare
open Diff
open State

let run jamesonOption (targetRunnerOption: TargetRunnerOption) : Result<DiffResults.t, JamesonFail.t list> =
    let readKeyFileSetResult =
        readJSONFile >> Result.map parse >> Result.mapError JamesonFail.Default
        //match readJSONFile path with
        //| Fail(jamesonResult) -> Fail    <| JamesonFail_ jamesonResult None
        //| Success(jsonValue)  -> Success <| parse jsonValue

    let source = targetRunnerOption.source
    let target = targetRunnerOption.target
    let originFileKeySetResult = readKeyFileSetResult source.path
    let targetFileKeySetResult = readKeyFileSetResult target.path

    let compareStep originFileKeySet comparingFileKeySet =
        let originResult =
            compare (source, OriginFile, originFileKeySet) (target, CompareeFile, comparingFileKeySet)

        let compareeResult =
            compare (target, CompareeFile, comparingFileKeySet) (source, OriginFile, originFileKeySet)

        let strictStep originFile compareeFile =
            let diffResults = DiffResults.make originFile [ compareeFile ]

            match originFile, compareeFile with
            | Same _, Same _ -> Ok diffResults
            | Same _, Different(fileArgument, difflineList)
            | Different(fileArgument, difflineList), Same _ ->
                Error [ JamesonFail.make NOT_SAME (Some(Different(fileArgument, difflineList))) ]
            | Different(fileArgumentA, difflineListA), Different(fileArgumentB, difflineListB) ->
                Error[JamesonFail.make NOT_SAME (Some(Different(fileArgumentA, difflineListA)))
                      JamesonFail.make NOT_SAME (Some(Different(fileArgumentB, difflineListB)))]

        HandleResultTuple (originResult, compareeResult) (strictStep)

    HandleResultTuple (originFileKeySetResult, targetFileKeySetResult) (compareStep)
