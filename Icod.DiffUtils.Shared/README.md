# Icod.DiffUtils.Shared

Use `Icod.DiffUtils.Shared` to compare UTF-8 documents, group line changes
into hunks, align three versions of a file or format side-by-side output in
a .NET 10 application. The library powers the
[Icod.DiffUtils commands](https://github.com/uniblab/Icod.DiffUtils)
and targets GNU Diffutils 3.12 behavior.

## Compare two documents

Add the library to your project with `dotnet add package Icod.DiffUtils.Shared`.
The following example compares two three-line documents. The unchanged
middle line separates the replacements into two blocks.

```csharp
using Icod.DiffUtils.Shared.Edits;
using Icod.DiffUtils.Shared.Lines;

var before = ComparisonDocumentReader.Decode( "old\nkeep\nlast\n"u8 );
var after = ComparisonDocumentReader.Decode( "new\nkeep\nend\n"u8 );
var script = LineDiffEngine.Compare( before.Lines, after.Lines );

System.Console.WriteLine( script.Differences.Count ); // 2
```

`ComparisonDocumentReader` retains the original bytes and records whether
each line ends with a newline. For a unified view, use
`LineDiffEngine.BuildHunks( script, contextLines: 3 )` to group nearby
changes with their surrounding lines.

For command-line inputs, `ComparisonInput.OpenBinary` uses CommandFramework's
`InputOperand`, `InputSource` and `CommandContext` to open a file or borrow
standard input. `ThreeWayMergeEngine` classifies overlapping edits relative
to a common input. The caller controls conflict markers, output formatting
and interactive merge choices.

## What's new in 1.0.5

The Myers algorithm now preserves the unchanged line in the example above.
`SideBySideLayout` uses Unicode display widths and tab stops when clipping
and padding text. The public API is unchanged.

This release requires `Icod.CommandFramework` 3.0.0. Applications that also
use the GNU or POSIX regular expression APIs previously supplied by
CommandFramework should reference `Icod.Expressions` directly.
