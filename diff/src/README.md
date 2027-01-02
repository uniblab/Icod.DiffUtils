# GNU diff command implementation

This directory contains the `Icod.DiffUtils.Diff` command front end.

- `Command` parses GNU-compatible options and constructs comparison requests.
- `DiffCoordinator` handles files, standard input, recursive directories, exclusions, absent-file policy, and status aggregation.
- `DiffOutputWriter` renders normal, context, unified, ed, forward-ed, RCS, side-by-side, brief, and conditional-merge output.
- [`LineFilter`](LineFilter.cs) supplies both `diff` and `sdiff` with the same
  blank-line and BRE rules. Both command projects compile this file so
  `Icod.DiffUtils.Shared` can keep its existing dependencies. It uses byte
  matching for malformed UTF-8 and string matching for valid text.
- `DiffInput`, `DiffOptions`, `DiffOutputStyle`, and `DiffUsageException` hold command-local state and validation.

## Paired directory traversal

`DiffCoordinator` uses CommandFramework's `IReadOnlyFileSystemProvider` to
observe operands and enumerate one level at a time. It filters names before
matching them. The paired walk applies `-S` at each operand pair's root,
then processes matching children in order. File metadata supplies sizes
for type differences and modification times for unlabeled context and
unified headers.

Each side has its own set of active directory identities. A recursive call
adds only new identities and removes those additions when it returns, even
after an error. This permits sibling aliases and comparisons where just one
side revisits an ancestor. A recursive descent needs a stable identity for
every present directory. A missing peer contributes none.

The system provider can report a link chain that never resolves as a missing
target. On that failure path, `Icod.Path` 1.1.0 distinguishes a link loop or
exhausted link limit from a missing file before applying `-N`. Comparisons and
diagnostics keep the original path spelling.

Reusable line documents, normalization, edit scripts, hunks, and logical
side-by-side rows live in `Icod.DiffUtils.Shared`.
