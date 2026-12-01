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
- **참고: `Utf8JsonReader` 스캔**: 두 문서를 `Utf8JsonReader`로 토큰 단위로 한 번 읽기만 하는 시간입니다. 3단계까지는
  이것이 하한선이었지만, 4단계부터 Jameson은 `Utf8JsonReader`를 쓰지 않으므로 이제는 비교용 기준점입니다.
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
| 3단계: `Utf8JsonReader` 스트리밍 1회 + 해시 경로 + 병렬 | 15.6 ms | 11.3 ms | 32 MB |
| **4단계: 직접 만든 스캐너 + 해시 1회** | **11.5 ms** | **8.8 ms** | **27 MB** |
| 참고: `Utf8JsonReader`로 읽기만 함 | 7.9 ms | | 0 |

처음 대비 **40배**(실제 앱 기준 **54배**) 빨라졌고, 메모리는 **17배** 적게 씁니다.
3단계 대비로는 26%(실제 앱 22%) 빨라졌습니다.

### 크기별

| 키 개수 | 처음 | 2단계 | 3단계 | 4단계 | 처음 대비 |
|---:|---:|---:|---:|---:|---:|
| 1,000 | 2.31 ms | 0.30 ms | 0.14 ms | 0.12 ms | **19배** |
| 10,000 | 45.8 ms | 6.2 ms | 1.56 ms | 1.22 ms | **38배** |
| 100,000 | 457 ms | 77 ms | 15.6 ms | 11.5 ms | **40배** |

(키 1천 개의 4단계 값은 중앙값입니다. 해당 실행에 GC로 인한 이상치가 있어 평균이 0.19 ms로 튀었습니다.)

### 무엇이 바뀌었나

**2단계**
1. FSharp.Data의 `JsonValue`를 System.Text.Json `JsonDocument`로 바꿨습니다.
2. JSON 값까지 레코드 전체를 구조적으로 비교하던 `Set<PseudoJson>`(균형 트리)을 경로를 키로 쓰는 `Dictionary`로 바꿨습니다.
3. diff는 빠진 키만 만들도록 했습니다.

**3단계**
1. **스트리밍 1회**: `JsonDocument` 트리를 만들지 않고, `Utf8JsonReader`로 파일을 한 번만 훑습니다.
2. **경로 대신 해시**: 각 키는 128비트 해시로 식별하고, 부모 경로의 해시에 이어 붙여 만듭니다. 키 이름은 문자열로 만들지
   않고 원본 바이트의 위치만 기록합니다. 경로 문자열은 출력할 키(보통 누락 키 몇 개)에 대해서만 만듭니다.
3. **병렬**: 원본과 대상 파일을 동시에 읽고, 양쪽 방향 비교도 동시에 합니다. 실패는 여전히 양쪽 것을 모두 모아 보고합니다.
4. **필요할 때만 계산**: `-c`의 경로 조각, `-w`의 전체 키 목록, `--f`의 `JsonNode` 트리는 해당 옵션을 쓸 때만 만듭니다.

**4단계**
1. **`Utf8JsonReader` 제거**: Jameson에 필요한 만큼만 하는 스캐너를 직접 만들었습니다. 문자열 안쪽은 `SearchValues`로
   따옴표·역슬래시·제어 문자를 SIMD로 찾아 한 번에 건너뛰고, 토큰 종류나 값을 따로 만들지 않습니다. 문법 검사는 그대로
   합니다(RFC 8259 + 주석 + 끝 쉼표). 잘못된 JSON은 `줄, 열` 위치가 담긴 오류 값으로 돌아옵니다.
2. **해시 1회**: 이름마다 XxHash3를 두 번(64비트 × 2) 계산하던 것을 XxHash128 한 번으로 바꾸고, 부모 해시는
   곱셈·회전(전단사)으로 섞어 XOR 합니다.
3. **복사 제거**: 경로 노드 목록을 배열로 다시 복사하지 않습니다.

검증: 테스트 78개에 더해, 무작위로 변형한 입력 58,181개(그중 유효한 JSON 21,499개)에서 System.Text.Json과 허용/거부
판정과 키 목록이 모두 같은지 퍼징으로 확인했습니다. `Utf8JsonReader`의 기본 중첩 한도(64)가 없어져 더 깊은 문서도 읽습니다.

시도했다가 되돌린 것: 직접 만든 open-addressing 해시 테이블은 .NET `Dictionary`보다 느려서(15.9 → 20.1 ms) 쓰지 않았습니다.

### 더 줄일 수 있나

이 데이터는 문자열이 짧아서(값 하나에 평균 40바이트 안팎) SIMD로 건너뛸 구간이 짧고, 시간 대부분이 키마다 하는 일(이름
해시, `Dictionary` 삽입, 경로 노드 기록)과 그 메모리 할당에 듭니다. 측정해 보니 스캐너와 경로 추적만 하면 파일 하나에
약 2.9 ms로 `Utf8JsonReader`로 읽기만 하는 시간과 같고, 해시와 `Dictionary`를 더하면 약 4.1 ms가 됩니다.
따라서 남은 여지는 주로 키당 작업과 할당이고, 같은 방식으로 몇 배를 더 줄이기는 어렵습니다.

## 다른 라이브러리와 비교 (4단계)

| 구현 | 키 1천 | 키 1만 | 키 10만 | 할당량 (10만) |
|---|---:|---:|---:|---:|
| 참고: `Utf8JsonReader`로 읽기만 함 | 0.08 ms | 0.80 ms | 7.9 ms | 0 |
| **Jameson** | **0.12 ms** | **1.22 ms** | **11.5 ms** | **27 MB** |
| Jameson 끝까지 실행 (파일 읽기, 병렬 로드) | 0.09 ms | 0.87 ms | 8.8 ms | 41 MB |
| System.Text.Json (UTF-8) + HashSet (손으로 짠 구현) | 0.25 ms | 3.9 ms | 44 ms | 35 MB |
| SystemTextJson.JsonDiffPatch (전체 diff) | 0.39 ms | 5.0 ms | 78 ms | 69 MB |
| FSharp.Data + HashSet | 0.34 ms | 6.9 ms | 103 ms | 93 MB |
| JsonDiffPatch.Net (전체 diff) | 0.42 ms | 9.8 ms | 166 ms | 116 MB |
| Newtonsoft.Json + HashSet | 0.44 ms | 9.1 ms | 184 ms | 134 MB |

Jameson은 비교한 모든 구현보다 빠릅니다. 손으로 짠 System.Text.Json + `HashSet` 구현보다 **3.8배**,
값까지 비교하는 SystemTextJson.JsonDiffPatch보다 **6.8배**, Newtonsoft.Json보다 **16배** 빠릅니다.

처음 Jameson은 모든 크기에서 가장 느렸습니다. 키 10만 개에서 System.Text.Json + HashSet보다 7.5배 느렸고 메모리는 13배
더 썼습니다.

BenchmarkDotNet 원본 보고서는 [`results/`](results/)에 있습니다. 순서대로 `before-optimization.md`(처음),
`after-optimization.md`(2단계), `after-streaming.md`(3단계), `after-custom-scanner.md`(4단계)입니다.
4단계 보고서의 `Floor: Utf8JsonReader scan only` 행은 지금 코드에서 `Reference: Utf8JsonReader scan only`로 이름이 바뀌었습니다.
