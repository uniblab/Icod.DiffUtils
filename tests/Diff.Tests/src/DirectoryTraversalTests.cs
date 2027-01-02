/*
	Icod.DiffUtils.Diff.Tests
	Tests for the diff command implementation.
	Copyright (C) 2026, 2027  Timothy J. Bruce <uniblab@hotmail.com>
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


using System.Runtime.CompilerServices;
using Icod.CommandFramework.Diagnostics;
using Icod.CommandFramework.FileSystem.Traversal;
using Icod.DiffUtils.Shared;
using Path = global::System.IO.Path;
using Xunit;

/// <summary>Checks paired traversal independently of host link privileges and filesystem case rules.</summary>
public sealed class DirectoryTraversalTests {
	private readonly DirectoryProvider provider = new();
	private readonly StringWriter output = new();
	private readonly StringWriter error = new();

	/// <summary>Names and depths can differ when both sides reach active ancestors.</summary>
	[Fact]
	public async Task StopsWhenNeitherSideAdvances() {
		var oldChild = Path.Combine( "old", "branch" );
		var newChild = Path.Combine( "new", "branch" );
		var oldLoop = Path.Combine( oldChild, "back" );
		var newLoop = Path.Combine( newChild, "back" );
		this.provider.Add( "old", "A", "branch", "z" );
		this.provider.Add( "new", "B", "branch" );
		this.provider.Add( oldChild, "A", "back" );
		this.provider.Add( newChild, "C", "back" );
		this.provider.Add( oldLoop, "A" );
		this.provider.Add( newLoop, "B" );

		var status = await this.CompareAsync();

		Assert.Equal( ComparisonStatus.Trouble, status );
		Assert.Equal( $"diff: {oldLoop}: recursive directory loop{Environment.NewLine}", this.error.ToString() );
		Assert.Equal( $"Only in old: z{Environment.NewLine}", this.output.ToString() );
		Assert.Equal( new[] { "old", "new", oldChild, newChild }, this.provider.Enumerated );
	}

	/// <summary>Same-target directory pairs need no descent or common-subdirectory report.</summary>
	[Theory]
	[InlineData( true )]
	[InlineData( false )]
	public async Task SkipsIdenticalDirectoryTargets( bool recursive ) {
		this.provider.Add( "old", "A", "alias" );
		this.provider.Add( "new", "B", "alias" );
		this.provider.Add( Path.Combine( "old", "alias" ), "C" );
		this.provider.Add( Path.Combine( "new", "alias" ), "C" );

		var status = await this.CompareAsync( new DiffOptions { Recursive = recursive } );

		Assert.Equal( ComparisonStatus.Equal, status );
		Assert.Empty( this.error.ToString() );
		Assert.Empty( this.output.ToString() );
		Assert.Equal( new[] { "old", "new" }, this.provider.Enumerated );
	}

	/// <summary>Only recursive descent requires stable directory identities.</summary>
	[Theory]
	[InlineData( true )]
	[InlineData( false )]
	public async Task UnavailableIdentityIsNeverAnEqualityKey( bool recursive ) {
		this.provider.Add( "old", null, "visible" );
		this.provider.Add( "new", null );

		var status = await this.CompareAsync( new DiffOptions { Recursive = recursive } );

		if ( recursive ) {
			Assert.Equal( ComparisonStatus.Trouble, status );
			Assert.Contains( "old: directory identity unavailable", this.error.ToString(), StringComparison.Ordinal );
			Assert.Empty( this.provider.Enumerated );
		} else {
			Assert.Equal( ComparisonStatus.Different, status );
			Assert.Equal( $"Only in old: visible{Environment.NewLine}", this.output.ToString() );
			Assert.Empty( this.error.ToString() );
		}
	}

	/// <summary>An inaccessible subtree releases both identities before comparing another alias.</summary>
	[Fact]
	public async Task EnumerationFailureDoesNotPoisonSiblingAliases() {
		this.provider.Add( "old", "A", "b", "a" );
		this.provider.Add( "new", "B", "b", "a" );
		foreach ( var name in new[] { "a", "b" } ) {
			this.provider.Add( Path.Combine( "old", name ), "C", "only" );
			this.provider.Add( Path.Combine( "new", name ), "D" );
		}
		this.provider.Denied = Path.Combine( "new", "a" );
		var status = await this.CompareAsync();

		Assert.Equal( ComparisonStatus.Trouble, status );
		Assert.Contains( this.provider.Denied, this.error.ToString(), StringComparison.Ordinal );
		Assert.DoesNotContain( "loop", this.error.ToString(), StringComparison.Ordinal );
		var next = Path.Combine( "old", "b" );
		Assert.Equal( $"Only in {next}: only{Environment.NewLine}", this.output.ToString() );
	}

	/// <summary>A listed, unobservable entry is never a synthetic missing file under -N.</summary>
	[Fact]
	public async Task FailedObservationsDoNotHideLaterEntries() {
		this.provider.Add( "old", "A", "lost", "z" );
		this.provider.Add( "new", "B", "lost", "z" );
		this.provider.Add( Path.Combine( "old", "z" ), "C", "value" );
		this.provider.Add( Path.Combine( "new", "z" ), "D" );
		var status = await this.CompareAsync( new DiffOptions { NewFile = true } );

		Assert.Equal( ComparisonStatus.Trouble, status );
		Assert.Contains( Path.Combine( "old", "lost" ), this.error.ToString(), StringComparison.Ordinal );
		Assert.Contains( Path.Combine( "new", "lost" ), this.error.ToString(), StringComparison.Ordinal );
		Assert.StartsWith( "Common subdirectories: ", this.output.ToString(), StringComparison.Ordinal );
	}

	/// <summary>Folding names must still diagnose two children from one directory with the same key.</summary>
	[Fact]
	public async Task DuplicateEntryNamesAreTrouble() {
		this.provider.Add( "old", "A", "File", "file" );
		this.provider.Add( "new", "B" );
		var status = await this.CompareAsync( new DiffOptions { Recursive = true, IgnoreFileNameCase = true } );
		Assert.Equal( ComparisonStatus.Trouble, status );
		Assert.Contains( "old: duplicate entry name", this.error.ToString(), StringComparison.Ordinal );
		Assert.Empty( this.output.ToString() );
	}

	/// <summary>Provider cancellation reaches the caller without a traversal diagnostic.</summary>
	[Fact]
	public async Task EnumerationReceivesCancellation() {
		this.provider.Add( "old", "A", "a" );
		this.provider.Add( "new", "B" );
		using var source = new CancellationTokenSource();
		this.provider.CancelOnEnumeration = source;
		var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => this.CompareAsync( cancellationToken: source.Token )
		);
		Assert.Equal( source.Token, exception.CancellationToken );
		Assert.Empty( this.error.ToString() );
		Assert.Equal( new[] { "old" }, this.provider.Enumerated );
	}

	private Task<ComparisonStatus> CompareAsync( DiffOptions? options = null, CancellationToken cancellationToken = default ) {
		var context = new CommandContext( "diff", TextReader.Null, this.output, this.error, cancellationToken: cancellationToken );
		var coordinator = new DiffCoordinator( options ?? new DiffOptions { Recursive = true }, context, this.provider );
		return coordinator.CompareAsync( "old", "new" );
	}

	private sealed class DirectoryProvider : IReadOnlyFileSystemProvider {
		private readonly Dictionary<string, (string? Identity, string[] Children)> entries = new( StringComparer.Ordinal );
		public List<string> Enumerated { get; } = new();
		public string? Denied { get; set; }
		public CancellationTokenSource? CancelOnEnumeration { get; set; }

		public void Add( string path, string? identity, params string[] children ) {
			this.entries.Add( path, (identity, children) );
		}

		public ValueTask<ReadOnlyFileSystemEntry> ObserveAsync( string path, bool followSymbolicLink, CancellationToken cancellationToken ) {
			cancellationToken.ThrowIfCancellationRequested();
			if ( !this.entries.TryGetValue( path, out var entry ) ) {
				throw new FileNotFoundException( "Missing", path );
			}
			return ValueTask.FromResult( new ReadOnlyFileSystemEntry(
				path, Path.GetFileName( path ), FileSystemEntryKind.Directory, false, false, null,
				new FileSystemEntryIdentity( "test", entry.Identity ), FileSystemIdentity.Unavailable
			) );
		}

		public async IAsyncEnumerable<ReadOnlyDirectoryEntry> EnumerateDirectoryAsync(
			string directoryPath,
			[EnumeratorCancellation] CancellationToken cancellationToken
		) {
			await Task.Yield();
			this.Enumerated.Add( directoryPath );
			this.CancelOnEnumeration?.Cancel();
			cancellationToken.ThrowIfCancellationRequested();
			if ( directoryPath == this.Denied ) {
				throw new UnauthorizedAccessException( $"{directoryPath}: access denied" );
			}
			foreach ( var name in this.entries[directoryPath].Children ) {
				yield return new ReadOnlyDirectoryEntry( name, Path.Combine( directoryPath, name ) );
			}
		}
	}
}
