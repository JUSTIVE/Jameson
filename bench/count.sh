#!/usr/bin/env bash
# Count the CPU instructions (and cycles) a command takes, over several runs.
#
# Wall-clock time on a shared machine swings 10-20% with whatever else is running; the number of instructions
# retired barely moves (about ±1%), so it is the better yardstick for comparing two builds. It does not see cache
# misses or parallelism, so confirm the final result with timings (BenchmarkDotNet, or this script's cycles).
#
#   bench/count.sh [-n runs] -- <command> [args...]
#
# Example (Native AOT build vs the framework-dependent one):
#   dotnet run -c Release --project bench/Jameson.Benchmarks -- --write-data /tmp/jameson-data 1000 100000
#   dotnet publish src/Jameson -c Release -r osx-arm64 -o /tmp/jameson-aot
#   bench/count.sh -- /tmp/jameson-aot/Jameson -t /tmp/jameson-data/source-100000.json /tmp/jameson-data/target-100000.json
#
# macOS uses `/usr/bin/time -l`; Linux uses `perf stat` (user-space counters, so it works without root when
# kernel.perf_event_paranoid <= 2). Compare numbers only between runs on the same machine and OS.
set -euo pipefail

runs=5
while [[ $# -gt 0 ]]; do
  case "$1" in
    -n) runs="$2"; shift 2 ;;
    --) shift; break ;;
    *) break ;;
  esac
done

if [[ $# -eq 0 ]]; then
  sed -n '2,16p' "$0"
  exit 2
fi

# Prints "<instructions> <cycles>" for one run. `/usr/bin/time -l` and `perf stat` report on stderr; the command's
# own stdout is discarded and its exit code ignored (Jameson uses 1 for "keys differ").
measure_report() {
  case "$(uname -s)" in
    Darwin) /usr/bin/time -l "$@" 2>&1 > /dev/null | awk '/instructions retired/ { i = $1 } /cycles elapsed/ { c = $1 } END { print i, c }' ;;
    Linux) perf stat -x, -e instructions:u,cycles:u -- "$@" 2>&1 > /dev/null | awk -F, '$3 ~ /^instructions/ { i = $1 } $3 ~ /^cycles/ { c = $1 } END { print i, c }' ;;
    *) echo "unsupported OS: $(uname -s)" >&2; exit 2 ;;
  esac
}

"$@" > /dev/null 2>&1 || true # warm the file cache

results=()
for ((run = 0; run < runs; run++)); do
  results+=("$(measure_report "$@" || true)")
done

printf '%s\n' "${results[@]}" | awk -v runs="$runs" '
  { instructions[NR] = $1; cycles[NR] = $2 }
  function sort(a, n,    i, j, t) { for (i = 2; i <= n; i++) for (j = i; j > 1 && a[j - 1] > a[j]; j--) { t = a[j]; a[j] = a[j - 1]; a[j - 1] = t } }
  function show(name, a, n) {
    sort(a, n)
    printf "%-13s median %10.2fM   min %10.2fM   max %10.2fM   spread %5.2f%%\n", name, a[int((n + 1) / 2)] / 1e6, a[1] / 1e6, a[n] / 1e6, (a[n] - a[1]) * 100 / a[int((n + 1) / 2)]
  }
  END {
    if (instructions[1] == "") { print "no counter values: is the command valid, and (Linux) is perf installed and permitted?" > "/dev/stderr"; exit 1 }
    printf "%d runs\n", NR
    show("instructions", instructions, NR)
    show("cycles", cycles, NR)
  }'
