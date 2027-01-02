# DIFFUTIL(1)

## NAME

`diffutil` — multi-command wrapper for the managed Icod Diffutils suite

## SYNOPSIS

```text
diffutil (cmp|diff|diff3|sdiff) [args...]
diffutil --help
diffutil --version
```

## DESCRIPTION

`diffutil` is the modern .NET entry point for `Icod.DiffUtils`. It provides one
installed tool command and routes its first operand to the corresponding managed
Diffutils implementation:

```text
diffutil cmp   [cmp options and operands]
diffutil diff  [diff options and operands]
diffutil diff3 [diff3 options and operands]
diffutil sdiff [sdiff options and operands]
```

The router does not launch another process. It invokes the same managed command
implementations used by the standalone `cmp`, `diff`, `diff3`, and `sdiff`
executables, preserving their standard input, standard output, standard error,
cancellation behavior, diagnostics, and exit status.

Command-specific option parsing is intentionally left to the selected command.
For example:

```text
diffutil diff --unified old.txt new.txt
diffutil cmp --verbose first.bin second.bin
diffutil diff3 --merge mine.txt old.txt yours.txt
diffutil sdiff --width=120 left.txt right.txt
```

Use `diffutil COMMAND --help` for the selected command's complete option list.

## ROUTER OPTIONS

`-h`, `--help`
: Display the router help and exit successfully.

`-v`, `--version`
: Display the `diffutil` version and exit successfully.

An omitted or unknown command is a usage error and returns status 2.

## EXIT STATUS

`diffutil` returns the selected command's status unchanged. In a script,
interpret it according to the command and output mode.

| Command | Status 0 | Status 1 |
|---|---|---|
| `cmp`, `diff` | Equal under the selected comparison rules | Differences found |
| `sdiff` | Inputs compare equal | Inputs differ, even after a successful interactive merge |
| `diff3` | Report completed or no conflict markers emitted | A merge or `ed` script marked a conflict |

Status 2 indicates trouble, including `q` at an `sdiff` prompt. Cancellation
returns 130. See the [`diff3` mode table](https://github.com/uniblab/Icod.DiffUtils/blob/main/diff3/README.md#exit-status)
and the [`sdiff` merge example](https://github.com/uniblab/Icod.DiffUtils/blob/main/sdiff/README.md#merge-two-changes)
for worked examples.

The router itself returns 0 for its own `--help` and `--version` operations and
2 when the command selector is missing or unknown.

## DISTRIBUTION MODES

The repository supports two complementary distribution forms.

### Conventional .NET tool

The `Icod.DiffUtils` NuGet tool package installs exactly one command:

```text
diffutil
```

This is the supported managed-tool interface. The package does not install
separate `cmp`, `diff`, `diff3`, or `sdiff` shims; those commands are selected
through the router's first argument.

The package version is inherited from the repository-wide version declared in
`Directory.Build.props`.

### Traditional executables

The `cmp`, `diff`, `diff3`, and `sdiff` projects remain standalone executable
projects for conventional binary distributions. Tagged GitHub releases also
include `diffutil`, producing framework-dependent single-file ZIPs for:

```text
win-x64
win-arm64
linux-x64
linux-arm64
osx-x64
osx-arm64
```

Each archive contains `cmp`, `diff`, `diff3`, `sdiff`, and `diffutil` together
with the repository `LICENSE` and `README.md`, and requires the .NET 10 runtime.

See `packaging/README.md` for the supported packaging, verification, and release
workflow.

## IMPLEMENTATION NOTES

`diffutil` references the four executable projects and `Icod.CommandFramework`
directly. The selected command receives a child `CommandContext` whose program
name is the traditional command name (`cmp`, `diff`, `diff3`, or `sdiff`), so
command diagnostics remain compatible rather than being rewritten as
`diffutil` diagnostics.

The implementation targets .NET 10 and C# 13. Repository version metadata is
centralized in the root `Directory.Build.props` and shared with the standalone
commands and `Icod.DiffUtils.Shared`.

## LICENSE

`diffutil` is an executable work in the Diffutils suite and is distributed under
the GNU General Public License version 3 or later. The `LICENSE` file beside the
project is the same GPLv3 license used by the standalone `cmp` project.

## SEE ALSO

`cmp(1)`, `diff(1)`, `diff3(1)`, `sdiff(1)`
