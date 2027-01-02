/*
	sdiff
	Merge two files interactively side by side.
	Copyright (C) 2026  Timothy J. Bruce <uniblab@hotmail.com>
*/

/*
	This program is free software: you can redistribute it and/or modify
	it under the terms of the GNU General Public License as published by
	the Free Software Foundation, either version 3 of the License, or
	(at your option) any later version.

	This program is distributed in the hope that it will be useful,
	but WITHOUT ANY WARRANTY; without even the implied warranty of
	MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
	GNU General Public License for more details.

	You should have received a copy of the GNU General Public License
	along with this program.  If not, see <https://www.gnu.org/licenses/>.
*/

namespace Icod.DiffUtils.SDiff;

using System.Text;
using Icod.CommandFramework.Diagnostics;
using Icod.DiffUtils.Shared.Lines;

/// <summary>Runs interactive merge commands and writes the selected lines.</summary>
internal static class SDiffMergeEngine {
	/// <summary>Writes the merged text to a caller-owned stream.</summary>
	/// <param name="destination">The staging stream.</param>
	/// <param name="output">The comparison display, separate from the merged file.</param>
	/// <param name="comparison">The aligned comparison.</param>
	/// <param name="left">The materialized left input.</param>
	/// <param name="right">The materialized right input.</param>
	/// <param name="options">The validated command options.</param>
	/// <param name="context">The injected command context.</param>
	/// <param name="editor">The interactive editor implementation.</param>
	/// <returns>A task representing the merge operation.</returns>
	public static async ValueTask MergeAsync(
		Stream destination,
		TextWriter output,
		SDiffComparison comparison,
		SDiffInput left,
		SDiffInput right,
		SDiffOptions options,
		CommandContext context,
		ISDiffEditor editor
	) {
		ArgumentNullException.ThrowIfNull( destination );
		ArgumentNullException.ThrowIfNull( comparison );
		ArgumentNullException.ThrowIfNull( left );
		ArgumentNullException.ThrowIfNull( right );
		ArgumentNullException.ThrowIfNull( options );
		ArgumentNullException.ThrowIfNull( context );
		ArgumentNullException.ThrowIfNull( editor );
		await using var writer = new StreamWriter( destination, new UTF8Encoding( false ), 65536, leaveOpen: true ) {
			NewLine = Environment.NewLine
		};
		var display = new SDiffOutputWriter( output, options, context.CancellationToken );
		var verboseCommonLines = true;
		foreach ( var group in comparison.Groups ) {
			context.CancellationToken.ThrowIfCancellationRequested();
			if ( !group.IsDifferent ) {
				await display.WriteGroupAsync( group, verboseCommonLines ).ConfigureAwait( false );
				await WriteLinesAsync( writer, group.LeftLines, context.CancellationToken ).ConfigureAwait( false );
				continue;
			}
			await display.WriteGroupAsync( group, showCommon: true ).ConfigureAwait( false );
			var selected = await SelectDifferenceAsync(
				group,
				left,
				right,
				context,
				editor,
				verboseCommonLines
			).ConfigureAwait( false );
			verboseCommonLines = selected.VerboseCommonLines;
			await WriteLinesAsync( writer, selected.Lines, context.CancellationToken ).ConfigureAwait( false );
		}
		await writer.FlushAsync( context.CancellationToken ).ConfigureAwait( false );
	}

	private static async Task<Selection> SelectDifferenceAsync(
		SDiffGroup group,
		SDiffInput left,
		SDiffInput right,
		CommandContext context,
		ISDiffEditor editor,
		bool verboseCommonLines
	) {
		while ( true ) {
			context.CancellationToken.ThrowIfCancellationRequested();
			await context.StandardOutput.WriteAsync( "%".AsMemory(), context.CancellationToken ).ConfigureAwait( false );
			await context.StandardOutput.FlushAsync( context.CancellationToken ).ConfigureAwait( false );
			var command = await context.StandardInput.ReadLineAsync( context.CancellationToken ).ConfigureAwait( false );
			if ( null == command ) {
				throw new IOException( "end of file on standard input" );
			}
			command = string.Concat( command.Where( character => !char.IsWhiteSpace( character ) ) ).ToLowerInvariant();
			switch ( command ) {
				case "l":
				case "1":
					return new Selection( group.LeftLines, verboseCommonLines );
				case "r":
				case "2":
					return new Selection( group.RightLines, verboseCommonLines );
				case "s":
					verboseCommonLines = false;
					continue;
				case "v":
					verboseCommonLines = true;
					continue;
				case "q":
					throw new SDiffQuitException();
				case "e":
					return await EditAsync( Array.Empty<ComparisonLine>(), editor, context, verboseCommonLines ).ConfigureAwait( false );
				case "eb":
					return await EditAsync(
						group.LeftLines.Concat( group.RightLines ).ToArray(),
						editor,
						context,
						verboseCommonLines
					).ConfigureAwait( false );
				case "el":
				case "e1":
					return await EditAsync( group.LeftLines, editor, context, verboseCommonLines ).ConfigureAwait( false );
				case "er":
				case "e2":
					return await EditAsync( group.RightLines, editor, context, verboseCommonLines ).ConfigureAwait( false );
				case "ed":
					return await EditAsync(
						BuildDecoratedEditorInput( group, left, right ),
						editor,
						context,
						verboseCommonLines
					).ConfigureAwait( false );
				default:
					await WriteMergeHelpAsync( context.StandardError, CancellationToken.None ).ConfigureAwait( false );
					break;
			}
		}
	}

	private static async Task<Selection> EditAsync(
		IReadOnlyList<ComparisonLine> initial,
		ISDiffEditor editor,
		CommandContext context,
		bool verboseCommonLines
	) {
		var result = await editor.EditAsync( initial, context.CancellationToken ).ConfigureAwait( false );
		return new Selection( result, verboseCommonLines );
	}

	private static IReadOnlyList<ComparisonLine> BuildDecoratedEditorInput(
		SDiffGroup group,
		SDiffInput left,
		SDiffInput right
	) {
		var lines = new List<ComparisonLine>();
		lines.Add( new ComparisonLine(
			$"--- {left.DisplayName} {FormatRange( group.LeftStart, group.LeftLines.Count )}",
			true
		) );
		lines.AddRange( group.LeftLines );
		lines.Add( new ComparisonLine(
			$"+++ {right.DisplayName} {FormatRange( group.RightStart, group.RightLines.Count )}",
			true
		) );
		lines.AddRange( group.RightLines );
		return lines.AsReadOnly();
	}

	private static string FormatRange( int start, int length ) {
		if ( 0 == length ) {
			return start.ToString( System.Globalization.CultureInfo.InvariantCulture );
		}
		var first = start + 1;
		return 1 == length
			? first.ToString( System.Globalization.CultureInfo.InvariantCulture )
			: $"{first},{first + length - 1}";
	}

	internal static async Task WriteLinesAsync(
		StreamWriter writer,
		IReadOnlyList<ComparisonLine> lines,
		CancellationToken cancellationToken
	) {
		foreach ( var line in lines ) {
			cancellationToken.ThrowIfCancellationRequested();
			var content = line.SourceContent;
			if ( line.HasLineTerminator
				&& writer.NewLine.StartsWith( '\r' )
				&& content.EndsWith( '\r' ) ) {
				content = content[..^1];
			}
			if ( line.HasMalformedUtf8 ) {
				await writer.FlushAsync( cancellationToken ).ConfigureAwait( false );
				await ComparisonUtf8.WriteAsync( writer.BaseStream, content.AsMemory(), cancellationToken ).ConfigureAwait( false );
			} else {
				await writer.WriteAsync( content.AsMemory(), cancellationToken ).ConfigureAwait( false );
			}
			if ( line.HasLineTerminator ) {
				await writer.WriteLineAsync( ReadOnlyMemory<char>.Empty, cancellationToken ).ConfigureAwait( false );
			}
		}
	}

	private static async Task WriteMergeHelpAsync( TextWriter error, CancellationToken cancellationToken ) {
		var lines = new[] {
			"ed:\tEdit then use both versions, each decorated with a header.",
			"eb:\tEdit then use both versions.",
			"el or e1:\tEdit then use the left version.",
			"er or e2:\tEdit then use the right version.",
			"e:\tDiscard both versions then edit a new one.",
			"l or 1:\tUse the left version.",
			"r or 2:\tUse the right version.",
			"s:\tSilently include common lines.",
			"v:\tVerbosely include common lines.",
			"q:\tQuit."
		};
		foreach ( var line in lines ) {
			await error.WriteLineAsync( line.AsMemory(), cancellationToken ).ConfigureAwait( false );
		}
	}

	private sealed record Selection( IReadOnlyList<ComparisonLine> Lines, bool VerboseCommonLines );
}
