using ProPair.Domain.Common;
using ProPair.Domain.Preparations;
using ProPair.Domain.Tournaments;

namespace ProPair.Domain.Tests;

public class SlugTests
{
    [Theory]
    [InlineData("Germany", "germany")]
    [InlineData("  Team  Österreich! ", "team-osterreich")]
    [InlineData("Łódź & Straße / Ærø", "lodz-strasse-aero")]
    [InlineData("O'Brien's #1", "o-brien-s-1")]
    [InlineData("Команда", "team")]
    public void Names_become_readable_slugs(string name, string slug) => Assert.Equal(slug, Slug.From(name, "team"));

    [Fact]
    public void Long_names_are_cut_without_a_trailing_hyphen()
    {
        var slug = Slug.From(new string('a', 59) + " bbbb", "x");

        Assert.Equal(new string('a', 59), slug);
    }

    [Theory]
    [InlineData("ETC", 2027, "etc-2027")]
    [InlineData("ETC 2027", 2027, "etc-2027")]
    [InlineData("ETC 2026 (Demo)", 2026, "etc-2026-demo")]
    public void Tournament_slug_is_name_plus_year(string name, int year, string slug) =>
        Assert.Equal(slug, NewTournament(name, new DateOnly(year, 7, 1)).WantedSlug);

    [Fact]
    public void Tournament_without_date_uses_the_name() => Assert.Equal("cup", NewTournament("Cup", null).WantedSlug);

    [Fact]
    public void Teams_get_unique_slugs_and_keep_them_when_others_join()
    {
        var tournament = NewTournament("Cup", null, "Red Dragons", "Red-Dragons");

        tournament.Update("Cup", null, null, true,
            [new Lineup("Red Dragons", []), new Lineup("Red-Dragons", []), new Lineup("RED dragons", [])], DateTimeOffset.UnixEpoch);

        Assert.Equal(["red-dragons", "red-dragons-2", "red-dragons-3"], tournament.Participants.Select(p => p.Slug));
    }

    [Fact]
    public void A_new_slug_keeps_the_old_one_for_redirects()
    {
        var tournament = NewTournament("Cup", null);
        tournament.AssignSlug("cup");
        tournament.AssignSlug("cup-2027");

        Assert.Equal("cup-2027", tournament.Slug);
        Assert.Equal(["cup"], tournament.PreviousSlugs);

        tournament.AssignSlug("cup"); // renamed back
        Assert.Equal(["cup-2027"], tournament.PreviousSlugs);
        Assert.Throws<DomainException>(() => tournament.AssignSlug("Not a slug"));
    }

    [Fact]
    public void New_tokens_are_ten_characters_of_crockford_base32()
    {
        var tokens = Enumerable.Range(0, 200).Select(_ => ShareToken.New().Value).ToList();

        Assert.All(tokens, t => Assert.Matches("^[0-9a-hjkmnp-tv-z]{10}$", t));
        Assert.Equal(tokens.Count, tokens.Distinct().Count());
    }

    private static Tournament NewTournament(string name, DateOnly? start, params string[] teams) =>
        new(TournamentId.New(), "x", name, "t9a", null, start,
            teams.Select(t => new Participant(ParticipantId.New(), t, [])));
}
