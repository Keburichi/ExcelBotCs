using ExcelBotCs.Database.Interfaces;
using ExcelBotCs.Extensions;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Services.API.Interfaces;
using ExcelBotCs.Services.Discord.Interfaces;
using ExcelBotCs.Services.Lottery.Interfaces;
using ExcelBotCs.Services.Lottery.Records;
using ExcelBotCs.Utilities;

namespace ExcelBotCs.Services.Lottery;

/// <summary>
///     The admin page's read model and audited mutations (#114). It is an orchestration layer: the round engine owns
///     the state machine, the settings service owns precedence and the audit row, and the pot ledger owns the balance.
///     This class only joins them into the shapes the page shows and enforces the admin-specific rules (who may act,
///     which transitions are legal, what a prize assignment does to the winner's history).
/// </summary>
public class LotteryAdminService : ILotteryAdminService
{
    private readonly ILotteryRoundRunner _runner;
    private readonly ILotterySettingsService _settings;
    private readonly ILotterySettingsHistoryRepository _settingsHistory;
    private readonly ILotteryPrizePoolRepository _prizes;
    private readonly ILotteryWinnerRepository _winners;
    private readonly ILotteryReminderOptinRepository _optIns;
    private readonly ILotteryReminderService _reminders;
    private readonly ILotteryPotLedgerService _pot;
    private readonly ILotteryPotLedgerRepository _ledger;
    private readonly IMemberService _members;
    private readonly ILotteryAnnouncementPreviewer _previewer;
    private readonly IDiscordMessageService _messages;
    private readonly TimeProvider _time;
    private readonly ILogger<LotteryAdminService> _logger;

    public LotteryAdminService(
        ILotteryRoundRunner runner,
        ILotterySettingsService settings,
        ILotterySettingsHistoryRepository settingsHistory,
        ILotteryPrizePoolRepository prizes,
        ILotteryWinnerRepository winners,
        ILotteryReminderOptinRepository optIns,
        ILotteryReminderService reminders,
        ILotteryPotLedgerService pot,
        ILotteryPotLedgerRepository ledger,
        IMemberService members,
        ILotteryAnnouncementPreviewer previewer,
        IDiscordMessageService messages,
        TimeProvider time,
        ILogger<LotteryAdminService> logger)
    {
        _runner = runner;
        _settings = settings;
        _settingsHistory = settingsHistory;
        _prizes = prizes;
        _winners = winners;
        _optIns = optIns;
        _reminders = reminders;
        _pot = pot;
        _ledger = ledger;
        _members = members;
        _previewer = previewer;
        _messages = messages;
        _time = time;
        _logger = logger;
    }

    /// <summary>Ledger rows per page when the request names no limit.</summary>
    public const int DefaultLedgerPageSize = 20;

    /// <summary>The largest ledger page the endpoint serves, so one request cannot pull the whole ledger.</summary>
    public const int MaxLedgerPageSize = 100;

    /// <summary>Payout rows per page when the request names no limit.</summary>
    public const int DefaultPayoutPageSize = 25;

    /// <summary>The largest payouts page the endpoint serves.</summary>
    public const int MaxPayoutPageSize = 100;

    /// <summary>The longest name an admin can give a custom pot entry type; it has to fit the ledger table.</summary>
    public const int MaxCustomTypeLength = 40;

    /// <summary>The pot entry types an admin may write; the others belong to the round engine.</summary>
    private static readonly IReadOnlyList<LotteryPotLedgerType> ManualPotTypes =
    [
        LotteryPotLedgerType.Correction, LotteryPotLedgerType.Riddle, LotteryPotLedgerType.Donation,
        LotteryPotLedgerType.Custom
    ];

    public async Task<LotteryAdminStatusResult> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var effective = await _settings.GetEffectiveAsync(cancellationToken);
        var snapshot = await _runner.GetStatusAsync(cancellationToken);

        var pendingPayouts = await _winners.CountByPayoutStatusAsync(LotteryPayoutStatus.Pending);
        var poolPrizes = await _prizes.CountInPoolAsync();
        var optedIn = await _optIns.CountEnabledAsync();
        var audience = await _reminders.GetAudienceAsync(cancellationToken);

        return new LotteryAdminStatusResult(effective.Status, effective, snapshot, pendingPayouts, poolPrizes,
            optedIn, audience.Recipients.Count, await GetLastSettingsChangeAsync(cancellationToken));
    }

    public Task<LotteryEffectiveSettings> GetSettingsAsync(CancellationToken cancellationToken = default)
    {
        return _settings.GetEffectiveAsync(cancellationToken);
    }

    public Task<LotteryCommandResult<LotteryEffectiveSettings>> SaveSettingsAsync(LotterySettingsValues values,
        bool resetTemplates, ulong? actorDiscordId, CancellationToken cancellationToken = default)
    {
        var request = resetTemplates ? LotterySettingsValidator.ResetTemplates(values) : values;
        return _settings.SaveAsync(request, actorDiscordId, cancellationToken);
    }

    public async Task<LotteryCommandResult<LotteryPotCorrection>> CorrectPotAsync(LotteryPotCorrectionInput input,
        ulong actorDiscordId, CancellationToken cancellationToken = default)
    {
        var errors = new List<LotterySettingsValidationError>();

        if (input.Amount <= 0)
            errors.Add(new LotterySettingsValidationError("Amount",
                "must be a positive whole number of Gil."));

        var signed = LotteryPotCorrectionDirection.Signed(input.Amount, input.Direction);
        if (!LotteryPotCorrectionDirection.IsKnown(input.Direction))
            errors.Add(new LotterySettingsValidationError("Direction",
                $"must be '{LotteryPotCorrectionDirection.Increase}' or '{LotteryPotCorrectionDirection.Decrease}'."));

        var type = LotteryPotLedgerType.Correction;
        if (!string.IsNullOrWhiteSpace(input.Type) &&
            (!EnumWireValue.TryParseWireValue(input.Type.Trim().ToLowerInvariant(), out type) ||
             !ManualPotTypes.Contains(type)))
            errors.Add(new LotterySettingsValidationError("Type",
                $"must be one of: {string.Join(", ", ManualPotTypes.Select(manual => manual.ToWireValue()))}."));
        else if (type is LotteryPotLedgerType.Riddle or LotteryPotLedgerType.Donation && signed < 0)
            errors.Add(new LotterySettingsValidationError("Direction",
                $"a {type.ToWireValue()} can only increase the pot; use a correction to take Gil out."));

        var customType = type == LotteryPotLedgerType.Custom ? input.CustomType?.Trim() : null;
        if (type == LotteryPotLedgerType.Custom && string.IsNullOrEmpty(customType))
            errors.Add(new LotterySettingsValidationError("CustomType", "is required for a custom type."));
        else if (customType?.Length > MaxCustomTypeLength)
            errors.Add(new LotterySettingsValidationError("CustomType",
                $"must be {MaxCustomTypeLength} characters or fewer."));

        var trimmedReason = input.Reason?.Trim();
        if (string.IsNullOrEmpty(trimmedReason))
            errors.Add(new LotterySettingsValidationError("Reason",
                "is required for the audit trail."));
        else if (trimmedReason.Length > 200)
            errors.Add(new LotterySettingsValidationError("Reason",
                "must be 200 characters or fewer."));

        if (errors.Count > 0) return LotteryCommand.Invalid(errors, "The pot correction is invalid; nothing moved.");

        var effective = await _settings.GetEffectiveAsync(cancellationToken);
        var key = ManualKey(input.IdempotencyKey);

        var existing = await _pot.FindAsync(key, cancellationToken);
        if (existing is not null)
        {
            // A retried submit of the same form: the stored entry is the answer, and the pot does not move again.
            var current = await _pot.GetBalanceAsync(effective.BasePot, cancellationToken);
            return Corrected(new LotteryPotCorrection(current, existing, true));
        }

        // The clamp is computed against the balance the entry is actually chained onto, so two admins correcting at the
        // same time cannot both clamp against the same stale balance.
        var entry = await _pot.AppendAsync(null, type,
            balance => new LotteryPotChange(LotteryPotMath.ApplyCorrection(balance, signed!.Value, effective.BasePot),
                trimmedReason!, customType),
            effective.BasePot, actorDiscordId, key, cancellationToken);

        return Corrected(new LotteryPotCorrection(entry.BalanceAfter, entry, false));
    }

    private static LotteryCommandResult<LotteryPotCorrection> Corrected(LotteryPotCorrection correction)
    {
        return LotteryCommand.Ok(LotteryCommandCode.Applied,
            $"The pot is now {correction.Balance:N0} Gil ({correction.Entry.Amount:+#,0;-#,0;0} applied).", correction);
    }

    /// <summary>
    ///     Namespaces a form-submitted idempotency key so it can never collide with a round-derived ledger key; a form
    ///     without a key gets a fresh one, which makes this request the one that wrote the entry.
    /// </summary>
    private static string ManualKey(string? idempotencyKey)
    {
        var value = idempotencyKey?.Trim();
        return value is null or ""
            ? $"manual:{Guid.NewGuid():N}"
            : $"manual:{value}";
    }

    public async Task<LotteryLedgerPageResult> GetLedgerAsync(string? cursor, int? limit,
        CancellationToken cancellationToken = default)
    {
        if (!KeysetCursor.TryRead<LotteryLedgerPageAnchor>(cursor, out var anchor, a => a.IsUsable()))
            return new LotteryLedgerPageResult([], null,
                "That page of the ledger is no longer valid. Reload the page to start from the newest entry.");

        var pageSize = Math.Clamp(limit ?? DefaultLedgerPageSize, 1, MaxLedgerPageSize);

        // One extra row tells us whether another page exists without a second count query.
        var (page, nextCursor) = KeysetCursor.ToPage(await _ledger.GetPageAsync(anchor, pageSize + 1), pageSize,
            LotteryLedgerPageAnchor.Of);

        return new LotteryLedgerPageResult(page, nextCursor);
    }

    public async Task<LotteryPayoutPageResult> GetPayoutsAsync(string? payoutStatus, string? cursor, int? limit,
        CancellationToken cancellationToken = default)
    {
        LotteryPayoutStatus? status = null;
        if (!string.IsNullOrWhiteSpace(payoutStatus))
        {
            if (!TryParsePayoutStatus(payoutStatus, out var parsed))
                return new LotteryPayoutPageResult([], null, 0, UnknownPayoutStatus(payoutStatus));
            status = parsed;
        }

        // The payouts table and the member timeline order winners identically, so they share one cursor shape.
        if (!KeysetCursor.TryRead<LotteryWinnerPageAnchor>(cursor, out var anchor, a => a.IsUsable()))
            return new LotteryPayoutPageResult([], null, 0, null,
                "That page of payouts is no longer valid. Reload the page to start from the newest draw.");

        var pageSize = Math.Clamp(limit ?? DefaultPayoutPageSize, 1, MaxPayoutPageSize);
        var (page, nextCursor) = KeysetCursor.ToPage(await _winners.GetPayoutPageAsync(status, anchor, pageSize + 1),
            pageSize, LotteryWinnerPageAnchor.Of);

        return new LotteryPayoutPageResult(page.Select(ToPayoutRow).ToList(), nextCursor,
            await _winners.CountByPayoutStatusAsync(LotteryPayoutStatus.Pending));
    }

    public async Task<LotteryCommandResult<LotteryPayoutUpdate>> UpdatePayoutAsync(string roundKey, string winnerId,
        string? payoutStatus, string? note, ulong actorDiscordId, CancellationToken cancellationToken = default)
    {
        if (!TryParsePayoutStatus(payoutStatus, out var status))
            return LotteryCommand.Fail(LotteryCommandCode.InvalidStatus, UnknownPayoutStatus(payoutStatus));

        // A path id is caller input: Mongo would throw on a malformed ObjectId, so an id that cannot be one is just a
        // missing winner (typed 404), never a raw exception.
        if (!KeysetCursor.IsDocumentId(winnerId))
            return LotteryCommand.Fail(LotteryCommandCode.NotFound,
                $"No winner {winnerId} exists in round {roundKey}.");

        var winner = await _winners.GetAsync(winnerId);
        if (winner is null || !string.Equals(winner.RoundKey.Value, roundKey, StringComparison.Ordinal))
            return LotteryCommand.Fail(LotteryCommandCode.NotFound,
                $"No winner {winnerId} exists in round {roundKey}.");

        if (winner.PayoutStatus == status)
            return AlreadySettled(winner, status);

        if (!IsAllowedPayoutTransition(winner.PayoutStatus, status))
            return LotteryCommand.Fail(LotteryCommandCode.InvalidTransition,
                $"A {winner.PayoutStatus.ToWireValue()} payout cannot become {status.ToWireValue()}. A forfeited payout " +
                "is final; re-award the prize instead of undoing it.");

        // A forfeit hands the winner's pool items back. They are read first so their names can leave BonusItems in the
        // same atomic update that moves the payout; they only return to the pool once that transition has won.
        var owned = status == LotteryPayoutStatus.Forfeited ? await GetOwnedPrizesAsync(winner) : [];

        var updated = await _winners.TrySetPayoutAsync(winner.Id, winner.RoundKey, winner.PayoutStatus, status,
            actorDiscordId, _time.GetUtcNow().UtcDateTime, string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            owned.Select(prize => prize.Name).ToList());

        if (updated is null)
        {
            // Another admin settled this payout between our read and our write; report what is stored now.
            var current = await _winners.GetAsync(winnerId);
            if (current is null)
                return LotteryCommand.Fail(LotteryCommandCode.NotFound,
                    $"No winner {winnerId} exists in round {roundKey}.");

            return current.PayoutStatus == status
                ? AlreadySettled(current, status)
                : LotteryCommand.Fail(LotteryCommandCode.InvalidTransition,
                    $"{current.DisplayName}'s payout changed to {current.PayoutStatus.ToWireValue()} meanwhile. " +
                    "Reload and try again.");
        }

        winner = updated;
        IReadOnlyList<LotteryPrize> returned = [];
        if (owned.Count > 0 && winner.DiscordId is { } ownerId)
        {
            await _prizes.ReturnToPoolAsync(owned.Select(prize => prize.Id), ownerId);
            returned = owned;
        }

        var message = status == LotteryPayoutStatus.Paid
            ? $"{winner.DisplayName}'s {winner.GilPrize:N0} Gil payout was marked paid."
            : $"{winner.DisplayName}'s payout was forfeited." +
              (returned.Count == 0 ? "" : $" Returned to the pool: {string.Join(", ", returned.Select(p => p.Name))}.");

        return LotteryCommand.Ok(LotteryCommandCode.Updated, message,
            new LotteryPayoutUpdate(ToPayoutRow(winner), returned));
    }

    private static LotteryCommandResult<LotteryPayoutUpdate> AlreadySettled(LotteryWinner winner,
        LotteryPayoutStatus status)
    {
        return LotteryCommand.Ok(LotteryCommandCode.Unchanged,
            $"{winner.DisplayName} is already {status.ToWireValue()}.", new LotteryPayoutUpdate(ToPayoutRow(winner), []));
    }

    /// <summary>A payout status as the page and the API spell it ("paid"), case and surrounding space ignored.</summary>
    private static bool TryParsePayoutStatus(string? text, out LotteryPayoutStatus status)
    {
        return EnumWireValue.TryParseWireValue(text?.Trim().ToLowerInvariant(), out status);
    }

    private static string UnknownPayoutStatus(string? text)
    {
        return $"'{text}' is not a payout status. Use one of: " +
               $"{string.Join(", ", EnumWireValue.All<LotteryPayoutStatus>())}.";
    }

    /// <summary>
    ///     The payout state machine of spec §5.9: a pending payout is settled either way, a paid one can still be
    ///     forfeited when the winner leaves before receiving the item, and a forfeit is final. Nothing goes back to
    ///     pending, so a mistaken click never re-opens a settled payout silently.
    /// </summary>
    private static bool IsAllowedPayoutTransition(LotteryPayoutStatus from, LotteryPayoutStatus to)
    {
        return (from, to) switch
        {
            (LotteryPayoutStatus.Pending, LotteryPayoutStatus.Paid) => true,
            (LotteryPayoutStatus.Pending, LotteryPayoutStatus.Forfeited) => true,
            (LotteryPayoutStatus.Paid, LotteryPayoutStatus.Forfeited) => true,
            _ => false
        };
    }

    /// <summary>
    ///     Hands the winner's assigned pool items back: each prize returns to <c>in-pool</c> with its award fields
    ///     cleared, and its name leaves the winner's <c>BonusItems</c> so the public history stops claiming it. Items a
    ///     historical winner carries without a pool row are left alone — there is nothing to return.
    /// </summary>
    private async Task<IReadOnlyList<LotteryPrize>> GetOwnedPrizesAsync(LotteryWinner winner)
    {
        if (winner.DiscordId is not { } discordId) return [];

        var awarded = await _prizes.GetByAwardedRoundKeyAsync(winner.RoundKey);
        return awarded
            .Where(prize => prize.Status == LotteryPrizePoolStatus.Awarded
                            && prize.AwardedToDiscordId == discordId)
            .ToList();
    }

    public async Task<LotteryPrizePoolResult> GetPrizesAsync(CancellationToken cancellationToken = default)
    {
        var all = await _prizes.GetAsync();

        // In-pool first in the order they were added (the order an admin works through them), then the awarded items
        // newest round first, so the pool card reads as a queue followed by an archive.
        var ordered = all
            .OrderBy(prize => prize.Status == LotteryPrizePoolStatus.InPool ? 0 : 1)
            .ThenByDescending(prize => prize.AwardedRoundKey)
            .ThenBy(prize => prize.AddedAt)
            .ThenBy(prize => prize.Id, StringComparer.Ordinal)
            .ToList();

        return new LotteryPrizePoolResult(ordered,
            ordered.Count(prize => prize.Status == LotteryPrizePoolStatus.InPool),
            ordered.Count(prize => prize.Status == LotteryPrizePoolStatus.Awarded));
    }

    public async Task<LotteryCommandResult<LotteryPrize>> AddPrizeAsync(string? name, ulong actorDiscordId,
        CancellationToken cancellationToken = default)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return LotteryCommand.Fail(LotteryCommandCode.Invalid, "A prize needs a name.", [
                new LotterySettingsValidationError(nameof(Modules.Lottery.LotteryPrize.Name), "is required.")
            ]);

        if (trimmed.Length > 100)
            return LotteryCommand.Fail(LotteryCommandCode.Invalid,
                "A prize name must be 100 characters or fewer.", [
                    new LotterySettingsValidationError(nameof(Modules.Lottery.LotteryPrize.Name),
                        "must be 100 characters or fewer.")
                ]);

        // Only in-pool names are unique: the same prize can be won again years later, and a historical awarded row
        // must not block restocking it.
        var inPool = await _prizes.GetInPoolAsync();
        if (inPool.Any(prize => string.Equals(prize.Name, trimmed, StringComparison.OrdinalIgnoreCase)))
            return LotteryCommand.Fail(LotteryCommandCode.Duplicate,
                $"'{trimmed}' is already in the prize pool.");

        var prize = new LotteryPrize
        {
            Name = trimmed,
            Status = LotteryPrizePoolStatus.InPool,
            AddedByDiscordId = actorDiscordId == 0 ? null : actorDiscordId,
            AddedAt = _time.GetUtcNow().UtcDateTime
        };

        await _prizes.CreateAsync(prize);
        _logger.LogInformation("Lottery prize '{Name}' added to the pool by {Actor}", prize.Name, actorDiscordId);

        return LotteryCommand.Ok(LotteryCommandCode.Created, $"'{prize.Name}' was added to the prize pool.", prize);
    }

    public async Task<LotteryCommandResult<LotteryPrize>> RemovePrizeAsync(string id, ulong actorDiscordId,
        CancellationToken cancellationToken = default)
    {
        if (!KeysetCursor.IsDocumentId(id))
            return LotteryCommand.Fail(LotteryCommandCode.NotFound, $"Prize {id} does not exist.");

        var prize = await _prizes.GetAsync(id);
        if (prize is null)
            return LotteryCommand.Fail(LotteryCommandCode.NotFound, $"Prize {id} does not exist.");

        if (prize.Status == LotteryPrizePoolStatus.Awarded)
            return LotteryCommand.Fail(LotteryCommandCode.Awarded,
                $"'{prize.Name}' is awarded to {prize.AwardedToName ?? "a winner"}; forfeit that payout to return it to " +
                "the pool.");

        if (!await _prizes.TryDeleteInPoolAsync(prize.Id))
        {
            // Awarded (or removed) by another admin after our read.
            var current = await _prizes.GetAsync(id);
            return current is null
                ? LotteryCommand.Fail(LotteryCommandCode.NotFound, $"Prize {id} does not exist.")
                : LotteryCommand.Fail(LotteryCommandCode.Awarded,
                    $"'{current.Name}' is awarded to {current.AwardedToName ?? "a winner"}; forfeit that payout to " +
                    "return it to the pool.");
        }

        _logger.LogInformation("Lottery prize '{Name}' ({Id}) removed from the pool by {Actor}", prize.Name, prize.Id,
            actorDiscordId);
        await LotteryAuditNotice.PostAsync(_messages, _logger,
            $"Lottery prize '{prize.Name}' removed from the pool by {LotteryAuditNotice.Actor(actorDiscordId)}");

        return LotteryCommand.Ok(LotteryCommandCode.Removed, $"'{prize.Name}' was removed from the prize pool.", prize);
    }

    public async Task<LotteryCommandResult<LotteryPrizeAssignment>> AssignPrizeAsync(string prizeId, string? roundKey,
        string? winnerId, ulong actorDiscordId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(roundKey) || string.IsNullOrWhiteSpace(winnerId))
            return LotteryCommand.Fail(LotteryCommandCode.Invalid,
                "A prize needs both a round key and a winner.");

        if (!KeysetCursor.IsDocumentId(prizeId))
            return LotteryCommand.Fail(LotteryCommandCode.NotFound,
                $"Prize {prizeId} does not exist.");

        var prize = await _prizes.GetAsync(prizeId);
        if (prize is null)
            return LotteryCommand.Fail(LotteryCommandCode.NotFound,
                $"Prize {prizeId} does not exist.");

        if (prize.Status != LotteryPrizePoolStatus.InPool)
            return LotteryCommand.Fail(LotteryCommandCode.Awarded,
                $"'{prize.Name}' is already awarded to {prize.AwardedToName ?? "a winner"}. An item goes to one winner.");

        // A path id is caller input: Mongo would throw on a malformed ObjectId, so an id that cannot be one is just a
        // missing winner (typed 404), never a raw exception.
        var winner = KeysetCursor.IsDocumentId(winnerId) ? await _winners.GetAsync(winnerId) : null;
        if (winner is null || !string.Equals(winner.RoundKey.Value, roundKey, StringComparison.Ordinal))
            return LotteryCommand.Fail(LotteryCommandCode.NotFound,
                $"No winner {winnerId} exists in round {roundKey}.");

        // A historical row has only a display name, so there is no Discord id to link an item to.
        if (winner.DiscordId is null)
            return LotteryCommand.Fail(LotteryCommandCode.Invalid,
                $"{winner.DisplayName} was recorded without a Discord id, so a prize cannot be linked to them.");

        if (winner.PayoutStatus == LotteryPayoutStatus.Forfeited)
            return LotteryCommand.Fail(LotteryCommandCode.InvalidTransition,
                $"{winner.DisplayName}'s payout was forfeited; assign the item to another winner.");

        var awarded = await _prizes.TryAwardAsync(prize.Id, winner.DiscordId.Value, winner.DisplayName,
            winner.RoundKey, actorDiscordId, _time.GetUtcNow().UtcDateTime);
        if (awarded is null)
        {
            // Another admin assigned (or removed) the item after our read; the pool row tells which.
            var current = await _prizes.GetAsync(prizeId);
            return current is null
                ? LotteryCommand.Fail(LotteryCommandCode.NotFound, $"Prize {prizeId} does not exist.")
                : LotteryCommand.Fail(LotteryCommandCode.Awarded,
                    $"'{current.Name}' is already awarded to {current.AwardedToName ?? "a winner"}. An item goes to " +
                    "one winner.");
        }

        prize = awarded;

        var withItem = await _winners.TryAddPrizeItemAsync(winner.Id, winner.RoundKey, prize.Name);
        if (withItem is null)
        {
            // The payout was forfeited between our read and the award: put the item back instead of stranding it.
            await _prizes.ReturnToPoolAsync([prize.Id], winner.DiscordId.Value);
            return LotteryCommand.Fail(LotteryCommandCode.InvalidTransition,
                $"{winner.DisplayName}'s payout was forfeited; assign the item to another winner.");
        }

        winner = withItem;

        _logger.LogInformation("Lottery prize '{Name}' assigned to {Winner} ({RoundKey}) by {Actor}", prize.Name,
            winner.DisplayName, winner.RoundKey, actorDiscordId);
        await LotteryAuditNotice.PostAsync(_messages, _logger,
            $"Lottery prize '{prize.Name}' assigned to {winner.DisplayName} (round {winner.RoundKey}) by " +
            LotteryAuditNotice.Actor(actorDiscordId));

        var row = ToPayoutRow(winner);
        return LotteryCommand.Ok(LotteryCommandCode.Assigned, $"'{prize.Name}' was assigned to {row.DisplayName}.",
            new LotteryPrizeAssignment(prize, row));
    }

    public async Task<LotteryOptInsResult> GetOptInsAsync(CancellationToken cancellationToken = default)
    {
        var optedIn = await _optIns.GetEnabledAsync();
        var audience = await _reminders.GetAudienceAsync(cancellationToken);
        var eligibleIds = audience.Recipients.Select(recipient => recipient.DiscordId).ToHashSet();

        // Only the opted-in members are looked up, not the whole member collection.
        var found = await _members.GetByDiscordIds(optedIn.Select(optIn => optIn.DiscordId));
        var byDiscordId = found
            .Where(member => member.GetDiscordSnowflake() is not null)
            .DistinctBy(member => member.GetDiscordSnowflake())
            .ToDictionary(member => member.GetDiscordSnowflake()!.Value);

        var rows = optedIn
            .Select(optIn =>
            {
                var member = byDiscordId.GetValueOrDefault(optIn.DiscordId);
                return new LotteryOptInRow(optIn.DiscordId, member?.DiscordName,
                    member?.IsMember.GetValueOrDefault() == true, eligibleIds.Contains(optIn.DiscordId),
                    optIn.DateCreated);
            })
            .OrderByDescending(row => row.IsEligible)
            .ThenBy(row => row.DisplayName ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.DiscordId)
            .ToList();

        return new LotteryOptInsResult(rows, optedIn.Count, audience.Recipients.Count);
    }

    public async Task<LotteryCommandResult<ulong>> RemoveOptInAsync(ulong discordId, ulong actorDiscordId,
        CancellationToken cancellationToken = default)
    {
        var optIn = await _optIns.GetByDiscordIdAsync(discordId);
        if (optIn is null)
            return LotteryCommand.Fail(LotteryCommandCode.NotFound,
                $"{discordId} does not have lottery reminders turned on.");

        await _optIns.DeleteAsync(optIn.Id);
        _logger.LogInformation("Lottery reminder opt-in {DiscordId} was removed by {Actor}", discordId, actorDiscordId);
        await LotteryAuditNotice.PostAsync(_messages, _logger,
            $"Lottery reminder opt-in of {discordId} removed by {LotteryAuditNotice.Actor(actorDiscordId)}");

        return LotteryCommand.Ok(LotteryCommandCode.Removed,
            $"{discordId} will no longer receive lottery reminders.", discordId);
    }

    public Task<LotteryReminderOutcome> SendTestReminderAsync(ulong requestingAdminDiscordId,
        CancellationToken cancellationToken = default)
    {
        return _reminders.SendTestAsync(requestingAdminDiscordId, cancellationToken);
    }

    public Task<LotteryAnnouncementPreview> RenderPreviewAsync(string? variant,
        CancellationToken cancellationToken = default)
    {
        // The page opens the Messages tab on the no-win copy; every other value must be one the composer knows, which
        // the previewer rejects with the typed message the controller turns into a 400.
        var resolved = string.IsNullOrWhiteSpace(variant) ? LotteryAnnouncementVariant.NoWin : variant.Trim();
        return _previewer.RenderAsync(resolved, cancellationToken);
    }

    private static LotteryPayoutRow ToPayoutRow(LotteryWinner winner)
    {
        return new LotteryPayoutRow(winner.Id, winner.RoundKey, winner.DiscordId, winner.DisplayName, winner.Guess,
            winner.GilPrize, winner.BonusItems, winner.PayoutStatus, winner.PayoutActorDiscordId, winner.PayoutAt,
            winner.PayoutNote);
    }

    private async Task<LotterySettingsChange?> GetLastSettingsChangeAsync(CancellationToken cancellationToken)
    {
        var newest = await _settingsHistory.GetLatestBySettingsKeyAsync(LotterySettings.SingletonKey);
        if (newest is null) return null;

        return new LotterySettingsChange(newest.Version, newest.ChangedAt, newest.ActorDiscordId,
            newest.NewValues.Keys.OrderBy(field => field, StringComparer.Ordinal).ToList());
    }
}
