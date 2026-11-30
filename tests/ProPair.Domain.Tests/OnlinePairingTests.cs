using ProPair.Domain.Common;
using ProPair.Domain.Pairing;
using ProPair.Domain.Pairing.Online;

namespace ProPair.Domain.Tests;

public class OnlinePairingTests
{
    private readonly List<PlayerId> _host = Players(5);
    private readonly List<PlayerId> _guest = Players(5);

    private static List<PlayerId> Players(int n) => Enumerable.Range(0, n).Select(_ => PlayerId.New()).ToList();

    private OnlinePairing Start() => OnlinePairing.Start(TournamentId.New(), PreparationId.New(), ParticipantId.New(),
        ParticipantId.New(), _host, _guest);

    private static void Lock(OnlinePairing p, PairingSide side, params PlayerId[] players) =>
        p.LockIn(side, p.RunId, p.Moves.Count, players);

    [Fact]
    public void A_step_is_revealed_only_when_both_sides_locked_in()
    {
        var p = Start();

        Lock(p, PairingSide.Host, _host[0]);
        Assert.Empty(p.Moves);
        Assert.Empty(p.OptionsFor(PairingSide.Host).Players); // locked: nothing left to pick
        Assert.Equal(5, p.OptionsFor(PairingSide.Guest).Players.Count);

        Lock(p, PairingSide.Guest, _guest[1]);
        Assert.Equal(new DefendersMove(_host[0], _guest[1]), Assert.Single(p.Moves));
        Assert.Equal(new DefendersMove(_guest[1], _host[0]), Assert.Single(p.MovesFor(PairingSide.Guest)));
        Assert.Null(p.PickOf(PairingSide.Host));
        Assert.Null(p.PickOf(PairingSide.Guest));
    }

    [Fact]
    public void A_locked_pick_cannot_be_changed_but_may_arrive_twice()
    {
        var p = Start();
        Lock(p, PairingSide.Host, _host[0]);

        Lock(p, PairingSide.Host, _host[0]);
        Assert.Throws<DomainException>(() => Lock(p, PairingSide.Host, _host[1]));
        Assert.Equal(_host[0], Assert.Single(p.PickOf(PairingSide.Host)!));
    }

    [Fact]
    public void Each_side_picks_only_what_the_rules_allow_it()
    {
        var p = Start();
        Assert.Throws<DomainException>(() => Lock(p, PairingSide.Host, _guest[0])); // not our player
        Assert.Throws<DomainException>(() => Lock(p, PairingSide.Host, _host[0], _host[1]));
        Lock(p, PairingSide.Host, _host[0]);
        Lock(p, PairingSide.Guest, _guest[0]);

        var attackers = p.OptionsFor(PairingSide.Guest);
        Assert.Equal(2, attackers.Count);
        Assert.DoesNotContain(_guest[0], attackers.Players);
        Assert.Throws<DomainException>(() => Lock(p, PairingSide.Guest, _guest[1], _guest[1]));
        Assert.Throws<DomainException>(() => Lock(p, PairingSide.Guest, _guest[0], _guest[1]));
        Lock(p, PairingSide.Host, _host[1], _host[2]);
        Lock(p, PairingSide.Guest, _guest[1], _guest[2]);

        // choice: one of the other team's attackers
        Assert.Equal([_guest[1], _guest[2]], p.OptionsFor(PairingSide.Host).Players);
        Assert.Equal([_host[1], _host[2]], p.OptionsFor(PairingSide.Guest).Players);
        Lock(p, PairingSide.Guest, _host[2]);
        Lock(p, PairingSide.Host, _guest[1]);
        Assert.Equal(new ChoicesMove(_guest[1], _host[2]), p.Moves[2]);
    }

    [Fact]
    public void Plays_to_the_end_and_both_sides_see_the_same_games()
    {
        var p = Start();
        while (p.State.Step != PairingStep.Done)
            foreach (var side in new[] { PairingSide.Host, PairingSide.Guest })
            {
                var options = p.OptionsFor(side);
                Lock(p, side, options.Players.Take(options.Count).ToArray());
            }

        var guest = p.MovesFor(PairingSide.Guest)
            .Aggregate(PairingState.Start(_guest, _host), (s, m) => s.Apply(m));
        Assert.Equal(PairingStep.Done, guest.Step);
        Assert.Equal(p.State.Games.Select(g => (g.Own, g.Opponent)).Order(Comparer),
            guest.Games.Select(g => (Own: g.Opponent, Opponent: g.Own)).Order(Comparer));
        Assert.Empty(p.OptionsFor(PairingSide.Host).Players);
    }

    private static readonly Comparer<(PlayerId Own, PlayerId Opponent)> Comparer =
        Comparer<(PlayerId Own, PlayerId Opponent)>.Create((a, b) => a.Own.Value.CompareTo(b.Own.Value));

    [Fact]
    public void A_pick_made_before_a_restart_is_refused()
    {
        var p = Start();
        var run = p.RunId;
        p.Restart(_host, _guest);

        Assert.Throws<DomainException>(() => p.LockIn(PairingSide.Host, run, 0, [_host[0]]));
        Assert.Throws<DomainException>(() => p.LockIn(PairingSide.Host, p.RunId, 1, [_host[0]]));
    }

    [Fact]
    public void The_first_to_join_takes_the_seat_until_it_is_reset()
    {
        var p = Start();
        var user = UserId.New();
        var seat = p.Join(null, user);

        Assert.True(p.HoldsSeat(seat));
        Assert.Equal(seat, p.Join(seat, null));
        Assert.Equal(seat, p.Join(null, user)); // same user, other device
        Assert.Throws<DomainException>(() => p.Join(null, null));
        Assert.Throws<DomainException>(() => p.Join("guess", UserId.New()));

        var code = p.InviteCode;
        Lock(p, PairingSide.Guest, _guest[0]);
        p.ResetSeat();
        Assert.NotEqual(code, p.InviteCode);
        Assert.False(p.HoldsSeat(seat));
        Assert.Null(p.PickOf(PairingSide.Guest));
        Assert.NotEqual(seat, p.Join(null, null));
    }
}
