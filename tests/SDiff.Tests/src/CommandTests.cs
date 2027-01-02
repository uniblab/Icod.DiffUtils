/*
	Icod.DiffUtils.SDiff.Tests
	Tests for the sdiff command implementation.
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

namespace Icod.DiffUtils.SDiff.Tests;

using System.Text;
using Icod.DiffUtils.SDiff;
using Icod.DiffUtils.Shared.Lines;
using Xunit;

/// <summary>Isolates changes to the process-wide EDITOR setting.</summary>
[CollectionDefinition( nameof( EditorEnvironment ), DisableParallelization = true )]
public sealed class EditorEnvironment {
}

/// <summary>Exercises GNU-compatible <c>sdiff</c> comparison and merge behavior.</summary>
[Collection( nameof( EditorEnvironment ) )]
public sealed class CommandTests {
	private static readonly string Nl = Environment.NewLine;

	/// <summary>The ignored-line expression contract comes from the published Expressions assembly.</summary>
	[Fact]
	public void IgnoredLinePatternUsesExpressionsAssembly() {
		var options = typeof( Command ).Assembly.GetType( "Icod.DiffUtils.SDiff.SDiffOptions", throwOnError: true )!;
		var patternList = options.GetProperty( "IgnoredLinePatterns" )!.PropertyType;
		Assert.Equal( "Icod.Expressions", patternList.GenericTypeArguments[0].Assembly.GetName().Name );
	}

	/// <summary>Ordinary output aligns common and changed rows and returns status one.</summary>
	[Fact]
	public async Task SideBySideOutputReportsDifferences() {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "same\nleft\n" );
		var right = fixture.Write( "right", "same\nright\n" );
		var result = await RunAsync( "-t", "-w", "25", left, right );
		Assert.Equal( 1, result.Status );
		Assert.Equal(
			$"same          same{Nl}left        | right{Nl}",
			result.Output
		);
		Assert.Equal( string.Empty, result.Error );
	}

	/// <summary>Equal inputs return status zero.</summary>
	[Fact]
	public async Task EqualInputsReturnZero() {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "same\n" );
		var right = fixture.Write( "right", "same\n" );
		var result = await RunAsync( "-t", "-w", "25", left, right );
		Assert.Equal( 0, result.Status );
		Assert.Equal( $"same          same{Nl}", result.Output );
	}

	/// <summary>Common-line controls affect only common rows.</summary>
	[Fact]
	public async Task CommonLineControlsAreHonored() {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "same\nleft\n" );
		var right = fixture.Write( "right", "same\nright\n" );
		var suppressed = await RunAsync( "-s", "-t", "-w", "25", left, right );
		Assert.Equal( $"left        | right{Nl}", suppressed.Output );
		var leftOnly = await RunAsync( "-l", "-t", "-w", "25", left, right );
		Assert.StartsWith( $"same        ({Nl}", leftOnly.Output, StringComparison.Ordinal );
		Assert.Contains( $"left        | right{Nl}", leftOnly.Output, StringComparison.Ordinal );
	}

	/// <summary>Case and whitespace policies can make source lines equivalent.</summary>
	[Fact]
	public async Task ComparisonPoliciesCanMakeInputsEquivalent() {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "Alpha  beta\n" );
		var right = fixture.Write( "right", "alpha beta   \n" );
		var result = await RunAsync( "-ib", "-w", "35", left, right );
		Assert.Equal( 0, result.Status );
		Assert.DoesNotContain( " | ", result.Output, StringComparison.Ordinal );
	}

	/// <summary>Output tab expansion removes literal tabs while retaining alignment.</summary>
	[Fact]
	public async Task ExpandTabsUsesConfiguredTabStops() {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "a\tb\n" );
		var right = fixture.Write( "right", "a\tb\n" );
		var result = await RunAsync( "-t", "--tabsize=4", "-w", "25", left, right );
		Assert.Equal( 0, result.Status );
		Assert.DoesNotContain( "\t", result.Output, StringComparison.Ordinal );
		Assert.Contains( "a   b", result.Output, StringComparison.Ordinal );
	}


	/// <summary>Display widths drive clipping, tab stops and gutter alignment without changing the merge.</summary>
	[Fact]
	public async Task WideTextAlignsWithoutTruncatingMergeOutput() {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "⌚\tx\nabcdef⌚x\n" );
		var right = fixture.Write( "right", "ab\ncd\n" );
		var merged = fixture.PathFor( "merged" );
		var result = await RunWithInputAsync( "l\n", "-o", merged, "-t", "--tabsize=4", "-w", "17", left, right );
		Assert.Equal( 1, result.Status );
		Assert.Equal( $"⌚  x   | ab{Nl}abcdef  | cd{Nl}%", result.Output );
		Assert.Equal( $"⌚\tx{Nl}abcdef⌚x{Nl}", File.ReadAllText( merged ) );
		Assert.Empty( result.Error );
	}

	/// <summary>Default output uses tab stops to align the right column like GNU <c>sdiff</c>.</summary>
	[Fact]
	public async Task DefaultLayoutUsesOutputTabs() {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "same\nleft\n" );
		var right = fixture.Write( "right", "same\nright\n" );
		var result = await RunAsync( "-w", "25", left, right );
		Assert.Equal( 1, result.Status );
		Assert.Equal( $"same\t\tsame{Nl}left\t    |\tright{Nl}", result.Output );
	}

	/// <summary>Very narrow output never exceeds the requested display width.</summary>
	[Theory]
	[InlineData( 1, " ", "|" )]
	[InlineData( 2, "  ", "| " )]
	[InlineData( 3, "   ", " | " )]
	public async Task NarrowWidthsRemainBounded( int width, string common, string changed ) {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "same\nleft\n" );
		var right = fixture.Write( "right", "same\nright\n" );
		var result = await RunAsync( "-w", width.ToString( System.Globalization.CultureInfo.InvariantCulture ), left, right );
		Assert.Equal( 1, result.Status );
		Assert.Equal( $"{common}{Nl}{changed}{Nl}", result.Output );
	}

	/// <summary>Asymmetric line termination selects GNU's slash and backslash gutter markers.</summary>
	[Theory]
	[InlineData( "left\n", "right", '/' )]
	[InlineData( "left", "right\n", '\\' )]
	public async Task AsymmetricIncompleteLinesUseDirectionalMarker( string leftText, string rightText, char marker ) {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", leftText );
		var right = fixture.Write( "right", rightText );
		var result = await RunAsync( "-t", "-w", "25", left, right );
		Assert.Equal( 1, result.Status );
		Assert.Equal( $"left        {marker} right{Nl}", result.Output );
	}

	/// <summary>Incomplete changed lines use GNU's slash markers and do not invent a final newline.</summary>
	[Fact]
	public async Task IncompleteLinesUseTerminationMarkers() {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "left" );
		var right = fixture.Write( "right", "right" );
		var result = await RunAsync( "-t", "-w", "25", left, right );
		Assert.Equal( 1, result.Status );
		Assert.Equal( "left        | right", result.Output );
	}

	/// <summary>Binary differences use the standard binary report unless text is forced.</summary>
	[Fact]
	public async Task BinaryInputsUseBinaryReport() {
		using var fixture = new FileFixture();
		var left = fixture.WriteBytes( "left", new byte[] { (byte)'a', 0, (byte)'b' } );
		var right = fixture.WriteBytes( "right", new byte[] { (byte)'a', 0, (byte)'c' } );
		var result = await RunAsync( left, right );
		Assert.Equal( 1, result.Status );
		Assert.Equal( $"Binary files {left} and {right} differ{Nl}", result.Output );
		var forced = await RunAsync( "-a", "-w", "25", left, right );
		Assert.Equal( 1, forced.Status );
		Assert.Contains( "\0", forced.Output, StringComparison.Ordinal );
	}


	/// <summary>Binary merge mode creates an empty transactional output without prompting.</summary>
	[Theory]
	[InlineData( true, false, 0 )]
	[InlineData( true, true, 0 )]
	[InlineData( false, false, 1 )]
	[InlineData( false, true, 1 )]
	public async Task BinaryMergeOutputIsEmpty( bool equal, bool existing, int expectedStatus ) {
		using var fixture = new FileFixture();
		var left = fixture.WriteBytes( "left", new byte[] { (byte)'a', 0, (byte)'b' } );
		var right = fixture.WriteBytes(
			"right",
			equal ? new byte[] { (byte)'a', 0, (byte)'b' } : new byte[] { (byte)'a', 0, (byte)'c' }
		);
		var directory = fixture.Directory( "out" );
		var output = existing ? fixture.Write( "out/merged", "old content" ) : fixture.PathFor( "out/merged" );
		var result = await RunAsync( "-o", output, left, right );
		Assert.Equal( expectedStatus, result.Status );
		Assert.Empty( File.ReadAllBytes( output ) );
		Assert.DoesNotContain( "%", result.Output, StringComparison.Ordinal );
		Assert.Empty( result.Error );
		Assert.Equal( output, Assert.Single( Directory.GetFileSystemEntries( directory ) ) );
	}

	/// <summary>Only the completed text becomes visible at the requested path.</summary>
	[Theory]
	[InlineData( false )]
	[InlineData( true )]
	public async Task InteractiveMergeUsesOnePrivateSibling( bool existing ) {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "common\nleft\n" );
		var right = fixture.Write( "right", "common\nright\n" );
		var directory = fixture.Directory( "out" );
		var output = existing ? fixture.Write( "out/merged", "original" ) : fixture.PathFor( "out/merged" );
		const UnixFileMode owner = UnixFileMode.UserRead | UnixFileMode.UserWrite;
		if ( existing && !OperatingSystem.IsWindows() ) {
			File.SetUnixFileMode( output, owner );
		}
		var editor = new RecordingEditor( new ComparisonLine( "café", false ) ) {
			OnEdit = () => {
				Assert.Equal( existing, File.Exists( output ) );
				if ( existing ) {
					Assert.Equal( "original", File.ReadAllText( output ) );
				}
				var sibling = Assert.Single( Directory.GetFiles( directory ), path => path != output );
				if ( !OperatingSystem.IsWindows() ) {
					Assert.Equal( UnixFileMode.None, File.GetUnixFileMode( sibling ) & ~owner );
				}
			}
		};

		var result = await RunWithInputAsync( "e\n", editor, "-o", output, left, right );

		Assert.Equal( 1, result.Status );
		Assert.Empty( result.Error );
		Assert.Equal( output, Assert.Single( Directory.GetFileSystemEntries( directory ) ) );
		Assert.Equal( Encoding.UTF8.GetBytes( $"common{Nl}café" ), File.ReadAllBytes( output ) );
		if ( !OperatingSystem.IsWindows() ) {
			var expected = existing ? owner : File.GetUnixFileMode( left );
			Assert.Equal( expected, File.GetUnixFileMode( output ) );
		}
	}

	/// <summary>Editing may take time. A concurrent writer's changes must survive the merge.</summary>
	[Theory]
	[InlineData( "create" )]
	[InlineData( "replace" )]
	[InlineData( "modify" )]
	[InlineData( "remove" )]
	public async Task MergeDoesNotOverwriteAChangedDestination( string change ) {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "left\n" );
		var right = fixture.Write( "right", "right\n" );
		var directory = fixture.Directory( "out" );
		var output = "create" == change ? fixture.PathFor( "out/merged" ) : fixture.Write( "out/merged", "original" );
		var editor = new RecordingEditor( new ComparisonLine( "edited", true ) ) {
			OnEdit = () => {
				if ( "remove" == change ) {
					File.Delete( output );
				} else if ( "replace" == change ) {
					File.Move( fixture.Write( "other", "external" ), output, overwrite: true );
				} else {
					File.WriteAllText( output, "another writer" );
				}
			}
		};

		var result = await RunWithInputAsync( "e\n", editor, "-o", output, left, right );

		Assert.Equal( 2, result.Status );
		Assert.Contains( output, result.Error, StringComparison.Ordinal );
		if ( "remove" == change ) {
			Assert.Empty( Directory.GetFileSystemEntries( directory ) );
		} else {
			Assert.Equal( output, Assert.Single( Directory.GetFileSystemEntries( directory ) ) );
			Assert.Equal( "replace" == change ? "external" : "another writer", File.ReadAllText( output ) );
		}
	}

	/// <summary>Publication replaces a Unix link or rejects a Windows link without writing through it.</summary>
	[Theory]
	[InlineData( false, false )]
	[InlineData( true, false )]
	[InlineData( false, true )]
	[InlineData( true, true )]
	public async Task MergeDoesNotWriteThroughSymbolicLink( bool binary, bool dangling ) {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", binary ? "l\0" : "left" );
		var right = fixture.Write( "right", "right" );
		var target = dangling ? fixture.PathFor( "target" ) : fixture.Write( "target", "unchanged" );
		var output = fixture.PathFor( "linked" );
		try {
			File.CreateSymbolicLink( output, target );
		} catch ( UnauthorizedAccessException ) when ( OperatingSystem.IsWindows() ) {
			// Local Windows builds may lack the privilege to create symbolic links.
			return;
		} catch ( IOException exception ) when ( OperatingSystem.IsWindows() && 1314 == ( exception.HResult & 0xffff ) ) {
			return;
		}

		var result = await RunWithInputAsync( "r\n", "-o", output, left, right );

		if ( OperatingSystem.IsWindows() ) {
			Assert.Equal( 2, result.Status );
			Assert.NotEmpty( result.Error );
			Assert.NotNull( new FileInfo( output ).LinkTarget );
		} else {
			Assert.Equal( 1, result.Status );
			Assert.Empty( result.Error );
			Assert.Null( new FileInfo( output ).LinkTarget );
			Assert.Equal( binary ? string.Empty : "right", File.ReadAllText( output ) );
		}
		Assert.Equal( !dangling, File.Exists( target ) );
		if ( !dangling ) {
			Assert.Equal( "unchanged", File.ReadAllText( target ) );
		}
	}

	/// <summary>Both output paths reject a directory without disturbing its contents.</summary>
	[Theory]
	[InlineData( false )]
	[InlineData( true )]
	public async Task MergeRejectsDirectoryOutput( bool binary ) {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", binary ? "l\0" : "left" );
		var right = fixture.Write( "right", "right" );
		var directory = fixture.Directory( "out" );
		var output = fixture.Directory( "out/merged" );
		var sentinel = fixture.Write( "out/merged/keep", "unchanged" );

		var result = await RunWithInputAsync( "r\n", "-o", output, left, right );

		Assert.Equal( 2, result.Status );
		Assert.Contains( output, result.Error, StringComparison.Ordinal );
		Assert.DoesNotContain( "%", result.Output, StringComparison.Ordinal );
		Assert.Equal( output, Assert.Single( Directory.GetFileSystemEntries( directory ) ) );
		Assert.Equal( "unchanged", File.ReadAllText( sentinel ) );
	}

	/// <summary>A file moved over the open Unix stage belongs to its creator.</summary>
	[Fact]
	public async Task UnixMergeNeitherPublishesNorDeletesAReplacedSibling() {
		if ( OperatingSystem.IsWindows() ) {
			return;
		}
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "left" );
		var right = fixture.Write( "right", "right" );
		var directory = fixture.Directory( "out" );
		var output = fixture.PathFor( "out/merged" );
		var editor = new RecordingEditor( new ComparisonLine( "edited", true ) ) {
			OnEdit = () => {
				var sibling = Assert.Single( Directory.GetFiles( directory ) );
				File.Move( fixture.Write( "other", "external" ), sibling, overwrite: true );
			}
		};

		var result = await RunWithInputAsync( "e\n", editor, "-o", output, left, right );

		Assert.Equal( 2, result.Status );
		Assert.Contains( output, result.Error, StringComparison.Ordinal );
		Assert.False( File.Exists( output ) );
		Assert.Equal( "external", File.ReadAllText( Assert.Single( Directory.GetFiles( directory ) ) ) );
	}

	/// <summary>A failed Windows replacement keeps the locked destination and releases the stage.</summary>
	[Fact]
	public async Task WindowsMergeCannotReplaceLockedOutput() {
		if ( !OperatingSystem.IsWindows() ) {
			return;
		}
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "left" );
		var right = fixture.Write( "right", "right" );
		var output = fixture.Write( "out/merged", "original" );
		using var reader = File.OpenRead( output );

		var result = await RunWithInputAsync( "l\n", "-o", output, left, right );

		Assert.Equal( 2, result.Status );
		Assert.NotEmpty( result.Error );
		Assert.Equal( "original", File.ReadAllText( output ) );
		Assert.Equal( output, Assert.Single( Directory.GetFileSystemEntries( fixture.PathFor( "out" ) ) ) );
	}

	/// <summary>Common and selected fragments survive display clipping and merge publication.</summary>
	[Theory]
	[InlineData( "l", 0x80 )]
	[InlineData( "r", 0x81 )]
	public async Task MalformedUtf8KeepsSelectedBytes( string choice, byte selected ) {
		using var fixture = new FileFixture();
		var left = fixture.WriteBytes( "left", [ 0xff, 10, .."prefix "u8, 0x80 ] );
		var right = fixture.WriteBytes( "right", [ 0xff, 10, .."prefix "u8, 0x81 ] );
		var output = fixture.Write( "merged", "previous" );
		var result = await RunWithInputAsync( string.Concat( choice, "\n" ), "-w", "9", "-o", output, left, right );
		Assert.Equal( 1, result.Status );
		Assert.Equal<byte>( [ 0xff, ..Encoding.UTF8.GetBytes( Nl ), .."prefix "u8, selected ], File.ReadAllBytes( output ) );
	}

	[Fact]
	public async Task MalformedUtf8IdenticalInputsPreserveBytesWithoutPrompting() {
		using var fixture = new FileFixture();
		byte[] bytes = [ 0xff, 0xe2, 0x82 ];
		var input = fixture.WriteBytes( "input", bytes );
		var output = fixture.PathFor( "merged" );
		var result = await RunWithInputAsync( string.Empty, "-o", output, input, input );
		Assert.Equal( 0, result.Status );
		Assert.Equal( bytes, File.ReadAllBytes( output ) );
	}

	/// <summary>Interactive left and right choices produce a complete merged file.</summary>
	[Theory]
	[InlineData( "l\n", "left" )]
	[InlineData( "1\n", "left" )]
	[InlineData( "r\n", "right" )]
	[InlineData( "2\n", "right" )]
	public async Task InteractiveChoicesSelectOneSide( string command, string selected ) {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "before\nleft\nafter\n" );
		var right = fixture.Write( "right", "before\nright\nafter\n" );
		var output = fixture.PathFor( "merged" );
		var result = await RunWithInputAsync( command, "-o", output, "-w", "25", left, right );
		Assert.Equal( 1, result.Status );
		Assert.Equal( $"before{Nl}{selected}{Nl}after{Nl}", File.ReadAllText( output ) );
		Assert.Contains( "%", result.Output, StringComparison.Ordinal );
	}

	/// <summary>A single common line keeps adjacent merge decisions independent.</summary>
	[Fact]
	public async Task OneCommonLineAllowsTwoMergeChoices() {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "left\nsame\nleft2\n" );
		var right = fixture.Write( "right", "right\nsame\nright2\n" );
		var output = fixture.PathFor( "merged" );
		var result = await RunWithInputAsync( "l\nr\n", "-o", output, left, right );
		Assert.Equal( 1, result.Status );
		Assert.Equal( 2, result.Output.Count( character => '%' == character ) );
		Assert.Equal( $"left{Nl}same{Nl}right2{Nl}", File.ReadAllText( output ) );
		Assert.Empty( result.Error );
	}

	/// <summary>Interactive output preserves a single carriage return from CRLF input.</summary>
	[Fact]
	public async Task MergeDoesNotDuplicateCarriageReturns() {
		using var fixture = new FileFixture();
		var left = fixture.WriteBytes( "left", new byte[] { (byte)'l', (byte)'e', (byte)'f', (byte)'t', 13, 10 } );
		var right = fixture.WriteBytes( "right", new byte[] { (byte)'r', (byte)'i', (byte)'g', (byte)'h', (byte)'t', 13, 10 } );
		var output = fixture.PathFor( "merged" );
		var result = await RunWithInputAsync( "l\n", "-o", output, left, right );
		Assert.Equal( 1, result.Status );
		Assert.Equal( new byte[] { (byte)'l', (byte)'e', (byte)'f', (byte)'t', 13, 10 }, File.ReadAllBytes( output ) );
	}

	/// <summary>Silent and verbose commands change later common-line display without changing merged content.</summary>
	[Fact]
	public async Task InteractiveSilentCommandSuppressesFollowingCommonDisplay() {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "before\nleft\nafter\n" );
		var right = fixture.Write( "right", "before\nright\nafter\n" );
		var output = fixture.PathFor( "merged" );
		var result = await RunWithInputAsync( "s\nl\n", "-o", output, "-t", "-w", "25", left, right );
		Assert.Equal( 1, result.Status );
		Assert.DoesNotContain( "after          after", result.Output, StringComparison.Ordinal );
		Assert.Equal( $"before{Nl}left{Nl}after{Nl}", File.ReadAllText( output ) );
	}

	/// <summary>Abandoning a partly resolved merge leaves an absent destination absent.</summary>
	[Theory]
	[InlineData( "l\nq\n" )]
	[InlineData( "l\n" )]
	[InlineData( "l\ne\n" )]
	public async Task InterruptedMergeLeavesNoNewOutput( string commands ) {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "left\nsame\nleft2\n" );
		var right = fixture.Write( "right", "right\nsame\nright2\n" );
		var directory = fixture.Directory( "out" );
		var output = fixture.PathFor( "out/merged" );

		var result = await RunWithInputAsync( commands, new FailingEditor(), "-o", output, left, right );

		Assert.Equal( 2, result.Status );
		Assert.Equal( 2, result.Output.Count( character => '%' == character ) );
		Assert.Empty( Directory.GetFileSystemEntries( directory ) );
	}

	/// <summary>Quit abandons the temporary output and preserves an existing destination.</summary>
	[Fact]
	public async Task QuitDoesNotCommitOutput() {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "left\n" );
		var right = fixture.Write( "right", "right\n" );
		var output = fixture.Write( "out/merged", "original\n" );
		var result = await RunWithInputAsync( "q\n", "-o", output, left, right );
		Assert.Equal( 2, result.Status );
		Assert.Empty( result.Error );
		Assert.Equal( output, Assert.Single( Directory.GetFileSystemEntries( fixture.PathFor( "out" ) ) ) );
		Assert.Equal( "original\n", File.ReadAllText( output ).Replace( "\r\n", "\n", StringComparison.Ordinal ) );
	}

	/// <summary>Nonterminal EOF is trouble and leaves the destination untouched.</summary>
	[Fact]
	public async Task NonterminalEofDoesNotCommitOutput() {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "left\n" );
		var right = fixture.Write( "right", "right\n" );
		var output = fixture.Write( "out/merged", "original\n" );
		var result = await RunWithInputAsync( string.Empty, "-o", output, left, right );
		Assert.Equal( 2, result.Status );
		Assert.Equal( output, Assert.Single( Directory.GetFileSystemEntries( fixture.PathFor( "out" ) ) ) );
		Assert.Contains( "end of file on standard input", result.Error, StringComparison.Ordinal );
		Assert.Equal( "original\n", File.ReadAllText( output ).Replace( "\r\n", "\n", StringComparison.Ordinal ) );
	}

	/// <summary>Editor modes use an injected editor and commit its result.</summary>
	[Theory]
	[InlineData( "e\n", 0 )]
	[InlineData( "eb\n", 2 )]
	[InlineData( "el\n", 1 )]
	[InlineData( "e1\n", 1 )]
	[InlineData( "er\n", 1 )]
	[InlineData( "e2\n", 1 )]
	public async Task EditorCommandsProvideExpectedInitialContent( string command, int expectedCount ) {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "left\n" );
		var right = fixture.Write( "right", "right\n" );
		var output = fixture.PathFor( "merged" );
		var editor = new RecordingEditor( new ComparisonLine( "edited", true ) );
		var result = await RunWithInputAsync( command, editor, "-o", output, left, right );
		Assert.Equal( 1, result.Status );
		Assert.Equal( expectedCount, editor.Initial.Count );
		Assert.Equal( $"edited{Nl}", File.ReadAllText( output ) );
	}

	/// <summary>The decorated editor command identifies both source ranges.</summary>
	[Fact]
	public async Task DecoratedEditorCommandAddsHeaders() {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "before\nleft\n" );
		var right = fixture.Write( "right", "before\nright\n" );
		var output = fixture.PathFor( "merged" );
		var editor = new RecordingEditor( new ComparisonLine( "edited", true ) );
		var result = await RunWithInputAsync( "ed\n", editor, "-o", output, left, right );
		Assert.Equal( 1, result.Status );
		Assert.Equal( 4, editor.Initial.Count );
		Assert.Equal( $"--- {left} 2", editor.Initial[0].Content );
		Assert.Equal( $"+++ {right} 2", editor.Initial[2].Content );
	}

	/// <summary>Editor failure aborts the output transaction.</summary>
	[Fact]
	public async Task EditorFailureDoesNotCommitOutput() {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "left\n" );
		var right = fixture.Write( "right", "right\n" );
		var output = fixture.Write( "out/merged", "original\n" );
		var result = await RunWithInputAsync( "e\n", new FailingEditor(), "-o", output, left, right );
		Assert.Equal( 2, result.Status );
		Assert.Equal( output, Assert.Single( Directory.GetFileSystemEntries( fixture.PathFor( "out" ) ) ) );
		Assert.Contains( "editor failed", result.Error, StringComparison.Ordinal );
		Assert.Equal( "original\n", File.ReadAllText( output ).Replace( "\r\n", "\n", StringComparison.Ordinal ) );
	}

	/// <summary>Real editor processes get private fragments and leave no workspaces or backups behind.</summary>
	[Theory]
	[InlineData( "malformed", 1 )]
	[InlineData( "in-place", 1 )]
	[InlineData( "replace", 1 )]
	[InlineData( "fail", 2 )]
	[InlineData( "cancel", 130 )]
	[InlineData( "cancel-held", 130 )]
	public async Task EditorWorkspaceIsRemovedAfterEachOutcome( string action, int expectedStatus ) {
		// Exercise the Windows exit race with a fresh editor and workspace on every iteration.
		var iterations = OperatingSystem.IsWindows() && ( action is "cancel" or "cancel-held" ) ? 5 : 1;
		for ( var index = 0; index < iterations; index++ ) {
			await AssertEditorWorkspaceRemovedAsync( action, expectedStatus );
		}
	}

	private static async Task AssertEditorWorkspaceRemovedAsync( string action, int expectedStatus ) {
		using var fixture = new FileFixture();
		var left = "malformed" == action
			? fixture.WriteBytes( "left", [ 0x80, .."café\r\nlast"u8, 0xe2, 0x82 ] )
			: fixture.Write( "left", "café\r\nlast" );
		var right = fixture.Write( "right", "other\n" );
		var output = fixture.Write( "out/merged", "original" );
		var report = fixture.PathFor( "editor report" );
		var dotnet = Environment.GetEnvironmentVariable( "DOTNET_HOST_PATH" ) ?? "dotnet";
		var editor = $"\"{dotnet}\" \"{typeof( TestEditor ).Assembly.Location}\" {action} \"{report}\"";
		var previous = Environment.GetEnvironmentVariable( "EDITOR" );
		using var cancellation = new CancellationTokenSource( TimeSpan.FromSeconds( 30 ) );
		using var error = new StringWriter();
		try {
			Environment.SetEnvironmentVariable( "EDITOR", editor );
			var merge = Command.RunAsync(
				new[] { "-o", output, left, right },
				new StringReader( "el\n" ),
				TextWriter.Null,
				error,
				cancellation.Token
			);
			if ( action is "cancel" or "cancel-held" ) {
				// The child publishes its report only after opening the replacement.
				while ( !File.Exists( report ) && !merge.IsCompleted ) {
					await Task.Delay( 20 );
				}
				// Hold a second handle without delete sharing through the first cleanup pass.
				using var reader = "cancel-held" == action && !merge.IsCompleted
					? File.OpenRead( File.ReadAllLines( report )[0] )
					: null;
				cancellation.Cancel();
				if ( null != reader ) {
					// Removing the editor's backup signals that recursive cleanup has started.
					using var timeout = new CancellationTokenSource( TimeSpan.FromSeconds( 10 ) );
					while ( File.Exists( reader.Name + "~" ) && !merge.IsCompleted ) {
						await Task.Delay( 10, timeout.Token );
					}
				}
			}
			Assert.Equal( expectedStatus, await merge );
		} finally {
			Environment.SetEnvironmentVariable( "EDITOR", previous );
		}

		if ( "fail" == action ) {
			Assert.EndsWith( $"editor exited with status 7{Nl}", error.ToString(), StringComparison.Ordinal );
		} else {
			Assert.Empty( error.ToString() );
		}
		if ( "malformed" == action ) {
			Assert.Equal<byte>( [ 0xfe, .."edited"u8, ..Encoding.UTF8.GetBytes( Nl ), 0xff ], File.ReadAllBytes( output ) );
		} else {
			Assert.Equal( 1 == expectedStatus ? $"edited{Nl}end" : "original", File.ReadAllText( output ) );
		}
		Assert.Equal( output, Assert.Single( Directory.GetFileSystemEntries( fixture.PathFor( "out" ) ) ) );
		Assert.Equal( File.ReadAllBytes( left ), File.ReadAllBytes( report + ".initial" ) );
		var observations = File.ReadAllLines( report );
		var path = observations[0];
		if ( !OperatingSystem.IsWindows() ) {
			Assert.Equal( nameof( UnixFileMode.None ), observations[1] );
		}
		Assert.False( File.Exists( path ) );
		Assert.False( File.Exists( path + "~" ) );
		Assert.False( Directory.Exists( System.IO.Path.GetDirectoryName( path ) ) );
	}

	/// <summary>Matching-line suppression removes a difference from status and prompting.</summary>
	[Fact]
	public async Task IgnoreMatchingLinesSuppressesDifference() {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "DEBUG one\n" );
		var right = fixture.Write( "right", "DEBUG two\n" );
		var result = await RunAsync( "-I", "^DEBUG", "-w", "35", left, right );
		Assert.Equal( 0, result.Status );
		Assert.DoesNotContain( " | ", result.Output, StringComparison.Ordinal );
	}

	/// <summary>Both sides of a change must satisfy the GNU BRE backreference to suppress it.</summary>
	[Fact]
	public async Task IgnoreMatchingLinesChecksBackreferencesOnBothSides() {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "build 12-12\n" );
		var matching = fixture.Write( "matching", "build 34-34\n" );
		var different = fixture.Write( "different", "build 34-35\n" );
		const string pattern = @"^build \([[:digit:]]\+\)-\1$";

		var ignored = await RunAsync( "-s", "-I", pattern, left, matching );
		Assert.Equal( 0, ignored.Status );
		Assert.Equal( string.Empty, ignored.Output );
		Assert.Equal( string.Empty, ignored.Error );

		var visible = await RunAsync( "-s", "-I", pattern, left, different );
		Assert.Equal( 1, visible.Status );
		Assert.Contains( "build 34-35", visible.Output, StringComparison.Ordinal );
		Assert.Equal( string.Empty, visible.Error );
	}

	/// <summary>Ignored one-sided changes use common-line gutters and respect left-column mode.</summary>
	[Fact]
	public async Task IgnoredInsertionsUseCommonLineLayout() {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", string.Empty );
		var right = fixture.Write( "right", "DEBUG two\n" );
		var result = await RunAsync( "-t", "-I", "^DEBUG", "-w", "35", left, right );
		Assert.Equal( 0, result.Status );
		Assert.Contains( ") DEBUG two", result.Output, StringComparison.Ordinal );
		var leftColumn = await RunAsync( "-t", "-l", "-I", "^DEBUG", "-w", "35", left, right );
		Assert.Equal( 0, leftColumn.Status );
		Assert.Equal( string.Empty, leftColumn.Output );
	}

	/// <summary>A directory operand resolves the basename of the file operand.</summary>
	[Fact]
	public async Task DirectoryOperandResolvesMatchingFile() {
		using var fixture = new FileFixture();
		var file = fixture.Write( "left/name.txt", "same\n" );
		var directory = fixture.Directory( "right" );
		fixture.Write( "right/name.txt", "same\n" );
		var result = await RunAsync( file, directory );
		Assert.Equal( 0, result.Status );
	}

	/// <summary>Repeated standard input is rejected.</summary>
	[Fact]
	public async Task RejectsRepeatedStandardInput() {
		var result = await RunAsync( "-", "-" );
		Assert.Equal( 2, result.Status );
		Assert.Contains( "standard input may be specified only once", result.Error, StringComparison.Ordinal );
	}

	/// <summary>Interactive mode rejects a standard-input file before consuming merge commands.</summary>
	[Fact]
	public async Task InteractiveModeRejectsStandardInputFile() {
		using var fixture = new FileFixture();
		var right = fixture.Write( "right", "right\n" );
		var output = fixture.PathFor( "merged" );
		var result = await RunWithInputAsync( "left\nl\n", "-o", output, "-", right );
		Assert.Equal( 2, result.Status );
		Assert.Contains( "cannot interactively merge standard input", result.Error, StringComparison.Ordinal );
		Assert.False( File.Exists( output ) );
	}

	/// <summary>An external comparison program is rejected instead of creating a tool dependency.</summary>
	[Fact]
	public async Task RejectsExternalDiffProgram() {
		var result = await RunAsync( "--diff-program=diff", "left", "right" );
		Assert.Equal( 2, result.Status );
		Assert.Contains( "--diff-program is not supported", result.Error, StringComparison.Ordinal );
	}

	/// <summary>Help and version are successful terminal actions.</summary>
	[Theory]
	[InlineData( "--help", "Usage: sdiff" )]
	[InlineData( "--version", "sdiff (Icod.DiffUtils)" )]
	public async Task ReportsHelpAndVersion( string option, string expected ) {
		var result = await RunAsync( option );
		Assert.Equal( 0, result.Status );
		Assert.Contains( expected, result.Output, StringComparison.Ordinal );
	}

	/// <summary>Pre-cancellation returns the command-framework cancellation status.</summary>
	[Fact]
	public async Task PreCanceledCommandReturnsCanceledStatus() {
		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();
		var output = new StringWriter();
		var error = new StringWriter();
		var status = await Command.RunAsync(
			new[] { "left", "right" },
			TextReader.Null,
			output,
			error,
			cancellation.Token
		);
		Assert.Equal( 130, status );
	}

	private static Task<CommandResult> RunAsync( params string[] arguments ) {
		return RunWithInputAsync( string.Empty, null, arguments );
	}

	private static Task<CommandResult> RunWithInputAsync( string input, params string[] arguments ) {
		return RunWithInputAsync( input, null, arguments );
	}

	private static async Task<CommandResult> RunWithInputAsync(
		string input,
		ISDiffEditor? editor,
		params string[] arguments
	) {
		var output = new StringWriter();
		var error = new StringWriter();
		await using var stream = new MemoryStream( Encoding.UTF8.GetBytes( input ) );
		var status = await Command.RunAsync(
			arguments,
			new StringReader( input ),
			output,
			error,
			stdinStream: stream,
			editor: editor
		);
		return new CommandResult( status, output.ToString(), error.ToString() );
	}

	private sealed record CommandResult( int Status, string Output, string Error );

	private sealed class RecordingEditor : ISDiffEditor {
		private readonly IReadOnlyList<ComparisonLine> result;

		/// <summary>Initializes an editor that returns the supplied lines.</summary>
		public RecordingEditor( params ComparisonLine[] result ) {
			this.result = result;
		}

		/// <summary>Gets the most recent initial editor contents.</summary>
		public IReadOnlyList<ComparisonLine> Initial { get; private set; } = Array.Empty<ComparisonLine>();

		/// <summary>Runs while the merge is waiting for the editor.</summary>
		public Action? OnEdit { get; init; }

		/// <inheritdoc />
		public Task<IReadOnlyList<ComparisonLine>> EditAsync(
			IReadOnlyList<ComparisonLine> initialContent,
			CancellationToken cancellationToken = default
		) {
			cancellationToken.ThrowIfCancellationRequested();
			this.OnEdit?.Invoke();
			this.Initial = initialContent.ToArray();
			return Task.FromResult( this.result );
		}
	}

	private sealed class FailingEditor : ISDiffEditor {
		/// <inheritdoc />
		public Task<IReadOnlyList<ComparisonLine>> EditAsync(
			IReadOnlyList<ComparisonLine> initialContent,
			CancellationToken cancellationToken = default
		) {
			throw new IOException( "editor failed" );
		}
	}

	private sealed class FileFixture : IDisposable {
		/// <summary>Initializes a temporary filesystem fixture.</summary>
		public FileFixture() {
			this.Root = System.IO.Path.Combine( System.IO.Path.GetTempPath(), $"Icod.DiffUtils.SDiff.Tests-{Guid.NewGuid():N}" );
			System.IO.Directory.CreateDirectory( this.Root );
		}

		/// <summary>Gets the fixture root.</summary>
		public string Root { get; }

		/// <summary>Returns a path under the fixture root.</summary>
		public string PathFor( string relativePath ) {
			return System.IO.Path.Combine( this.Root, relativePath.Replace( '/', System.IO.Path.DirectorySeparatorChar ) );
		}

		/// <summary>Creates a directory under the fixture root.</summary>
		public string Directory( string relativePath ) {
			var path = this.PathFor( relativePath );
			System.IO.Directory.CreateDirectory( path );
			return path;
		}

		/// <summary>Writes UTF-8 text under the fixture root.</summary>
		public string Write( string relativePath, string content ) {
			var path = this.PathFor( relativePath );
			System.IO.Directory.CreateDirectory( System.IO.Path.GetDirectoryName( path )! );
			File.WriteAllText( path, content, new UTF8Encoding( false ) );
			return path;
		}

		/// <summary>Writes bytes under the fixture root.</summary>
		public string WriteBytes( string relativePath, byte[] content ) {
			var path = this.PathFor( relativePath );
			System.IO.Directory.CreateDirectory( System.IO.Path.GetDirectoryName( path )! );
			File.WriteAllBytes( path, content );
			return path;
		}

		/// <inheritdoc />
		public void Dispose() {
			try {
				System.IO.Directory.Delete( this.Root, recursive: true );
			} catch ( IOException ) {
				// Best effort fixture cleanup.
			} catch ( UnauthorizedAccessException ) {
				// Best effort fixture cleanup.
			}
		}
	}
}
