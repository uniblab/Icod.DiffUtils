# Edit models and line differencing

This directory contains the Diffutils-specific two-way edit model shared by `diff`, `diff3`, and `sdiff`.

- `LineDiffEngine` computes a shortest edit script and groups edits into changed blocks and context hunks.
- `EditScript`, `EditOperation`, and `EditOperationKind` describe the ordered comparison result.
- `DifferenceBlock` and `DifferenceHunk` provide command-neutral ranges used by textual and merge-oriented front ends.

## Choosing a shortest script

At each edit distance, Myers' algorithm keeps the path that reaches furthest along each diagonal. A deletion consumes one old line. An insertion consumes one new line. When both paths start at the same old-line index, deletion advances one line further in the old input. The engine keeps the insertion in this case only if an immediate match reaches the same point at no extra cost. This preserves the existing alignment of repeated lines. Both the tie decision and the following run of matches use normalized comparison keys.

The trace records the chosen predecessor coordinates for each reachable diagonal. Backtracking follows those coordinates to recover the line operations. An unchanged line separates two change blocks even when the requested context combines them into one output hunk. This lets `sdiff` prompt for the changes independently and `diff3` determine which changes overlap.

The individual command projects control output syntax and command-line policy.
