/*
	Icod.DiffUtils.Shared
	Provides shared comparison and merge infrastructure for Icod.DiffUtils.
	Copyright (C) 2026  Timothy J. Bruce <uniblab@hotmail.com>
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
using System.Text.Unicode;

/// <summary>Represents one logical input line while retaining whether it ended with a line-feed byte.</summary>
/// <param name="Content">The display text without the terminating line feed. Invalid UTF-8 is shown as U+FFFD.</param>
/// <param name="HasLineTerminator">Whether the source line ended with a line-feed byte.</param>
public sealed record ComparisonLine(
	string Content,
	bool HasLineTerminator
) {
	// Keep a single string per line. Only display access needs replacement characters.
	internal string SourceContent { get; private init; } = Content;
	internal bool HasMalformedUtf8 { get; private init; }

	internal ComparisonLine( ReadOnlySpan<byte> bytes, bool terminated )
		: this( string.Empty, terminated ) {
		this.HasMalformedUtf8 = !Utf8.IsValid( bytes );
		this.SourceContent = this.HasMalformedUtf8
			? ComparisonUtf8.DecodeMalformed( bytes )
			: Encoding.UTF8.GetString( bytes );
	}

	/// <summary>Gets the display text or replaces it, discarding any prior byte identity.</summary>
	public string Content {
		get => this.HasMalformedUtf8 ? ComparisonUtf8.Display( this.SourceContent ) : this.SourceContent;
		init {
			this.SourceContent = value;
			this.HasMalformedUtf8 = false;
		}
	}
}
