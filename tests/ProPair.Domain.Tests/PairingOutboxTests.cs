using ProPair.Domain.Pairing;

namespace ProPair.Domain.Tests;

public class PairingOutboxTests
{
    private static string[] Moves(params string[] moves) => moves;

    [Fact]
    public void Own_saves_build_on_each_other()
    {
        var outbox = new PairingOutbox<string>();
        outbox.Seen(3);
        outbox.Enter(Moves("d"), false);
        var first = outbox.Next()!;
        outbox.Enter(Moves("d", "a"), false); // entered while the first save is under way
        outbox.Confirmed(4);

        var second = outbox.Next()!;
        outbox.Confirmed(5);

        Assert.Equal(3, first.BasedOn);
        Assert.Equal(4, second.BasedOn);
        Assert.Equal(Moves("d", "a"), second.Moves);
        Assert.False(outbox.HasUnsent);
        Assert.Null(outbox.Next());
        Assert.Equal(5, outbox.Revision);
    }

    [Fact]
    public void A_save_without_an_answer_goes_again_as_it_was_before_anything_newer()
    {
        var outbox = new PairingOutbox<string>();
        outbox.Enter(Moves("d"), false);
        var lost = outbox.Next()!;
        outbox.Enter(Moves("d", "a"), false);

        // the app was closed meanwhile
        var reopened = new PairingOutbox<string>(outbox.State);
        reopened.Seen(1); // the server holds the first list by now
        var again = reopened.Next()!;
        reopened.Confirmed(1);
        var newer = reopened.Next()!;

        Assert.Equal(lost.Moves, again.Moves);
        Assert.Equal(0, again.BasedOn); // what it was built on – seeing the stored pairing does not change that
        Assert.Equal(1, newer.BasedOn);
        Assert.Equal(Moves("d", "a"), newer.Moves);
    }

    [Fact]
    public void A_save_the_server_did_not_take_is_followed_by_the_newest_list()
    {
        var outbox = new PairingOutbox<string>();
        outbox.Enter(Moves("d"), false);
        outbox.Next();
        outbox.Enter(Moves("d", "a"), false);
        outbox.NotTaken();

        Assert.Equal(Moves("d", "a"), outbox.Next()!.Moves);
    }

    [Fact]
    public void After_a_refusal_nothing_is_sent_without_a_choice()
    {
        var outbox = Refused();

        outbox.Enter(Moves("d", "a"), false);

        Assert.True(outbox.IsRefused);
        Assert.True(outbox.HasUnsent);
        Assert.Null(outbox.Next());
    }

    [Fact]
    public void Overwriting_sends_our_newest_list_on_top_of_theirs()
    {
        var outbox = Refused();

        outbox.Overwrite(7);
        var save = outbox.Next()!;

        Assert.Equal(7, save.BasedOn);
        Assert.Equal(Moves("d"), save.Moves);

        outbox.Refused(); // changed once more: asked again
        Assert.Null(outbox.Next());
    }

    [Fact]
    public void Taking_their_pairing_drops_our_moves()
    {
        var outbox = Refused();

        outbox.Drop(7);

        Assert.False(outbox.HasUnsent);
        Assert.False(outbox.IsRefused);
        Assert.Equal(7, outbox.Revision);
    }

    [Fact]
    public void Recommendations_shown_meanwhile_go_along_with_the_waiting_list()
    {
        var outbox = new PairingOutbox<string>();
        outbox.NoteHintsShown(); // nothing waits: nothing to add
        Assert.False(outbox.HasUnsent);

        outbox.Enter(Moves("d"), false);
        outbox.Next();
        outbox.NoteHintsShown();
        outbox.Confirmed(1);

        Assert.True(outbox.Next()!.HintsShown);
    }

    private static PairingOutbox<string> Refused()
    {
        var outbox = new PairingOutbox<string>();
        outbox.Enter(Moves("d"), false);
        outbox.Next();
        outbox.Refused();
        return outbox;
    }
}
