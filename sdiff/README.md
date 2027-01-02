# SDIFF(1)

## NAME

**sdiff** — compare two files side by side and optionally merge them interactively

## SYNOPSIS

```text
sdiff [OPTION]... FILE1 FILE2
```

## DESCRIPTION

`Icod.DiffUtils.SDiff` is a managed .NET implementation of GNU Diffutils `sdiff(1)`, modeled on GNU Diffutils 3.12.

Without `--output`, the command displays a side-by-side comparison of two inputs. With `--output=FILE`, it enters interactive merge mode and writes the selected result transactionally to `FILE`. The comparison, edit-script, and merge planning are provided by `Icod.DiffUtils.Shared` rather than an external `diff` process.

A single input may be `-` to read standard input in display mode. Interactive merge mode requires two named files.

The width (`-w`) counts display columns, including the gutter. Wide characters
can occupy two columns and combining marks can occupy zero. Narrowing the
display or expanding tabs with `-t` leaves the full text and tabs available
when you select a line for the merge.

## OPTIONS

```text
-o, --output=FILE
    Operate interactively and write the merged result to FILE.

-i, --ignore-case
    Ignore case differences.

-E, --ignore-tab-expansion
    Ignore changes caused only by tab expansion.

-Z, --ignore-trailing-space
    Ignore white space at line end.

-b, --ignore-space-change
    Ignore changes in the amount of white space.

-W, --ignore-all-space
    Ignore all white space.

-B, --ignore-blank-lines
    Ignore change groups whose lines are all blank.

-I, --ignore-matching-lines=RE
    Ignore change groups whose changed lines all match GNU BRE RE.

--strip-trailing-cr
    Strip trailing carriage returns before comparison.

-a, --text
    Treat all inputs as text.

-w, --width=NUM
    Limit output to NUM print columns; the default is 130.

-l, --left-column
    Output only the left column for common lines.

-s, --suppress-common-lines
    Do not output common lines.

-t, --expand-tabs
    Expand tabs to spaces in output.

--tabsize=NUM
    Use tab stops every NUM columns; the default is 8.

-d, --minimal
-H, --speed-large-files
    Accepted GNU compatibility hints. The current managed comparison engine does
    not switch algorithms based on these hints.

--diff-program=PROGRAM
    Recognized for GNU compatibility but deliberately rejected because this
    implementation always uses the in-process Diffutils engine.

--help
    Display command help and exit.

-v, --version
    Display version information and exit.
```

## INTERACTIVE MERGE

With `-o FILE`, enter a command at each `%` prompt and press Enter. The
prompt covers one group of changed lines. Common lines go into the output
automatically, even when hidden on screen.

| Command | Action |
|---|---|
| `l` or `1` | Take the left side. |
| `r` or `2` | Take the right side. |
| `s` | Hide subsequent common lines and prompt again for this group. |
| `v` | Resume showing common lines unless `-s` was supplied at startup. Prompt again. |
| `e` | Start the editor with an empty file and write a replacement. |
| `el` or `e1` | Edit the left side. |
| `er` or `e2` | Edit the right side. |
| `eb` | Edit the left side followed by the right side. |
| `ed` | Edit both sides with file names and line ranges. Remove the headers unless you want to keep them. |
| `q` | Quit without publishing the merge. |

Enter `?` to display the command list and repeat the prompt.

### Select an editor

Set `EDITOR` to an installed editor that waits until you finish saving the
file. For example, use `export EDITOR=vi` in a POSIX shell or
`$env:EDITOR = 'vim.exe'` in PowerShell if that editor is installed. If
`EDITOR` is empty or unset, `sdiff` runs `ed`.

`sdiff` starts the executable directly, passes any arguments in `EDITOR`
and appends the temporary file name. Quote paths containing spaces inside
the value of `EDITOR`. For a graphical editor, include its wait option if
needed. When the process exits successfully, `sdiff` reads the saved text.
A nonzero editor exit aborts the merge.

Each edit uses a private directory under the system temporary directory.
On Unix, the directory and initial file request permissions `0700` and `0600`
respectively. The editor can save in place or replace the file by renaming it.
After each edit, `sdiff` attempts to remove the directory and any backups the
editor left inside it, including on failure or cancellation.

### Merge two changes

In a POSIX shell, create two files with an unchanged line between two edits.

```sh
printf 'old\nkeep\nlast\n' > left.txt
printf 'new\nkeep\nend\n' > right.txt
diffutil sdiff -t -w 25 -o merged.txt left.txt right.txt
```

Choose `l` at the first prompt and `r` at the second. The session looks like this.

```text
old         | new
%l
keep          keep
last        | end
%r
```

`merged.txt` now contains three lines.

```text
old
keep
end
```

The completed merge returns **1** because the inputs differ. Repeat the
command and enter `q` at either prompt to leave this result intact and
return **2**.

## MERGE OUTPUT

`sdiff -o FILE left right` writes to a temporary file in the destination
directory. Only a completed merge replaces `FILE`. Quit, end of input,
editor failure, cancellation or a write error abandons the staged file.

**Check the inputs before choosing a destination.** If either file contains
a NUL byte, `sdiff -o` publishes an empty file without prompting, even when
the inputs are identical. `-a` forces text handling. Use `cmp` for byte comparisons.

Text merges preserve malformed UTF-8 bytes in common lines, selected lines
and editor files. Two lines can look identical on screen and still prompt
for a choice. Use `l` or `r` to take a side directly. An external editor
may change the encoding when it saves. `sdiff` uses the bytes it reads back.
`-I` uses the same [byte matching rules as `diff`](https://github.com/uniblab/Icod.DiffUtils/blob/main/diff/README.md#check-exact-file-contents).

If another writer changes the destination while you are merging, `sdiff` checks for a change in existence, file type, available identity, size, modification time or Unix mode before publication. A detected change stops the merge with status 2. This check does not lock the destination.

On Unix, the temporary file starts with owner-only access. New output uses mode `0666` filtered by the process creation mask. For an existing regular file, the result is further limited to that file's read and write permissions. For example, with a mask of `022`, a new file gets `0644` and a private `0600` file stays private.

On Unix, a symbolic link at the output name is replaced, leaving its target alone. On Windows, `sdiff` rejects output reparse points, including symbolic links. Replacing one hard link leaves the other names attached to the original file. Directories and special files cannot be merge destinations.

## EXIT STATUS

```text
0    The compared inputs are equal.
1    The inputs differ and comparison or merge processing completed.
2    The user quit, input ended at a prompt, or an operational error occurred.
130  The operation was cancelled.
```

## PLATFORM NOTES

The project targets .NET 10 and is intended for Windows, Linux, and macOS. Side-by-side comparison is platform-neutral. Interactive editing launches the command-local editor integration and therefore depends on a usable host process/editor environment.

## AUTHORS

GNU `sdiff` was written by Thomas Lord.

Migrated to .Net by Timothy J. Bruce <uniblab@hotmail.com>.

## COPYRIGHT

Copyright (c) 2026 Timothy J. Bruce

See `sdiff.LICENSE.txt` and the repository `LICENSE` file for licensing terms and notices applicable to this project.

## SEE ALSO

`sdiff(1)`, `diff(1)`, `cmp(1)`, `diff3(1)`, `patch(1)`
