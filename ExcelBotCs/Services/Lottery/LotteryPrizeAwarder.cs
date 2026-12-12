using System.Collections.Concurrent;
using ExcelBotCs.Database.Interfaces;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Services.Discord.Interfaces;
using ExcelBotCs.Services.Lottery.Interfaces;
using ExcelBotCs.Utilities;

namespace ExcelBotCs.Services.Lottery;

public class LotteryPrizeAwarder : ILotteryPrizeAwarder
{
    private readonly ILogger<LotteryPrizeAwarder> _logger;
    private readonly IDiscordMessageService _messages;
    private readonly ILotteryPrizePoolRepository _prizes;
    private readonly TimeProvider _time;
    private readonly ILotteryWinnerRepository _winners;

    // A draw that resumes after an interruption runs the award again; the shared-win notice is posted once per round
    // and set of winners. Process memory is enough: a restart in the middle of a draw is rare and only repeats it once.
    private readonly ConcurrentDictionary<string, bool> _sharedWinNotices = new();

    public LotteryPrizeAwarder(ILotteryPrizePoolRepository prizes, ILotteryWinnerRepository winners,
        IDiscordMessageService messages, TimeProvider time, ILogger<LotteryPrizeAwarder> logger)
    {
        _prizes = prizes;
        _winners = winners;
        _messages = messages;
        _time = time;
        _logger = logger;
    }

    public async Task<IReadOnlyList<string>> PreviewItemsAsync(int winnerCount,
        CancellationToken cancellationToken = default)
    {
        return winnerCount == 1 ? await LotteryPrizePoolNames.InPoolAsync(_prizes) : [];
    }

    public async Task AwardPoolToWinnerAsync(LotteryRoundKey roundKey, ulong? actorDiscordId,
        CancellationToken cancellationToken = default)
    {
        var winners = await _winners.GetByRoundKeyAsync(roundKey);
        if (winners.Count == 0) return;

        var pool = await _prizes.GetInPoolAsync();

        if (winners.Count > 1)
        {
            // An item is indivisible, so a shared win cannot split the pool; an admin decides who gets what.
            var noticeKey = $"{roundKey}:{string.Join(',', winners.Select(winner => winner.Id).Order())}";
            if (pool.Count > 0 && _sharedWinNotices.TryAdd(noticeKey, true))
                await LotteryAuditNotice.PostAsync(_messages, _logger,
                    $"Lottery round {roundKey} has {winners.Count} winners, so the {pool.Count} prize item(s) in the " +
                    "pool stay there. Assign them on the admin page under Pot & payouts.");
            return;
        }

        var winner = winners[0];
        if (winner.DiscordId is not { } winnerDiscordId) return;

        var awardedAt = _time.GetUtcNow().UtcDateTime;
        foreach (var prize in pool)
            await _prizes.TryAwardAsync(prize.Id, winnerDiscordId, winner.DisplayName, roundKey, actorDiscordId,
                awardedAt);

        // List everything this round awarded to the winner, including items an interrupted attempt claimed but did
        // not get to write onto the winner row. Adding a name is idempotent.
        var awarded = await _prizes.GetByAwardedRoundKeyAsync(roundKey);
        foreach (var prize in awarded.Where(prize => prize.AwardedToDiscordId == winnerDiscordId))
            await _winners.TryAddPrizeItemAsync(winner.Id, roundKey, prize.Name);

        if (awarded.Count > 0)
            _logger.LogInformation("Lottery round {RoundKey} awarded {Count} prize item(s) to {Winner}", roundKey,
                awarded.Count, winner.DisplayName);
    }

    public async Task<long> ReturnRoundPrizesAsync(LotteryRoundKey roundKey, CancellationToken cancellationToken = default)
    {
        var awarded = await _prizes.GetByAwardedRoundKeyAsync(roundKey);
        if (awarded.Count == 0) return 0;

        long returned = 0;
        foreach (var byWinner in awarded.Where(prize => prize.AwardedToDiscordId is not null)
                     .GroupBy(prize => prize.AwardedToDiscordId!.Value))
            returned += await _prizes.ReturnToPoolAsync(byWinner.Select(prize => prize.Id), byWinner.Key);

        await _winners.RemovePrizeItemsAsync(roundKey, awarded.Select(prize => prize.Name).ToList());

        _logger.LogInformation("Lottery round {RoundKey} returned {Count} prize item(s) to the pool", roundKey,
            returned);
        return returned;
    }
}
