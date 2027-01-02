/*
	diff
	Compare files or directories line by line.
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

namespace Icod.DiffUtils.Diff;

using Icod.CommandFramework.Diagnostics;
using Icod.CommandFramework.FileSystem.Metadata;
using Icod.CommandFramework.FileSystem.Traversal;
using Icod.DiffUtils.Shared;
using Icod.DiffUtils.Shared.Edits;
using Icod.DiffUtils.Shared.Lines;
using Icod.Path;

/// <summary>Coordinates file, directory, and standard-input comparisons.</summary>
internal sealed class DiffCoordinator {
	private sealed record Operand( string Path, ReadOnlyFileSystemEntry? Entry ) {
		public bool IsStandardInput => "-" == this.Path;
		public bool IsMissing => null == this.Entry && !this.IsStandardInput;
		public bool IsDirectory => FileSystemEntryKind.Directory == this.Entry?.Kind;
		public bool IsLink => this.Entry?.Kind is FileSystemEntryKind.SymbolicLink or FileSystemEntryKind.NameSurrogate;
		public FileSystemEntryIdentity Identity => this.Entry?.EntryIdentity ?? FileSystemEntryIdentity.Unavailable;
		public string LinkTarget => this.Entry?.LinkTarget ?? throw new IOException( $"{this.Path}: symbolic link target unavailable" );
	}

	private readonly CommandContext context;
	private readonly DiffOptions options;
	private readonly DiffOutputWriter writer;
	private readonly IReadOnlyFileSystemProvider fileSystem;
	private readonly IFileSystemMetadataProvider metadata;
	private readonly HashSet<FileSystemEntryIdentity> oldAncestors = new();
	private readonly HashSet<FileSystemEntryIdentity> newAncestors = new();
	private ComparisonDocument? standardInputDocument;
	private bool AllowMissingOld => this.options.NewFile || this.options.UnidirectionalNewFile;

	/// <summary>Initializes a comparison coordinator.</summary>
	public DiffCoordinator( DiffOptions options, CommandContext context, IReadOnlyFileSystemProvider fileSystem ) {
		this.options = options ?? throw new ArgumentNullException( nameof( options ) );
		this.context = context ?? throw new ArgumentNullException( nameof( context ) );
		this.fileSystem = fileSystem ?? throw new ArgumentNullException( nameof( fileSystem ) );
		this.metadata = new SystemFileSystemMetadataProvider( fileSystem );
		this.writer = new DiffOutputWriter(
			options,
			context.StandardOutput,
			context.StandardError,
			context.CancellationToken
		);
	}

	/// <summary>Compares one ordered pair of operands.</summary>
	public async Task<ComparisonStatus> CompareAsync( string oldPath, string newPath ) {
		try {
			this.context.CancellationToken.ThrowIfCancellationRequested();
			var left = await this.ObserveAsync( oldPath, this.AllowMissingOld ).ConfigureAwait( false );
			var right = await this.ObserveAsync( newPath, this.options.NewFile ).ConfigureAwait( false );
			if ( null == left || null == right ) {
				return ComparisonStatus.Trouble;
			}
			if ( left.IsMissing && right.IsMissing ) {
				await this.TroubleAsync( $"{oldPath}: No such file or directory" ).ConfigureAwait( false );
				return await this.TroubleAsync( $"{newPath}: No such file or directory" ).ConfigureAwait( false );
			}
			if ( IsDirectoryPair( left, right ) ) {
				return await this.CompareDirectoriesAsync( left, right, topLevel: true ).ConfigureAwait( false );
			}
			if ( left.IsDirectory || right.IsDirectory ) {
				if ( left.IsStandardInput || right.IsStandardInput ) {
					throw new DiffUsageException( "standard input cannot be compared to a directory" );
				}
				if ( left.IsDirectory ) {
					oldPath = System.IO.Path.Combine( oldPath, GetFileNameRequired( newPath ) );
					left = await this.ObserveAsync( oldPath, this.AllowMissingOld ).ConfigureAwait( false );
				} else {
					newPath = System.IO.Path.Combine( newPath, GetFileNameRequired( oldPath ) );
					right = await this.ObserveAsync( newPath, this.options.NewFile ).ConfigureAwait( false );
				}
			}
			return await this.CompareEntryAsync( left, right ).ConfigureAwait( false );
		} catch ( Exception exception ) when ( Command.IsOperationalException( exception ) ) {
			return await this.TroubleAsync( exception.Message ).ConfigureAwait( false );
		}
	}

	private async ValueTask<Operand?> ObserveAsync( string path, bool allowMissing = false ) {
		if ( "-" == path ) {
			return new Operand( path, null );
		}
		try {
			var entry = await this.fileSystem.ObserveAsync(
				path, followSymbolicLink: !this.options.NoDereference, this.context.CancellationToken
			).ConfigureAwait( false );
			return new Operand( path, entry );
		} catch ( Exception exception ) when ( Command.IsOperationalException( exception ) ) {
			// The system provider also reports unresolved link chains as missing targets.
			// Classify that failure before -N can turn a cycle into an empty input.
			if ( exception is FileNotFoundException && !this.options.NoDereference && this.fileSystem is SystemReadOnlyFileSystemProvider ) {
				var resolution = await new CanonicalPathResolver().ResolvePhysicalAsync(
					path, cancellationToken: this.context.CancellationToken
				).ConfigureAwait( false );
				if ( resolution.Failure?.Code is CanonicalPathFailureCode.SymbolicLinkLoop or CanonicalPathFailureCode.TooManySymbolicLinks ) {
					await this.TroubleAsync( $"{path}: Too many levels of symbolic links" ).ConfigureAwait( false );
					return null;
				}
			}
			var missing = exception is FileNotFoundException or DirectoryNotFoundException;
			if ( missing && allowMissing ) {
				return new Operand( path, null );
			}
			var message = missing ? "No such file or directory" : exception.Message;
			await this.TroubleAsync( $"{path}: {message}" ).ConfigureAwait( false );
			return null;
		}
	}

	private static bool IsDirectoryPair( Operand left, Operand right ) {
		return left.IsDirectory
			? right.IsDirectory || right.IsMissing
			: left.IsMissing && right.IsDirectory;
	}

	private async Task<ComparisonStatus> CompareDirectoriesAsync( Operand left, Operand right, bool topLevel ) {
		if ( left.Identity.IsAvailable && left.Identity == right.Identity ) {
			return ComparisonStatus.Equal;
		}
		var startingFile = topLevel ? this.options.StartingFile : null;
		if ( !this.options.Recursive ) {
			if ( topLevel ) {
				return await this.CompareContentsAsync( left, right, startingFile ).ConfigureAwait( false );
			}
			await this.context.StandardOutput.WriteLineAsync(
				$"Common subdirectories: {left.Path} and {right.Path}".AsMemory(),
				this.context.CancellationToken
			).ConfigureAwait( false );
			return ComparisonStatus.Equal;
		}
		if ( ( left.IsDirectory && !left.Identity.IsAvailable ) || ( right.IsDirectory && !right.Identity.IsAvailable ) ) {
			var path = left.IsDirectory && !left.Identity.IsAvailable ? left.Path : right.Path;
			return await this.TroubleAsync( $"{path}: directory identity unavailable for recursive comparison" ).ConfigureAwait( false );
		}

		// One side may revisit an ancestor while its peer still has a new subtree to compare.
		// An absent side contributes no directory. Only remove identities added by this frame.
		var addedLeft = left.IsDirectory && this.oldAncestors.Add( left.Identity );
		var addedRight = right.IsDirectory && this.newAncestors.Add( right.Identity );
		if ( !addedLeft && !addedRight ) {
			var path = left.IsDirectory ? left.Path : right.Path;
			return await this.TroubleAsync( $"{path}: recursive directory loop" ).ConfigureAwait( false );
		}
		try {
			return await this.CompareContentsAsync( left, right, startingFile ).ConfigureAwait( false );
		} finally {
			if ( addedLeft ) {
				this.oldAncestors.Remove( left.Identity );
			}
			if ( addedRight ) {
				this.newAncestors.Remove( right.Identity );
			}
		}
	}

	private async Task<ComparisonStatus> CompareContentsAsync( Operand left, Operand right, string? startingFile ) {
		var comparer = this.options.IgnoreFileNameCase
			? StringComparer.OrdinalIgnoreCase
			: StringComparer.Ordinal;
		var oldEntries = await this.EnumerateDirectoryAsync( left, comparer ).ConfigureAwait( false );
		var newEntries = await this.EnumerateDirectoryAsync( right, comparer ).ConfigureAwait( false );
		var names = oldEntries.Keys.Union( newEntries.Keys, comparer );
		if ( null != startingFile ) {
			names = names.Where( name => 0 <= comparer.Compare( name, startingFile ) );
		}
		var status = ComparisonStatus.Equal;
		foreach ( var name in names.OrderBy( name => name, comparer ) ) {
			this.context.CancellationToken.ThrowIfCancellationRequested();
			var oldPath = oldEntries.GetValueOrDefault( name );
			var newPath = newEntries.GetValueOrDefault( name );
			if ( ( null == oldPath && !this.AllowMissingOld ) || ( null == newPath && !this.options.NewFile ) ) {
				var containing = null == oldPath ? right.Path : left.Path;
				await this.context.StandardOutput.WriteLineAsync(
					$"Only in {containing}: {name}".AsMemory(),
					this.context.CancellationToken
				).ConfigureAwait( false );
				status = Combine( status, ComparisonStatus.Different );
				continue;
			}
			// Only a name absent from the listing is synthetic. A listed but unreadable child is trouble.
			var oldChild = null == oldPath
				? new Operand( System.IO.Path.Combine( left.Path, name ), null )
				: await this.ObserveAsync( oldPath ).ConfigureAwait( false );
			var newChild = null == newPath
				? new Operand( System.IO.Path.Combine( right.Path, name ), null )
				: await this.ObserveAsync( newPath ).ConfigureAwait( false );
			try {
				var result = await this.CompareEntryAsync( oldChild, newChild ).ConfigureAwait( false );
				status = Combine( status, result );
			} catch ( Exception exception ) when ( Command.IsOperationalException( exception ) ) {
				status = await this.TroubleAsync( exception.Message ).ConfigureAwait( false );
			}
		}
		return status;
	}

	private async Task<ComparisonStatus> CompareEntryAsync( Operand? left, Operand? right ) {
		if ( null == left || null == right ) {
			return ComparisonStatus.Trouble;
		}
		if ( IsDirectoryPair( left, right ) ) {
			return await this.CompareDirectoriesAsync( left, right, topLevel: false ).ConfigureAwait( false );
		}
		if ( !left.IsDirectory && !right.IsDirectory && !left.IsLink && !right.IsLink ) {
			return await this.CompareLeafAsync( left, right ).ConfigureAwait( false );
		}
		if ( left.IsMissing || right.IsMissing ) {
			var missing = left.IsMissing ? left.Path : right.Path;
			return await this.TroubleAsync( $"{missing}: No such file or directory" ).ConfigureAwait( false );
		}
		var oldName = this.GetHeaderName( left.Path, 0 );
		var newName = this.GetHeaderName( right.Path, 1 );
		string message;
		if ( left.IsLink && right.IsLink ) {
			if ( string.Equals( left.LinkTarget, right.LinkTarget, StringComparison.Ordinal ) ) {
				await this.writer.WriteIdenticalAsync( oldName, newName ).ConfigureAwait( false );
				return ComparisonStatus.Equal;
			}
			message = $"Symbolic links {oldName} and {newName} differ";
		} else {
			var oldKind = await this.DescribeAsync( left ).ConfigureAwait( false );
			var newKind = await this.DescribeAsync( right ).ConfigureAwait( false );
			message = $"File {oldName} is a {oldKind} while file {newName} is a {newKind}";
		}
		await this.context.StandardOutput.WriteLineAsync( message.AsMemory(), this.context.CancellationToken ).ConfigureAwait( false );
		return ComparisonStatus.Different;
	}

	private async ValueTask<string> DescribeAsync( Operand operand ) {
		if ( operand.IsDirectory ) {
			return "directory";
		}
		if ( operand.IsLink ) {
			return "symbolic link";
		}
		if ( FileSystemEntryKind.File == operand.Entry?.Kind ) {
			// Only a type mismatch needs the size. Do not open the file to compare against a link.
			var metadata = await this.metadata.GetMetadataAsync(
				operand.Path, followSymbolicLink: !this.options.NoDereference, this.context.CancellationToken
			).ConfigureAwait( false );
			if ( metadata.Size is { IsAvailable: true, Value: 0 } ) {
				return "regular empty file";
			}
		}
		return "regular file";
	}

	private async Task<ComparisonStatus> CompareLeafAsync( Operand left, Operand right ) {
		var oldInput = await this.LoadInputAsync( left, labelIndex: 0 ).ConfigureAwait( false );
		var newInput = await this.LoadInputAsync( right, labelIndex: 1 ).ConfigureAwait( false );
		var binary = !this.options.TreatAsText && ( oldInput.Document.ContainsNullByte || newInput.Document.ContainsNullByte );
		var writer = this.writer;
		if ( !binary && ( oldInput.Document.HasMalformedUtf8 || newInput.Document.HasMalformedUtf8 ) ) {
			writer = new DiffOutputWriter(
				this.options,
				await ComparisonOutput.CreateAsync( this.context ).ConfigureAwait( false ),
				this.context.StandardError,
				this.context.CancellationToken
			);
		}
		var edInputTrouble = !binary
			&& await writer.WriteEdIncompleteWarningsAsync( oldInput, newInput ).ConfigureAwait( false );
		if ( oldInput.Document.Bytes.Span.SequenceEqual( newInput.Document.Bytes.Span ) ) {
			if ( !binary && EmitsUnchangedContent( this.options.OutputStyle ) ) {
				var identicalScript = LineDiffEngine.Compare(
					oldInput.Document.Lines,
					newInput.Document.Lines,
					this.options.ComparisonPolicy,
					this.context.CancellationToken
				);
				await writer.WriteAsync( oldInput, newInput, identicalScript ).ConfigureAwait( false );
			}
			await writer.WriteIdenticalAsync( oldInput.HeaderName, newInput.HeaderName ).ConfigureAwait( false );
			return edInputTrouble ? ComparisonStatus.Trouble : ComparisonStatus.Equal;
		}
		if ( binary ) {
			if ( DiffOutputStyle.Brief == this.options.OutputStyle ) {
				await writer.WriteAsync( oldInput, newInput, EmptyDifferentScript() ).ConfigureAwait( false );
			} else {
				await writer.WriteBinaryDifferenceAsync( oldInput, newInput ).ConfigureAwait( false );
			}
			return ComparisonStatus.Different;
		}
		var script = LineDiffEngine.Compare(
			oldInput.Document.Lines,
			newInput.Document.Lines,
			this.options.ComparisonPolicy,
			this.context.CancellationToken
		);
		script = writer.ApplyDifferenceFilters( script );
		if ( !script.HasDifferences ) {
			if ( EmitsUnchangedContent( this.options.OutputStyle ) ) {
				await writer.WriteAsync( oldInput, newInput, script ).ConfigureAwait( false );
			}
			await writer.WriteIdenticalAsync( oldInput.HeaderName, newInput.HeaderName ).ConfigureAwait( false );
			return edInputTrouble ? ComparisonStatus.Trouble : ComparisonStatus.Equal;
		}
		await writer.WriteAsync( oldInput, newInput, script ).ConfigureAwait( false );
		return edInputTrouble ? ComparisonStatus.Trouble : ComparisonStatus.Different;
	}

	private async Task<DiffInput> LoadInputAsync( Operand operand, int labelIndex ) {
		var path = operand.Path;
		if ( operand.IsMissing ) {
			return new DiffInput(
				path,
				path,
				GetHeaderName( path, labelIndex ),
				DateTimeOffset.UnixEpoch,
				ComparisonDocumentReader.Decode( ReadOnlySpan<byte>.Empty ),
				isMissing: true
			);
		}
		ComparisonDocument document;
		if ( operand.IsStandardInput ) {
			this.standardInputDocument ??= await ReadStandardInputAsync( this.context ).ConfigureAwait( false );
			document = this.standardInputDocument;
		} else {
			var comparisonInput = ComparisonInput.Create( path );
			await using var source = comparisonInput.OpenBinary( this.context );
			document = await ComparisonDocumentReader.ReadAsync(
				source.BinaryStream ?? throw new InvalidOperationException( "A binary input stream was not supplied." ),
				this.context.CancellationToken
			).ConfigureAwait( false );
		}
		return new DiffInput(
			path,
			operand.IsStandardInput ? "standard input" : path,
			GetHeaderName( path, labelIndex ),
			await this.GetModifiedTimeAsync( operand, labelIndex ).ConfigureAwait( false ),
			document
		);
	}

	private static async Task<ComparisonDocument> ReadStandardInputAsync( CommandContext context ) {
		var stream = context.StandardInputStream ?? throw new InvalidOperationException( "A binary standard-input stream was not supplied." );
		return await ComparisonDocumentReader.ReadAsync( stream, context.CancellationToken ).ConfigureAwait( false );
	}

	private string GetHeaderName( string path, int labelIndex ) {
		return labelIndex < this.options.Labels.Count
			? this.options.Labels[labelIndex]
			: "-" == path ? "-" : path;
	}

	private bool ShouldIncludeDirectoryEntry( string name ) {
		foreach ( var pattern in this.options.ExcludePatterns ) {
			if ( pattern.IsMatch( name ) ) {
				return false;
			}
		}
		return true;
	}

	private async Task<Dictionary<string, string>> EnumerateDirectoryAsync( Operand directory, StringComparer comparer ) {
		var result = new Dictionary<string, string>( comparer );
		if ( directory.IsMissing ) {
			return result;
		}
		await foreach ( var child in this.fileSystem.EnumerateDirectoryAsync(
			directory.Path, this.context.CancellationToken
		).ConfigureAwait( false ) ) {
			this.context.CancellationToken.ThrowIfCancellationRequested();
			// Exclusions may distinguish names that the final pairing policy considers equal.
			if ( !this.ShouldIncludeDirectoryEntry( child.Name ) ) {
				continue;
			}
			if ( !result.TryAdd( child.Name, child.AccessPath ) ) {
				throw new IOException( $"{directory.Path}: duplicate entry name under the selected case policy: {child.Name}" );
			}
		}
		return result;
	}

	private async ValueTask<ComparisonStatus> TroubleAsync( string message ) {
		await this.context.Diagnostics.ErrorAsync( message, this.context.CancellationToken ).ConfigureAwait( false );
		return ComparisonStatus.Trouble;
	}

	private static string GetFileNameRequired( string path ) {
		var name = System.IO.Path.GetFileName( path );
		if ( string.IsNullOrEmpty( name ) ) {
			throw new IOException( $"cannot determine a file name for '{path}'" );
		}
		return name;
	}

	private async ValueTask<DateTimeOffset?> GetModifiedTimeAsync( Operand operand, int labelIndex ) {
		if ( operand.IsStandardInput || labelIndex < this.options.Labels.Count
			|| this.options.OutputStyle is not ( DiffOutputStyle.Context or DiffOutputStyle.Unified ) ) {
			return null;
		}
		try {
			var metadata = await this.metadata.GetMetadataAsync(
				operand.Path, followSymbolicLink: !this.options.NoDereference, this.context.CancellationToken
			).ConfigureAwait( false );
			return metadata.ModificationTime.IsAvailable ? metadata.ModificationTime.GetRequiredValue().ToUniversalTime() : null;
		} catch ( Exception exception ) when ( Command.IsOperationalException( exception ) ) {
			return null;
		}
	}

	private static bool EmitsUnchangedContent( DiffOutputStyle style ) {
		return style is DiffOutputStyle.SideBySide or DiffOutputStyle.IfDef;
	}

	private static EditScript EmptyDifferentScript() {
		var line = new ComparisonLine( string.Empty, true );
		var delete = new EditOperation( EditOperationKind.Delete, 0, null, line );
		var insert = new EditOperation( EditOperationKind.Insert, null, 0, line );
		var operations = Array.AsReadOnly( new[] { delete, insert } );
		var block = new DifferenceBlock( 0, 1, 0, 1, operations );
		return new EditScript( operations, Array.AsReadOnly( new[] { block } ) );
	}

	private static ComparisonStatus Combine( ComparisonStatus first, ComparisonStatus second ) {
		return (ComparisonStatus)Math.Max( (int)first, (int)second );
	}
}
