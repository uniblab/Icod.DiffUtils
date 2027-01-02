/*
	Icod.DiffUtils
	Filter changed lines in diff and sdiff.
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

extern alias Expressions;

namespace Icod.DiffUtils;

using Expressions::Icod.CommandFramework.RegularExpressions;
using Icod.DiffUtils.Shared.Edits;
using Icod.DiffUtils.Shared.Lines;

/// <summary>Applies the same blank-line and GNU BRE rules in diff and sdiff.</summary>
/// <remarks>Compiled into both commands so the Shared library has no Expressions dependency.</remarks>
internal static class LineFilter {
	internal static bool IsIgnored(
		DifferenceBlock difference,
		bool ignoreBlankLines,
		LineComparisonPolicy policy,
		IReadOnlyList<ICompiledRegularExpression> patterns,
		CancellationToken cancellationToken
	) {
		if ( !ignoreBlankLines && 0 == patterns.Count ) {
			return false;
		}
		var changed = false;
		foreach ( var operation in difference.Operations ) {
			cancellationToken.ThrowIfCancellationRequested();
			if ( EditOperationKind.Equal == operation.Kind ) {
				continue;
			}
			changed = true;
			var line = operation.Line;
			if ( ignoreBlankLines && LineNormalizer.IsBlank( line, policy ) ) {
				continue;
			}
			if ( 0 == patterns.Count ) {
				return false;
			}
			var value = line.SourceContent;
			if ( policy.StripTrailingCarriageReturn && value.EndsWith( '\r' ) ) {
				value = value[..^1];
			}
			// Encode a malformed line just once even with several -I patterns.
			var bytes = line.HasMalformedUtf8 ? ComparisonUtf8.Encode( value ) : default;
			var matched = false;
			foreach ( var pattern in patterns ) {
				if ( Matches( pattern, value, bytes, cancellationToken ) ) {
					matched = true;
					break;
				}
			}
			if ( !matched ) {
				return false;
			}
		}
		return changed;
	}

	internal static bool Matches(
		ICompiledRegularExpression expression,
		string value,
		ReadOnlyMemory<byte> originalBytes,
		CancellationToken cancellationToken
	) {
		// A string match would turn every opaque byte into U+FFFD. Preserve the original
		// bytes for these lines and keep the ordinary string path for well-formed input.
		if ( !originalBytes.IsEmpty ) {
			var match = expression.Match( originalBytes, cancellationToken: cancellationToken );
			return match.IsSuccess
				? match.IsMatch
				: throw new IOException( match.Diagnostic?.Message ?? "regular-expression matching failed" );
		}
		var result = expression.Match( value, cancellationToken: cancellationToken );
		return result.IsSuccess
			? result.IsMatch
			: throw new IOException( result.Diagnostic?.Message ?? "regular-expression matching failed" );
	}
}
