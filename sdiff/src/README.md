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
Disposal removes the registered file and its directory. If an editor leaves a
backup or swap file, cleanup retries recursively inside that workspace. Cleanup
is independent of cancellation and preserves the original editor result.

Merge output is written to a unique temporary file in the destination directory
and replaces the requested path only after every difference is resolved. Quit,
EOF, cancellation, editor failure, and filesystem failure remove the temporary
file and leave an existing destination unchanged. Binary merge mode follows GNU
behavior by transactionally producing an empty output file without prompting.
