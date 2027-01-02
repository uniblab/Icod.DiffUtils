/*
	Icod.DiffUtils.Shared.Tests
	Tests for the Icod.DiffUtils.Shared library.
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

namespace Icod.DiffUtils.Shared.Tests;

using Icod.DiffUtils.Shared.Layout;
using Xunit;

/// <summary>Exercises reusable GNU side-by-side display-column calculations.</summary>
public sealed class SideBySideLayoutTests {
	/// <summary>Default tab-preserving geometry aligns the right field to an output tab stop.</summary>
	[Fact]
	public void CalculatesTabAlignedGeometry() {
		var geometry = SideBySideLayout.CalculateGeometry( 25, 8, expandTabs: false );
		Assert.Equal( 9, geometry.HalfWidth );
		Assert.Equal( 16, geometry.Column2Offset );
		Assert.Equal( 12, geometry.SeparatorColumn );
	}

	/// <summary>Expanded output uses all available columns rather than tab alignment.</summary>
	[Fact]
	public void CalculatesExpandedGeometry() {
		var geometry = SideBySideLayout.CalculateGeometry( 25, 8, expandTabs: true );
		Assert.Equal( 11, geometry.HalfWidth );
		Assert.Equal( 14, geometry.Column2Offset );
		Assert.Equal( 12, geometry.SeparatorColumn );
	}

	/// <summary>Very large tab intervals do not overflow geometry calculations.</summary>
	[Fact]
	public void LargeTabIntervalRemainsBounded() {
		var geometry = SideBySideLayout.CalculateGeometry( 25, int.MaxValue, expandTabs: false );
		Assert.Equal( 0, geometry.HalfWidth );
		Assert.Equal( 25, geometry.Column2Offset );
		Assert.Equal( 12, geometry.SeparatorColumn );
	}

	/// <summary>Formatting remains bounded when the tab interval is the largest supported integer.</summary>
	[Fact]
	public void FormatsLargeTabIntervalWithoutOverflow() {
		Assert.Equal(
			"            |            ",
			SideBySideLayout.FormatRow( "left", '|', "right", 25, int.MaxValue, expandTabs: false )
		);
	}

	/// <summary>Row formatting emits GNU-compatible tab and gutter placement.</summary>
	[Fact]
	public void FormatsTabAlignedRows() {
		Assert.Equal( "same\t\tsame", SideBySideLayout.FormatRow( "same", ' ', "same", 25, 8, expandTabs: false ) );
		Assert.Equal( "left\t    |\tright", SideBySideLayout.FormatRow( "left", '|', "right", 25, 8, expandTabs: false ) );
		Assert.Equal( "same\t    (", SideBySideLayout.FormatRow( "same", '(', null, 25, 8, expandTabs: false ) );
	}

	/// <summary>Tiny widths retain only the available gutter columns.</summary>
	[Theory]
	[InlineData( 1, " ", "|" )]
	[InlineData( 2, "  ", "| " )]
	[InlineData( 3, "   ", " | " )]
	public void FormatsNarrowRows( int width, string common, string changed ) {
		Assert.Equal( common, SideBySideLayout.FormatRow( "same", ' ', "same", width, 8, expandTabs: false ) );
		Assert.Equal( changed, SideBySideLayout.FormatRow( "left", '|', "right", width, 8, expandTabs: false ) );
	}

	/// <summary>Truncation respects combining marks and double-column runes.</summary>
	[Fact]
	public void FitsUnicodeByDisplayColumns() {
		var value = SideBySideLayout.FitText( "A\u0301界B", 3, 8, expandTabs: false );
		Assert.Equal( "A\u0301界", value );
		Assert.Equal( 3, SideBySideLayout.MeasureDisplayWidth( value, 8 ) );
	}

	/// <summary>Field clipping and measurement agree on scalar widths and cursor movements.</summary>
	[Theory]
	[InlineData( "⌚x", 1, "", 0 )]
	[InlineData( "⌚x", 2, "⌚", 2 )]
	[InlineData( "a\u0301界z", 3, "a\u0301界", 3 )]
	[InlineData( "A\u1160B", 2, "A\u1160B", 2 )]
	[InlineData( "x\u0001y", 2, "x\u0001y", 2 )]
	[InlineData( "\bA\b\bB", 1, "A\bB", 1 )]
	[InlineData( "abc\rX", 2, "ab\rX", 1 )]
	[InlineData( "😀\tx", 5, "😀  x", 5 )]
	[InlineData( "⌚\tx", 3, "⌚ ", 3 )]
	public void FitsAndMeasuresColumns( string input, int width, string expected, int columns ) {
		var fitted = SideBySideLayout.FitText( input, width, 4, expandTabs: true );
		Assert.Equal( expected, fitted );
		Assert.Equal( columns, SideBySideLayout.MeasureDisplayWidth( fitted, 4 ) );
	}

	/// <summary>Backspacing into a clipped field moves from the last position actually printed.</summary>
	[Theory]
	[InlineData( "abc界\b\bY", "abcY" )]
	[InlineData( "abc界\b\b\bY", "abc\bY" )]
	[InlineData( "x\t\bY", "x  Y" )]
	[InlineData( "x\t\b\bY", "x  \bY" )]
	public void ReentersClippedField( string value, string expected ) {
		Assert.Equal( expected, SideBySideLayout.FitText( value, 4, 4, expandTabs: false ) );
	}

	/// <summary>Only an actual right field needs padding, including after a carriage return.</summary>
	[Fact]
	public void RespectsEmptyFieldsAndCarriageReturns() {
		Assert.Empty( SideBySideLayout.FormatRow( "", ' ', "", 17, 8, true ) );
		Assert.Equal( "old     |", SideBySideLayout.FormatRow( "old", '|', "", 17, 8, true ) );
		Assert.Equal( "abc\rde      | xy\r          z", SideBySideLayout.FormatRow( "abc\rde", '|', "xy\rz", 17, 8, true ) );
	}

	/// <summary>Large tab stops are bounded by the field and public widths saturate at the integer limit.</summary>
	[Fact]
	public void LargeTabStopsDoNotOverflow() {
		Assert.Equal( "a   ", SideBySideLayout.FitText( "a\tb", 4, int.MaxValue, expandTabs: true ) );
		Assert.Equal( "a", SideBySideLayout.FitText( "a\tb", 4, int.MaxValue, expandTabs: false ) );
		Assert.Equal( int.MaxValue, SideBySideLayout.MeasureDisplayWidth( "\t\t", int.MaxValue ) );
		Assert.Equal( "\t", SideBySideLayout.CreatePadding( 0, int.MaxValue, int.MaxValue, false ) );
	}

	/// <summary>Padding uses tabs only when they land on or before the target column.</summary>
	[Fact]
	public void CreatesTabStopPadding() {
		Assert.Equal( "\t    ", SideBySideLayout.CreatePadding( 4, 12, 8, expandTabs: false ) );
		Assert.Equal( "\t", SideBySideLayout.CreatePadding( 13, 16, 8, expandTabs: false ) );
		Assert.Equal( "        ", SideBySideLayout.CreatePadding( 4, 12, 8, expandTabs: true ) );
	}
}
