using ProPair.Domain.Common;
using ProPair.Domain.Pairing.Advice;

namespace ProPair.Domain.Pairing.Records;

/// <summary>What one of the app's strategies would have picked at a recorded step.</summary>
/// <param name="Pick">Its first option.</param>
/// <param name="Top">All options it finds equally good, the first one included (more than one = tied).</param>
public sealed record StrategyPick(AdviceMode Mode, IReadOnlyList<PlayerId> Pick, IReadOnlyList<IReadOnlyList<PlayerId>> Top);

/// <summary>One step of a recorded pairing, as <see cref="PairingRecord.Own"/> decided it.</summary>
/// <param name="Pick">The defender, the two attackers, or – in the choice step – the attacker of the other team it takes.</param>
/// <param name="OpponentPick">The same from the other team (in the choice step: the own attacker it takes).</param>
/// <param name="Strategies">On the own matrix, not knowing the opponent's – like the hints of the practice pairing.</param>
public sealed record RecordedDecision(int Round, PairingStep Step, IReadOnlyList<PlayerId> Pick,
    IReadOnlyList<PlayerId> OpponentPick, IReadOnlyList<StrategyPick> Strategies);
