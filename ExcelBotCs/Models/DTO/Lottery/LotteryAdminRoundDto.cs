using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Utilities;

namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>One round as the admin page reads it: the drawn result, the failure detail and the pot movement.</summary>
public sealed record LotteryAdminRoundDto(
    LotteryRoundKey RoundKey,
    LotteryRoundStatus Status,
    DateTime ScheduledAt,
    DateTime? RunAt,
    int? WinningNumber,
    long? PotBefore,
    long? PotAfter,
    LotteryFailedStep? FailedStep,
    int Attempts,
    DateTime? NextRetryAt,
    string? LastError,
    string? AnnouncementMessageId);
