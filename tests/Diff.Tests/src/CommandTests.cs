/*
	Icod.DiffUtils.Diff.Tests
	Tests for the diff command implementation.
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

namespace Icod.DiffUtils.Diff.Tests;

using System.Text;
using Icod.DiffUtils.Diff;
using Xunit;

/// <summary>Exercises GNU-compatible <c>diff</c> command behavior.</summary>
public sealed class CommandTests {
	private static readonly string Nl = Environment.NewLine;

	/// <summary>The function-line expression contract comes from the published Expressions assembly.</summary>
	[Fact]
	public void FunctionPatternUsesExpressionsAssembly() {
		var options = typeof( Command ).Assembly.GetType( "Icod.DiffUtils.Diff.DiffOptions", throwOnError: true )!;
		var expression = options.GetProperty( "FunctionExpression" )!.PropertyType;
		Assert.Equal( "Icod.Expressions", expression.Assembly.GetName().Name );
	}

	/// <summary>Traditional output reports a changed line and status one.</summary>
	[Fact]
	public async Task NormalFormatReportsChangedLine() {
		using var fixture = new FileFixture();
		var first = fixture.Write( "first", "one\ntwo\nthree\n" );
		var second = fixture.Write( "second", "one\nTWO\nthree\n" );
		var result = await RunAsync( first, second );
		Assert.Equal( 1, result.Status );
		Assert.Equal( $"2c2{Nl}< two{Nl}---{Nl}> TWO{Nl}", result.Output );
		Assert.Equal( string.Empty, result.Error );
	}

	/// <summary>One common line separates replacements in normal and zero-context output.</summary>
	[Fact]
	public async Task ReplacementsAroundOneCommonLineRemainSeparate() {
		using var fixture = new FileFixture();
		var first = fixture.Write( "first", "left\nsame\nleft2\n" );
		var second = fixture.Write( "second", "right\nsame\nright2\n" );
		var normal = await RunAsync( first, second );
		Assert.Equal( 1, normal.Status );
		Assert.Equal(
			$"1c1{Nl}< left{Nl}---{Nl}> right{Nl}3c3{Nl}< left2{Nl}---{Nl}> right2{Nl}",
			normal.Output
		);
		Assert.Empty( normal.Error );

		var unified = await RunAsync( "-U0", "--label", "A", "--label", "B", first, second );
		Assert.Equal( 1, unified.Status );
		Assert.Equal(
			$"--- A{Nl}+++ B{Nl}@@ -1 +1 @@{Nl}-left{Nl}+right{Nl}@@ -3 +3 @@{Nl}-left2{Nl}+right2{Nl}",
			unified.Output
		);
		Assert.Empty( unified.Error );
	}

	/// <summary>Unified output uses labels and zero-context ranges consumable by patch.</summary>
	[Fact]
	public async Task UnifiedFormatUsesLabelsAndRanges() {
		using var fixture = new FileFixture();
		var first = fixture.Write( "first", "one\ntwo\nthree\n" );
		var second = fixture.Write( "second", "one\nTWO\nthree\n" );
		var result = await RunAsync( "-U0", "--label", "OLD", "--label", "NEW", first, second );
		Assert.Equal( 1, result.Status );
		Assert.Equal(
			$"--- OLD{Nl}+++ NEW{Nl}@@ -2 +2 @@{Nl}-two{Nl}+TWO{Nl}",
			result.Output
		);
	}

	/// <summary>Context output omits the unchanged old body for a pure insertion.</summary>
	[Fact]
	public async Task ContextFormatHandlesPureInsertion() {
		using var fixture = new FileFixture();
		var first = fixture.Write( "first", "one\n" );
		var second = fixture.Write( "second", "x\none\n" );
		var result = await RunAsync( "-C1", "--label", "A", "--label", "B", first, second );
		Assert.Equal(
			$"*** A{Nl}--- B{Nl}***************{Nl}*** 1 ****{Nl}--- 1,2 ----{Nl}+ x{Nl}  one{Nl}",
			result.Output
		);
	}

	/// <summary>GNU BRE filters and function headings apply independently to unified output.</summary>
	[Fact]
	public async Task IgnoreMatchingLinesPreservesFunctionHeadingForRemainingChange() {
		using var fixture = new FileFixture();
		var first = fixture.Write( "first", "build 12-12\nSECTION 7\nunchanged\nold\n" );
		var second = fixture.Write( "second", "build 34-34\nSECTION 7\nunchanged\nnew\n" );
		var result = await RunAsync(
			"-U0", "-I", @"^build \([[:digit:]]\+\)-\1$", "-F", @"^SECTION [[:digit:]]\+$",
			"--label", "A", "--label", "B", first, second
		);

		Assert.Equal( 1, result.Status );
		Assert.Equal( $"--- A{Nl}+++ B{Nl}@@ -4 +4 @@ SECTION 7{Nl}-old{Nl}+new{Nl}", result.Output );
		Assert.Equal( string.Empty, result.Error );
	}

	/// <summary>Function context appears on the context hunk separator.</summary>
	[Fact]
	public async Task ContextFunctionAppearsOnHunkSeparator() {
		using var fixture = new FileFixture();
		var first = fixture.Write( "first", "SECTION one\nline\nold\n" );
		var second = fixture.Write( "second", "SECTION one\nline\nnew\n" );
		var result = await RunAsync( "-C0", "-F", "^SECTION", "--label", "A", "--label", "B", first, second );
		Assert.Equal(
			$"*** A{Nl}--- B{Nl}*************** SECTION one{Nl}*** 3 ****{Nl}! old{Nl}--- 3 ----{Nl}! new{Nl}",
			result.Output
		);
	}

	/// <summary>The reverse-order ed format can change the first input into the second.</summary>
	[Fact]
	public async Task EdFormatWritesEdScript() {
		using var fixture = new FileFixture();
		var first = fixture.Write( "first", "one\ntwo\nthree\n" );
		var second = fixture.Write( "second", "one\nTWO\nthree\n" );
		var result = await RunAsync( "-e", first, second );
		Assert.Equal( $"2c{Nl}TWO{Nl}.{Nl}", result.Output );
	}

	/// <summary>Forward ed format uses space-separated ranges and leaves period lines unescaped.</summary>
	[Fact]
	public async Task ForwardEdFormatUsesItsHistoricalSyntax() {
		using var fixture = new FileFixture();
		var first = fixture.Write( "first", "a\nb\nc\nd\n" );
		var second = fixture.Write( "second", "a\nX\nY\nd\n.\n" );
		var result = await RunAsync( "-f", first, second );
		Assert.Equal(
			$"c2 3{Nl}X{Nl}Y{Nl}.{Nl}a4{Nl}.{Nl}.{Nl}",
			result.Output
		);
	}

	/// <summary>Ed formats diagnose incomplete text inputs and return trouble.</summary>
	[Fact]
	public async Task EdFormatTreatsIncompleteInputAsTrouble() {
		using var fixture = new FileFixture();
		var first = fixture.Write( "first", "same" );
		var second = fixture.Write( "second", "same" );
		var result = await RunAsync( "-e", first, second );
		Assert.Equal( 2, result.Status );
		Assert.Equal( string.Empty, result.Output );
		Assert.Equal(
			$"diff: {first}: No newline at end of file{Nl}{Nl}diff: {second}: No newline at end of file{Nl}{Nl}",
			result.Error
		);
	}

	/// <summary>RCS format emits deletion and insertion commands.</summary>
	[Fact]
	public async Task RcsFormatWritesCommands() {
		using var fixture = new FileFixture();
		var first = fixture.Write( "first", "one\ntwo\nthree\n" );
		var second = fixture.Write( "second", "one\nTWO\nthree\n" );
		var result = await RunAsync( "-n", first, second );
		Assert.Equal( $"d2 1{Nl}a2 1{Nl}TWO{Nl}", result.Output );
	}

	/// <summary>Conditional format retains both alternatives.</summary>
	[Fact]
	public async Task IfDefFormatWritesConditionalMerge() {
		using var fixture = new FileFixture();
		var first = fixture.Write( "first", "one\ntwo\nthree\n" );
		var second = fixture.Write( "second", "one\nTWO\nthree\n" );
		var result = await RunAsync( "-D", "FEATURE", first, second );
		Assert.Equal(
			$"one{Nl}#ifndef FEATURE{Nl}two{Nl}#else /* FEATURE */{Nl}TWO{Nl}#endif /* FEATURE */{Nl}three{Nl}",
			result.Output
		);
	}

	/// <summary>Whitespace and case policies affect comparison but preserve original output.</summary>
	[Fact]
	public async Task ComparisonPoliciesCanMakeInputsEquivalent() {
		using var fixture = new FileFixture();
		var first = fixture.Write( "first", "Alpha   beta \n" );
		var second = fixture.Write( "second", "alpha BETA\t\n" );
		var result = await RunAsync( "-i", "-b", first, second );
		Assert.Equal( 0, result.Status );
		Assert.Equal( string.Empty, result.Output );
	}

	/// <summary>Ignore-space-change preserves a leading-space difference when the other line has none.</summary>
	[Fact]
	public async Task IgnoreSpaceChangeDoesNotEraseLeadingWhitespace() {
		using var fixture = new FileFixture();
		var first = fixture.Write( "first", "Alpha beta\n" );
		var second = fixture.Write( "second", " Alpha beta\n" );
		var result = await RunAsync( "-b", first, second );
		Assert.Equal( 1, result.Status );
	}

	/// <summary>An incomplete changed line receives the standard marker.</summary>
	[Fact]
	public async Task IncompleteLinesAreMarked() {
		using var fixture = new FileFixture();
		var first = fixture.Write( "first", "old" );
		var second = fixture.Write( "second", "new" );
		var result = await RunAsync( first, second );
		Assert.Equal(
			$"1c1{Nl}< old{Nl}\\ No newline at end of file{Nl}---{Nl}> new{Nl}\\ No newline at end of file{Nl}",
			result.Output
		);
	}

	/// <summary>Side-by-side padding and clipping count display columns on both sides of the gutter.</summary>
	[Theory]
	[InlineData( "⌚x", "⌚x     | ab" )]
	[InlineData( "e\u0301x", "e\u0301x      | ab" )]
	[InlineData( "A\u0001B", "A\u0001B      | ab" )]
	[InlineData( "x\bby", "x\bby      | ab" )]
	[InlineData( "abc\rX", "abc\rX       | ab" )]
	[InlineData( "abcdef⌚x", "abcdef  | ab" )]
	[InlineData( "⌚\tx", "⌚  x   | ab" )]
	public async Task SideBySideUsesDisplayColumns( string text, string expected ) {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", text + "\n" );
		var right = fixture.Write( "right", "ab\n" );
		var result = await RunAsync( "-y", "-t", "-W", "17", "--tabsize=4", left, right );
		Assert.Equal( 1, result.Status );
		Assert.Equal( expected + Nl, result.Output );
		Assert.Empty( result.Error );
	}

	/// <summary>Common, inserted and deleted lines share the same field geometry.</summary>
	[Fact]
	public async Task SideBySideAlignsOneSidedRows() {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "L\nsame\n" );
		var right = fixture.Write( "right", "same\nR\n" );
		var result = await RunAsync( "-y", "-t", "-W", "17", left, right );
		Assert.Equal( 1, result.Status );
		Assert.Equal( $"L       <{Nl}same      same{Nl}        > R{Nl}", result.Output );
	}

	/// <summary>Common rows show both original texts even when comparison ignores case.</summary>
	[Fact]
	public async Task SideBySideUsesTheOriginalFieldsAndTabAlignedGutter() {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "⌚x\n" );
		var right = fixture.Write( "right", "⌚X\n" );
		var both = await RunAsync( "-yi", "-W", "25", left, right );
		var first = await RunAsync( "-yi", "-W", "25", "--left-column", left, right );
		var neither = await RunAsync( "-yi", "-W", "25", "--suppress-common-lines", left, right );
		Assert.Equal( 0, both.Status );
		Assert.Equal( $"⌚x\t\t⌚X{Nl}", both.Output );
		Assert.Equal( $"⌚x\t    ({Nl}", first.Output );
		Assert.Empty( neither.Output );
	}

	/// <summary>Filtered changes stay in the common range and keep the original text on each side.</summary>
	[Fact]
	public async Task SideBySideRespectsFilteredDifferences() {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "old\r\ncommon\r\n#skip\r\n" );
		var right = fixture.Write( "right", "new\ncommon\n#other\n" );
		var result = await RunAsync( "-y", "-t", "-W", "17", "--strip-trailing-cr", "-I", "^#", left, right );
		Assert.Equal( 1, result.Status );
		Assert.Equal( $"old     | new{Nl}common    common{Nl}#skip     #other{Nl}", result.Output );
		Assert.Empty( result.Error );
	}

	/// <summary>A narrow output width can leave space only for the gutter.</summary>
	[Fact]
	public async Task SideBySideRespectsNarrowWidth() {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", "a\nb\n" );
		var right = fixture.Write( "right", "A\nb\n" );
		var result = await RunAsync( "-y", "-W", "2", left, right );
		Assert.Equal( 1, result.Status );
		Assert.Equal( $"| {Nl}  {Nl}", result.Output );
	}

	/// <summary>Side-by-side output retains incomplete line markers and does not invent a final newline.</summary>
	[Theory]
	[InlineData( "left\n", "right", "left    / right", true )]
	[InlineData( "left", "right\n", "left    \\ right", true )]
	[InlineData( "left", "right", "left    | right", false )]
	[InlineData( "left", "left", "left      left", false )]
	public async Task SideBySideRetainsLineEndings( string first, string second, string expected, bool terminated ) {
		using var fixture = new FileFixture();
		var left = fixture.Write( "left", first );
		var right = fixture.Write( "right", second );
		var result = await RunAsync( "-y", "-t", "-W", "17", left, right );
		Assert.Equal( first == second ? 0 : 1, result.Status );
		Assert.Equal( terminated ? expected + Nl : expected, result.Output );
	}

	/// <summary>Initial-tab mode preserves context prefixes before the alignment tab.</summary>
	[Fact]
	public async Task InitialTabPreservesContextPrefixes() {
		using var fixture = new FileFixture();
		var first = fixture.Write( "first", "one\ntwo\n" );
		var second = fixture.Write( "second", "one\nTWO\n" );
		var result = await RunAsync( "-U1", "-T", "--label", "A", "--label", "B", first, second );
		Assert.Equal(
			$"--- A{Nl}+++ B{Nl}@@ -1,2 +1,2 @@{Nl}\tone{Nl}-\ttwo{Nl}+\tTWO{Nl}",
			result.Output
		);
	}

	/// <summary>Ifdef output terminates incomplete source lines before directives.</summary>
	[Fact]
	public async Task IfDefFormatTerminatesIncompleteLines() {
		using var fixture = new FileFixture();
		var first = fixture.Write( "first", "old" );
		var second = fixture.Write( "second", "new" );
		var result = await RunAsync( "-D", "FEATURE", first, second );
		Assert.Equal(
			$"#ifndef FEATURE{Nl}old{Nl}#else /* FEATURE */{Nl}new{Nl}#endif /* FEATURE */{Nl}",
			result.Output
		);
	}

	/// <summary>NUL-containing inputs use the binary report unless text is forced.</summary>
	[Fact]
	public async Task BinaryInputsUseBinaryReport() {
		using var fixture = new FileFixture();
		var first = fixture.WriteBytes( "first", new byte[] { 0, 1 } );
		var second = fixture.WriteBytes( "second", new byte[] { 0, 2 } );
		var result = await RunAsync( first, second );
		Assert.Equal( 1, result.Status );
		Assert.Equal( $"Binary files {first} and {second} differ{Nl}", result.Output );
	}

	/// <summary>Recursive comparison reports changes in matching descendants.</summary>
	[Fact]
	public async Task RecursiveDirectoriesCompareDescendants() {
		using var fixture = new FileFixture();
		var firstDirectory = fixture.Directory( "first" );
		var secondDirectory = fixture.Directory( "second" );
		Directory.CreateDirectory( System.IO.Path.Combine( firstDirectory, "nested" ) );
		Directory.CreateDirectory( System.IO.Path.Combine( secondDirectory, "nested" ) );
		File.WriteAllText( System.IO.Path.Combine( firstDirectory, "nested", "value.txt" ), "old\n" );
		File.WriteAllText( System.IO.Path.Combine( secondDirectory, "nested", "value.txt" ), "new\n" );
		var result = await RunAsync( "-r", firstDirectory, secondDirectory );
		Assert.Equal( 1, result.Status );
		Assert.Contains( "1c1", result.Output, StringComparison.Ordinal );
		Assert.Contains( "< old", result.Output, StringComparison.Ordinal );
		Assert.Contains( "> new", result.Output, StringComparison.Ordinal );
	}

	/// <summary>A loop stops that descent, preserves trouble and leaves later siblings eligible.</summary>
	[Theory]
	[InlineData( "." )]
	[InlineData( ".." )]
	public async Task RecursiveLoopKeepsComparingSiblings( string target ) {
		using var fixture = new FileFixture();
		var left = fixture.Directory( "left" );
		var right = fixture.Directory( "right" );
		var first = fixture.Directory( System.IO.Path.Combine( "left", "nested" ) );
		var second = fixture.Directory( System.IO.Path.Combine( "right", "nested" ) );
		var loop = System.IO.Path.Combine( first, "back" );
		if ( !TryCreateDirectoryLink( loop, target ) || !TryCreateDirectoryLink( System.IO.Path.Combine( second, "back" ), target ) ) {
			return;
		}
		var innerLeft = fixture.Write( System.IO.Path.Combine( first, "y" ), "old\n" );
		var innerRight = fixture.Write( System.IO.Path.Combine( second, "y" ), "new\n" );
		var outerLeft = fixture.Write( System.IO.Path.Combine( left, "z" ), "old\n" );
		var outerRight = fixture.Write( System.IO.Path.Combine( right, "z" ), "new\n" );

		var result = await RunAsync( "-rq", left, right );

		Assert.Equal( 2, result.Status );
		Assert.Equal( $"diff: {loop}: recursive directory loop{Nl}", result.Error );
		Assert.Equal( $"Files {innerLeft} and {innerRight} differ{Nl}Files {outerLeft} and {outerRight} differ{Nl}", result.Output );
	}

	/// <summary>One side can revisit an ancestor while the other advances to a fresh directory.</summary>
	[Fact]
	public async Task OneRepeatingSideStillComparesNewContents() {
		using var fixture = new FileFixture();
		var left = fixture.Directory( "left" );
		var right = fixture.Directory( "right" );
		var child = fixture.Directory( System.IO.Path.Combine( "right", "child" ) );
		var alias = System.IO.Path.Combine( left, "child" );
		if ( !TryCreateDirectoryLink( alias, "." ) ) {
			return;
		}
		fixture.Write( System.IO.Path.Combine( left, "value" ), "old\n" );
		var other = fixture.Write( System.IO.Path.Combine( child, "value" ), "new\n" );
		var throughAlias = System.IO.Path.Combine( alias, "value" );
		var result = await RunAsync( "-rq", left, right );

		Assert.Equal( 1, result.Status );
		Assert.Empty( result.Error );
		Assert.Equal( $"Only in {alias}: child{Nl}Files {throughAlias} and {other} differ{Nl}Only in {left}: value{Nl}", result.Output );
	}

	/// <summary>Absent directories introduce no new identity under either new-file policy.</summary>
	[Theory]
	[InlineData( "-N", true )]
	[InlineData( "-N", false )]
	[InlineData( "--unidirectional-new-file", true )]
	public async Task RecursiveLoopWithAbsentPeer( string option, bool missingFirst ) {
		using var fixture = new FileFixture();
		var missing = System.IO.Path.Combine( fixture.Root, "missing" );
		var present = fixture.Directory( "present" );
		var loop = System.IO.Path.Combine( present, "loop" );
		if ( !TryCreateDirectoryLink( loop, "." ) ) {
			return;
		}
		var oldPath = missingFirst ? missing : present;
		var newPath = missingFirst ? present : missing;
		var result = await RunAsync( "-rq", option, oldPath, newPath );

		Assert.Equal( 2, result.Status );
		Assert.Equal( $"diff: {loop}: recursive directory loop{Nl}", result.Error );
		Assert.Empty( result.Output );
	}

	/// <summary>Paired links are physical leaves under no-dereference and can be pruned before observation.</summary>
	[Fact]
	public async Task DirectoryLinksRespectSelectionAndDereferencePolicy() {
		using var fixture = new FileFixture();
		var left = fixture.Directory( "left" );
		var right = fixture.Directory( "right" );
		var first = System.IO.Path.Combine( left, "back" );
		var second = System.IO.Path.Combine( right, "back" );
		if ( !TryCreateDirectoryLink( first, "." ) || !TryCreateDirectoryLink( second, "." ) ) {
			return;
		}
		var links = await RunAsync( "-r", "--no-dereference", left, right );
		var excluded = await RunAsync( "-r", "-x", "back", left, right );
		var skipped = await RunAsync( "-r", "-S", "z", left, right );
		var shallow = await RunAsync( left, right );
		var same = await RunAsync( "-r", left, left );
		var equal = new CommandResult( 0, string.Empty, string.Empty );

		Assert.Equal( equal, links );
		Assert.Equal( equal, excluded );
		Assert.Equal( equal, skipped );
		Assert.Equal( equal, same );
		Assert.Equal( new CommandResult( 0, $"Common subdirectories: {first} and {second}{Nl}", string.Empty ), shallow );
	}

	/// <summary>Multiple sibling links to the same target must each compare their descendants in name order.</summary>
	[Fact]
	public async Task DirectoryAliasesAreScopedToTheActiveDescent() {
		using var fixture = new FileFixture();
		var left = fixture.Directory( "left" );
		var right = fixture.Directory( "right" );
		var first = fixture.Directory( "first" );
		var second = fixture.Directory( "second" );
		fixture.Write( System.IO.Path.Combine( first, "value" ), "old\n" );
		fixture.Write( System.IO.Path.Combine( second, "value" ), "new\n" );
		foreach ( var name in new[] { "b", "a" } ) {
			if ( !TryCreateDirectoryLink( System.IO.Path.Combine( left, name ), first )
				|| !TryCreateDirectoryLink( System.IO.Path.Combine( right, name ), second ) ) {
				return;
			}
		}

		var result = await RunAsync( "-rq", left, right );
		var expected = new StringBuilder();
		foreach ( var name in new[] { "a", "b" } ) {
			var oldFile = System.IO.Path.Combine( left, name, "value" );
			var newFile = System.IO.Path.Combine( right, name, "value" );
			expected.AppendLine( $"Files {oldFile} and {newFile} differ" );
		}
		Assert.Equal( new CommandResult( 1, expected.ToString(), string.Empty ), result );
		var physical = await RunAsync( "-rq", "--no-dereference", left, right );
		Assert.Equal( 1, physical.Status );
		Assert.Contains( "Symbolic links ", physical.Output, StringComparison.Ordinal );
		Assert.Empty( physical.Error );
	}

	/// <summary>A link chain that never resolves is trouble even when a missing operand would be empty.</summary>
	[Fact]
	public async Task NewFileDoesNotSubstituteForALinkCycle() {
		using var fixture = new FileFixture();
		var loop = System.IO.Path.Combine( fixture.Root, "loop" );
		if ( !TryCreateDirectoryLink( loop, "loop" ) ) {
			return;
		}
		var file = fixture.Write( "value", "new\n" );
		var result = await RunAsync( "-Nq", loop, file );
		Assert.Equal( 2, result.Status );
		Assert.Contains( loop, result.Error, StringComparison.Ordinal );
		Assert.Empty( result.Output );
	}

	/// <summary>New-file mode can supply empty file contents but cannot synthesize a link target.</summary>
	[Fact]
	public async Task PhysicalLinkWithoutPeerIsTrouble() {
		using var fixture = new FileFixture();
		var left = fixture.Directory( "left" );
		var right = fixture.Directory( "right" );
		if ( !TryCreateDirectoryLink( System.IO.Path.Combine( left, "link" ), "." ) ) {
			return;
		}
		var missing = System.IO.Path.Combine( right, "link" );
		var result = await RunAsync( "-rqN", "--no-dereference", left, right );
		Assert.Equal( 2, result.Status );
		Assert.Equal( $"diff: {missing}: No such file or directory{Nl}", result.Error );
		Assert.Empty( result.Output );
	}

	/// <summary>Type differences retain labels and describe a physical link without reading its target.</summary>
	[Theory]
	[InlineData( "", "regular empty file" )]
	[InlineData( "content", "regular file" )]
	public async Task PhysicalLinkAndFileReportKinds( string content, string kind ) {
		using var fixture = new FileFixture();
		var left = fixture.Directory( "left" );
		var right = fixture.Directory( "right" );
		if ( !TryCreateDirectoryLink( System.IO.Path.Combine( left, "link" ), "." ) ) {
			return;
		}
		fixture.Write( System.IO.Path.Combine( right, "link" ), content );
		var result = await RunAsync( "-rq", "--no-dereference", "--label=old", "--label=new", left, right );
		Assert.Equal( 1, result.Status );
		Assert.Equal( $"File old is a symbolic link while file new is a {kind}{Nl}", result.Output );
		Assert.Empty( result.Error );
	}

	private static bool TryCreateDirectoryLink( string path, string target ) {
		try {
			Directory.CreateSymbolicLink( path, target );
			return true;
		} catch ( UnauthorizedAccessException ) when ( OperatingSystem.IsWindows() ) {
			// A local Windows account can lack the privilege to create symbolic links.
			return false;
		} catch ( IOException exception ) when ( OperatingSystem.IsWindows() && 1314 == ( exception.HResult & 0xffff ) ) {
			return false;
		}
	}

	/// <summary>Recursive context and unified headers use the compared file's modification time in UTC.</summary>
	[Theory]
	[InlineData( "-ru", "---", "+++" )]
	[InlineData( "-rc", "***", "---" )]
	public async Task RecursiveHeadersUseFileMetadata( string flags, string firstMarker, string secondMarker ) {
		using var fixture = new FileFixture();
		var left = fixture.Directory( "left" );
		var right = fixture.Directory( "right" );
		var first = fixture.Write( System.IO.Path.Combine( left, "value" ), "old\n" );
		var second = fixture.Write( System.IO.Path.Combine( right, "value" ), "new\n" );
		File.SetLastWriteTimeUtc( first, new DateTime( 2024, 5, 6, 7, 8, 10, DateTimeKind.Utc ) );
		File.SetLastWriteTimeUtc( second, new DateTime( 2024, 5, 6, 7, 8, 12, DateTimeKind.Utc ) );
		var result = await RunAsync( flags, left, right );
		Assert.Equal( 1, result.Status );
		Assert.StartsWith(
			$"{firstMarker} {first}\t2024-05-06 07:08:10.0000000 +00:00{Nl}{secondMarker} {second}\t2024-05-06 07:08:12.0000000 +00:00{Nl}",
			result.Output,
			StringComparison.Ordinal
		);
		Assert.Empty( result.Error );
	}

	/// <summary>Both exclusion sources match whole entry names, including leading periods.</summary>
	[Theory]
	[InlineData( "item[0-9].tmp", "item7.tmp", true )]
	[InlineData( "item[!0-6].tmp", "item7.tmp", true )]
	[InlineData( "item[!0-9].tmp", "item7.tmp", false )]
	[InlineData( "item?.tmp", "item12.tmp", false )]
	[InlineData( "*.tmp", ".hidden.tmp", true )]
	[InlineData( "*.tmp", "ITEM.TMP", false )]
	[InlineData( "item[[]7].tmp", "item[7].tmp", true )]
	[InlineData( "item[7", "item[7", true )]
	[InlineData( "item[7", "item7", false )]
	[InlineData( "./*.tmp", "item7.tmp", false )]
	[InlineData( "item7.tmp/", "item7.tmp", false )]
	[InlineData( "**/*.tmp", "item7.tmp", false )]
	public async Task ExclusionsMatchEntryNames( string pattern, string name, bool excluded ) {
		using var fixture = new FileFixture();
		var left = fixture.Directory( "left" );
		var right = fixture.Directory( "right" );
		File.WriteAllText( System.IO.Path.Combine( left, name ), "old\n" );
		var patterns = fixture.Write( "patterns", pattern );

		var direct = await RunAsync( "-x", pattern, left, right );
		var fromFile = await RunAsync( "--exclude-from", patterns, left, right );

		Assert.Equal( excluded ? 0 : 1, direct.Status );
		Assert.Equal( excluded ? string.Empty : $"Only in {left}: {name}{Nl}", direct.Output );
		Assert.Empty( direct.Error );
		Assert.Equal( direct, fromFile );
	}

	/// <summary>Backslash quotes a bracket on Unix and separates path components on Windows.</summary>
	[Fact]
	public async Task ExclusionBackslashFollowsHostPathSyntax() {
		using var fixture = new FileFixture();
		var left = fixture.Directory( "left" );
		var right = fixture.Directory( "right" );
		File.WriteAllText( System.IO.Path.Combine( left, "item[7]" ), "old\n" );

		var result = await RunAsync( "-x", @"item\[7]", left, right );

		Assert.Equal( OperatingSystem.IsWindows() ? 1 : 0, result.Status );
		Assert.Empty( result.Error );
	}

	/// <summary>Only pattern files discard trailing whitespace. Leading whitespace remains significant.</summary>
	[Fact]
	public async Task PatternFilesTrimOnlyLineEndsAndSkipBlanks() {
		using var fixture = new FileFixture();
		var left = fixture.Directory( "left" );
		var right = fixture.Directory( "right" );
		File.WriteAllText( System.IO.Path.Combine( left, "keep" ), "old\n" );
		File.WriteAllText( System.IO.Path.Combine( right, "item7.tmp" ), "new\n" );
		var patterns = fixture.Write( "patterns", " \t\r\n\n keep\nitem[0-9].tmp \t" );

		var result = await RunAsync( "--exclude=keep ", "-X", patterns, left, right );

		Assert.Equal( 1, result.Status );
		Assert.Equal( $"Only in {left}: keep{Nl}", result.Output );
		Assert.Empty( result.Error );
	}

	/// <summary>Files, arguments and borrowed standard input contribute exclusions at every depth.</summary>
	[Fact]
	public async Task ExclusionsCombineWithoutClosingStandardInput() {
		using var fixture = new FileFixture();
		var left = fixture.Directory( "left" );
		var right = fixture.Directory( "right" );
		fixture.Directory( System.IO.Path.Combine( "left", "cache1" ) );
		fixture.Directory( System.IO.Path.Combine( "left", "nested" ) );
		fixture.Directory( System.IO.Path.Combine( "right", "nested" ) );
		File.WriteAllText( System.IO.Path.Combine( left, "nested", "item7.tmp" ), "old\n" );
		File.WriteAllText( System.IO.Path.Combine( right, "nested", ".hidden" ), "new\n" );
		var patterns = fixture.Write( "patterns", ".hid*\n" );
		using var input = new StringReader( "\r\nitem[0-9].tmp \t\r\n" );
		using var output = new StringWriter();
		using var error = new StringWriter();

		var status = await Command.RunAsync(
			new[] { "-r", "-X", "-", "-x", "cache?", "-X", patterns, "--exclude-from=-", left, right },
			input, output, error
		);

		Assert.Equal( 0, status );
		Assert.Empty( output.ToString() );
		Assert.Empty( error.ToString() );
		Assert.Equal( -1, input.Peek() );
	}

	/// <summary>Each pattern keeps the case policy active when it was read, before directory pairing.</summary>
	[Theory]
	[InlineData( "-x", "-X" )]
	[InlineData( "-X", "-x" )]
	public async Task ExclusionsUseCasePolicyInOptionOrder( string first, string second ) {
		using var fixture = new FileFixture();
		var left = fixture.Directory( "left" );
		var right = fixture.Directory( "right" );
		File.WriteAllText( System.IO.Path.Combine( left, "item.tmp" ), "old\n" );
		File.WriteAllText( System.IO.Path.Combine( right, "ITEM.TMP" ), "old\n" );
		File.WriteAllText( System.IO.Path.Combine( right, "other.LOG" ), "new\n" );
		var sensitive = "-x" == first ? "*.tmp" : fixture.Write( "sensitive", "*.tmp\n" );
		var insensitive = "-x" == second ? "*.log" : fixture.Write( "insensitive", "*.log\n" );

		var result = await RunAsync( first, sensitive, "--ignore-file-name-case", second, insensitive, left, right );
		var reset = await RunAsync(
			first, sensitive, "--ignore-file-name-case", second, insensitive, "--no-ignore-file-name-case", left, right
		);

		Assert.Equal( 1, result.Status );
		Assert.Equal( $"Only in {right}: ITEM.TMP{Nl}", result.Output );
		Assert.Empty( result.Error );
		Assert.Equal( result, reset );
	}

	/// <summary>Invalid pattern-file operands report trouble before comparing the directories.</summary>
	[Theory]
	[InlineData( true )]
	[InlineData( false )]
	public async Task InvalidExclusionFileReportsTrouble( bool empty ) {
		using var fixture = new FileFixture();
		var path = empty ? string.Empty : System.IO.Path.Combine( fixture.Root, "missing" );

		var result = await RunAsync( "-X", path, fixture.Root, fixture.Root );

		Assert.Equal( 2, result.Status );
		Assert.Empty( result.Output );
		Assert.Contains( "diff:", result.Error, StringComparison.Ordinal );
	}

	/// <summary>Cancellation takes precedence over opening a missing exclusion file.</summary>
	[Fact]
	public async Task CanceledExclusionReadDoesNotOpenFile() {
		using var fixture = new FileFixture();
		var missing = System.IO.Path.Combine( fixture.Root, "missing" );
		using var error = new StringWriter();

		var status = await Command.RunAsync(
			new[] { "-X", missing, fixture.Root, fixture.Root },
			stderr: error,
			cancellationToken: new CancellationToken( canceled: true )
		);

		Assert.Equal( 130, status );
		Assert.Empty( error.ToString() );
	}

	/// <summary>The first selected directory includes children whose names precede the starting file.</summary>
	[Fact]
	public async Task StartingFileOnlyFiltersTopLevelEntries() {
		using var fixture = new FileFixture();
		var left = fixture.Directory( "left" );
		var right = fixture.Directory( "right" );
		Directory.CreateDirectory( System.IO.Path.Combine( left, "z" ) );
		Directory.CreateDirectory( System.IO.Path.Combine( right, "z" ) );
		File.WriteAllText( System.IO.Path.Combine( left, "a" ), "skip\n" );
		File.WriteAllText( System.IO.Path.Combine( left, "z", "a" ), "old\n" );
		File.WriteAllText( System.IO.Path.Combine( right, "z", "a" ), "new\n" );

		var result = await RunAsync( "-r", "-S", "z", left, right );

		Assert.Equal( 1, result.Status );
		Assert.Equal( $"1c1{Nl}< old{Nl}---{Nl}> new{Nl}", result.Output );
		Assert.Empty( result.Error );
	}

	/// <summary>Recursive exclusions still apply below a starting name that is absent at the top level.</summary>
	[Fact]
	public async Task StartingFileKeepsExclusionsInDescendants() {
		using var fixture = new FileFixture();
		var left = fixture.Directory( "left" );
		var right = fixture.Directory( "right" );
		var nested = System.IO.Path.Combine( "z", "sub" );
		var child = Directory.CreateDirectory( System.IO.Path.Combine( left, nested ) ).FullName;
		Directory.CreateDirectory( System.IO.Path.Combine( right, nested ) );
		File.WriteAllText( System.IO.Path.Combine( child, "a" ), "keep\n" );
		File.WriteAllText( System.IO.Path.Combine( child, "z.tmp" ), "exclude\n" );

		var result = await RunAsync( "-r", "--starting-file=m", "-x", "*.tmp", left, right );

		Assert.Equal( 1, result.Status );
		Assert.Equal( $"Only in {child}: a{Nl}", result.Output );
		Assert.Empty( result.Error );
	}

	/// <summary>An absent directory operand still starts at the requested name and compares whole subtrees.</summary>
	[Theory]
	[InlineData( "-N", true )]
	[InlineData( "-N", false )]
	[InlineData( "--unidirectional-new-file", true )]
	public async Task StartingFileWithMissingDirectory( string option, bool missingFirst ) {
		using var fixture = new FileFixture();
		var missing = System.IO.Path.Combine( fixture.Root, "missing" );
		var present = fixture.Directory( "present" );
		Directory.CreateDirectory( System.IO.Path.Combine( present, "z" ) );
		File.WriteAllText( System.IO.Path.Combine( present, "a" ), "skip\n" );
		File.WriteAllText( System.IO.Path.Combine( present, "z", "a" ), "value\n" );

		var result = await RunAsync(
			"-r", option, "-S", "z", missingFirst ? missing : present, missingFirst ? present : missing
		);

		Assert.Equal( 1, result.Status );
		Assert.Equal( missingFirst ? $"0a1{Nl}> value{Nl}" : $"1d0{Nl}< value{Nl}", result.Output );
		Assert.Empty( result.Error );
	}

	/// <summary>Each operand pair uses the same case policy and independently applies the starting file.</summary>
	[Theory]
	[InlineData( "--from-file" )]
	[InlineData( "--to-file" )]
	public async Task StartingFileAppliesToEachDirectoryPair( string option ) {
		using var fixture = new FileFixture();
		var reference = fixture.Directory( "reference" );
		var first = fixture.Directory( "first" );
		var second = fixture.Directory( "second" );
		Directory.CreateDirectory( System.IO.Path.Combine( reference, "Z" ) );
		foreach ( var directory in new[] { first, second } ) {
			Directory.CreateDirectory( System.IO.Path.Combine( directory, "Z" ) );
			File.WriteAllText( System.IO.Path.Combine( directory, "b" ), "skip\n" );
			File.WriteAllText( System.IO.Path.Combine( directory, "Z", "a" ), "keep\n" );
		}

		var result = await RunAsync( "-r", "--ignore-file-name-case", "--starting-file=z", option, reference, first, second );

		Assert.Equal( 1, result.Status );
		Assert.Equal(
			$"Only in {System.IO.Path.Combine( first, "Z" )}: a{Nl}Only in {System.IO.Path.Combine( second, "Z" )}: a{Nl}",
			result.Output
		);
		Assert.Empty( result.Error );
	}

	/// <summary>New-file mode compares an absent operand as an empty file.</summary>
	[Fact]
	public async Task NewFileTreatsAbsentInputAsEmpty() {
		using var fixture = new FileFixture();
		var missing = System.IO.Path.Combine( fixture.Root, "missing" );
		var present = fixture.Write( "present", "new\n" );
		var result = await RunAsync( "-N", missing, present );
		Assert.Equal( 1, result.Status );
		Assert.Equal( $"0a1{Nl}> new{Nl}", result.Output );
	}

	/// <summary>New-file mode does not descend into absent subdirectories without recursion.</summary>
	[Fact]
	public async Task NewFileRequiresRecursiveOptionForAbsentSubdirectories() {
		using var fixture = new FileFixture();
		var missing = System.IO.Path.Combine( fixture.Root, "missing" );
		var present = fixture.Directory( "present" );
		var child = System.IO.Path.Combine( present, "nested" );
		Directory.CreateDirectory( child );
		File.WriteAllText( System.IO.Path.Combine( child, "value.txt" ), "new\n" );
		var result = await RunAsync( "-N", missing, present );
		Assert.Equal( 0, result.Status );
		Assert.Equal(
			$"Common subdirectories: {System.IO.Path.Combine( missing, "nested" )} and {child}{Nl}",
			result.Output
		);
	}

	/// <summary>Repeated standard input is materialized once and compares equal to itself.</summary>
	[Fact]
	public async Task RepeatedStandardInputComparesEqual() {
		var result = await RunWithInputAsync( "value\n", "-", "-" );
		Assert.Equal( 0, result.Status );
		Assert.Equal( string.Empty, result.Output );
	}

	/// <summary>Pre-cancellation returns the command-framework cancellation status.</summary>
	[Fact]
	public async Task PreCanceledCommandReturnsCanceledStatus() {
		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();
		var output = new StringWriter();
		var error = new StringWriter();
		var status = await Command.RunAsync(
			new[] { "-", "-" },
			new StringReader( "value" ),
			output,
			error,
			cancellation.Token
		);
		Assert.Equal( 130, status );
	}

	/// <summary>Help and version are successful terminal actions.</summary>
	[Theory]
	[InlineData( "--help", "Usage: diff" )]
	[InlineData( "--help", "--exclude=PATTERN" )]
	[InlineData( "--help", "--exclude-from=FILE" )]
	[InlineData( "--version", "diff (Icod.DiffUtils)" )]
	public async Task ReportsHelpAndVersion( string option, string expected ) {
		var result = await RunAsync( option );
		Assert.Equal( 0, result.Status );
		Assert.Contains( expected, result.Output, StringComparison.Ordinal );
	}

	private static Task<CommandResult> RunAsync( params string[] arguments ) {
		return RunWithInputAsync( string.Empty, arguments );
	}

	private static async Task<CommandResult> RunWithInputAsync( string input, params string[] arguments ) {
		var output = new StringWriter();
		var error = new StringWriter();
		await using var stream = new MemoryStream( Encoding.UTF8.GetBytes( input ) );
		var status = await Command.RunAsync(
			arguments,
			new StringReader( input ),
			output,
			error,
			stdinStream: stream
		);
		return new CommandResult( status, output.ToString(), error.ToString() );
	}

	private sealed record CommandResult( int Status, string Output, string Error );

	private sealed class FileFixture : IDisposable {
		/// <summary>Initializes a temporary filesystem fixture.</summary>
		public FileFixture() {
			this.Root = System.IO.Path.Combine( System.IO.Path.GetTempPath(), $"Icod.DiffUtils.Diff.Tests-{Guid.NewGuid():N}" );
			System.IO.Directory.CreateDirectory( this.Root );
		}

		/// <summary>Gets the fixture root.</summary>
		public string Root { get; }

		/// <summary>Creates a named child directory.</summary>
		public string Directory( string name ) {
			var path = System.IO.Path.Combine( this.Root, name );
			System.IO.Directory.CreateDirectory( path );
			return path;
		}

		/// <summary>Writes UTF-8 text and returns its path.</summary>
		public string Write( string name, string content ) {
			var path = System.IO.Path.Combine( this.Root, name );
			File.WriteAllText( path, content, new UTF8Encoding( false ) );
			return path;
		}

		/// <summary>Writes bytes and returns their path.</summary>
		public string WriteBytes( string name, byte[] bytes ) {
			var path = System.IO.Path.Combine( this.Root, name );
			File.WriteAllBytes( path, bytes );
			return path;
		}

		/// <inheritdoc/>
		public void Dispose() {
			try {
				System.IO.Directory.Delete( this.Root, recursive: true );
			} catch ( IOException ) {
			} catch ( UnauthorizedAccessException ) {
			}
		}
	}
}
