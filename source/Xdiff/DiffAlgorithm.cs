// Copyright (C) 2026 Yi Jin
// SPDX-License-Identifier: LGPL-2.1-or-later
// See LICENSE for license terms and the disclaimer of warranty.

namespace Xdiff;

/// <summary>
/// Selects the diff algorithm used to compute the edit script between two buffers.
/// </summary>
/// <remarks>
/// Only <see cref="Minimal"/> guarantees a shortest edit script. Other algorithms
/// use heuristics or anchors that can trade edit count for speed or readability.
/// </remarks>
public enum DiffAlgorithm
{
    /// <summary>
    /// Default Myers O(ND) algorithm with forward/backward snake heuristics
    /// (<c>XDL_SNAKE_CNT=20</c>, <c>XDL_K_HEUR=4</c>). Fast on typical inputs;
    /// may produce slightly non-minimal output on adversarial cases.
    /// </summary>
    Myers,

    /// <summary>
    /// Myers O(ND) with the heuristic short-circuits disabled (<c>need_min=true</c>).
    /// Keeps frequent matching lines that standalone xdiff may discard during
    /// preparation. This guarantees a minimum-length script at a possible cost in time.
    /// </summary>
    Minimal,

    /// <summary>
    /// Patience diff: anchors the script on unique common lines (longest increasing
    /// subsequence) and recurses into the gaps. Produces more human-readable output
    /// on reorderings. Deeply nested gaps fall back to Myers to bound recursion.
    /// </summary>
    Patience,

    /// <summary>
    /// Histogram diff: like patience but uses the most-common rare line as the
    /// anchor and falls back to Myers on degenerate regions. Robust against
    /// duplicated lines that confuse patience. Skips the trim/cleanup pre-pass.
    /// </summary>
    Histogram,
}
