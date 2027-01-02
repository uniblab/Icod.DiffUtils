/*
	Icod.DiffUtils.DiffUtil.Tests
	Tests for the diffutil command implementation.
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

namespace Icod.DiffUtils.DiffUtil.Tests;

using System.Text;
using Icod.CommandFramework.Diagnostics;
using Xunit;

/// <summary>Exercises the router with byte streams. A StringWriter alone cannot verify original bytes.</summary>
public sealed class MalformedUtf8Tests : IDisposable {
	private static readonly byte[] NewLine = Encoding.UTF8.GetBytes( Environment.NewLine );
	private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory();

	[Theory]
	[InlineData( "diff" )]
	[InlineData( "sdiff" )]
	public async Task MatchingLinesDistinguishRealReplacementCharacters( string command ) {
		var left = this.Write( "left", [ 0x80, 10 ] );
		var right = this.Write( "right", [ 0x81, 10 ] );
		var result = await RunAsync( 1, command, "-I", "\uFFFD", left, right );
		Assert.Contains( (byte)0x80, result );
		Assert.Contains( (byte)0x81, result );
	}

	[Fact]
	public async Task NormalOutputKeepsMalformedBytesAndRealScalarsInOrder() {
		byte[] prefix = "é\U00010080\uFFFD"u8.ToArray();
		var left = this.Write( "left", [ ..prefix, 0xe2, 0x82, 10 ] );
		var right = this.Write( "right", [ ..prefix, 0xe2, 0x83, 10 ] );
		var result = await RunAsync( 1, "diff", left, right );
		byte[] expected = [
			.."1c1"u8, ..NewLine, .."< "u8, ..prefix, 0xe2, 0x82, ..NewLine,
			.."---"u8, ..NewLine, .."> "u8, ..prefix, 0xe2, 0x83, ..NewLine
		];
		Assert.Equal( expected, result );
	}

	[Fact]
	public async Task BriefComparisonAndLineFiltersRetainTheirMeaning() {
		var left = this.Write( "left", [ .."stamp "u8, 0xff ] );
		var right = this.Write( "right", [ .."stamp "u8, 0xfe ] );
		await RunAsync( 1, "diff", "-q", left, right );
		Assert.Empty( await RunAsync( 0, "diff", "-I", "^stamp ", left, right ) );
	}

	[Fact]
	public async Task MergeRetainsAllThreeVersionsOfAConflict() {
		var mine = this.Write( "mine", [ 0x80, 10 ] );
		var older = this.Write( "older", [ 0x81, 10 ] );
		var yours = this.Write( "yours", [ 0x82, 10 ] );
		var result = await RunAsync( 1, "diff3", "-m", "-L", "A", "-L", "B", "-L", "C", mine, older, yours );
		byte[] expected = [
			.."<<<<<<< A"u8, ..NewLine, 0x80, ..NewLine, .."||||||| B"u8, ..NewLine, 0x81, ..NewLine,
			.."======="u8, ..NewLine, 0x82, ..NewLine, ..">>>>>>> C"u8, ..NewLine
		];
		Assert.Equal( expected, result );
	}

	[Fact]
	public async Task CleanMergeIncludesUnchangedBytesAndAnIncompleteReplacement() {
		var older = this.Write( "older", [ 0xff, 10, 0x80 ] );
		var yours = this.Write( "yours", [ 0xff, 10, 0x81 ] );
		var result = await RunAsync( 0, "diff3", "-m", older, older, yours );
		Assert.Equal<byte>( [ 0xff, ..NewLine, 0x81 ], result );
	}

	[Theory]
	[InlineData( "diff", "-y", "-W" )]
	[InlineData( "sdiff", "--suppress-common-lines", "-w" )]
	public async Task SideBySideKeepsTheOriginalUnitsOnBothSides( string command, string style, string width ) {
		var left = this.Write( "left", [ 0x80, 10 ] );
		var right = this.Write( "right", [ 0x81, 10 ] );
		var result = await RunAsync( 1, command, style, "--expand-tabs", width, "25", left, right );
		Assert.Equal<byte>( [ 0x80, .."            | "u8, 0x81, ..NewLine ], result );
	}

	[Fact]
	public async Task UnifiedHeaderUsesTheOriginalMatchingBytes() {
		var left = this.Write( "left", [ .."heading "u8, 0xff, 10, .."old\n"u8 ] );
		var right = this.Write( "right", [ .."heading "u8, 0xff, 10, .."new\n"u8 ] );
		var result = await RunAsync( 1, "diff", "-U0", "-F", "^heading", left, right );
		byte[] suffix = [ .."@@ -2 +2 @@ heading "u8, 0xff, ..NewLine, .."-old"u8, ..NewLine, .."+new"u8, ..NewLine ];
		Assert.True( result.AsSpan().EndsWith( suffix ) );
	}

	[Fact]
	public async Task MergeReadsRawStandardInputAcrossBufferBoundaries() {
		var path = this.Write( "base", "old"u8.ToArray() );
		byte[] payload = [
			..Enumerable.Repeat( (byte)'a', 65535 ), .."\U00010080"u8, 0xff,
			..Enumerable.Range( 128, 128 ).SelectMany( value => new byte[] { (byte)value, 32 } ),
			0xf0, 0x90, 0x80
		];
		await using var input = new MemoryStream( payload );
		await using var output = new MemoryStream();
		using var error = new StringWriter();
		var context = new CommandContext( "diffutil", TextReader.Null, TextWriter.Null, error, input, output );
		var status = await Command.RunAsync( [ "diff3", "-m", path, path, "-" ], context );
		Assert.Empty( error.ToString() );
		Assert.Equal( 0, status );
		Assert.Equal( payload, output.ToArray() );
		Assert.True( input.CanRead && output.CanWrite );
	}

	[Fact]
	public async Task ByteBackreferencesRequireTheSameOpaqueByte() {
		var repeated = this.Write( "repeated", [ 0x80, 0x80, 10 ] );
		var different = this.Write( "different", [ 0x81, 0x80, 10 ] );
		var other = this.Write( "other", [ 0xff, 0xff, 10 ] );
		const string pattern = @"^\(.\)\1$";
		await RunAsync( 1, "diff", "-I", pattern, repeated, different );
		Assert.Empty( await RunAsync( 0, "diff", "-I", pattern, repeated, other ) );
	}

	[Fact]
	public async Task RealReplacementCharactersStillMatchTheFilter() {
		var left = this.Write( "left", "A\uFFFD\n"u8.ToArray() );
		var right = this.Write( "right", "B\uFFFD\n"u8.ToArray() );
		Assert.Empty( await RunAsync( 0, "diff", "-I", "\uFFFD", left, right ) );
	}

	[Fact]
	public async Task Utf8WriterFlushesEarlierTextAndLeavesTheUnderlyingStreamOpen() {
		var path = this.Write( "input", [ 0x80, 0x81 ] );
		await using var output = new MemoryStream();
		await using var writer = new StreamWriter( output, new UTF8Encoding( false ), leaveOpen: true );
		await writer.WriteAsync( "before" );
		var context = new CommandContext( "diffutil", TextReader.Null, writer, TextWriter.Null );
		var status = await Command.RunAsync( [ "diff3", "-m", path, path, path ], context );
		Assert.Equal( 0, status );
		await writer.WriteAsync( "after" );
		await writer.FlushAsync();
		Assert.Equal<byte>( [ .."before"u8, 0x80, 0x81, .."after"u8 ], output.ToArray() );
	}

	[Fact]
	public async Task TextOnlyDisplayUsesReplacementGlyphsButReportsDifferences() {
		var left = this.Write( "left", [ 0x80, 10 ] );
		var right = this.Write( "right", [ 0x81, 10 ] );
		using var output = new StringWriter();
		var context = new CommandContext( "diffutil", TextReader.Null, output, TextWriter.Null );
		var status = await Command.RunAsync( [ "diff", left, right ], context );
		Assert.Equal( 1, status );
		var lines = output.ToString().Split( Environment.NewLine, StringSplitOptions.RemoveEmptyEntries );
		Assert.Equal( new[] { "1c1", "< \uFFFD", "---", "> \uFFFD" }, lines );
	}

	private string Write( string name, byte[] bytes ) {
		var path = System.IO.Path.Combine( this.directory.FullName, name );
		File.WriteAllBytes( path, bytes );
		return path;
	}

	private static async Task<byte[]> RunAsync( int expectedStatus, params string[] arguments ) {
		await using var output = new MemoryStream();
		await using var writer = new StreamWriter( output, new UTF8Encoding( false ), leaveOpen: true );
		using var error = new StringWriter();
		var context = new CommandContext( "diffutil", TextReader.Null, writer, error, standardOutputStream: output );
		var status = await Command.RunAsync( arguments, context );
		await writer.FlushAsync();
		Assert.Empty( error.ToString() );
		Assert.Equal( expectedStatus, status );
		Assert.True( output.CanWrite );
		return output.ToArray();
	}

	public void Dispose() {
		this.directory.Delete( recursive: true );
	}
}
