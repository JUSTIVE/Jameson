# 벤치마크 결과

측정 대상: JSON 문서 두 개가 주어졌을 때 각 쪽에 없는 키를 찾는 작업입니다.
키 집합을 직접 만드는 구현은 모두 Jameson과 같은 경로 규칙을 따릅니다. 객체 키는 `:`로 이어 붙이고, 배열 원소는
부모 경로를 함께 쓰며, 빈 객체/배열도 키 하나로 셉니다. 이 구현들이 찾아낸 누락 키 개수가 모두 같지 않으면
벤치마크는 실행되지 않습니다.

- **데이터**: `TestData.fs`가 만드는 합성 i18n 파일입니다. `Keys`개의 리프 키가 3단계로 중첩돼 있고, 50번째 값마다
  배열이며, 값은 한국어와 영어가 섞여 있습니다(키 10만 개 = 파일 하나에 6.2 MB). 대상 파일은 키의 약 0.5%가 빠져 있고
  약 0.5%가 더 있습니다. 공통 키의 값은 모두 같아서, diff 라이브러리도 Jameson이 찾는 구조 차이만 보게 됩니다.
- **입력 형식**: Jameson과 System.Text.Json은 UTF-8 바이트(디스크에서 읽은 그대로)를 받고, 나머지는 각 라이브러리 API가
  받는 문자열을 받습니다.
- **diff 라이브러리**(`JsonDiffPatch.Net`, `SystemTextJson.JsonDiffPatch`)는 값까지 비교하는 전체 diff를 계산하므로
  키 비교보다 하는 일이 많습니다. 바로 가져다 쓸 수 있는 대안이라서 비교에 넣었습니다.
- **하한선(Floor)**: 두 문서를 `Utf8JsonReader`로 토큰 단위로 한 번 읽기만 하고 아무것도 하지 않는 시간입니다.
  한 파일을 여러 스레드로 나눠 읽을 수 없으므로, 어떤 구현도 이보다 크게 빠를 수 없습니다.
- **환경**: BenchmarkDotNet 0.15.8, in-process 툴체인, Apple M4 Pro, macOS 27.2, .NET 11.0.0
  (net10.0 어셈블리를 roll forward해서 실행). 같은 머신에서도 실행할 때마다 ±20% 정도 차이가 납니다.

재현 방법:

```bash
dotnet run -c Release --project bench/Jameson.Benchmarks -- --filter '*' --inProcess
```

## 최적화 단계별 변화 (키 100,000개)

| 단계 | Jameson | 끝까지 실행 (파일 읽기 포함) | 할당량 |
|---|---:|---:|---:|
| 처음: FSharp.Data + F# `Set` | 457 ms | 479 ms | 463 MB |
| 2단계: System.Text.Json `JsonDocument` + `Dictionary` | 77 ms | 78 ms | 53 MB |
| **3단계: 스트리밍 1회 + 해시 경로 + 병렬** | **15.6 ms** | **11.3 ms** | **32 MB** |
| 하한선: `Utf8JsonReader`로 읽기만 함 | 8.2 ms | | 0 |

처음 대비 **29배**(실제 앱 기준 42배) 빨라졌고, 메모리는 **14배** 적게 씁니다.
순차 실행 기준으로 하한선의 1.9배이고, 파일 두 개를 동시에 읽는 실제 앱은 하한선의 1.4배입니다.

### 크기별 (3단계)

| 키 개수 | 처음 | 2단계 | 3단계 | 처음 대비 |
|---:|---:|---:|---:|---:|
| 1,000 | 2.31 ms | 0.30 ms | 0.14 ms | **17배** |
| 10,000 | 45.8 ms | 6.2 ms | 1.56 ms | **29배** |
| 100,000 | 457 ms | 77 ms | 15.6 ms | **29배** |

### 무엇이 바뀌었나

**2단계**
1. FSharp.Data의 `JsonValue`를 System.Text.Json `JsonDocument`로 바꿨습니다.
2. JSON 값까지 레코드 전체를 구조적으로 비교하던 `Set<PseudoJson>`(균형 트리)을 경로를 키로 쓰는 `Dictionary`로 바꿨습니다.
3. diff는 빠진 키만 만들도록 했습니다.

**3단계**
1. **스트리밍 1회**: `JsonDocument` 트리를 만들지 않고, `Utf8JsonReader`로 파일을 한 번만 훑습니다.
2. **경로 대신 해시**: 각 키는 XxHash3 두 개를 이어 만든 128비트 해시로 식별합니다. 부모 경로의 해시를 시드로 써서 한 단계씩
   이어 붙입니다. 키 이름은 문자열로 만들지 않고 원본 바이트의 위치만 기록합니다. 경로 문자열은 출력할 키(보통 누락 키
   몇 개)에 대해서만 만들고, 파일을 다시 읽지 않아도 됩니다.
3. **병렬**: 원본과 대상 파일을 동시에 읽고, 양쪽 방향 비교도 동시에 합니다. 실패는 여전히 양쪽 것을 모두 모아 보고합니다.
4. **필요할 때만 계산**: `-c`의 경로 조각, `-w`의 전체 키 목록, `--f`의 `JsonNode` 트리는 해당 옵션을 쓸 때만 만듭니다.

시도했다가 되돌린 것: 직접 만든 open-addressing 해시 테이블은 .NET `Dictionary`보다 느려서(15.9 → 20.1 ms) 쓰지 않았습니다.

### 100배는 왜 안 되나

77 ms의 100배는 0.77 ms인데, 두 파일(12.4 MB)을 `Utf8JsonReader`로 읽기만 해도 8.2 ms가 걸립니다.
JSON은 앞에서부터 차례로 읽어야 해서 한 파일을 여러 스레드로 나눠 읽을 수 없습니다. 두 파일을 동시에 읽는 약 4 ms가
실질적인 바닥이고, 지금 실제 앱은 11.3 ms입니다.

## 다른 라이브러리와 비교 (3단계)

| 구현 | 키 1천 | 키 1만 | 키 10만 | 할당량 (10만) |
|---|---:|---:|---:|---:|
| 하한선: `Utf8JsonReader`로 읽기만 함 | 0.08 ms | 0.84 ms | 8.2 ms | 0 |
| **Jameson** | **0.14 ms** | **1.56 ms** | **15.6 ms** | **32 MB** |
| Jameson 끝까지 실행 (파일 읽기, 병렬 로드) | 0.11 ms | 1.11 ms | 11.3 ms | 46 MB |
| System.Text.Json (UTF-8) + HashSet (손으로 짠 구현) | 0.22 ms | 4.2 ms | 48 ms | 35 MB |
| SystemTextJson.JsonDiffPatch (전체 diff) | 0.42 ms | 5.3 ms | 95 ms | 69 MB |
| FSharp.Data + HashSet | 0.35 ms | 7.5 ms | 112 ms | 93 MB |
| JsonDiffPatch.Net (전체 diff) | 0.43 ms | 10.5 ms | 175 ms | 116 MB |
| Newtonsoft.Json + HashSet | 0.48 ms | 10.2 ms | 201 ms | 134 MB |

이제 Jameson은 비교한 모든 구현보다 빠릅니다. 손으로 짠 System.Text.Json + `HashSet` 구현보다도 **3.1배**,
값까지 비교하는 SystemTextJson.JsonDiffPatch보다 **6배**, Newtonsoft.Json보다 **13배** 빠릅니다.

처음 Jameson은 모든 크기에서 가장 느렸습니다. 키 10만 개에서 System.Text.Json + HashSet보다 7.5배 느렸고 메모리는 13배
더 썼습니다.

BenchmarkDotNet 원본 보고서는 [`results/`](results/)에 있습니다. 순서대로 `before-optimization.md`(처음),
`after-optimization.md`(2단계), `after-streaming.md`(3단계)입니다.
