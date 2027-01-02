/*
	Icod.DiffUtils.SDiff.Tests
	Tests for the sdiff command implementation.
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

namespace Icod.DiffUtils.SDiff.Tests;

/// <summary>Acts as an external editor when the test assembly is launched directly.</summary>
internal static class TestEditor {
	public static async Task<int> Main( string[] args ) {
		if ( 3 != args.Length ) {
			return 64;
		}
		var action = args[0];
		var report = args[1];
		var path = args[2];
		var sharedAccess = UnixFileMode.None;
		if ( !OperatingSystem.IsWindows() ) {
			const UnixFileMode shared = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
				| UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;
			var directory = System.IO.Path.GetDirectoryName( path )!;
			sharedAccess = ( File.GetUnixFileMode( path ) | File.GetUnixFileMode( directory ) ) & shared;
		}
		File.Copy( path, report + ".initial" );
		if ( "in-place" != action ) {
			File.Move( path, path + "~" );
		}
		if ( "malformed" == action ) {
			await File.WriteAllBytesAsync( path, (byte[])[ 0xfe, .."edited\n"u8, 0xff ] );
		} else {
			await File.WriteAllTextAsync( path, "edited\nend" );
		}
		var sharing = "cancel-held" == action ? FileShare.Read : FileShare.None;
		using var handle = File.Open( path, FileMode.Open, FileAccess.Read, sharing );
		await File.WriteAllLinesAsync( report + ".tmp", new[] { path, sharedAccess.ToString() } );
		File.Move( report + ".tmp", report );
		if ( action is "cancel" or "cancel-held" ) {
			await Task.Delay( TimeSpan.FromMinutes( 1 ) );
			return 1;
		}
		return "fail" == action ? 7 : 0;
	}
}
