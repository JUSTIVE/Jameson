# 벤치마크 결과

측정 대상: JSON 문서 두 개(문자열)가 주어졌을 때 각 쪽에 없는 키를 찾는 작업입니다.
키 집합을 직접 만드는 구현은 모두 Jameson과 같은 경로 규칙을 따릅니다. 객체 키는 `:`로 이어 붙이고, 배열 원소는
부모 경로를 함께 쓰며, 빈 객체/배열도 키 하나로 셉니다. 이 구현들이 찾아낸 누락 키 개수가 모두 같지 않으면
벤치마크는 실행되지 않습니다.

- **데이터**: `TestData.fs`가 만드는 합성 i18n 파일입니다. `Keys`개의 리프 키가 3단계로 중첩돼 있고, 50번째 값마다
  배열이며, 값은 한국어와 영어가 섞여 있습니다. 대상 파일은 키의 약 0.5%가 빠져 있고 약 0.5%가 더 있습니다.
  공통 키의 값은 모두 같아서, diff 라이브러리도 Jameson이 찾는 구조 차이만 보게 됩니다.
- **diff 라이브러리**(`JsonDiffPatch.Net`, `SystemTextJson.JsonDiffPatch`)는 값까지 비교하는 전체 diff를 계산하므로
  키 비교보다 하는 일이 많습니다. 바로 가져다 쓸 수 있는 대안이라서 비교에 넣었습니다.
- **환경**: BenchmarkDotNet 0.15.8, in-process 툴체인, Apple M4 Pro, macOS 27.2, .NET 11.0.0
  (net10.0 어셈블리를 roll forward해서 실행). 같은 머신에서도 실행할 때마다 ±20% 정도 차이가 납니다.

재현 방법:

```bash
dotnet run -c Release --project bench/Jameson.Benchmarks -- --filter '*' --inProcess
```

## 최적화 전 → 후

Jameson 자체 파이프라인(`JsonParser.parse` + `Compare.compare`, 메모리에 있는 문자열 대상):

| 키 개수 | 전 | 후 | 속도 향상 | 할당량 전 | 할당량 후 | 메모리 절감 |
|---:|---:|---:|---:|---:|---:|---:|
| 1,000 | 2.31 ms | 0.30 ms | **7.6배** | 3.8 MB | 0.55 MB | **7.0배** |
| 10,000 | 45.8 ms | 6.2 ms | **7.4배** | 42.4 MB | 5.3 MB | **8.0배** |
| 100,000 | 457 ms | 77 ms | **6.0배** | 463 MB | 53 MB | **8.8배** |

파일 읽기까지 포함해 runner로 끝까지 실행하면, 키 100,000개 기준으로 479 ms / 511 MB → 78 ms / 86 MB입니다.

바뀐 점:

1. **파서**: FSharp.Data의 `JsonValue`를 System.Text.Json의 `JsonDocument`로 바꿨습니다. 디스크의 UTF-8 바이트를 그대로 읽습니다.
2. **키 집합**: `Set<PseudoJson>`을 경로를 키로 쓰는 `Dictionary`(`KeySet`)로 바꿨습니다. F# `Set`은 균형 트리이고,
   JSON 값까지 포함한 레코드 전체를 구조적으로 비교하고 있었습니다.
3. **경로**: 문서를 순회하면서 경로를 한 번만 만들고, 키에 `:`나 `\`가 있을 때만 이스케이프 `Replace`를 호출합니다.
   경로 조각은 뒤집힌 리스트로 저장해서 형제 키끼리 부모 부분을 공유합니다.
4. **diff**: 빠진 키만 만듭니다. 키마다 `NotChanged` 줄을 만들던 동작은 없앴습니다.

아래 `FSharp.Data + HashSet` 행으로 두 원인을 나눠 볼 수 있습니다. 평범한 `HashSet`을 써도 FSharp.Data는
키 100k에서 약 110 ms가 걸립니다. 즉 예전 457 ms 중 약 3/4은 `Set` 기반 자료구조 비용이었고, 나머지가 파서 비용이었습니다.

## 다른 라이브러리와 비교 (최적화 후)

| 구현 | 키 1k | 키 10k | 키 100k | 할당량 (100k) |
|---|---:|---:|---:|---:|
| **Jameson** | **0.30 ms** | **6.2 ms** | **77 ms** | **53 MB** |
| Jameson 끝까지 실행 (파일 읽기 포함) | 0.31 ms | 4.9 ms | 78 ms | 86 MB |
| System.Text.Json + HashSet (손으로 짠 최소 구현) | 0.24 ms | 4.3 ms | 49 ms | 35 MB |
| FSharp.Data + HashSet | 0.34 ms | 7.1 ms | 110 ms | 93 MB |
| Newtonsoft.Json + HashSet | 0.52 ms | 9.9 ms | 193 ms | 134 MB |
| JsonDiffPatch.Net (전체 diff) | 0.43 ms | 10.1 ms | 175 ms | 116 MB |
| SystemTextJson.JsonDiffPatch (전체 diff) | 0.42 ms | 5.4 ms | 85 ms | 69 MB |

이제 Jameson은 바로 가져다 쓸 수 있는 어떤 라이브러리보다 빠르고, 손으로 짠 System.Text.Json + `HashSet` 루프와도
1.5배 정도밖에 차이 나지 않습니다. 남은 차이는 Jameson이 다른 기능 때문에 추가로 유지하는 정보에서 생깁니다.
`-c`에 필요한 경로 조각과, 결과를 항상 같은 순서로 출력하고 `-o`에 쓰기 위해 정렬한 경로입니다.

최적화 전의 Jameson은 모든 크기에서 가장 느렸습니다. 키 100k에서 System.Text.Json + HashSet보다
7.5배 느렸고 메모리는 13배 더 썼습니다.

BenchmarkDotNet 원본 보고서는 [`results/`](results/)에 있습니다.
