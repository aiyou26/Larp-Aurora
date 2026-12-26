"""Summarize Aurora's XeSS telemetry locally without printing paths or log lines."""
# SPDX-License-Identifier: GPL-3.0-or-later
import argparse
import re
from statistics import mean, median

REPORT = re.compile(
    r"XeSS frame generation: ([\d.]+) presents a second, ([\d.]+) pictures shown; "
    r"between presents longest ([\d.]+) ms, (\d+) over 50 ms, (\d+) over 100 ms; "
    r"(\d+) without inputs, (\d+) paused"
)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("log", help="one engine.log session")
    args = parser.parse_args()
    kept, memory, total = [], [], 0
    with open(args.log, encoding="utf-8", errors="replace") as stream:
        for line in stream:
            report = REPORT.search(line)
            if report:
                total += 1
                row = tuple(map(float, report.groups()))
                if row[-2:] == (0, 0):
                    kept.append(row)
            vram = re.search(r"vram_minute_summary .*?local_usage_mib=([\d.]+)", line)
            if vram:
                memory.append(float(vram[1]) / 1024)
            cache = re.search(r"shader cache: flushed at exit hits=(\d+) misses=(\d+)", line)
            if cache:
                print(f"Cache hits {cache[1]}, misses {cache[2]}")
            shed = re.search(r"shed translated DXIL .*?evicted=(\d+) freed_bytes=(\d+) reload_failures=(\d+)", line)
            if shed:
                print(f"DXIL copies {shed[1]}, freed {int(shed[2]) / 1048576:.1f} MiB, reload failures {shed[3]}")
    if memory:
        print(f"Local VRAM ({len(memory)} samples) {min(memory):.2f} to {max(memory):.2f} GiB")
    if not kept:
        parser.error("No active XeSS FG reports with complete inputs")
    print(f"Kept {len(kept)} of {total} reports")
    for i, name in enumerate(("Base", "Displayed")):
        rates = [row[i] for row in kept]
        print(f"{name} FPS mean {mean(rates):.1f}, median {median(rates):.2f}, range {min(rates):.1f} to {max(rates):.1f}")
    print(f"Longest gap {max(row[2] for row in kept):.1f} ms, over 50 ms {sum(int(row[3]) for row in kept)}")


if __name__ == "__main__":
    main()

