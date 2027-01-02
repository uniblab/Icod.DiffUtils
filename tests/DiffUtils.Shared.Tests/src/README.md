# Icod.DiffUtils.Shared tests

This directory contains tests for the reusable contracts and algorithms in `Icod.DiffUtils.Shared`.

- `ComparisonContractsTests.cs` covers suite-wide operands and exit statuses.
- `LineDiffEngineTests.cs` checks normalized matches, change blocks and context hunks. It replays both inputs and compares the edit count with an independent longest common subsequence calculation for all 14,641 ordered pairs of sequences of zero to four lines drawn from three values.
- `ThreeWayMergeTests.cs` covers two-way alignment details and the connected three-way regions consumed by `diff3` and future merge-oriented commands.
