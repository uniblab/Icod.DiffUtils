/*
	Icod.DiffUtils.Shared
	Provides shared comparison and merge infrastructure for Icod.DiffUtils.
	Copyright (C) 2027  Timothy J. Bruce <uniblab@hotmail.com>
*/

/*
	This program is free software: you can redistribute it and/or modify
	it under the terms of the GNU Lesser General Public License as published by
	the Free Software Foundation, either version 3 of the License, or
	(at your option) any later version.

	This program is distributed in the hope that it will be useful,
	but WITHOUT ANY WARRANTY; without even the implied warranty of
	MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
	GNU Lesser General Public License for more details.

	You should have received a copy of the GNU Lesser General Public License
	along with this program.  If not, see <https://www.gnu.org/licenses/>.
*/

namespace Icod.DiffUtils.Shared.Lines;

using System.Buffers;
using System.Text;
using System.Text.Unicode;

/// <summary>Maps malformed bytes to unpaired low surrogates for internal line operations.</summary>
/// <remarks>
/// Valid UTF-8 cannot produce an unpaired surrogate. The UTF-16 decoder consumes complete
/// pairs first, so a supplementary scalar ending in DC80..DCFF always keeps its meaning.
/// </remarks>
internal static class ComparisonUtf8 {
	private const int EscapeBase = 0xdc00;

	internal static string DecodeMalformed( ReadOnlySpan<byte> source ) {
		// One UTF-16 code unit per source byte is an upper bound, including a truncated tail.
		var buffer = new char[source.Length];
		var length = 0;
		while ( !source.IsEmpty ) {
			var status = Utf8.ToUtf16(
				source, buffer.AsSpan( length ), out var read, out var written, replaceInvalidSequences: false
			);
			length += written;
			source = source[read..];
			if ( OperationStatus.Done == status ) {
				break;
			}
			if ( OperationStatus.InvalidData != status ) {
				throw new InvalidOperationException( "Insufficient space for a decoded line." );
			}
			buffer[length++] = (char)( EscapeBase + source[0] );
			source = source[1..];
		}
		return new string( buffer, 0, length );
	}

	// Only inspect the first UTF-16 code unit of a decoded scalar or an invalid sequence.
	internal static bool IsEscapedByte( char first ) => first is >= '\udc80' and <= '\udcff';

	internal static string Display( ReadOnlySpan<char> text ) => Encoding.UTF8.GetString( Encode( text ).Span );

	internal static ReadOnlyMemory<byte> Encode( ReadOnlySpan<char> text ) {
		// UTF-8 replacement fallback would use three bytes for each one-byte escape.
		var buffer = new byte[Encoding.UTF8.GetByteCount( text )];
		return buffer.AsMemory( 0, EncodeInto( text, buffer ) );
	}

	internal static async Task WriteAsync( Stream stream, ReadOnlyMemory<char> text, CancellationToken cancellationToken ) {
		if ( text.IsEmpty ) {
			return;
		}
		const int chunkSize = 16384;
		var buffer = ArrayPool<byte>.Shared.Rent( Encoding.UTF8.GetMaxByteCount( Math.Min( chunkSize, text.Length ) ) );
		try {
			while ( !text.IsEmpty ) {
				cancellationToken.ThrowIfCancellationRequested();
				var count = Math.Min( chunkSize, text.Length );
				if ( count < text.Length && char.IsHighSurrogate( text.Span[count - 1] ) ) {
					count--;
				}
				var written = EncodeInto( text.Span[..count], buffer );
				await stream.WriteAsync( buffer.AsMemory( 0, written ), cancellationToken ).ConfigureAwait( false );
				text = text[count..];
			}
		} finally {
			ArrayPool<byte>.Shared.Return( buffer );
		}
	}

	private static int EncodeInto( ReadOnlySpan<char> text, Span<byte> buffer ) {
		var length = 0;
		while ( !text.IsEmpty ) {
			var status = Utf8.FromUtf16(
				text, buffer[length..], out var read, out var written, replaceInvalidSequences: false
			);
			length += written;
			text = text[read..];
			if ( OperationStatus.Done == status ) {
				break;
			}
			if ( OperationStatus.InvalidData != status ) {
				throw new InvalidOperationException( "Insufficient space for an encoded line." );
			}
			if ( IsEscapedByte( text[0] ) ) {
				buffer[length++] = (byte)( text[0] - EscapeBase );
			} else {
				length += Rune.ReplacementChar.EncodeToUtf8( buffer[length..] );
			}
			text = text[1..];
		}
		return length;
	}
}
