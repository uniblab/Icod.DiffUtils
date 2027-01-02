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

**Fix the false equality first.** [DiffCoordinator](../diff/src/DiffCoordinator.cs) applies `StartingFile` at every recursion depth. Restrict it to the top level of each comparison pair. Continue applying exclusions at every level. This is a `diff` policy fix and needs no new framework API.

## Recommended framework changes

### 1. Give the sdiff editor a private workspace

[ProcessSDiffEditor](../sdiff/src/ProcessSDiffEditor.cs) writes the initial merge text to a GUID-named file in the system temporary directory. With a Linux umask of `022`, a test editor observed mode `0644`. In the same environment, [TemporaryWorkspace](https://github.com/uniblab/Icod.CommandFramework/blob/v3.0.0/src/Temporary/TemporaryWorkspace.cs) created a `0700` directory and a `0600` file.

Use `Create` and `CreateFile`, then open the owned file for writing. The current `FileMode.CreateNew` would fail on an already created file. Close the writer before launching the editor and reopen by name after it exits. Keep editor argument parsing, process cancellation and line endings in `sdiff`. Cover editor replacement by rename, backup files left behind, failure and cancellation. Workspace disposal can throw, so preserve the original failure.

### 2. Use framework inputs and pathname matching for diff exclusions

[Command.CreateOptionsAsync](../diff/src/Command.cs) uses `File.ReadAllLinesAsync`. Pass the command context through and use `InputSource.OpenText` with an `InputOperand` to support `-X -` without closing standard input. Trim trailing whitespace and skip empty lines in pattern files. Preserve literal `-x` arguments.

[DiffCoordinator.ShouldIncludeDirectoryEntry](../diff/src/DiffCoordinator.cs) uses `FileSystemName.MatchesSimpleExpression`. The framework's [segment matcher](https://github.com/uniblab/Icod.CommandFramework/blob/v3.0.0/src/FileSystem/Traversal/PathnamePatternMatcher.cs) matched `item[0-9].tmp` and negated ranges in local checks. Set `LeadingPeriodPolicy.WildcardMayMatch` and explicit case sensitivity. Test quoted metacharacters, malformed brackets and separators, which the segment API rejects. Parse once per pattern where possible.

One gap remains. The framework did not match `item[[:digit:]].tmp` against `item7.tmp`, while GNU diff did. Track named classes separately. Exclusions use shell patterns, so the BRE provider for `-I` and `-F` is unsuitable.

### 3. Share one output writer for both sdiff merge paths

[Binary output](../sdiff/src/Command.cs) and [interactive output](../sdiff/src/SDiffMergeEngine.cs) independently create a sibling file, write it, rename it over the destination and delete it on failure. Both can attempt deletion even if creation failed. Record ownership only after successful creation.

Use a single command-local writer with the [sibling file operations](https://github.com/uniblab/Icod.CommandFramework/blob/v3.0.0/src/FileSystem/TransactionalReplacement/SystemTransactionalReplacementFileSystem.cs). The framework stage had mode `0600` and the current output had mode `0644` under umask `022`. Decide the published mode explicitly. Test new and existing destinations, link handling, quit, EOF, cancellation, write failure, and empty binary output. The full transaction also stages rollback copies and restricts existing targets to ordinary files with stable identity. Review those costs and semantics before adopting it.

### 4. Share display width and tab calculations

[SideBySideLayout](../Icod.DiffUtils.Shared/src/Layout/SideBySideLayout.cs) maintains its own wide-character ranges. It counts U+231A as one column. `UnicodeDisplayWidthProvider.Instance.GetWidth` returns two. With `⌚x` opposite `ab`, `diff -y -t -W 17` placed the separator one column farther right than GNU diff under `C.UTF-8`.

Use the provider with explicit handling for negative widths. Replace UTF-16 `PadRight` in [DiffOutputWriter](../diff/src/DiffOutputWriter.cs) with display-column padding. Evaluate `TabStopSet.Every` and `DisplayColumnState` for output. Keep gutter placement, clipping and markers in DiffUtils. Test combining marks, controls, backspace, wide characters, narrow fields and large tab intervals. Qualify [comparison normalization](../Icod.DiffUtils.Shared/src/Lines/LineNormalizer.cs) separately because changing `-E` can change the exit status.

### 5. Reuse filesystem observations during paired traversal

Use `IReadOnlyFileSystemProvider.ObserveAsync` and `EnumerateDirectoryAsync` for entry kinds, link targets and cancellation. In a Linux probe, following a directory link yielded the target's identity and observing it without following yielded the link. Track active ancestor identities per side, including a policy for unavailable identities. Keep paired ordering, duplicate-name diagnostics, absent-file handling and status aggregation in `diff`.

## Responsibilities to keep

- All five entry points already use `CommandContext.CreateConsole`. The comparison commands use `OptionParser`, `OptionDiagnosticFormatter` and [ComparisonInput](../Icod.DiffUtils.Shared/src/ComparisonInput.cs). Keep the router's command selection and child program names.
- [cmp](../cmp/src/Command.cs) already uses `StreamOperations.SkipAsync`. Its two buffers handle unequal short reads, limits and early termination. `ReadAtMostAsync` allocates and tries to fill the requested count.
- [ComparisonDocumentReader](../Icod.DiffUtils.Shared/src/Lines/ComparisonDocumentReader.cs) retains whole-file bytes alongside decoded lines, NUL detection and final-line state. A streaming reader alone cannot satisfy that contract. Benchmark any change against malformed UTF-8 and peak memory.
- Keep edit scripts, hunks, comparison statuses, three-way alignment and [diff3 output policy](../diff3/src/Diff3OutputWriter.cs) in DiffUtils. Keep GNU BRE matching in Icod.Expressions 1.0.0.
