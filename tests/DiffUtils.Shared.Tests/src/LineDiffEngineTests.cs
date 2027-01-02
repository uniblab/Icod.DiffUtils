/*
	Icod.DiffUtils.Shared.Tests
	Tests for the Icod.DiffUtils.Shared library.
	Copyright (C) 2027  Timothy J. Bruce <uniblab@hotmail.com>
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

using Icod.DiffUtils.Shared.Edits;
using Icod.DiffUtils.Shared.Lines;
using Xunit;

/// <summary>Checks minimum edit cost and the alignment shared by the comparison commands.</summary>
public sealed class LineDiffEngineTests {
	/// <summary>Opaque bytes remain distinct from one another and from real replacement characters.</summary>
	[Theory]
	[InlineData( "80", "81" )]
	[InlineData( "FF", "EFBFBD" )]
	[InlineData( "E282", "E283" )]
	[InlineData( "EDA080", "EDB080" )]
	[InlineData( "C080", "C180" )]
	[InlineData( "80FF", "FF80" )]
	public void MalformedUtf8RetainsByteIdentity( string first, string second ) {
		var before = ComparisonDocumentReader.Decode( Convert.FromHexString( first ) );
		var after = ComparisonDocumentReader.Decode( Convert.FromHexString( second ) );
		var policy = new LineComparisonPolicy { IgnoreCase = true, IgnoreAllSpace = true };
		Assert.True( LineDiffEngine.Compare( before.Lines, after.Lines, policy ).HasDifferences );
		Assert.False( LineDiffEngine.Compare( before.Lines, before.Lines, policy ).HasDifferences );
	}

	/// <summary>Normalization still applies to the valid text surrounding an opaque byte.</summary>
	[Fact]
	public void MalformedUtf8KeepsTextComparisonPolicyAndFinalLineState() {
		var before = ComparisonDocumentReader.Decode( [ .."é "u8, 0xfe, 13, 10 ] );
		var after = ComparisonDocumentReader.Decode( [ .."É"u8, 0xfe, 10 ] );
		var incomplete = ComparisonDocumentReader.Decode( [ .."É"u8, 0xfe ] );
		var policy = new LineComparisonPolicy { IgnoreCase = true, IgnoreAllSpace = true };
		Assert.False( LineDiffEngine.Compare( before.Lines, after.Lines, policy ).HasDifferences );
		Assert.True( LineDiffEngine.Compare( before.Lines, incomplete.Lines, policy ).HasDifferences );
	}

	[Fact]
	public void MalformedUtf8DisplayAndRecordCopiesKeepTheirContracts() {
		var before = ComparisonDocumentReader.Decode( [ 0x80 ] ).Lines[0];
		var again = ComparisonDocumentReader.Decode( [ 0x80 ] ).Lines[0];
		var other = ComparisonDocumentReader.Decode( [ 0x81 ] ).Lines[0];
		Assert.Equal( "\uFFFD", before.Content );
		Assert.Equal( before, again );
		Assert.NotEqual( before, other );
		Assert.Equal( new ComparisonLine( "edited", false ), before with { Content = "edited" } );
		Assert.Equal( ComparisonDocumentReader.Decode( [ 0x80, 10 ] ).Lines[0], before with { HasLineTerminator = true } );
	}

	/// <summary>Line comparison policy determines which unchanged lines separate edit blocks.</summary>
	[Fact]
	public void NormalizedMatchSeparatesChangesEvenWhenContextJoinsTheHunks() {
		var script = LineDiffEngine.Compare(
			Lines( "aBc" ),
			Lines( "xby" ),
			new LineComparisonPolicy { IgnoreCase = true }
		);
		Assert.Equal(
			new[] { (0, 1, 0, 1), (2, 1, 2, 1) },
			script.Differences.Select( block => (block.OldStart, block.OldLength, block.NewStart, block.NewLength) )
		);
		var match = Assert.Single( script.Operations, operation => EditOperationKind.Equal == operation.Kind );
		Assert.Equal( 1, match.OldIndex );
		Assert.Equal( 1, match.NewIndex );
		Assert.Equal( "B", match.Line.Content );
		var hunk = Assert.Single( LineDiffEngine.BuildHunks( script, 1 ) );
		Assert.Contains( match, hunk.Operations );
	}

	/// <summary>A match under the active policy preserves the leading deletion on a repeated-line tie.</summary>
	[Fact]
	public void RepeatedLineTieUsesNormalizedKeys() {
		var script = LineDiffEngine.Compare(
			Lines( "abb" ),
			Lines( "baB" ),
			new LineComparisonPolicy { IgnoreCase = true }
		);
		Assert.Equal(
			new[] { EditOperationKind.Delete, EditOperationKind.Equal, EditOperationKind.Insert, EditOperationKind.Equal },
			script.Operations.Select( operation => operation.Kind )
		);
	}

	/// <summary>Every short script must consume both inputs in order with the fewest insertions and deletions.</summary>
	[Fact]
	public void ShortScriptsReplayBothInputsAtMinimumCost() {
		var samples = Sequences( 4 ).Select( text => (Text: text, Lines: Lines( text )) ).ToArray();
		foreach ( var before in samples ) {
			foreach ( var after in samples ) {
				var script = LineDiffEngine.Compare( before.Lines, after.Lines );
				var edits = script.Operations.Count( operation => EditOperationKind.Equal != operation.Kind );
				Assert.Equal(
					(before.Text, after.Text, MinimumEdits( before.Text, after.Text )),
					(before.Text, after.Text, edits)
				);
				var oldIndex = 0;
				var newIndex = 0;
				foreach ( var operation in script.Operations ) {
					if ( EditOperationKind.Insert == operation.Kind ) {
						Assert.Null( operation.OldIndex );
					} else {
						Assert.Equal( oldIndex, operation.OldIndex );
						Assert.Equal( before.Lines[oldIndex++], operation.Line );
					}
					if ( EditOperationKind.Delete == operation.Kind ) {
						Assert.Null( operation.NewIndex );
					} else {
						Assert.Equal( newIndex, operation.NewIndex );
						Assert.Equal( after.Lines[newIndex++], operation.Line );
					}
				}
				Assert.Equal( before.Lines.Length, oldIndex );
				Assert.Equal( after.Lines.Length, newIndex );
			}
		}
	}

	// Each character represents one complete line. Use an independent longest common subsequence table.
	private static int MinimumEdits( string before, string after ) {
		var lengths = new int[before.Length + 1, after.Length + 1];
		for ( var x = 1; x <= before.Length; x++ ) {
			for ( var y = 1; y <= after.Length; y++ ) {
				lengths[x, y] = before[x - 1] == after[y - 1]
					? lengths[x - 1, y - 1] + 1
					: Math.Max( lengths[x - 1, y], lengths[x, y - 1] );
			}
		}
		return before.Length + after.Length - ( 2 * lengths[before.Length, after.Length] );
	}

	private static IEnumerable<string> Sequences( int maximumLength ) {
		yield return string.Empty;
		if ( 0 == maximumLength ) {
			yield break;
		}
		foreach ( var prefix in Sequences( maximumLength - 1 ) ) {
			foreach ( var value in "abc" ) {
				yield return string.Concat( prefix, value );
			}
		}
	}

	private static ComparisonLine[] Lines( string text ) {
		return text.Select( value => new ComparisonLine( value.ToString(), true ) ).ToArray();
	}
}
