# CommandFramework 3.0.0 reuse audit

This review compares [DiffUtils 1.0.4](https://github.com/uniblab/Icod.DiffUtils/tree/ebeef7c03b9cd40f781569247857b76550f7dc22) with [CommandFramework 3.0.0](https://github.com/uniblab/Icod.CommandFramework/tree/v3.0.0/src). The dependency upgrade preserves command behavior. The changes below are recommendations for separate PRs.

## Findings that affect users

The same cases reproduced before and after the dependency upgrade on Linux x64. The reference is the [GNU Diffutils 3.12 manual, chapter 4](https://www.gnu.org/s/diffutils/manual/diffutils.pdf#page=37). The local GNU executables were 3.10, so the observations below do not establish full 3.12 compatibility.

| Case | DiffUtils | Local GNU diff |
| --- | --- | --- |
| Two directories differ only in `z/a`. Run `diff -r -S z` on them. | Reports equality (0) | Reports the difference (1) |
| Two directories differ only in `item7.tmp`. Exclude `item[0-9].tmp` with `-x` or a pattern file. | Reports the difference (1) | Excludes the file (0) |
| Same directories, with `*.tmp` followed by two spaces in the pattern file | Reports the difference (1) | Excludes the file (0) |
| Same directories, with `*.tmp` on standard input and `-X -` | Tries to open a file named `-` (2 when absent) | Reads the pattern and excludes the file (0) |

**Resolved after the audit.** [DiffCoordinator](../diff/src/DiffCoordinator.cs) now applies `-S` only at the top level of each directory pair. The `z/a` case returns 1. The three exclusion cases now return 0. Exclusions still apply at every level.

## Recommended framework changes

### 1. Give the sdiff editor a private workspace

The original editor wrote the initial merge text to a GUID-named file in the system temporary directory. With a Linux umask of `022`, a test editor observed mode `0644` and left a backup behind.

**Resolved after the audit.** [ProcessSDiffEditor](../sdiff/src/ProcessSDiffEditor.cs) now uses a separate [TemporaryWorkspace](https://github.com/uniblab/Icod.CommandFramework/blob/v3.0.0/src/Temporary/TemporaryWorkspace.cs) for each edit. The same check observed a `0700` directory and a `0600` file, with no backup remaining. [Process tests](../tests/SDiff.Tests/src/CommandTests.cs) cover in-place saves, replacement by rename, editor failure and cancellation. Item 3 covers the separate merge output.

### 2. Use framework inputs and pathname matching for diff exclusions

**Resolved after the audit.** [Command](../diff/src/Command.cs) uses `InputSource.OpenText` with an `InputOperand` for each `-X`. It borrows standard input for `-X -`, trims trailing whitespace and skips blank lines. Direct `-x` arguments keep their whitespace.

[DiffOptions](../diff/src/DiffOptions.cs) parses each base-name pattern once with [PathnamePattern](https://github.com/uniblab/Icod.CommandFramework/blob/v3.0.0/src/FileSystem/Traversal/PathnamePattern.cs). Wildcards can match leading periods. Each exclusion retains its case setting, so [DiffCoordinator](../diff/src/DiffCoordinator.cs) filters each side before pairing names. [Command tests](../tests/Diff.Tests/src/CommandTests.cs) cover ranges, negation, quoting, unmatched brackets, separators, option order and input ownership.

**Matcher follow-up.** With `LC_ALL=C`, GNU diff 3.10 matched `item[[:digit:]].tmp` against `item7.tmp` and rejected `item[9-0].tmp` for the same name. CommandFramework 3.0.0 gave the opposite results. Track named classes and reversed ranges in the framework's shell matcher. Keep BRE matching separate.

### 3. Share one output writer for both sdiff merge paths

**Resolved after the audit.** [SDiffMergeOutput](../sdiff/src/SDiffMergeOutput.cs) now uses the [transactional sibling operations](https://github.com/uniblab/Icod.CommandFramework/blob/v3.0.0/src/FileSystem/TransactionalReplacement/SystemTransactionalReplacementFileSystem.cs) for both empty binary output and interactive merges. Cleanup starts only after successful exclusive creation and checks the sibling's identity when available. The destination is checked again after the write.

The [single-file design](../sdiff/src/README.md#merge-output) avoids a full rollback copy and preserves Unix replacement of terminal symlinks. Under umask `022` on Linux, the stage was `0600`, new output was `0644` and replacing a private file retained `0600`. A forced file-size limit during writing returned 2, preserved the destination and left no sibling. [Command tests](../tests/SDiff.Tests/src/CommandTests.cs) cover publication, link handling, concurrent changes, quit, EOF, editor failure and cancellation.

### 4. Share display width and tab calculations

**Resolved after the audit.** [SideBySideLayout](../Icod.DiffUtils.Shared/src/Layout/SideBySideLayout.cs) uses CommandFramework's `UnicodeDisplayWidthProvider`, `DisplayColumnState` and `TabStopSet`. [DiffOutputWriter](../diff/src/DiffOutputWriter.cs) now uses the same formatter as [SDiffOutputWriter](../sdiff/src/SDiffOutputWriter.cs). With `⌚x` opposite `ab`, `diff -y -t -W 17` now places the separator in column 9, matching GNU diff 3.10 under `C.UTF-8`.

[Layout tests](../tests/DiffUtils.Shared.Tests/src/SideBySideLayoutTests.cs) cover wide and combining characters, controls, clipping, cursor movement and large tab intervals. [Merge tests](../tests/SDiff.Tests/src/CommandTests.cs) check that a selected line retains its tabs and full text. Review [comparison normalization](../Icod.DiffUtils.Shared/src/Lines/LineNormalizer.cs) separately because changing `-E` can change the exit status.

### 5. Reuse filesystem observations during paired traversal

**Resolved after the audit.** [DiffCoordinator](../diff/src/DiffCoordinator.cs) uses CommandFramework's [read-only provider](https://github.com/uniblab/Icod.CommandFramework/blob/v3.0.0/src/FileSystem/Traversal/IReadOnlyFileSystemProvider.cs) for entry kinds, link targets, directory identities and cancellable one-level enumeration. CommandFramework metadata supplies file sizes for type differences and modification times for headers. DiffUtils owns pairing, ordering, exclusions, absent-file rules and status aggregation.

On Linux, with `loop -> .` in both trees and a later difference in `z`, the previous `diff -rq` hit the host link limit and missed `z`. It now diagnoses the first recursive pair, reports the difference in `z` and returns 2. A single repeating side may still be compared with a new directory. Recursive comparison reports trouble if a present directory lacks a stable identity. [Provider tests](../tests/Diff.Tests/src/DirectoryTraversalTests.cs) cover those cases independently of the host filesystem. [Command tests](../tests/Diff.Tests/src/CommandTests.cs) exercise real links and metadata.

`Icod.Path` 1.1.0 already shipped through CommandFramework. The command now references it directly to distinguish unresolved link cycles from missing targets when the system provider reports a lookup failure. See [paired traversal](../diff/src/README.md#paired-directory-traversal) for the division of responsibilities.

## Responsibilities to keep

- All five entry points already use `CommandContext.CreateConsole`. The comparison commands use `OptionParser`, `OptionDiagnosticFormatter` and [ComparisonInput](../Icod.DiffUtils.Shared/src/ComparisonInput.cs). Keep the router's command selection and child program names.
- [cmp](../cmp/src/Command.cs) already uses `StreamOperations.SkipAsync`. Its two buffers handle unequal short reads, limits and early termination. `ReadAtMostAsync` allocates and tries to fill the requested count.
- [ComparisonDocumentReader](../Icod.DiffUtils.Shared/src/Lines/ComparisonDocumentReader.cs) retains whole-file bytes alongside decoded lines, NUL detection and final-line state. A streaming reader alone cannot satisfy that contract. Benchmark any change against malformed UTF-8 and peak memory.
- Keep edit scripts, hunks, comparison statuses, three-way alignment and [diff3 output policy](../diff3/src/Diff3OutputWriter.cs) in DiffUtils. The current GNU BRE dependency is Icod.Expressions 1.0.1.
