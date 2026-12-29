// Copyright (C) 2026 Yi Jin
// SPDX-License-Identifier: LGPL-2.1-or-later
// See LICENSE for license terms and the disclaimer of warranty.

namespace Xdiff.Util;

internal static class OptionValidation
{
    private const WhitespaceMode Supported = WhitespaceMode.IgnoreAll | WhitespaceMode.IgnoreChanges |
        WhitespaceMode.IgnoreAtEol | WhitespaceMode.IgnoreCrAtEol;

    internal static void ValidateComparison(DiffAlgorithm algorithm, WhitespaceMode whitespace)
    {
        if (algorithm is < DiffAlgorithm.Myers or > DiffAlgorithm.Histogram)
        {
            ThrowInvalidOption(nameof(DiffOptions.Algorithm), algorithm);
        }

        if ((whitespace & ~Supported) != 0)
        {
            ThrowInvalidOption(nameof(DiffOptions.Whitespace), whitespace);
        }
    }

    internal static void ValidateMerge(MergeOptions options)
    {
        ValidateComparison(options.Algorithm, options.Whitespace);
        if (options.Level is < MergeLevel.Minimal or > MergeLevel.ZealousAlnum)
        {
            ThrowInvalidOption(nameof(MergeOptions.Level), options.Level);
        }

        if (options.Style is < MergeStyle.Merge or > MergeStyle.ZealousDiff3)
        {
            ThrowInvalidOption(nameof(MergeOptions.Style), options.Style);
        }

        if (options.Favor is < MergeFavor.Default or > MergeFavor.Union)
        {
            ThrowInvalidOption(nameof(MergeOptions.Favor), options.Favor);
        }
    }

    private static void ThrowInvalidOption(string property, object value)
        => throw new ArgumentOutOfRangeException(property, value, "Unsupported option value.");
}
