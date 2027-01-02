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

using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Icod.CommandFramework.Temporary;
using Icod.DiffUtils.Shared.Lines;

/// <summary>Invokes <c>EDITOR</c>, or <c>ed</c> when unset, without shell interpolation.</summary>
public sealed class ProcessSDiffEditor : ISDiffEditor {
	/// <inheritdoc />
	public async Task<IReadOnlyList<ComparisonLine>> EditAsync(
		IReadOnlyList<ComparisonLine> initialContent,
		CancellationToken cancellationToken = default
	) {
		ArgumentNullException.ThrowIfNull( initialContent );
		cancellationToken.ThrowIfCancellationRequested();
		var workspace = CreateWorkspace( cancellationToken );
		try {
			var path = workspace.CreateFile( "sdiff-XXXXXXXX.tmp", cancellationToken );
			await WriteLinesAsync( path, initialContent, cancellationToken ).ConfigureAwait( false );
			var commandLine = Environment.GetEnvironmentVariable( "EDITOR" );
			if ( string.IsNullOrWhiteSpace( commandLine ) ) {
				commandLine = "ed";
			}
			var command = SplitCommandLine( commandLine );
			if ( 0 == command.Count ) {
				throw new IOException( "the selected editor command is empty" );
			}
			var startInfo = new ProcessStartInfo {
				FileName = command[0],
				UseShellExecute = false
			};
			for ( var index = 1; index < command.Count; index++ ) {
				startInfo.ArgumentList.Add( command[index] );
			}
			startInfo.ArgumentList.Add( path );
			using var process = new Process { StartInfo = startInfo };
			try {
				if ( !process.Start() ) {
					throw new IOException( $"cannot start editor '{command[0]}'" );
				}
			} catch ( Win32Exception exception ) {
				throw new IOException( $"cannot start editor '{command[0]}': {exception.Message}", exception );
			}
			// Keep the exit notification registered while cancellation terminates the editor.
			var exited = process.WaitForExitAsync( CancellationToken.None );
			try {
				await exited.WaitAsync( cancellationToken ).ConfigureAwait( false );
			} catch ( OperationCanceledException ) when ( cancellationToken.IsCancellationRequested ) {
				try {
					if ( !exited.IsCompleted ) {
						process.Kill( entireProcessTree: true );
						await exited.ConfigureAwait( false );
					}
				} catch ( Exception exception ) when (
					exception is InvalidOperationException or Win32Exception or NotSupportedException or AggregateException
				) {
					// The editor may have exited or a descendant may have resisted termination.
					// Preserve cancellation in either case.
				}
				throw;
			}
			if ( 0 != process.ExitCode ) {
				throw new IOException( $"editor exited with status {process.ExitCode}" );
			}
			await using var source = new FileStream(
				path,
				FileMode.Open,
				FileAccess.Read,
				FileShare.Read,
				65536,
				FileOptions.Asynchronous | FileOptions.SequentialScan
			);
			var document = await ComparisonDocumentReader.ReadAsync( source, cancellationToken ).ConfigureAwait( false );
			return document.Lines;
		} finally {
			await CleanUpWorkspaceAsync( workspace ).ConfigureAwait( false );
		}
	}

	private static TemporaryWorkspace CreateWorkspace( CancellationToken cancellationToken ) {
		try {
			return TemporaryWorkspace.Create( directoryTemplate: "sdiff.XXXXXXXX", cancellationToken: cancellationToken );
		} catch ( ArgumentException exception ) when ( "parentDirectory" == exception.ParamName ) {
			// A missing host temporary directory is an operational failure.
			throw new IOException( $"cannot create editor workspace in '{System.IO.Path.GetTempPath()}'", exception );
		}
	}

	private static async ValueTask CleanUpWorkspaceAsync( TemporaryWorkspace workspace ) {
		try {
			workspace.Dispose();
			return;
		} catch ( IOException ) {
			// Disposal runs once. The editor may have left backups, swap files or open handles.
		}
		const int initialDelayMilliseconds = 10;
		const int maximumRetries = 6;
		for ( var retry = 0; ; retry++ ) {
			try {
				Directory.Delete( workspace.RootPath, recursive: true );
			} catch ( Exception exception ) when ( Command.IsOperationalException( exception ) ) {
				if ( !IsRetryableDeleteError( exception ) ) {
					return;
				}
			}
			// Windows can also report success while deletion is still pending on an open handle.
			if ( !OperatingSystem.IsWindows() || retry == maximumRetries || !Directory.Exists( workspace.RootPath ) ) {
				return;
			}
			await Task.Delay( initialDelayMilliseconds << retry, CancellationToken.None ).ConfigureAwait( false );
		}
	}

	private static bool IsRetryableDeleteError( Exception exception ) {
		const int accessDenied = 5;
		const int sharingViolation = 32;
		const int lockViolation = 33;
		const int directoryNotEmpty = 145;
		return exception is IOException or UnauthorizedAccessException
			&& ( exception.HResult & 0xFFFF ) is accessDenied or sharingViolation or lockViolation or directoryNotEmpty;
	}

	private static async Task WriteLinesAsync(
		string path,
		IReadOnlyList<ComparisonLine> lines,
		CancellationToken cancellationToken
	) {
		await using var stream = new FileStream(
			path,
			FileMode.Open,
			FileAccess.Write,
			FileShare.None,
			65536,
			FileOptions.Asynchronous | FileOptions.SequentialScan
		);
		await using var writer = new StreamWriter( stream, new UTF8Encoding( false ), 65536, leaveOpen: false ) {
			NewLine = Environment.NewLine
		};
		foreach ( var line in lines ) {
			cancellationToken.ThrowIfCancellationRequested();
			var content = line.Content;
			if ( line.HasLineTerminator
				&& writer.NewLine.StartsWith( '\r' )
				&& content.EndsWith( '\r' ) ) {
				content = content[..^1];
			}
			await writer.WriteAsync( content.AsMemory(), cancellationToken ).ConfigureAwait( false );
			if ( line.HasLineTerminator ) {
				await writer.WriteLineAsync( ReadOnlyMemory<char>.Empty, cancellationToken ).ConfigureAwait( false );
			}
		}
		await writer.FlushAsync( cancellationToken ).ConfigureAwait( false );
	}

	private static IReadOnlyList<string> SplitCommandLine( string commandLine ) {
		var arguments = new List<string>();
		var builder = new StringBuilder();
		char quote = '\0';
		for ( var index = 0; index < commandLine.Length; index++ ) {
			var character = commandLine[index];
			if ( '\0' != quote ) {
				if ( character == quote ) {
					quote = '\0';
					continue;
				}
				if ( '\'' != quote
					&& '\\' == character
					&& index + 1 < commandLine.Length
					&& commandLine[index + 1] is '"' or '\\' ) {
					builder.Append( commandLine[++index] );
					continue;
				}
				builder.Append( character );
				continue;
			}
			if ( character is '\'' or '"' ) {
				quote = character;
				continue;
			}
			if ( char.IsWhiteSpace( character ) ) {
				if ( 0 < builder.Length ) {
					arguments.Add( builder.ToString() );
					builder.Clear();
				}
				continue;
			}
			if ( '\\' == character && index + 1 < commandLine.Length ) {
				var next = commandLine[index + 1];
				if ( char.IsWhiteSpace( next ) || next is '\'' or '"' or '\\' ) {
					builder.Append( next );
					index++;
					continue;
				}
			}
			builder.Append( character );
		}
		if ( '\0' != quote ) {
			throw new IOException( "unterminated quote in editor command" );
		}
		if ( 0 < builder.Length ) {
			arguments.Add( builder.ToString() );
		}
		return arguments.AsReadOnly();
	}
}
