using ExcelBotCs.Models.DTO.Lottery;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Services.Lottery.Records;
using static ExcelBotCs.Mappers.Lottery.LotteryDiscordIdMapper;

namespace ExcelBotCs.Mappers.Lottery;

/// <summary>The pot ledger and pot correction DTOs (spec §5.4, §8).</summary>
public static class LotteryPotMappingExtensions
{
    public static LotteryLedgerEntryDto ToLedgerEntryDto(this LotteryPotLedgerEntry entry)
    {
        return new LotteryLedgerEntryDto(
            entry.Id,
            entry.RoundKey,
            entry.Type,
            entry.CustomType,
            entry.Amount,
            entry.Reason,
            DiscordId(entry.ActorDiscordId),
            entry.BalanceAfter,
            entry.IdempotencyKey,
            entry.DateCreated);
    }

    public static LotteryPotCorrectionInput ToPotCorrectionInput(this PotCorrectionRequest request)
    {
        return new LotteryPotCorrectionInput(request.Amount, request.Direction, request.Type, request.CustomType,
            request.Reason, request.IdempotencyKey);
    }
}
