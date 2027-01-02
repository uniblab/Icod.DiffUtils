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

using System.Text;
using Icod.CommandFramework.Diagnostics;

/// <summary>Writes an entire comparison to one destination when a line contains opaque bytes.</summary>
internal sealed class ComparisonOutput : TextWriter {
	private readonly TextWriter text;
	private readonly Stream? bytes;

	private ComparisonOutput( CommandContext context ) {
		this.text = context.StandardOutput;
		this.bytes = context.StandardOutputStream;
		if ( null == this.bytes && this.text is StreamWriter writer && writer.Encoding.CodePage == Encoding.UTF8.CodePage ) {
			this.bytes = writer.BaseStream;
		}
		this.NewLine = this.text.NewLine;
	}

	public override Encoding Encoding => Encoding.UTF8;

	internal static async ValueTask<TextWriter> CreateAsync( CommandContext context ) {
		// The text writer may have buffered directory diagnostics or earlier comparisons.
		await context.StandardOutput.FlushAsync( context.CancellationToken ).ConfigureAwait( false );
		return new ComparisonOutput( context );
	}

	public override Task WriteAsync( ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default ) {
		cancellationToken.ThrowIfCancellationRequested();
		if ( null != this.bytes ) {
			return ComparisonUtf8.WriteAsync( this.bytes, buffer, cancellationToken );
		}
		// A text-only caller can display the decoded line but cannot transport arbitrary bytes.
		if ( this.text == TextWriter.Null || !buffer.Span.ContainsAnyInRange( '\udc80', '\udcff' ) ) {
			return this.text.WriteAsync( buffer, cancellationToken );
		}
		return this.text.WriteAsync( ComparisonUtf8.Display( buffer.Span ).AsMemory(), cancellationToken );
	}

	public override async Task WriteLineAsync( ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default ) {
		if ( !buffer.IsEmpty ) {
			await this.WriteAsync( buffer, cancellationToken ).ConfigureAwait( false );
		}
		await this.WriteAsync( this.NewLine.AsMemory(), cancellationToken ).ConfigureAwait( false );
	}
}
