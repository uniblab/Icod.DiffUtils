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

using Icod.CommandFramework.FileSystem.Modes;
using Icod.CommandFramework.FileSystem.Mutation;
using Icod.CommandFramework.FileSystem.TransactionalReplacement;
using Icod.CommandFramework.FileSystem.Traversal;

/// <summary>Publishes one completed merge by replacing its directory entry.</summary>
internal static class SDiffMergeOutput {
	private const PosixFileModeBits OwnerAccess = PosixFileModeBits.UserRead | PosixFileModeBits.UserWrite;
	private static readonly ITransactionalReplacementFileSystem FileSystem = SystemTransactionalReplacementFileSystem.Instance;

	/// <summary>Stages binary or interactive output in the destination directory.</summary>
	public static async Task WriteAsync(
		string outputPath,
		TransactionalReplacementContentWriter write,
		CancellationToken cancellationToken
	) {
		cancellationToken.ThrowIfCancellationRequested();
		string path;
		try {
			path = System.IO.Path.GetFullPath( outputPath );
		} catch ( ArgumentException ) {
			throw new SDiffUsageException( "invalid output file name" );
		}

		var original = await ObserveAsync( path, cancellationToken ).ConfigureAwait( false );
		if ( original.Metadata is { } entry ) {
			// Unix rename replaces a terminal symlink itself. Keep Windows reparse points out of ReplaceFileW.
			var replaceable = OperatingSystem.IsWindows()
				? FileSystemEntryKind.File == entry.Kind && !entry.IsReparsePoint
				: entry.Kind is FileSystemEntryKind.File or FileSystemEntryKind.SymbolicLink;
			if ( !replaceable ) {
				throw new IOException( $"cannot replace output '{path}' of type {entry.Kind}" );
			}
		}

		// Only a successful exclusive creation gives us a sibling to clean up.
		var sibling = await FileSystem.CreateSiblingTemporaryFileAsync(
			path, "sdiff", cancellationToken
		).ConfigureAwait( false );
		FileSystemEntryIdentity? identity = null;
		try {
			var stage = await ObserveAsync( sibling, CancellationToken.None ).ConfigureAwait( false );
			identity = stage.Metadata?.EntryIdentity;
			if ( stage.Metadata is not { Kind: FileSystemEntryKind.File } file ) {
				throw new IOException( $"cannot open staged output for '{path}'" );
			}
			cancellationToken.ThrowIfCancellationRequested();
			// Creation and writing use separate opens. A restrictive umask can remove owner write.
			if ( !OperatingSystem.IsWindows() && file.Mode.IsAvailable
				&& 0 == ( file.Mode.GetRequiredValue() & (uint)PosixFileModeBits.UserWrite ) ) {
				await SetModeAsync( stage, new PosixFileMode( OwnerAccess ), cancellationToken ).ConfigureAwait( false );
			}
			await WriteContentAsync( sibling, path, write, cancellationToken ).ConfigureAwait( false );
			if ( !await IsOwnedFileAsync( sibling, identity, cancellationToken ).ConfigureAwait( false ) ) {
				throw new IOException( $"staged output for '{path}' changed during merge" );
			}
			await FileSystem.FlushFileAsync( sibling, cancellationToken ).ConfigureAwait( false );
			await CheckDestinationAsync( original, cancellationToken ).ConfigureAwait( false );
			if ( !OperatingSystem.IsWindows() ) {
				await SetModeAsync( stage, OutputMode( original ), cancellationToken ).ConfigureAwait( false );
			}
			await FileSystem.CommitFileAsync(
				sibling, path, replaceExisting: original.Exists, allowNonAtomicFallback: false, cancellationToken
			).ConfigureAwait( false );
		} catch {
			try {
				if ( await IsOwnedFileAsync( sibling, identity, CancellationToken.None ).ConfigureAwait( false ) ) {
					await FileSystem.DeleteTemporaryFileAsync( sibling, CancellationToken.None ).ConfigureAwait( false );
				}
			} catch ( Exception exception ) when ( Command.IsOperationalException( exception ) ) {
				// Preserve the original failure, quit or cancellation.
			}
			throw;
		}
	}

	private static ValueTask<TransactionalReplacementObservation> ObserveAsync( string path, CancellationToken token ) =>
		FileSystem.ObserveAsync( path, PathDereferenceMode.NoFollow, token );

	private static async ValueTask WriteContentAsync(
		string sibling,
		string path,
		TransactionalReplacementContentWriter write,
		CancellationToken cancellationToken
	) {
		try {
			await FileSystem.WriteTemporaryFileAsync( sibling, write, cancellationToken ).ConfigureAwait( false );
		} catch ( ArgumentOutOfRangeException exception ) when ( "value" == exception.ParamName ) {
			// FileStream can report EFBIG this way, including on its final buffered flush.
			throw new IOException( $"cannot write output '{path}': {exception.Message}", exception );
		}
	}

	private static async ValueTask<bool> IsOwnedFileAsync(
		string path,
		FileSystemEntryIdentity? identity,
		CancellationToken cancellationToken
	) {
		var current = await ObserveAsync( path, cancellationToken ).ConfigureAwait( false );
		return current.Metadata is { Kind: FileSystemEntryKind.File } file
			&& ( null == identity || identity == file.EntryIdentity );
	}

	private static async ValueTask CheckDestinationAsync(
		TransactionalReplacementObservation original,
		CancellationToken cancellationToken
	) {
		var current = await ObserveAsync( original.Path, cancellationToken ).ConfigureAwait( false );
		if ( original.Exists != current.Exists
			|| original.Metadata?.Kind != current.Metadata?.Kind
			|| original.Metadata?.EntryIdentity != current.Metadata?.EntryIdentity
			|| original.Length != current.Length
			|| original.ModificationTime != current.ModificationTime
			|| original.Metadata?.Mode != current.Metadata?.Mode ) {
			throw new IOException( $"output '{original.Path}' changed during merge" );
		}
	}

	private static PosixFileMode OutputMode( TransactionalReplacementObservation original ) {
		// Start with the ordinary creation mode and never widen an existing file's permissions.
		var permissions = OwnerAccess
			| PosixFileModeBits.GroupRead | PosixFileModeBits.GroupWrite
			| PosixFileModeBits.OtherRead | PosixFileModeBits.OtherWrite;
		if ( original.Metadata is { Kind: FileSystemEntryKind.File } file ) {
			if ( !file.Mode.IsAvailable ) {
				throw new IOException( $"cannot determine permissions for '{original.Path}'" );
			}
			permissions &= (PosixFileModeBits)file.Mode.GetRequiredValue();
		}
		return SystemFileCreationMaskProvider.Instance.GetCurrentMask().Apply( new PosixFileMode( permissions ) );
	}

	private static async ValueTask SetModeAsync(
		TransactionalReplacementObservation stage,
		PosixFileMode mode,
		CancellationToken cancellationToken
	) {
		var condition = FileSystemMutationPrecondition.FromObservation(
			FileSystemEntryKind.File, stage.Metadata!.EntryIdentity, PathDereferenceMode.NoFollow
		);
		var result = await SystemFileSystemMutationProvider.Instance.SetModeAsync(
			stage.Path, mode, PathDereferenceMode.NoFollow, condition, cancellationToken
		).ConfigureAwait( false );
		if ( !result.Succeeded ) {
			cancellationToken.ThrowIfCancellationRequested();
			throw new IOException( result.Message ?? $"cannot set permissions for '{stage.Path}'", result.Exception );
		}
	}
}
