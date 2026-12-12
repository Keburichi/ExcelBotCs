using ExcelBotCs.Utilities;

namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     The admin Overview payload (spec §5.9, §8: <c>GET /api/lottery/admin/status</c>). It carries everything the
///     page shows without a second round-trip: the status pill inputs, the pot and the needs-attention counts, the
///     latest and blocking rounds, the next run, the last settings change and the deployment ids that are
///     deliberately read-only. All Discord ids are strings because a snowflake does not survive a JavaScript number.
/// </summary>
public sealed record LotteryAdminStatusResponse(
    string AutomationStatus,
    string AutomationLabel,
    bool SchedulerEnabled,
    bool AutomationEnabled,
    bool DryRun,
    bool PauseAutomation,
    bool Degraded,
    bool Blocked,
    long Pot,
    int PendingPayouts,
    int PoolPrizes,
    int OptedIn,
    int EligibleReminders,
    bool RemindersEnabled,
    LotteryAdminRoundDto? LatestRound,
    LotteryAdminRoundDto? PendingRound,
    DateTime? NextRunAtUtc,
    LotteryRoundKey? NextRoundKey,
    string? LastError,
    LotteryAdminDeploymentDto Deployment,
    LotteryAdminSettingsChangeDto? LastSettingsChange,
    IReadOnlyList<string> InvalidSettingsFields);
