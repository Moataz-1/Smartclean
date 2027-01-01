"""Reject missing, skipped or failed phase-2 tests independently of other branches."""
import pathlib
import sys
import xml.etree.ElementTree as ET

expected = {"MarketIntelligenceTests": 12, "MarketIntelligenceIntegrationTests": 8}
counts = dict.fromkeys(expected, 0)
for path in pathlib.Path(sys.argv[1]).glob("*.trx"):
    root = ET.parse(path).getroot()
    definitions = {}
    for test in root.findall(".//{*}UnitTest"):
        method = test.find("{*}TestMethod")
        if method is not None:
            definitions[test.get("id")] = method.get("className", "")
    for result in root.findall(".//{*}UnitTestResult"):
        name = definitions.get(result.get("testId"), "") + " " + result.get("testName", "")
        for group in expected:
            if group in name:
                if result.get("outcome") != "Passed":
                    raise SystemExit(f"Market test did not pass: {group}")
                counts[group] += 1
if any(counts[group] < minimum for group, minimum in expected.items()):
    raise SystemExit(f"Missing Market Intelligence tests: {counts}; expected {expected}")
print(f"PASS: {sum(counts.values())} Market Intelligence phase 2 tests ({counts})")
