namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>
///     The admin Overview payload (spec §5.9, §8: <c>GET /api/lottery/admin/status</c>). It carries everything the
///     page shows without a second round-trip: the status pill inputs, the pot and the needs-attention counts, the
///     latest and blocking rounds, the next run, the last settings change and the deployment ids that are
///     deliberately read-only. All Discord ids are strings because a snowflake does not survive a JavaScript number.
/// </summary>
public sealed record LotteryAdminStatus(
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
    LotteryAdminRound? LatestRound,
    LotteryAdminRound? PendingRound,
    DateTime? NextRunAtUtc,
    string? NextRoundKey,
    string? LastError,
    LotteryAdminDeployment Deployment,
    LotteryAdminSettingsChange? LastSettingsChange,
    IReadOnlyList<string> InvalidSettingsFields);
