using System.Reflection;
using ExcelBotCs.Database.Interfaces;
using ExcelBotCs.Models.Config;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Services.Discord.Interfaces;
using ExcelBotCs.Services.Lottery.Interfaces;
using ExcelBotCs.Services.Lottery.Records;
using ExcelBotCs.Utilities;
using Microsoft.Extensions.Options;

namespace ExcelBotCs.Services.Lottery;

/// <summary>
///     The single place that knows the lottery settings precedence (spec §7 "Precedence and validation"):
///     deployment config &gt; stored <c>lottery_settings</c> &gt; the defaults in
///     <see cref="LotterySettingsDefaults" />. Every later ticket reads settings through
///     <see cref="GetEffectiveAsync" /> instead of touching the repository, so a corrupted document can never reach
///     the scheduler.
/// </summary>
public class LotterySettingsService : ILotterySettingsService
{
    private readonly ILotterySettingsRepository _settingsRepository;
    private readonly ILotterySettingsHistoryRepository _historyRepository;
    private readonly IOptions<LotteryOptions> _options;
    private readonly IDiscordMessageService _messageService;
    private readonly TimeProvider _time;
    private readonly ILogger<LotterySettingsService> _logger;

    public LotterySettingsService(
        ILotterySettingsRepository settingsRepository,
        ILotterySettingsHistoryRepository historyRepository,
        IOptions<LotteryOptions> options,
        IDiscordMessageService messageService,
        TimeProvider time,
        ILogger<LotterySettingsService> logger)
    {
        _settingsRepository = settingsRepository;
        _historyRepository = historyRepository;
        _options = options;
        _messageService = messageService;
        _time = time;
        _logger = logger;
    }

    /// <summary>Concurrent admin saves are rare; this only bounds a pathological loop.</summary>
    private const int MaxSaveAttempts = 5;

    /// <summary>The audited fields, in declaration order; the history keys are their names ("RunTime").</summary>
    private static readonly PropertyInfo[] ValueProperties =
        typeof(LotterySettingsValues).GetProperties(BindingFlags.Public | BindingFlags.Instance);

    public async Task<LotteryEffectiveSettings> GetEffectiveAsync(CancellationToken cancellationToken = default)
    {
        return BuildEffective(await _settingsRepository.GetSingletonAsync());
    }

    public async Task<LotteryRoundKey?> GetLastDryRunRoundKeyAsync(CancellationToken cancellationToken = default)
    {
        return (await _settingsRepository.GetSingletonAsync())?.LastDryRunRoundKey;
    }

    public Task MarkDryRunRoundAsync(LotteryRoundKey roundKey, CancellationToken cancellationToken = default)
    {
        // A dry-run marker is scheduler bookkeeping, not an operational setting: it writes no history row and no audit
        // notice, and it never changes the effective settings.
        return _settingsRepository.SetLastDryRunRoundKeyAsync(roundKey);
    }

    public async Task<LotteryCommandResult<LotteryEffectiveSettings>> SaveAsync(LotterySettingsValues values,
        ulong? actorDiscordId, CancellationToken cancellationToken = default)
    {
        // A blank template means "use the default" (the admin form sends an empty field after a reset), so the
        // defaults are applied before validation: an empty field is never an invalid template.
        var request = WithTemplateDefaults(values);
        var errors = LotterySettingsValidator.Validate(request);
        if (errors.Count > 0) return LotteryCommand.Invalid(errors, "Some settings are invalid; nothing was saved.");

        var storedValues = LotterySettingsValidator.Normalize(request);

        // Optimistic concurrency on Version: two admins saving at once both read version N, only one write to N+1 can
        // match, and the other re-reads and recomputes its audit row against the winner's values.
        for (var attempt = 1;; attempt++)
        {
            var stored = await _settingsRepository.GetSingletonAsync();
            var before = BuildEffective(stored);

            // A save is a no-op when it would not change an effective value (so rewriting "tuesday" as "Tuesday" is not
            // an audited change) and would not repair anything in the document. A stored document that needed repair is
            // always rewritten: the admin form is prefilled from the repaired values, so saving it unchanged must clear
            // the degraded state instead of leaving the bad values in place forever.
            if (before.Values == storedValues && before.InvalidFields.Count == 0)
                return LotteryCommand.Ok(LotteryCommandCode.Unchanged, "The settings are already saved.", before);

            var expectedVersion = stored?.Version ?? 0;
            var settings = new LotterySettings
            {
                Values = storedValues,
                Version = expectedVersion + 1,
                UpdatedByDiscordId = actorDiscordId,
                // Scheduler bookkeeping in the same singleton: TrySaveAsync never writes it, and the returned effective
                // values carry the stored one.
                LastDryRunRoundKey = stored?.LastDryRunRoundKey
            };

            if (!await _settingsRepository.TrySaveAsync(settings, expectedVersion))
            {
                if (attempt >= MaxSaveAttempts)
                    throw new InvalidOperationException(
                        $"The lottery settings changed {attempt} times while saving; try again.");

                _logger.LogInformation("Lottery settings version {Version} was taken by a concurrent save; retrying",
                    settings.Version);
                continue;
            }

            // The audit "old" side is what was really stored, so a repair is traceable ("Funday" -> "Tuesday").
            var history = BuildHistory(storedValues, stored?.Values ?? before.Values, settings.Version,
                actorDiscordId, _time.GetUtcNow().UtcDateTime);
            await _historyRepository.CreateAsync(history);

            await PostAuditNoticeAsync(history);

            // The effective values come from the document that was just stored, so the caller sees the new version.
            return LotteryCommand.Ok(LotteryCommandCode.Updated, $"Lottery settings v{settings.Version} were saved.",
                BuildEffective(settings));
        }
    }

    private LotteryEffectiveSettings BuildEffective(LotterySettings? stored)
    {
        var defaults = LotterySettingsValues.Defaults;
        var values = stored?.Values ?? defaults;
        var invalidFields = new List<string>();

        string Repair(LotteryFieldValidation validation, string field, string fallback)
        {
            if (validation.IsValid) return validation.Normalized;
            invalidFields.Add(field);
            return fallback;
        }

        var repaired = values with
        {
            RunDay = Repair(LotterySettingsValidator.ValidateDay(values.RunDay), nameof(values.RunDay),
                defaults.RunDay),
            RunTime = Repair(LotterySettingsValidator.ValidateTime(values.RunTime), nameof(values.RunTime),
                defaults.RunTime),
            RunTimezone = Repair(LotterySettingsValidator.ValidateTimezone(values.RunTimezone),
                nameof(values.RunTimezone), defaults.RunTimezone),
            ReminderDay = Repair(LotterySettingsValidator.ValidateDay(values.ReminderDay), nameof(values.ReminderDay),
                defaults.ReminderDay),
            ReminderTime = Repair(LotterySettingsValidator.ValidateTime(values.ReminderTime),
                nameof(values.ReminderTime), defaults.ReminderTime),
            ReminderTimezone = Repair(LotterySettingsValidator.ValidateTimezone(values.ReminderTimezone),
                nameof(values.ReminderTimezone), defaults.ReminderTimezone),
            // Result-template rules belong to #111; a stored template that is present is returned as stored.
            WinTemplate = string.IsNullOrWhiteSpace(values.WinTemplate) ? defaults.WinTemplate : values.WinTemplate,
            NoWinTemplate = string.IsNullOrWhiteSpace(values.NoWinTemplate)
                ? defaults.NoWinTemplate
                : values.NoWinTemplate
        };

        var automation = _options.Value.Automation;
        return new LotteryEffectiveSettings(repaired, stored?.Version ?? 0, stored?.UpdatedByDiscordId,
            automation.Enabled, automation.DryRun, automation.BasePot, automation.WeeklyIncrement, invalidFields);
    }

    private static LotterySettingsValues WithTemplateDefaults(LotterySettingsValues values)
    {
        return values with
        {
            WinTemplate = string.IsNullOrWhiteSpace(values.WinTemplate)
                ? LotterySettingsDefaults.WinTemplate
                : values.WinTemplate,
            NoWinTemplate = string.IsNullOrWhiteSpace(values.NoWinTemplate)
                ? LotterySettingsDefaults.NoWinTemplate
                : values.NoWinTemplate
        };
    }

    /// <summary>One audit row holding only the fields whose value changed, old and new side by side.</summary>
    private static LotterySettingsHistory BuildHistory(LotterySettingsValues after, LotterySettingsValues before,
        int version, ulong? actorDiscordId, DateTime changedAt)
    {
        var oldValues = new Dictionary<string, object?>();
        var newValues = new Dictionary<string, object?>();

        foreach (var property in ValueProperties)
        {
            var oldValue = property.GetValue(before);
            var newValue = property.GetValue(after);
            if (Equals(oldValue, newValue)) continue;

            oldValues[property.Name] = oldValue;
            newValues[property.Name] = newValue;
        }

        return new LotterySettingsHistory
        {
            SettingsKey = LotterySettings.SingletonKey,
            Version = version,
            ActorDiscordId = actorDiscordId,
            ChangedAt = changedAt,
            OldValues = oldValues,
            NewValues = newValues
        };
    }

    private Task PostAuditNoticeAsync(LotterySettingsHistory history)
    {
        return LotteryAuditNotice.PostAsync(_messageService, _logger, FormatAuditNotice(history));
    }

    /// <summary>Concise and secret-free: which fields changed, by whom, at which version.</summary>
    private static string FormatAuditNotice(LotterySettingsHistory history)
    {
        var fields = history.NewValues.Keys.Count == 0 ? "none" : string.Join(", ", history.NewValues.Keys);

        return $"Lottery settings v{history.Version} updated by {LotteryAuditNotice.Actor(history.ActorDiscordId)}: " +
               fields;
    }
}
