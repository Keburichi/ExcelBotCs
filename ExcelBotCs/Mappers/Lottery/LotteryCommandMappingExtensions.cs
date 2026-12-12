using ExcelBotCs.Models.DTO.Lottery;
using ExcelBotCs.Services.Lottery.Records;

namespace ExcelBotCs.Mappers.Lottery;

/// <summary>The per-field errors every rejected admin command answers with.</summary>
public static class LotteryCommandMappingExtensions
{
    public static IReadOnlyList<LotteryFieldErrorDto> ToFieldErrors<T>(this LotteryCommandResult<T> result)
    {
        return result.Errors.Select(error => new LotteryFieldErrorDto(error.Field, error.Message)).ToList();
    }
}
