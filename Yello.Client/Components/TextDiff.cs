using Yello.Merge;

namespace Yello.Client.Components;

/// <summary>
/// Turns one edit of a text field into merge changes, and maps a caret through a change made under it.
/// </summary>
/// <remarks>
/// <b>The changed span is what lies between the common prefix and the common suffix</b> of the text before and after, so a
/// keystroke, a paste over a selection and an undo each become at most one delete and one insert, the insert split only
/// when it is very long. Neither boundary may fall between the halves of a surrogate pair: the merge refuses an index that
/// splits one, and a character is never half changed.
/// </remarks>
internal static class TextDiff
{
    /// <summary>
    /// The most scalars one insert carries. A paste longer than this travels as several inserts, each after the last, so no
    /// single change outgrows a batch and is refused for its size.
    /// </summary>
    internal const int MostScalarsPerInsert = 16_384;

    /// <summary>
    /// Applies the edit from <paramref name="before"/> to <paramref name="after"/> to the replica and adds its changes to
    /// <paramref name="changes"/>: a delete, then the inserted text as one insert or, when it is long, several chained ones.
    /// </summary>
    /// <remarks>
    /// Each change is added as soon as the replica has made it, so a delete the replica holds is never lost to an insert
    /// that throws after it: the replica's version already counts the delete, and the server must receive it.
    /// </remarks>
    /// <param name="replica">The local replica, holding <paramref name="before"/>.</param>
    /// <param name="before">The text the field held.</param>
    /// <param name="after">The text it holds now.</param>
    /// <param name="changes">Where the changes go.</param>
    internal static void Record(ITextReplica replica, string before, string after, List<TextChange> changes)
    {
        var (prefix, suffix) = Span(before, after);
        var removed = before.Length - prefix - suffix;
        var inserted = after.Length - prefix - suffix;

        if (removed > 0)
        {
            changes.Add(replica.Delete(prefix, removed));
        }

        var at = prefix;

        foreach (var piece in Pieces(after.AsSpan(prefix, inserted)))
        {
            changes.Add(replica.Insert(at, piece));
            at += piece.Length;
        }
    }

    /// <summary>
    /// Where a position in <paramref name="before"/> lands in <paramref name="after"/>: unchanged before the changed span,
    /// shifted by its growth after it, and at its end inside it.
    /// </summary>
    /// <param name="before">The text before the change.</param>
    /// <param name="after">The text after it.</param>
    /// <param name="position">A UTF-16 position in <paramref name="before"/>.</param>
    /// <returns>The position in <paramref name="after"/>.</returns>
    internal static int Map(string before, string after, int position)
    {
        var (prefix, suffix) = Span(before, after);

        if (position <= prefix)
        {
            return Math.Min(position, after.Length);
        }

        return position >= before.Length - suffix
            ? Math.Clamp(position + after.Length - before.Length, 0, after.Length)
            : after.Length - suffix;
    }

    /// <summary>
    /// The lengths of the common prefix and the common suffix, neither overlapping the other nor splitting a surrogate pair.
    /// </summary>
    internal static (int Prefix, int Suffix) Span(string before, string after)
    {
        var prefix = CommonPrefix(before, after);

        return (prefix, CommonSuffix(before, after, prefix));
    }

    private static int CommonPrefix(string before, string after)
    {
        var shorter = Math.Min(before.Length, after.Length);
        var prefix = 0;

        while (prefix < shorter && before[prefix] == after[prefix])
        {
            prefix++;
        }

        return prefix > 0 && (SplitsAPair(before, prefix) || SplitsAPair(after, prefix)) ? prefix - 1 : prefix;
    }

    private static int CommonSuffix(string before, string after, int prefix)
    {
        var room = Math.Min(before.Length, after.Length) - prefix;
        var suffix = 0;

        while (suffix < room && before[before.Length - 1 - suffix] == after[after.Length - 1 - suffix])
        {
            suffix++;
        }

        return suffix > 0 && (SplitsAPair(before, before.Length - suffix) || SplitsAPair(after, after.Length - suffix)) ? suffix - 1 : suffix;
    }

    /// <summary>
    /// The inserted text in pieces of at most <see cref="MostScalarsPerInsert"/> scalars, never splitting a surrogate pair;
    /// an unpaired surrogate is left in its piece for the replica to refuse.
    /// </summary>
    private static List<string> Pieces(ReadOnlySpan<char> text)
    {
        var pieces = new List<string>();
        var start = 0;

        while (start < text.Length)
        {
            var end = start;

            for (var scalars = 0; end < text.Length && scalars < MostScalarsPerInsert; scalars++)
            {
                _ = System.Text.Rune.DecodeFromUtf16(text[end..], out _, out var consumed);
                end += consumed;
            }

            pieces.Add(text[start..end].ToString());
            start = end;
        }

        return pieces;
    }

    private static bool SplitsAPair(string text, int index) =>
        index > 0 && index < text.Length && char.IsLowSurrogate(text[index]);
}
