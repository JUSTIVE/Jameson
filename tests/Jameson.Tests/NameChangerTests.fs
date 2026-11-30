module NameChangerTests

open Invocation
open Expecto
open NameChanger

let stringTestRunner action (input: string) (expected: string) () =
    Expect.equal (action input) expected $"\"{input}\" should become \"{expected}\""

let singleStringTestGen convention =
    stringTestRunner (setNameConvention convention)

let camelSingleStringTest = singleStringTestGen (HeadCharConventionType CamelCase)

let Test_SingleStringCamelCase_Upper =
    camelSingleStringTest "CAMELIZETHIS" "cAMELIZETHIS"

let Test_SingleStringCamelCase_Lower =
    camelSingleStringTest "camelizethis" "camelizethis"

let Test_SingleStringCamelCase_Camel =
    camelSingleStringTest "camelizeThis" "camelizeThis"

let Test_SingleStringCamelCase_Pascal =
    camelSingleStringTest "CamelizeThis" "camelizeThis"

let Test_SingleStringCamelCase_Snake =
    camelSingleStringTest "camelize_this" "camelizeThis"

let pascalSingleStringTest = singleStringTestGen (HeadCharConventionType PascalCase)

let Test_SingleStringPascalCase_Upper =
    pascalSingleStringTest "PASCALIZETHIS" "PASCALIZETHIS"

let Test_SingleStringPascalCase_Lower =
    pascalSingleStringTest "pascalizethis" "Pascalizethis"

let Test_SingleStringPascalCase_Camel =
    pascalSingleStringTest "pascalizeThis" "PascalizeThis"

let Test_SingleStringPascalCase_Pascal =
    pascalSingleStringTest "PascalizeThis" "PascalizeThis"

let Test_SingleStringPascalCase_Snake =
    pascalSingleStringTest "pascalize_this" "PascalizeThis"

let upperSingleStringTest = singleStringTestGen (SimpleConventionType UpperCase)
let Test_SingleStringUpperCase_Upper = upperSingleStringTest "UPPERTHIS" "UPPERTHIS"
let Test_SingleStringUpperCase_Lower = upperSingleStringTest "upperthis" "UPPERTHIS"
let Test_SingleStringUpperCase_Camel = upperSingleStringTest "upperThis" "UPPERTHIS"

let Test_SingleStringUpperCase_Pascal =
    upperSingleStringTest "UpperThis" "UPPERTHIS"

let Test_SingleStringUpperCase_Snake =
    upperSingleStringTest "upper_this" "UPPERTHIS"

let lowerSingleStringTest = singleStringTestGen (SimpleConventionType LowerCase)
let Test_SingleStringLowerCase_Upper = lowerSingleStringTest "LOWERTHIS" "lowerthis"
let Test_SingleStringLowerCase_Lower = lowerSingleStringTest "lowerthis" "lowerthis"
let Test_SingleStringLowerCase_Camel = lowerSingleStringTest "lowerThis" "lowerthis"

let Test_SingleStringLowerCase_Pascal =
    lowerSingleStringTest "LowerThis" "lowerthis"

let Test_SingleStringLowerCase_Snake =
    lowerSingleStringTest "lower_this" "lowerthis"

let snakeSingleStringTest = singleStringTestGen (ComplexConventionType SnakeCase)

let Test_SingleStringSnakeCase_Upper =
    snakeSingleStringTest "SNAKETHIS" "s_n_a_k_e_t_h_i_s"

let Test_SingleStringSnakeCase_Lower = snakeSingleStringTest "snakethis" "snakethis"

let Test_SingleStringSnakeCase_Camel =
    snakeSingleStringTest "snakeThis" "snake_this"

let Test_SingleStringSnakeCase_Pascal =
    snakeSingleStringTest "SnakeThis" "snake_this"

let Test_SingleStringSnakeCase_Snake =
    snakeSingleStringTest "snake_this" "snake_this"

let Test_EmptyString_Camel () =
    // Empty segments come from leading/trailing/double underscores and must not crash.
    Expect.equal (setNameConvention (HeadCharConventionType CamelCase) "") "" ""

let Test_DoubleUnderscore_Pascal () =
    Expect.equal (setNameConvention (HeadCharConventionType PascalCase) "_a__b_") "AB" ""

let Test_ConventionViolations () =
    let keySet =
        JsonParser.parse (FSharp.Data.JsonValue.Parse """{"okKey": 1, "bad_key": {"alsoOk": 2}, "Bad": 3}""")

    Expect.equal
        (conventionViolations (HeadCharConventionType CamelCase) keySet)
        [ ":Bad"; ":bad_key:alsoOk" ]
        "only keys that change under camelCase are reported"

[<Tests>]
let tests =
    testList
        "NameChanger"
        [
            testCase "Test_EmptyString_Camel" Test_EmptyString_Camel
            testCase "Test_DoubleUnderscore_Pascal" Test_DoubleUnderscore_Pascal
            testCase "Test_ConventionViolations" Test_ConventionViolations
            testCase "Test_SingleStringCamelCase_Upper" Test_SingleStringCamelCase_Upper
            testCase "Test_SingleStringCamelCase_Lower" Test_SingleStringCamelCase_Lower
            testCase "Test_SingleStringCamelCase_Camel" Test_SingleStringCamelCase_Camel
            testCase "Test_SingleStringCamelCase_Pascal" Test_SingleStringCamelCase_Pascal
            testCase "Test_SingleStringCamelCase_Snake" Test_SingleStringCamelCase_Snake
            testCase "Test_SingleStringPascalCase_Upper" Test_SingleStringPascalCase_Upper
            testCase "Test_SingleStringPascalCase_Lower" Test_SingleStringPascalCase_Lower
            testCase "Test_SingleStringPascalCase_Camel" Test_SingleStringPascalCase_Camel
            testCase "Test_SingleStringPascalCase_Pascal" Test_SingleStringPascalCase_Pascal
            testCase "Test_SingleStringPascalCase_Snake" Test_SingleStringPascalCase_Snake
            testCase "Test_SingleStringUpperCase_Upper" Test_SingleStringUpperCase_Upper
            testCase "Test_SingleStringUpperCase_Lower" Test_SingleStringUpperCase_Lower
            testCase "Test_SingleStringUpperCase_Camel" Test_SingleStringUpperCase_Camel
            testCase "Test_SingleStringUpperCase_Pascal" Test_SingleStringUpperCase_Pascal
            testCase "Test_SingleStringUpperCase_Snake" Test_SingleStringUpperCase_Snake
            testCase "Test_SingleStringLowerCase_Upper" Test_SingleStringLowerCase_Upper
            testCase "Test_SingleStringLowerCase_Lower" Test_SingleStringLowerCase_Lower
            testCase "Test_SingleStringLowerCase_Camel" Test_SingleStringLowerCase_Camel
            testCase "Test_SingleStringLowerCase_Pascal" Test_SingleStringLowerCase_Pascal
            testCase "Test_SingleStringLowerCase_Snake" Test_SingleStringLowerCase_Snake
            testCase "Test_SingleStringSnakeCase_Upper" Test_SingleStringSnakeCase_Upper
            testCase "Test_SingleStringSnakeCase_Lower" Test_SingleStringSnakeCase_Lower
            testCase "Test_SingleStringSnakeCase_Camel" Test_SingleStringSnakeCase_Camel
            testCase "Test_SingleStringSnakeCase_Pascal" Test_SingleStringSnakeCase_Pascal
            testCase "Test_SingleStringSnakeCase_Snake" Test_SingleStringSnakeCase_Snake
        ]
