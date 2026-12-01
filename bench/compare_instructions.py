#!/usr/bin/env python3
"""Compare the instructions two Jameson builds execute, counted with valgrind's cachegrind.

Cachegrind simulates the CPU, so the count does not depend on what else the machine (a shared CI runner) is
doing. It is used in CI to flag performance regressions; it does not see cache misses or parallel speed-ups,
so it complements BenchmarkDotNet rather than replacing it.

    bench/compare_instructions.py --data <dir> --head <binary> [--base <binary>] [--runs 3] [--threshold 5]

<dir> holds source-<keys>.json / target-<keys>.json (bench project: `--write-data <dir> 1000 100000`).
Writes a Markdown table to stdout (and to $GITHUB_STEP_SUMMARY when set). Exits 1 when a scenario got slower
than the base by more than --threshold percent.
"""

import argparse
import os
import re
import subprocess
import sys

SCENARIOS = [
    ("-t, 1k keys", ["-t", "{data}/source-1000.json", "{data}/target-1000.json"]),
    ("-t, 100k keys", ["-t", "{data}/source-100000.json", "{data}/target-100000.json"]),
    ("-w, 100k keys", ["-w", "{data}/source-100000.json"]),
]


def count(binary: str, args: list[str]) -> int:
    """Instructions executed by one run, all threads included."""
    completed = subprocess.run(
        ["valgrind", "--tool=cachegrind", "--cache-sim=no", "--cachegrind-out-file=/dev/null", binary, *args],
        stdout=subprocess.DEVNULL,
        stderr=subprocess.PIPE,
        text=True,
    )
    match = re.search(r"I\s+refs:\s+([\d,]+)", completed.stderr)
    if not match:
        sys.exit(f"no instruction count from valgrind for {binary} {' '.join(args)}:\n{completed.stderr}")
    return int(match.group(1).replace(",", ""))


def measure(binary: str, args: list[str], runs: int) -> tuple[int, float]:
    """Lowest instruction count over the runs, and the spread between runs in percent.

    Valgrind runs one thread at a time, so time a thread spends spin-waiting for another (e.g. on a Task) shows
    up as extra instructions that vary between runs. That noise only ever adds, so the minimum is the count of
    the work itself.
    """
    counts = [count(binary, args) for _ in range(runs)]
    lowest = min(counts)
    return lowest, (max(counts) - lowest) * 100 / lowest


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--data", required=True)
    parser.add_argument("--head", required=True)
    parser.add_argument("--base")
    parser.add_argument("--runs", type=int, default=5)
    parser.add_argument("--threshold", type=float, default=5.0)
    options = parser.parse_args()

    lines = ["### Instructions executed (cachegrind, Native AOT linux-x64, lowest of the runs)", ""]
    if options.base:
        lines += ["| Scenario | Base | This commit | Change | Spread |", "|---|---:|---:|---:|---:|"]
    else:
        lines += ["| Scenario | This commit | Spread |", "|---|---:|---:|"]

    regressions = []
    for name, template in SCENARIOS:
        args = [argument.format(data=options.data) for argument in template]
        head, head_spread = measure(options.head, args, options.runs)

        if options.base:
            base, base_spread = measure(options.base, args, options.runs)
            change = (head - base) * 100 / base
            if change > options.threshold:
                regressions.append(f"{name}: {change:+.1f}%")
            spread = max(head_spread, base_spread)
            lines.append(f"| {name} | {base / 1e6:.1f}M | {head / 1e6:.1f}M | {change:+.1f}% | {spread:.2f}% |")
        else:
            lines.append(f"| {name} | {head / 1e6:.1f}M | {head_spread:.2f}% |")

    if not options.base:
        lines += ["", "No base build to compare with."]
    elif regressions:
        lines += ["", f"**Regression above {options.threshold}%:** " + ", ".join(regressions)]

    report = "\n".join(lines) + "\n"
    print(report)

    summary = os.environ.get("GITHUB_STEP_SUMMARY")
    if summary:
        with open(summary, "a", encoding="utf-8") as file:
            file.write(report)

    return 1 if regressions else 0


if __name__ == "__main__":
    sys.exit(main())
