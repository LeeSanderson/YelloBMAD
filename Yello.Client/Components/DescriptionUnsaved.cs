using System.Text;
using Yello.Merge;

namespace Yello.Client.Components;

/// <summary>
/// Splits a replica's text into what the server holds and the person's own text it never admitted.
/// </summary>
/// <remarks>
/// <para>
/// <b>Only the person's own words are kept</b> when access ends or the Role drops: another person's text in the same field
/// belongs to the Space, and showing it after the Space is gone would disclose it.
/// </para>
/// <para>
/// <b>Worked out on a copy</b>, withdrawing the unadmitted changes latest first. Each withdrawal is one contiguous change,
/// so the span between the common prefix and suffix of the text before and after it is exactly what that change wrote; a
/// character the person typed and later deleted is not in the final text and is never kept.
/// </para>
/// </remarks>
internal static class DescriptionUnsaved
{
    /// <summary>
    /// The text without the person's unadmitted changes, and the person's own characters that only those changes wrote.
    /// </summary>
    /// <param name="merge">The merge, which loads the copy.</param>
    /// <param name="replica">The person's replica.</param>
    /// <param name="unadmitted">The changes the server has not admitted, oldest first.</param>
    /// <returns>The text without them, and the person's own unsent text.</returns>
    internal static (string Admitted, string Own) Split(ITextMergeStrategy merge, ITextReplica replica, IReadOnlyList<TextChange> unadmitted)
    {
        var final = replica.Text;

        if (unadmitted.Count == 0 || merge.LoadReplica(replica.Id, replica.EncodeState().Span) is not { Admission: ChangeAdmission.Admitted, Value: { } copy })
        {
            return (final, string.Empty);
        }

        // For each character of the text as the walk has it, where it sits in the final text, or -1 for one a withdrawal put
        // back.
        var at = Enumerable.Range(0, final.Length).ToList();
        var own = new bool[final.Length];
        var text = final;

        // Stops at a change another builds on: what is kept is what the changes withdrawn so far wrote.
        for (var change = unadmitted.Count - 1; change >= 0 && TryWithdraw(copy, unadmitted[change].Id); change--)
        {
            var before = copy.Text;
            var (prefix, suffix) = TextDiff.Span(text, before);
            var written = text.Length - prefix - suffix;
            var restored = before.Length - prefix - suffix;

            foreach (var index in at.Skip(prefix).Take(written).Where(index => index >= 0))
            {
                own[index] = true;
            }

            at = [.. at.Take(prefix), .. Enumerable.Repeat(-1, restored), .. at.Skip(prefix + written)];
            text = before;
        }

        var kept = new StringBuilder();

        for (var index = 0; index < final.Length; index++)
        {
            if (own[index])
            {
                kept.Append(final[index]);
            }
        }

        return (text, kept.ToString());
    }

    private static bool TryWithdraw(ITextReplica copy, ChangeId change)
    {
        try
        {
            copy.Withdraw(change);

            return true;
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            // Another change builds on it.
            return false;
        }
    }
}
