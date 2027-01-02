/*
	Icod.DiffUtils.Shared
	Provides shared comparison and merge infrastructure for Icod.DiffUtils.
	Copyright (C) 2026  Timothy J. Bruce <uniblab@hotmail.com>
*/

/*
	This program is free software: you can redistribute it and/or modify
	it under the terms of the GNU Lesser General Public License as published by
	the Free Software Foundation, either version 3 of the License, or
	(at your option) any later version.

	This program is distributed in the hope that it will be useful,
	but WITHOUT ANY WARRANTY; without even the implied warranty of
	MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
	GNU Lesser General Public License for more details.

	You should have received a copy of the GNU Lesser General Public License
	along with this program.  If not, see <https://www.gnu.org/licenses/>.
*/

namespace Icod.DiffUtils.Shared.Layout;

using System.Text;
using Icod.CommandFramework.Text;
using Icod.DiffUtils.Shared.Edits;
using Icod.DiffUtils.Shared.Lines;

/// <summary>Builds reusable side-by-side rows and display-column constrained text.</summary>
public static class SideBySideLayout {
	/// <summary>Builds logical rows from an edit script.</summary>
	/// <param name="script">The two-way edit script to align.</param>
	/// <returns>The logical side-by-side rows in source order.</returns>
	public static IReadOnlyList<SideBySideRow> BuildRows( EditScript script ) {
		ArgumentNullException.ThrowIfNull( script );
		var rows = new List<SideBySideRow>();
		var operations = script.Operations;
		var index = 0;
		while ( index < operations.Count ) {
			if ( EditOperationKind.Equal == operations[index].Kind ) {
				rows.Add( new SideBySideRow( operations[index].Line.Content, ' ', operations[index].Line.Content, true ) );
				index++;
				continue;
			}
			var deletes = new List<string>();
			var inserts = new List<string>();
			while ( index < operations.Count && EditOperationKind.Equal != operations[index].Kind ) {
				var operation = operations[index++];
				if ( EditOperationKind.Delete == operation.Kind ) {
					deletes.Add( operation.Line.Content );
				} else {
					inserts.Add( operation.Line.Content );
				}
			}
			var count = Math.Max( deletes.Count, inserts.Count );
			for ( var row = 0; row < count; row++ ) {
				var left = row < deletes.Count ? deletes[row] : null;
				var right = row < inserts.Count ? inserts[row] : null;
				rows.Add( new SideBySideRow(
					left,
					null == left ? '>' : null == right ? '<' : '|',
					right,
					false
				) );
			}
		}
		return rows.AsReadOnly();
	}

	/// <summary>Calculates GNU-compatible field, separator, and right-column positions.</summary>
	/// <param name="width">The maximum total display width.</param>
	/// <param name="tabSize">The output tab interval.</param>
	/// <param name="expandTabs">Whether alignment is performed entirely with spaces.</param>
	/// <returns>The calculated side-by-side geometry.</returns>
	public static SideBySideGeometry CalculateGeometry( int width, int tabSize, bool expandTabs ) {
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero( width );
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero( tabSize );
		var alignment = expandTabs ? 1L : tabSize;
		var alignmentPlusGutter = alignment + 3L;
		var unalignedOffset = ( width >> 1 )
			+ ( alignmentPlusGutter >> 1 )
			+ ( 0L != ( width & alignmentPlusGutter & 1L ) ? 1L : 0L );
		var column2Offset = unalignedOffset - ( unalignedOffset % alignment );
		var halfWidth = Math.Max( 0L, Math.Min( column2Offset - 3L, (long)width - column2Offset ) );
		if ( 0L == halfWidth ) {
			column2Offset = width;
		}
		var separatorColumn = ( halfWidth + column2Offset - 1L ) >> 1;
		return new SideBySideGeometry(
			checked( (int)halfWidth ),
			checked( (int)column2Offset ),
			checked( (int)separatorColumn )
		);
	}

	/// <summary>Formats one logical row within the requested total display width.</summary>
	/// <param name="left">The optional left-side text.</param>
	/// <param name="marker">The gutter marker, or a space for a common two-column row.</param>
	/// <param name="right">The optional right-side text.</param>
	/// <param name="width">The maximum total display width.</param>
	/// <param name="tabSize">The output tab interval.</param>
	/// <param name="expandTabs">Whether all layout padding and input tabs are emitted as spaces.</param>
	/// <returns>The formatted row without a line terminator.</returns>
	public static string FormatRow(
		string? left,
		char marker,
		string? right,
		int width,
		int tabSize,
		bool expandTabs
	) {
		var geometry = CalculateGeometry( width, tabSize, expandTabs );
		var stops = GetTabStops( tabSize );
		var builder = new StringBuilder();
		var column = AppendField( builder, left, geometry.HalfWidth, stops, expandTabs, 0 );
		if ( ' ' != marker ) {
			AppendPadding( builder, column, geometry.SeparatorColumn, stops, expandTabs );
			builder.Append( marker );
			column = geometry.SeparatorColumn + 1;
		}
		if ( !string.IsNullOrEmpty( right ) ) {
			AppendPadding( builder, column, geometry.Column2Offset, stops, expandTabs );
			AppendField( builder, right, geometry.HalfWidth, stops, expandTabs, geometry.Column2Offset );
		}
		return builder.ToString();
	}

	/// <summary>Expands tabs when requested and truncates text to a display-column width.</summary>
	/// <param name="value">The source text.</param>
	/// <param name="width">The maximum display width.</param>
	/// <param name="tabSize">The tab-stop interval.</param>
	/// <param name="expandTabs">Whether tabs are emitted as spaces.</param>
	/// <returns>The fitted text.</returns>
	public static string FitText( string value, int width, int tabSize, bool expandTabs ) {
		ArgumentNullException.ThrowIfNull( value );
		ArgumentOutOfRangeException.ThrowIfNegative( width );
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero( tabSize );
		var builder = new StringBuilder( Math.Min( value.Length, width ) );
		AppendField( builder, value, width, GetTabStops( tabSize ), expandTabs, 0 );
		return builder.ToString();
	}

	/// <summary>Measures text in terminal display columns using the selected tab interval.</summary>
	/// <param name="value">The text to measure.</param>
	/// <param name="tabSize">The tab-stop interval.</param>
	/// <returns>The terminal display width.</returns>
	public static int MeasureDisplayWidth( string value, int tabSize ) {
		ArgumentNullException.ThrowIfNull( value );
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero( tabSize );
		var stops = GetTabStops( tabSize );
		var state = new DisplayColumnState();
		var position = 0;
		foreach ( var rune in value.EnumerateRunes() ) {
			Advance( state, rune, value[position], stops );
			position += rune.Utf16SequenceLength;
		}
		return (int)Math.Min( state.Column, int.MaxValue );
	}

	/// <summary>Pads text with spaces until it occupies the requested display width.</summary>
	/// <param name="value">The text to pad.</param>
	/// <param name="width">The requested display width.</param>
	/// <param name="tabSize">The tab-stop interval used to measure existing text.</param>
	/// <returns>The original or space-padded text.</returns>
	public static string PadRight( string value, int width, int tabSize ) {
		ArgumentNullException.ThrowIfNull( value );
		ArgumentOutOfRangeException.ThrowIfNegative( width );
		var current = MeasureDisplayWidth( value, tabSize );
		return current < width ? string.Concat( value, new string( ' ', width - current ) ) : value;
	}

	/// <summary>Creates padding that advances from one display column to another.</summary>
	/// <param name="fromColumn">The current zero-based display column.</param>
	/// <param name="toColumn">The target zero-based display column.</param>
	/// <param name="tabSize">The output tab interval.</param>
	/// <param name="expandTabs">Whether to emit spaces instead of tabs.</param>
	/// <returns>The required tab-and-space padding.</returns>
	public static string CreatePadding(
		int fromColumn,
		int toColumn,
		int tabSize,
		bool expandTabs
	) {
		ArgumentOutOfRangeException.ThrowIfNegative( fromColumn );
		ArgumentOutOfRangeException.ThrowIfNegative( toColumn );
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero( tabSize );
		if ( toColumn <= fromColumn ) {
			return string.Empty;
		}
		var builder = new StringBuilder();
		AppendPadding( builder, fromColumn, toColumn, GetTabStops( tabSize ), expandTabs );
		return builder.ToString();
	}

	private static TabStopSet GetTabStops( int tabSize ) =>
		8 == tabSize ? TabStopSet.Default : TabStopSet.Every( (ulong)tabSize );

	private static void Advance( DisplayColumnState state, Rune rune, char first, TabStopSet stops ) {
		// Like GNU diff, emit malformed bytes without advancing the display column.
		if ( ComparisonUtf8.IsEscapedByte( first ) ) {
			return;
		}
		switch ( rune.Value ) {
			case '\t':
				state.TryAdvanceToNextTabStop( stops );
				break;
			case '\b':
				state.Backspace();
				break;
			case '\r':
				state.CarriageReturn();
				break;
			default:
				// Keep nonprinting controls in the output without moving the cursor.
				state.Advance( Math.Max( 0, UnicodeDisplayWidthProvider.Instance.GetWidth( rune ) ) );
				break;
		}
	}

	private static int AppendField(
		StringBuilder builder,
		string? value,
		int width,
		TabStopSet stops,
		bool expandTabs,
		int offset
	) {
		if ( string.IsNullOrEmpty( value ) ) {
			return 0;
		}
		// Track clipped text too. A later backspace or carriage return can bring it back into the field.
		var state = new DisplayColumnState();
		var limit = (ulong)width;
		var canReturn = value.AsSpan().ContainsAny( '\b', '\r' );
		var printed = 0;
		var position = 0;
		foreach ( var rune in value.EnumerateRunes() ) {
			// EnumerateRunes yields U+FFFD for an opaque byte. Copy the original span below.
			var start = position;
			position += rune.Utf16SequenceLength;
			var before = state.Column;
			Advance( state, rune, value[start], stops );
			if ( '\t' == rune.Value ) {
				if ( expandTabs && before < limit ) {
					var count = (int)( Math.Min( state.Column, limit ) - before );
					builder.Append( ' ', count );
					printed += count;
				} else if ( !expandTabs && state.Column < limit ) {
					builder.Append( '\t' );
					printed = (int)state.Column;
				}
			} else if ( '\r' == rune.Value ) {
				builder.Append( '\r' );
				AppendPadding( builder, 0, offset, stops, expandTabs );
				printed = 0;
			} else if ( '\b' == rune.Value ) {
				if ( 0 < before && before <= limit ) {
					// A clipped tab or wide scalar can leave the cursor short of the input column.
					var target = (int)state.Column;
					if ( target < printed ) {
						builder.Append( '\b' );
					} else {
						builder.Append( ' ', target - printed );
					}
					printed = target;
				}
			} else if ( state.Column <= limit ) {
				builder.Append( value, start, position - start );
				printed += (int)( state.Column - before );
			}
			if ( state.Column > limit && !canReturn ) {
				break;
			}
		}
		return printed;
	}

	private static void AppendPadding(
		StringBuilder builder,
		int column,
		int targetColumn,
		TabStopSet stops,
		bool expandTabs
	) {
		if ( !expandTabs ) {
			while ( stops.GetNextStop( (ulong)column ) is { } next && next <= (ulong)targetColumn ) {
				builder.Append( '\t' );
				column = (int)next;
			}
		}
		if ( column < targetColumn ) {
			builder.Append( ' ', targetColumn - column );
		}
	}
}
