namespace ExcelBotCs.Modules.Lottery;

/// <summary>
///     A winner row of a voided attempt, kept on its round when an admin re-runs the date. The re-run replaces the
///     round's live winner rows, but the spec keeps winners indefinitely, so the old row — with its payout status,
///     actor and note — stays in the round's audit trail.
/// </summary>
public class LotteryVoidedWinner
{
    /// <summary>The attempt the winner belonged to (see <see cref="LotteryRound.Attempt" />).</summary>
    public int Attempt { get; set; }

    public LotteryWinner Winner { get; set; } = new();
}
