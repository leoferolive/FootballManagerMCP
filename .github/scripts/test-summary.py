"""Writes a Markdown summary of the test run (TRX results and Cobertura coverage) for the job summary.

Usage: python3 test-summary.py <results directory>. Prints Markdown to stdout. Standard library only.
"""

import glob
import os
import sys
import xml.etree.ElementTree as ET

TRX = "{http://microsoft.com/schemas/VisualStudio/TeamTest/2010}"


def main(results_dir: str) -> int:
    lines = ["## Tests", ""]

    trx_files = glob.glob(os.path.join(results_dir, "**", "*.trx"), recursive=True)
    if not trx_files:
        lines.append(":warning: No test results found.")
    failed_tests = []
    for trx in trx_files:
        root = ET.parse(trx).getroot()
        counters = root.find(f"{TRX}ResultSummary/{TRX}Counters")
        outcome = root.find(f"{TRX}ResultSummary").get("outcome", "?")
        total = int(counters.get("total", 0))
        passed = int(counters.get("passed", 0))
        failed = int(counters.get("failed", 0))
        skipped = total - int(counters.get("executed", total))
        icon = ":white_check_mark:" if failed == 0 else ":x:"
        lines.append(f"{icon} **{os.path.basename(trx)}**: {outcome}")
        lines.append("")
        lines.append("| Total | Passed | Failed | Skipped |")
        lines.append("|---:|---:|---:|---:|")
        lines.append(f"| {total} | {passed} | {failed} | {skipped} |")
        lines.append("")
        for result in root.iter(f"{TRX}UnitTestResult"):
            if result.get("outcome") == "Failed":
                message = result.find(f"{TRX}Output/{TRX}ErrorInfo/{TRX}Message")
                text = (message.text or "").strip().splitlines()[0] if message is not None and message.text else ""
                failed_tests.append(f"- `{result.get('testName')}`: {text}")

    if failed_tests:
        lines.append("### Failed tests")
        lines.append("")
        lines.extend(failed_tests[:50])
        if len(failed_tests) > 50:
            lines.append(f"- ... and {len(failed_tests) - 50} more")
        lines.append("")

    # Each run writes the same report twice (attachment and "In" copy): one is enough.
    coverage_files = sorted(
        f for f in glob.glob(os.path.join(results_dir, "**", "*.cobertura.xml"), recursive=True)
        if f"{os.sep}In{os.sep}" not in f
    )
    if coverage_files:
        root = ET.parse(coverage_files[0]).getroot()
        lines.append("## Coverage")
        lines.append("")
        lines.append("| Assembly | Lines | Branches |")
        lines.append("|---|---:|---:|")
        total_covered = total_valid = 0
        for package in root.iter("package"):
            name = package.get("name")
            if name.endswith(".Tests"):
                continue
            hits = [int(line.get("hits", 0)) for line in package.findall("classes/class/lines/line")]
            total_covered += sum(1 for h in hits if h > 0)
            total_valid += len(hits)
            lines.append(
                f"| {name} | {float(package.get('line-rate', 0)):.1%} | {float(package.get('branch-rate', 0)):.1%} |"
            )
        if total_valid:
            lines.append(f"| **Total** | **{total_covered / total_valid:.1%}** ({total_covered}/{total_valid}) | |")
        lines.append("")

    print("\n".join(lines))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1] if len(sys.argv) > 1 else "TestResults"))
