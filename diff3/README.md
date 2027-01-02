# DIFF3(1)

## NAME

**diff3** — compare three files line by line

## SYNOPSIS

```text
diff3 [OPTION]... MYFILE OLDFILE YOURFILE
```

## DESCRIPTION

`Icod.DiffUtils.Diff3` is a managed .NET implementation of GNU Diffutils `diff3(1)`, modeled on GNU Diffutils 3.12.

The command performs a three-way comparison using the in-process merge engine in `Icod.DiffUtils.Shared`. It can report three-way changes, produce ed scripts, select overlapping or non-overlapping changes, mark conflicts, or write a merged file directly. Standard input may replace at most one operand.

The implementation does not shell out to an external `diff` executable. The GNU `--diff-program` option is recognized so incompatible invocations receive a controlled diagnostic, but external comparison programs are deliberately unsupported.

## OPTIONS

```text
-A, --show-all
    Output all changes, bracketing conflicts.

-e, --ed
    Output an ed script incorporating changes from OLDFILE to YOURFILE into MYFILE.

-E, --show-overlap
    Like -e, but bracket overlapping changes.

-3, --easy-only
    Incorporate only non-overlapping changes.

-x, --overlap-only
    Incorporate only overlapping changes.

-X
    Like -x, but bracket overlapping changes.

-i
    Append `w` and `q` commands to generated ed scripts.

-m, --merge
    Write the merged text to standard output. Defaults to -A.

-a, --text
    Treat all inputs as text.

--strip-trailing-cr
    Strip trailing carriage returns before comparison.

-T, --initial-tab
    Prepend a tab to normal-format content.

-L, --label=LABEL
    Set a conflict label for MYFILE, OLDFILE or YOURFILE, in that order.
    Supply up to three labels in a conflict-marking mode.

--diff-program=PROGRAM
    Recognized for GNU compatibility but deliberately rejected because this
    implementation always uses the in-process Diffutils engine.

--help
    Display command help and exit.

-v, --version
    Display version information and exit.
```

## OPERANDS

`MYFILE` is the user's version, `OLDFILE` is the common ancestor, and `YOURFILE` is the other version. A single operand may be `-` to read that input from standard input.

## EXAMPLES

### Combine independent changes

In a POSIX shell, put the common version in the middle. One person changed
the color and the other changed the size. The unchanged `mode` line separates
the edits.

```sh
printf 'color=blue\nmode=safe\nsize=10\n' > base.txt
printf 'color=red\nmode=safe\nsize=10\n' > mine.txt
printf 'color=blue\nmode=safe\nsize=12\n' > yours.txt
diffutil diff3 -m mine.txt base.txt yours.txt > merged.txt
```

The command returns 0 and `merged.txt` contains both changes.

```text
color=red
mode=safe
size=12
```

Always redirect to a separate file. Redirecting to an input can truncate it
before `diff3` reads it. Review the result and exit status before replacing
any input.

### Inspect a conflict

Now both people have changed the color. Run a report first, then request
a merge with explicit labels.

```sh
printf 'color=green\nmode=safe\nsize=10\n' > yours.txt
diffutil diff3 mine.txt base.txt yours.txt
diffutil diff3 -m -L mine -L base -L yours mine.txt base.txt yours.txt > review.txt
```

The report identifies the change with `====` and returns 0. The merge
returns 1 and writes the following text to `review.txt`.

    <<<<<<< mine
    color=red
    ||||||| base
    color=blue
    =======
    color=green
    >>>>>>> yours
    mode=safe
    size=10

Choose the intended color and remove the marker lines and unwanted versions.
Use `-m -E` to show only the two competing versions in each conflict.

## EXIT STATUS

The status depends on the output mode. Choose at most one of the six
selection options below. Each produces an `ed` script by default. Add `-m`
to emit merged text using the same selection.

| Mode | Handling of changes | Status on completion |
|---|---|---|
| Default report | Describe the differences among all three inputs. | 0 even for overlapping changes |
| `-A` (the default with `-m`) | Include independent changes and mark conflicts, including when only the ancestor differs. | 1 if any conflict is marked, otherwise 0 |
| `-E` | Apply independent changes and mark competing edits from the two versions. | 1 if any overlap is marked, otherwise 0 |
| `-X` | Mark only competing edits and skip other changes from `YOURFILE`. | 1 if any overlap is marked, otherwise 0 |
| `-e` | Take changes from `YOURFILE`, including competing edits. | 0 |
| `-3` | Take only independent changes from `YOURFILE`. | 0 |
| `-x` | Take only competing edits from `YOURFILE`. | 0 |

In every mode, status 2 indicates an invocation, I/O or other operational
error. Cancellation returns 130.

## PLATFORM NOTES

The project targets .NET 10 and is intended for Windows, Linux, and macOS.
Three-way line comparison and conflict construction run in managed code.
An input containing a NUL byte requires `--text`. Distinct malformed UTF-8
bytes can produce a conflict even when the terminal renders identical glyphs.
Reports, scripts and merged output retain those bytes from each input.

## AUTHORS

GNU `diff3` was written by Randy Smith.

Migrated to .Net by Timothy J. Bruce <uniblab@hotmail.com>.

## COPYRIGHT

Copyright (c) 2026 Timothy J. Bruce

See `diff3.LICENSE.txt` and the repository `LICENSE` file for licensing terms and notices applicable to this project.

## SEE ALSO

`diff3(1)`, `diff(1)`, `cmp(1)`, `sdiff(1)`, `patch(1)`
