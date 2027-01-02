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

extern alias Expressions;

namespace Icod.DiffUtils.Diff;

using Expressions::Icod.CommandFramework.RegularExpressions;
using Icod.CommandFramework.FileSystem.Traversal;
using Icod.DiffUtils.Shared.Lines;

/// <summary>Contains validated command options and compiled matching policies.</summary>
internal sealed class DiffOptions {
	/// <summary>Gets or sets the selected output style.</summary>
	public DiffOutputStyle OutputStyle { get; set; }
	/// <summary>Gets or sets the number of context lines.</summary>
	public int ContextLines { get; set; } = 3;
	/// <summary>Gets or sets whether identical files are reported.</summary>
	public bool ReportIdenticalFiles { get; set; }
	/// <summary>Gets or sets whether directories are traversed recursively.</summary>
	public bool Recursive { get; set; }
	/// <summary>Gets or sets whether symbolic links are compared as links.</summary>
	public bool NoDereference { get; set; }
	/// <summary>Gets or sets whether absent files on either side are treated as empty.</summary>
	public bool NewFile { get; set; }
	/// <summary>Gets or sets whether only an absent first file is treated as empty.</summary>
	public bool UnidirectionalNewFile { get; set; }
	/// <summary>Gets or sets whether directory entry names ignore case.</summary>
	public bool IgnoreFileNameCase { get; set; }
	/// <summary>Gets or sets whether all files are forced through the text difference engine.</summary>
	public bool TreatAsText { get; set; }
	/// <summary>Gets or sets whether changed groups consisting only of blank lines are ignored.</summary>
	public bool IgnoreBlankLines { get; set; }
	/// <summary>Gets or sets whether tabs are expanded in output.</summary>
	public bool ExpandTabs { get; set; }
	/// <summary>Gets or sets whether an initial tab is emitted before normal/context line prefixes.</summary>
	public bool InitialTab { get; set; }
	/// <summary>Gets or sets whether whitespace before empty output lines is suppressed.</summary>
	public bool SuppressBlankEmpty { get; set; }
	/// <summary>Gets or sets the tab-stop width.</summary>
	public int TabSize { get; set; } = 8;
	/// <summary>Gets or sets the side-by-side total width.</summary>
	public int Width { get; set; } = 130;
	/// <summary>Gets or sets whether common side-by-side lines show only the left column.</summary>
	public bool LeftColumn { get; set; }
	/// <summary>Gets or sets whether common side-by-side lines are omitted.</summary>
	public bool SuppressCommonLines { get; set; }
	/// <summary>Gets or sets the preprocessor symbol used by ifdef output.</summary>
	public string? IfDefName { get; set; }
	/// <summary>Gets or sets the first fixed comparison source used by <c>--from-file</c>.</summary>
	public string? FromFile { get; set; }
	/// <summary>Gets or sets the second fixed comparison source used by <c>--to-file</c>.</summary>
	public string? ToFile { get; set; }
	/// <summary>Gets or sets the inclusive starting name for the top level of each directory pair.</summary>
	public string? StartingFile { get; set; }
	/// <summary>Gets the repeated alternate header labels.</summary>
	public List<string> Labels { get; } = new();
	/// <summary>Gets the parsed patterns for individual directory entries.</summary>
	public List<PathnamePattern> ExcludePatterns { get; } = new();
	/// <summary>Gets the compiled line patterns used by <c>-I</c>.</summary>
	public List<ICompiledRegularExpression> IgnoredLinePatterns { get; } = new();
	/// <summary>Gets or sets the function-context expression.</summary>
	public ICompiledRegularExpression? FunctionExpression { get; set; }
	/// <summary>Gets or sets whether the built-in C-function context matcher is enabled.</summary>
	public bool ShowCFunction { get; set; }
	/// <summary>Gets or sets the line normalization policy.</summary>
	public LineComparisonPolicy ComparisonPolicy { get; set; } = new();

	/// <summary>Parses an exclusion with the file-name case policy in effect at this option.</summary>
	public void AddExclusion( string pattern ) {
		// Exclusions apply to base names. Pathname matching could otherwise discard a trailing separator or "./".
		if ( 0 == pattern.Length || pattern.AsSpan().ContainsAny(
			System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar, '\0'
		) ) {
			return;
		}
		this.ExcludePatterns.Add( PathnamePattern.Parse( pattern, new PathnamePatternOptions {
			CaseSensitivity = this.IgnoreFileNameCase ? PathCaseSensitivity.Insensitive : PathCaseSensitivity.Sensitive,
			LeadingPeriodPolicy = LeadingPeriodPolicy.WildcardMayMatch
		} ) );
	}
}
