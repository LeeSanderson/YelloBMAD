using Xunit;
using Yello.Merge;

namespace Yello.Tests.Merge.Conformance;

internal static partial class MergeCases
{
    public static void A_change_anchored_on_a_character_the_replica_does_not_hold_is_refused_and_leaves_it_unchanged(ITextMergeStrategy strategy)
    {
        var author = strategy.CreateReplica(Network.IdOf(0));
        var builder = strategy.CreateReplica(Network.IdOf(1));
        var server = strategy.CreateReplica(Network.IdOf(2));
        var unseen = author.Insert(0, "ab");

        Network.Admit(builder, unseen);

        var anchored = builder.Insert(2, "c");
        var text = server.Text;
        var version = server.Version.Encoded.ToArray();

        Assert.Equal(StrictAdmission.MissingDependency, StrictAdmission.Admit(server, anchored));
        Assert.Equal(text, server.Text);
        Assert.Equal(version, server.Version.Encoded.ToArray());

        // The refusal is about order, not the change: once what it builds on is admitted, the same bytes are placeable.
        Assert.Equal(ChangeAdmission.Admitted, StrictAdmission.Admit(server, unseen));
        Assert.Equal(ChangeAdmission.Admitted, StrictAdmission.Admit(server, anchored));
        Assert.Equal("abc", server.Text);
    }

    public static void A_delete_of_characters_the_replica_does_not_hold_is_refused(ITextMergeStrategy strategy)
    {
        var author = strategy.CreateReplica(Network.IdOf(0));
        var builder = strategy.CreateReplica(Network.IdOf(1));
        var server = strategy.CreateReplica(Network.IdOf(2));

        Network.Admit(builder, author.Insert(0, "abc"));

        var delete = builder.Delete(1, 1);
        var version = server.Version.Encoded.ToArray();

        Assert.Equal(StrictAdmission.MissingDependency, StrictAdmission.Admit(server, delete));
        Assert.Equal(string.Empty, server.Text);
        Assert.Equal(version, server.Version.Encoded.ToArray());
    }

    public static void A_change_built_on_a_refused_change_is_refused_too(ITextMergeStrategy strategy)
    {
        var author = strategy.CreateReplica(Network.IdOf(0));
        var builder = strategy.CreateReplica(Network.IdOf(1));
        var server = strategy.CreateReplica(Network.IdOf(2));

        Network.Admit(builder, author.Insert(0, "x"));

        var first = builder.Insert(1, "y");
        var second = builder.Insert(2, "z");
        var version = server.Version.Encoded.ToArray();

        Assert.Equal(StrictAdmission.MissingDependency, StrictAdmission.Admit(server, first));
        Assert.Equal(StrictAdmission.MissingDependency, StrictAdmission.Admit(server, second));
        Assert.Equal(string.Empty, server.Text);
        Assert.Equal(version, server.Version.Encoded.ToArray());
    }

    public static void A_change_whose_identities_jump_beyond_the_allowance_is_refused(ITextMergeStrategy strategy)
    {
        var (sender, server) = SeededPair(strategy, "base");

        // Withdrawn inserts still advance the sender's identities, which is how an honest client jumps at all; one character
        // more than the allowance takes the next insert past it.
        sender.Withdraw(sender.Insert(4, new string('w', StrictAdmission.IdentityAllowance)).Id);

        var jump = sender.Insert(4, "!");
        var version = server.Version.Encoded.ToArray();

        Assert.Equal(StrictAdmission.ImplausibleIdentity, StrictAdmission.Admit(server, jump));
        Assert.Equal("base", server.Text);
        Assert.Equal(version, server.Version.Encoded.ToArray());
    }

    public static void A_change_whose_identities_advance_by_exactly_the_allowance_is_admitted(ITextMergeStrategy strategy)
    {
        var (sender, server) = SeededPair(strategy, "base");

        sender.Withdraw(sender.Insert(4, new string('w', StrictAdmission.IdentityAllowance - 1)).Id);

        Assert.Equal(ChangeAdmission.Admitted, StrictAdmission.Admit(server, sender.Insert(4, "!")));
        Assert.Equal("base!", server.Text);
        Assert.Equal(server.Text, sender.Text);
    }

    public static void Refused_changes_withdrawn_by_their_author_are_never_resurrected(ITextMergeStrategy strategy)
    {
        var author = strategy.CreateReplica(Network.IdOf(0));
        var sender = strategy.CreateReplica(Network.IdOf(1));
        var server = strategy.CreateReplica(Network.IdOf(2));
        var unseen = author.Insert(0, "u");

        Network.Admit(sender, unseen);

        var first = sender.Insert(1, "R");
        var second = sender.Insert(2, "S");

        Assert.Equal(StrictAdmission.MissingDependency, StrictAdmission.Admit(server, first));
        Assert.Equal(StrictAdmission.MissingDependency, StrictAdmission.Admit(server, second));

        sender.Withdraw(second.Id);
        sender.Withdraw(first.Id);

        Assert.Equal(ChangeAdmission.Admitted, StrictAdmission.Admit(server, unseen));

        // An echo of a withdrawn change is admitted as already settled and changes nothing.
        Assert.Equal(ChangeAdmission.Admitted, sender.Apply(first));
        Network.Exchange(sender, server);

        Assert.Equal("u", server.Text);
        Assert.Equal(server.Text, sender.Text);
    }

    public static void Apply_still_holds_a_change_until_what_it_builds_on_arrives(ITextMergeStrategy strategy)
    {
        var author = strategy.CreateReplica(Network.IdOf(0));
        var builder = strategy.CreateReplica(Network.IdOf(1));
        var receiver = strategy.CreateReplica(Network.IdOf(2));
        var unseen = author.Insert(0, "ab");

        Network.Admit(builder, unseen);

        var anchored = builder.Insert(2, "c");

        Network.Admit(receiver, anchored);
        Assert.Equal(string.Empty, receiver.Text);

        Network.Admit(receiver, unseen);
        Assert.Equal("abc", receiver.Text);
    }

    public static void A_waiting_own_change_can_be_withdrawn_and_stays_withdrawn(ITextMergeStrategy strategy)
    {
        var other = strategy.CreateReplica(Network.IdOf(1));
        var self = strategy.CreateReplica(Network.IdOf(0));
        var before = self.EncodeState().ToArray();
        var theirs = other.Insert(0, "t");

        Network.Admit(self, theirs);

        var mine = self.Insert(1, "m");

        // The same editor resumed from a state older than the other's change, then handed its own change back before the
        // change it builds on, as a resend after reconnection can: its own change is held, waiting.
        var resumed = Port.Admitted(strategy.LoadReplica(self.Id, before));

        Network.Admit(resumed, mine);
        Assert.Equal(string.Empty, resumed.Text);

        resumed.Withdraw(mine.Id);
        Network.Admit(resumed, theirs);

        Assert.Equal("t", resumed.Text);
        Assert.DoesNotContain(resumed.ChangesMissingFrom(other.Version), change => change.Id == mine.Id);

        var reloaded = Port.Admitted(strategy.LoadReplica(resumed.Id, resumed.EncodeState().Span));

        Network.Admit(reloaded, mine);
        Assert.Equal("t", reloaded.Text);
    }

    /// <summary>
    /// A sender and a server that both hold <paramref name="text"/>, typed by the sender.
    /// </summary>
    private static (ITextReplica Sender, ITextReplica Server) SeededPair(ITextMergeStrategy strategy, string text)
    {
        var sender = strategy.CreateReplica(Network.IdOf(0));
        var server = strategy.CreateReplica(Network.IdOf(1));

        Network.Admit(server, sender.Insert(0, text));

        return (sender, server);
    }
}
