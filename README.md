# Icod.DiffUtils

![Icod.DiffUtils](https://raw.githubusercontent.com/uniblab/Icod.DiffUtils/main/Icod.DiffUtils.banner.png)

[![PR Staging build](https://github.com/uniblab/Icod.DiffUtils/actions/workflows/pull-request.yaml/badge.svg?event=pull_request)](https://github.com/uniblab/Icod.DiffUtils/actions/workflows/pull-request.yaml)
[![Main Release validation](https://github.com/uniblab/Icod.DiffUtils/actions/workflows/main.yaml/badge.svg?branch=main)](https://github.com/uniblab/Icod.DiffUtils/actions/workflows/main.yaml)

`Icod.DiffUtils` is a managed .NET implementation of GNU Diffutils 3.12,
providing the familiar `cmp`, `diff`, `diff3`, and `sdiff` command-line tools in
C#, together with the `diffutil` multi-command .NET tool router.

The project targets .NET 10 and C# 13 and is designed for Windows, Linux, and
macOS, with best-effort support for BSD-family systems. Shared comparison and
merge behavior is factored into the reusable `Icod.DiffUtils.Shared` library,
while general command-line and platform infrastructure is supplied by
`Icod.CommandFramework`.

The goal is practical GNU Diffutils compatibility without shelling out to the
host operating system's native Diffutils installation.

## Install and run

With the .NET 10 SDK installed, run these commands to install the tool and
compare two files in unified format.

```sh
dotnet tool install --global Icod.DiffUtils
diffutil --version
diffutil diff -u before.txt after.txt
```

For an existing global installation, run `dotnet tool update --global Icod.DiffUtils`.
The `diff` command returns 0 for equal files, 1 for differences and 2 for trouble.
To run the individual commands with just the .NET 10 runtime, follow the
[standalone installation instructions](https://github.com/uniblab/Icod.DiffUtils/blob/main/README.md#traditional-executables)
below.

Use `diffutil cmp` for byte-for-byte verification. The line-oriented commands
decode UTF-8 and preserve each malformed byte as a distinct unit. Text options
such as `-i` still apply to the surrounding text. For inputs containing a
NUL byte, `sdiff -o` can replace the destination with an empty file without
prompting. See the
[merge output rules](https://github.com/uniblab/Icod.DiffUtils/blob/main/sdiff/README.md#merge-output).

## What's new in 1.0.5

- `diff`, `diff3` and `sdiff` distinguish malformed UTF-8 bytes from each other
  and from an actual U+FFFD character. Output retains the selected bytes,
  including in conflict regions and interactive merge files.
- An unchanged line between two edits now keeps the edits separate. This
  restores independent choices in `sdiff` and avoids false conflicts in `diff3`.
- Recursive `diff` reports directory loops and continues comparing later entries.
  `-S` applies only at the top level, and `-X -` reads exclusions from standard input.
- `diff -y` and `sdiff` align wide characters, combining marks and tabs using
  the same display widths.
- `sdiff` gives each editor session a private workspace and cleans up after the
  editor exits. Quitting a merge leaves the existing output file intact.

## Included commands

| Command | Purpose |
|---|---|
| [`cmp`](https://github.com/uniblab/Icod.DiffUtils/blob/main/cmp/README.md) | Compare two files byte by byte. |
| [`diff`](https://github.com/uniblab/Icod.DiffUtils/blob/main/diff/README.md) | Compare files or directories line by line and emit GNU-style difference formats. |
| [`diff3`](https://github.com/uniblab/Icod.DiffUtils/blob/main/diff3/README.md) | Compare three files and report, script, or merge three-way changes. |
| [`sdiff`](https://github.com/uniblab/Icod.DiffUtils/blob/main/sdiff/README.md) | Display side-by-side differences and optionally perform an interactive merge. |
| [`diffutil`](https://github.com/uniblab/Icod.DiffUtils/blob/main/diffutil/README.md) | Route `cmp`, `diff`, `diff3`, or `sdiff` through one installable .NET tool command. |

Each executable directory contains a dedicated man-page-style `README.md`
describing its implemented command-line profile, exit statuses, platform
behavior, and relevant compatibility notes.

## Icod.DiffUtils.Shared

[`Icod.DiffUtils.Shared`](https://github.com/uniblab/Icod.DiffUtils/blob/main/Icod.DiffUtils.Shared/README.md) is the suite-specific
class library used by the Diffutils commands.

It contains behavior genuinely shared by two or more tools, including:

- comparison inputs and result status;
- byte-preserving UTF-8 comparison documents;
- incomplete-line tracking;
- line-normalization policies;
- Myers edit scripts;
- contiguous difference blocks;
- context-expanded hunks;
- GNU-compatible three-way alignment and overlap classification; and
- side-by-side layout and display-column mechanics.

Command-specific concerns such as command-line policy, directory traversal,
labels, binary reporting, output syntax, editor invocation, and interactive
behavior remain in the individual command projects.

All five entry points use `Icod.CommandFramework` 3.0.0 for command contexts
and diagnostics. The four comparison commands also use its option parser and
input streams. For directory comparisons, `diff` uses the framework's pathname
matcher for `-x` and `-X`. For example, `diff -r -x 'item[0-9].tmp' old new`
skips matching names at every depth. Use `-X -` to read one pattern per line
from standard input. See the [exclusion options](https://github.com/uniblab/Icod.DiffUtils/blob/main/diff/README.md#comparison-and-directory-selection)
and [framework reuse audit](https://github.com/uniblab/Icod.DiffUtils/blob/main/doc/CommandFramework-3.0.0-audit.md) for details.

For recursive comparisons, `diff` uses CommandFramework to enumerate each
directory and identify the targets of followed links. If both sides lead
back to ancestors, `diff -r` reports the loop, continues with other entries
and returns status 2. Use `--no-dereference` to compare the links themselves.

`diff -y` and `sdiff` share CommandFramework's Unicode display widths and tab
stops. For example, `diff -y -t -W 80 old new` and `sdiff -t -w 80 old new`
use the same 80-column layout. Display clipping leaves merge input intact.

`diff -I`, `diff -F` and `sdiff -I` use GNU basic regular expressions from
`Icod.Expressions` 1.0.1. Both projects reference that package directly and
keep `extern alias Expressions` to isolate the two packages’ overlapping
`TextDecodingMode` and `InvalidEncodingPolicy` names. CommandFramework 3.0.0
no longer ships the regular expression engine.

## Compatibility philosophy

GNU Diffutils 3.12 is the behavioral reference for this project.

The implementation aims to preserve familiar GNU command syntax, output formats,
and exit-status behavior while remaining a managed, cross-platform .NET codebase.
The commands do not invoke an external `diff`, `cmp`, `diff3`, or `sdiff`
executable to perform their core work.

Platform-neutral comparison and merge behavior lives in managed code. Where a
feature necessarily interacts with the host filesystem, process environment, or
terminal, the implementation uses the abstractions supplied by .NET and
`Icod.CommandFramework`.

## Highlights

### `cmp`

`cmp` performs binary, byte-for-byte comparison and supports GNU-style initial
offsets, comparison limits, quiet operation, visible-byte output, and verbose
difference reporting.

### `diff`

`diff` supports file and directory comparison, recursive operation, normal,
context, unified, ed, forward-ed, RCS, side-by-side, brief, and conditional
merged output, together with GNU-style whitespace and matching controls.

### `diff3`

`diff3` performs three-way comparison and can produce human-readable reports,
ed scripts, conflict-marked output, or a directly merged result using the
in-process three-way merge engine.

### `sdiff`

`sdiff` displays differences side by side and lets you select or edit each
region. With `-o FILE`, it stages the merge beside `FILE` and publishes the
completed result in one step. See [merge output](https://github.com/uniblab/Icod.DiffUtils/blob/main/sdiff/README.md#merge-output)
for permissions, link handling and failure behavior.

See each command's own README for its exact implemented option set.

## Distribution

### NuGet packages

The repository produces two NuGet packages at the repository version:

- `Icod.DiffUtils` — the installable .NET tool package containing `diffutil`;
- `Icod.DiffUtils.Shared` — the reusable shared comparison library.

Build all packable projects with:

```text
dotnet pack Icod.DiffUtils.sln -c Release -o artifacts
```

The `Icod.DiffUtils` tool package installs one command, `diffutil`, which
dispatches to the four managed command implementations in-process.

### Traditional executables

`cmp`, `diff`, `diff3`, and `sdiff` remain independent executable projects and
are intentionally not NuGet-packable. Tagged releases publish framework-
dependent single-file archives containing all five executable entry points
(`cmp`, `diff`, `diff3`, `sdiff`, and `diffutil`) plus the repository `LICENSE`
and `README.md`.

Install the .NET 10 runtime for your architecture. From the same
[GitHub release](https://github.com/uniblab/Icod.DiffUtils/releases), download
`SHA256SUMS.txt` and the ZIP for your system into an empty directory.

| System | x64 | ARM64 |
|---|---|---|
| Windows | `win-x64` | `win-arm64` |
| Linux | `linux-x64` | `linux-arm64` |
| macOS | `osx-x64` | `osx-arm64` |

Run the appropriate example in that directory, adjusting the version and
platform in `dir` to match the ZIP. Each example checks just the selected
archive before extracting it. Stop if the checksum is missing or fails.

**Windows x64 (PowerShell)**

```powershell
$dir = 'Icod.DiffUtils-1.0.5-win-x64'
$zip = "$dir.zip"
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256 -ErrorAction Stop).Hash.ToLowerInvariant()
if ((Get-Content -LiteralPath .\SHA256SUMS.txt -ErrorAction Stop) -notcontains "$hash  $zip") {
    throw "Missing or incorrect checksum for $zip"
}
Expand-Archive -LiteralPath $zip -DestinationPath . -ErrorAction Stop
& ".\$dir\diffutil.exe" --version
```

**Linux x64**

```sh
dir=Icod.DiffUtils-1.0.5-linux-x64
awk -v zip="$dir.zip" '$2 == zip' SHA256SUMS.txt | sha256sum -c - &&
    unzip "$dir.zip" && "./$dir/diffutil" --version
```

**macOS on Apple silicon**

```sh
dir=Icod.DiffUtils-1.0.5-osx-arm64
awk -v zip="$dir.zip" '$2 == zip' SHA256SUMS.txt | shasum -a 256 -c - &&
    unzip "$dir.zip" && "./$dir/diffutil" --version
```

Keep the extracted directory. From inside it, use `.\diff.exe` in PowerShell
or `./diff` in a Unix shell to select the downloaded executable even if your
shell already provides a command named `diff`.

### Publishing a release

A `v<semver>` tag on a commit contained in `main` starts the Release publication
workflow. The tag version must match the package version derived from
`Directory.Build.props`. The workflow validates the tag and default-branch
containment, builds matching NuGet packages, creates all six RID archives,
publishes packages to NuGet.org and GitHub Packages, writes SHA-256 checksums,
and creates the GitHub Release only after all applicable publication and archive
jobs succeed.

See [`packaging/README.md`](https://github.com/uniblab/Icod.DiffUtils/blob/main/packaging/README.md) for distribution verification
and release instructions.

## Building

The repository requires a .NET 10 SDK. The build wrappers also require
Windows PowerShell (`powershell`) on Windows or PowerShell (`pwsh`) on Unix.

On Windows:

```text
build.cmd
```

On Unix-like hosts:

```text
./build.sh
```

Both wrappers use the `Debug` configuration and run the canonical local sequence:

```text
clean → restore → build → test → pack → validate
```

Or build the solution directly:

```text
dotnet restore Icod.DiffUtils.sln
dotnet build Icod.DiffUtils.sln -c Debug --no-restore
dotnet test Icod.DiffUtils.sln -c Debug --no-build --no-restore
```

The solution defines `Debug`, `Staging`, and `Release` configurations.

## Versioning

Repository versioning is centralized in the root
[`Directory.Build.props`](https://github.com/uniblab/Icod.DiffUtils/blob/main/Directory.Build.props). `VersionPrefix` is the single
source for `Version`, `PackageVersion`, `AssemblyVersion` and `FileVersion`
across all production projects. Both NuGet packages share the same release version.

All five commands report the full release version with `--version`, whether
run directly or through `diffutil`.

## Continuous integration

Pull requests use the `Staging` configuration on:

- `windows-latest`;
- `ubuntu-latest`;
- `macos-latest`.

All three restore, build, and test the solution. The Linux job also packs and
performs exact NuGet artifact validation.

Pushes to `main` use the `Release` configuration and run authoritative
distribution validation across six hosted runners:

- Windows x64;
- Windows ARM64;
- Linux x64;
- Linux ARM64;
- macOS x64;
- macOS ARM64.

Release builds treat compiler warnings as errors except for documentation warning
`CS1591`. The separate `release.yaml` workflow is triggered only by supported
`v<semver>` tags contained in the default branch and performs package/archive
publication under the `Release` configuration.

## Project layout

```text
Icod.DiffUtils/
├── Icod.DiffUtils.Shared/    shared Diffutils comparison and merge library
├── cmp/                      byte-by-byte comparison
├── diff/                     two-way file and directory comparison
├── diff3/                    three-way comparison and merge
├── sdiff/                    side-by-side comparison and interactive merge
├── diffutil/                 multi-command .NET tool router
├── packaging/                distribution verification and release tooling
├── tests/                    command and shared-library tests
├── Directory.Build.props     centralized repository version
├── Icod.DiffUtils.sln
├── build.cmd
└── build.sh
```

## Documentation

Every executable, including `diffutil`, has a dedicated `README.md` intended to
function much like a manual page.

For the reusable comparison and merge architecture, see
[`Icod.DiffUtils.Shared/README.md`](https://github.com/uniblab/Icod.DiffUtils/blob/main/Icod.DiffUtils.Shared/README.md).

## Licensing

The executable tools in this repository use the repository
[`LICENSE`](https://github.com/uniblab/Icod.DiffUtils/blob/main/LICENSE), with command-specific licensing notices included alongside
the individual tools.

`Icod.DiffUtils.Shared` has its own licensing terms and declares
`LGPL-3.0-or-later`; see
[`Icod.DiffUtils.Shared/LICENSE`](https://github.com/uniblab/Icod.DiffUtils/blob/main/Icod.DiffUtils.Shared/LICENSE) for the
complete license applicable to the reusable library.

## Upstream inspiration and authorship

These programs are migrated from and modeled on GNU Diffutils 3.12.

The upstream GNU command authors credited by Diffutils are:

- `cmp` — Torbjörn Granlund and David MacKenzie
- `diff` — Paul Eggert, Mike Haertel, David Hayes, Richard Stallman, and Len Tower
- `diff3` — Randy Smith
- `sdiff` — Thomas Lord

Individual tool READMEs retain the corresponding upstream authorship
attribution.

Migrated to .Net by Timothy J. Bruce <uniblab@hotmail.com>.

## Copyright

Copyright (c) 2026 Timothy J. Bruce
