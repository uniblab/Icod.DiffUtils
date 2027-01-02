# Side-by-side layout

Both `diff -y` and `sdiff` call `SideBySideLayout.FormatRow`. DiffUtils calculates
the field widths, gutter and right-column offset. With tabs preserved, the
right column starts at a tab stop. With `-t`, each field can use all the
available space. A tiny width can leave room only for the gutter.

CommandFramework supplies `UnicodeDisplayWidthProvider`, `DisplayColumnState`
and `TabStopSet`. Measure and clip by Unicode scalar value. A negative provider
width counts as zero. Backspace stops at the field origin, and a carriage
return in the right field restores its left margin. The input and printed
columns can differ after clipping, so the formatter tracks both until a
backspace or carriage return brings the cursor back into view.

`BuildRows(EditScript)` projects the text available in the operations. The
commands retain both source documents for original spelling and line endings.
Comparison rules such as `-E` and the text selected for an interactive merge
are independent of display clipping and tab expansion.
