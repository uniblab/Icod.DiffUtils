# Icod.DiffUtils.SDiff command implementation

The command consumes byte-preserving comparison documents, line policies, Myers
edit scripts, and side-by-side display primitives from `Icod.DiffUtils.Shared`.
It does not reference or invoke `Icod.DiffUtils.Diff` for its defining operation.

Command-local responsibilities include GNU `sdiff` option parsing, file/directory
operand resolution, binary policy, ignored-difference grouping, interactive merge
commands, editor selection, and transactional output replacement. Display uses
GNU field and gutter geometry, configurable tab stops, Unicode display-column
measurement, common-line suppression, left-column mode, and incomplete-line
slash or backslash markers without querying terminal capabilities.

Interactive editing launches `EDITOR`, or `ed` when it is unset, through
`ProcessStartInfo.ArgumentList` with `UseShellExecute = false`. Editor command
parsing preserves quoted arguments and Windows path backslashes.

`ProcessSDiffEditor` creates a CommandFramework `TemporaryWorkspace` for each edit.
It opens the file reserved by `CreateFile`, closes the writer before launching
the editor and reopens the path after a successful exit to pick up replacements.

Cancellation requests termination of the editor process tree and waits for
the editor using the exit notification registered at launch. Workspace
cleanup runs before the command returns, even when the command token is
cancelled. If disposal leaves editor backups or swap files, cleanup removes
them recursively inside that workspace.

On Windows, another handle can temporarily prevent deletion. If the workspace
remains after the first recursive pass, cleanup retries sharing, lock, access
and directory-not-empty errors or pending deletion up to six times. Delays
double from 10 to 320 ms. A persistent failure can leave files behind, but
does not change the editor result or cancellation status.

## Merge output

[SDiffMergeOutput](SDiffMergeOutput.cs) uses CommandFramework's
`SystemTransactionalReplacementFileSystem` to create, write, flush and commit
one sibling file. [SDiffMergeEngine](SDiffMergeEngine.cs) writes UTF-8 text
without a byte-order mark and leaves the stream open for the provider. The
binary branch in [Command](Command.cs) supplies an empty writer.

The writer observes the destination without following the final link and
checks it again before publication. It requests a no-replace commit for an
absent destination and disallows a non-atomic fallback. A single rename or
replacement completes the operation. This avoids copying the old file for
rollback and allows Unix output links to be replaced directly. The checks
cannot detect every concurrent edit or prevent a race after the last check.

The Unix stage requests `0600`. If the creation mask removes owner write,
the writer restores owner access so the provider can reopen the file. After
the content is complete, it applies the [output mode](../README.md#merge-output)
using a no-follow mutation precondition. On failure, cleanup checks the stage
identity when available and runs independently of command cancellation.
A persistent cleanup failure may leave the stage behind. The original
diagnostic and exit status take precedence.
