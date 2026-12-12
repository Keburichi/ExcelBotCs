namespace ExcelBotCs.Modules.Lottery;

/// <summary>
///     A winner row of a voided attempt, kept on its round. A void takes the row out of the live winners, so it no
///     longer shows in the history, the last five or the payouts, but the spec keeps winners indefinitely: the row —
///     with its prize items, payout status, actor and note — stays in the round's audit trail.
/// </summary>
public class LotteryVoidedWinner
{
    /// <summary>The attempt the winner belonged to (see <see cref="LotteryRound.Attempt" />).</summary>
    public int Attempt { get; set; }

    public LotteryWinner Winner { get; set; } = new();
}
