# Icod.DiffUtils.Shared

Use `Icod.DiffUtils.Shared` to compare UTF-8 documents, group line changes
into hunks, align three versions of a file or format side-by-side output in
a .NET 10 application. The library powers the
[Icod.DiffUtils commands](https://github.com/uniblab/Icod.DiffUtils)
and targets GNU Diffutils 3.12 behavior.

Add the library to your project with `dotnet add package Icod.DiffUtils.Shared`.
Each C# example below can run on its own as `Program.cs` in a .NET 10
console project.

## Compare two documents and build hunks

A difference block contains consecutive changes. A hunk includes context
for display. Here the unchanged middle line separates two replacements
into two blocks.

```csharp
using Icod.DiffUtils.Shared.Edits;
using Icod.DiffUtils.Shared.Lines;

var before = ComparisonDocumentReader.Decode( "old\nkeep\nlast\n"u8 );
var after = ComparisonDocumentReader.Decode( "new\nkeep\nend\n"u8 );
var script = LineDiffEngine.Compare( before.Lines, after.Lines );
var hunks = LineDiffEngine.BuildHunks( script, contextLines: 1 );

System.Console.WriteLine( script.Differences.Count ); // 2
System.Console.WriteLine( hunks.Count );              // 1
System.Console.WriteLine( hunks[0].OldLength );       // 3
```

The two context ranges share `keep`, so one hunk covers all three lines.
With `contextLines: 0` the same script produces two hunks. Each hunk has
zero-based `OldStart` and `NewStart` positions, lengths for each side and
an `Operations` list for rendering. An unchanged input produces no hunks.

## Inspect a three-way comparison

Pass your version first, the common ancestor second and the other version
third. In this example both versions changed the same setting.

```csharp
using Icod.DiffUtils.Shared.Lines;
using Icod.DiffUtils.Shared.Merge;

var mine = ComparisonDocumentReader.Decode( "color=red\n"u8 );
var older = ComparisonDocumentReader.Decode( "color=blue\n"u8 );
var yours = ComparisonDocumentReader.Decode( "color=green\n"u8 );
var comparison = ThreeWayMergeEngine.Compare( mine.Lines, older.Lines, yours.Lines );

System.Console.WriteLine( comparison.HasOverlaps );    // True
System.Console.WriteLine( comparison.Regions[0].Kind ); // Overlap
```

Each region supplies the lines and zero-based starting position for all
three inputs. Use `Kind` to decide which text to present or accept.

| `ThreeWayChangeKind` | Meaning |
|---|---|
| `MineOnly` | Only your version changed. |
| `YoursOnly` | Only the other version changed. |
| `OlderOnly` | Both versions agree with each other and differ from the ancestor. |
| `Overlap` | The two versions made competing changes in the same region. |

`HasConflicts` includes both `OlderOnly` and `Overlap`. Use `HasOverlaps`
when you need only competing changes. The caller chooses how to resolve
regions, format conflict markers and write the merged result.

## Read streams and cancel work

Run this example with `dotnet run -- before.txt after.txt`. Both reads and
the comparison share one cancellation token. A caller can also pass its
own token to the same methods.

```csharp
using System;
using System.IO;
using System.Threading;
using Icod.DiffUtils.Shared.Edits;
using Icod.DiffUtils.Shared.Lines;

if ( 2 != args.Length ) {
    Console.Error.WriteLine( "Supply two file names." );
    return 2;
}

using var timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
var token = timeout.Token;
await using var first = File.OpenRead( args[0] );
await using var second = File.OpenRead( args[1] );
var before = await ComparisonDocumentReader.ReadAsync( first, token );
var after = await ComparisonDocumentReader.ReadAsync( second, token );
var policy = new LineComparisonPolicy { StripTrailingCarriageReturn = true };
var script = LineDiffEngine.Compare( before.Lines, after.Lines, policy, token );
Console.WriteLine( script.HasDifferences );
return 0;
```

The program prints `False` if the files differ only in CRLF versus LF line
endings. The policy preserves the original input. Cancellation is cooperative.
When a read or comparison observes cancellation it throws
`OperationCanceledException`. `ThreeWayMergeEngine.Compare` also accepts
`cancellationToken`.

`ReadAsync` reads from the current stream position to the end and leaves
the stream open. The caller owns the stream. Plan for the whole document
in memory, including both the original bytes and the decoded lines.

For command-line inputs, `ComparisonInput.OpenBinary` uses CommandFramework's
`InputOperand`, `InputSource` and `CommandContext` to open a file or borrow
standard input.

## Input encoding and byte equality

`ComparisonDocument.Bytes` retains the input bytes. `ContainsNullByte` flags
an embedded NUL. `Lines` holds UTF-8 text split at LF. Each line records
`HasLineTerminator`, so `"end"` and `"end\n"` compare differently by default.

`ComparisonLine.Content` is display text. Two malformed lines can display
the same U+FFFD character. Pass the reader's original `Lines` to the comparison
engines so they can distinguish each malformed byte and a literal U+FFFD.
Assigning new `Content` to a record copy replaces the source text for that
line. Treat `LineNormalizer.Normalize` results as comparison keys.

For exact equality use `before.Bytes.Span.SequenceEqual( after.Bytes.Span )`
with `using System;`. Use `Bytes` to reproduce the input exactly. When
hosting the commands, supply `CommandContext.StandardOutputStream` to
capture arbitrary bytes. A text-only writer can show replacement characters.

## What's new in 1.0.5

The comparison engines retain malformed UTF-8 byte identity. The Myers
algorithm now preserves the unchanged line in the first example above.
`SideBySideLayout` uses Unicode display widths and tab stops when clipping
and padding text. The public API is unchanged.

This release requires `Icod.CommandFramework` 3.0.0. Applications that also
use the GNU or POSIX regular expression APIs previously supplied by
CommandFramework should reference `Icod.Expressions` directly.
