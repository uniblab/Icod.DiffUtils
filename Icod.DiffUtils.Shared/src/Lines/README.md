# Comparison line model

This directory contains the byte-preserving line-document model and normalization policy shared by line-oriented GNU Diffutils commands.

The reader splits at LF and records whether the last line was terminated.
`ComparisonLine.Content` exposes display text. The comparison engines use
`SourceContent` so malformed bytes remain distinct through normalization,
alignment and output. Valid lines need only their decoded string.

`ComparisonUtf8` represents an invalid byte `80` through `FF` internally as
an unpaired low surrogate `DC80` through `DCFF`. A valid supplementary scalar
can end with one of those code units. Always consume the whole pair first.
Display layout copies the original units and gives malformed bytes zero
columns. A real U+FFFD keeps its normal width.

`ComparisonOutput` switches the entire comparison to the borrowed byte
stream when a document contains malformed UTF-8. Flushing the text writer
first preserves ordering with earlier directory reports. A UTF-8
`StreamWriter` can also supply its underlying stream. With only a text
sink, the caller gets the display representation.
