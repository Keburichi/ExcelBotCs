using System.Globalization;
using ExcelBotCs.Attributes;
using ExcelBotCs.Mappers.Lottery;
using ExcelBotCs.Models.Config;
using ExcelBotCs.Models.DTO;
using ExcelBotCs.Models.DTO.Lottery;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Services;
using ExcelBotCs.Services.Lottery.Interfaces;
using ExcelBotCs.Services.Lottery.Records;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace ExcelBotCs.Controllers;

/// <summary>
///     The admin API behind <c>/lottery/admin</c> (spec §5.9, §8, #114). Every route is <see cref="AdminAuthAttribute" />;
///     expected failures are typed results the page can show verbatim, never raw exceptions. The controller only maps
///     the domain results in <see cref="ILotteryAdminService" /> and <see cref="ILotteryRoundRunner" /> to DTOs and
///     status codes — a disposition keeps its meaning across HTTP so the page never parses prose.
/// </summary>
[ApiController]
[AdminAuth]
[Route("api/lottery/admin")]
public class LotteryAdminController : AuthorizedController
{
    private readonly ILotteryAdminService _admin;
    private readonly ILotteryRoundRunner _runner;
    private readonly ICurrentMemberAccessor _currentMemberAccessor;
    private readonly IOptions<DiscordBotOptions> _discordOptions;
    private readonly IOptions<WebBaseUrlOptions> _webOptions;

    public LotteryAdminController(
        ILogger<LotteryAdminController> logger,
        ILotteryAdminService admin,
        ILotteryRoundRunner runner,
        ICurrentMemberAccessor currentMemberAccessor,
        IOptions<DiscordBotOptions> discordOptions,
        IOptions<WebBaseUrlOptions> webOptions)
        : base(logger)
    {
        _admin = admin;
        _runner = runner;
        _currentMemberAccessor = currentMemberAccessor;
        _discordOptions = discordOptions;
        _webOptions = webOptions;
    }

    private CancellationToken Aborted => HttpContext.RequestAborted;

    [HttpGet("status")]
    public async Task<IActionResult> GetStatus()
    {
        return Ok((await _admin.GetStatusAsync(Aborted)).ToStatusDto(_discordOptions.Value, _webOptions.Value.BaseUrl));
    }

    [HttpGet("settings")]
    public async Task<IActionResult> GetSettings()
    {
        return Ok((await _admin.GetSettingsAsync(Aborted)).ToSettingsDto());
    }

    [HttpPut("settings")]
    public Task<IActionResult> PutSettings([FromBody] LotterySettingsSaveRequest request)
    {
        // The binder leaves a missing JSON property null on a record; the validator turns that into a per-field
        // message instead of a null reference, so a typo'd body is a typed 400 like any other invalid field.
        var values = new LotterySettingsValues(
            request.RunDay ?? string.Empty,
            request.RunTime ?? string.Empty,
            request.RunTimezone ?? string.Empty,
            request.ReminderDay ?? string.Empty,
            request.ReminderTime ?? string.Empty,
            request.ReminderTimezone ?? string.Empty,
            request.RemindersEnabled,
            request.PauseAutomation,
            request.WinTemplate ?? string.Empty,
            request.NoWinTemplate ?? string.Empty);

        return WithActorAsync(async actor =>
        {
            var result = await _admin.SaveSettingsAsync(values, request.ResetTemplates, actor, Aborted);

            return Command(result, new LotterySettingsSaveResponse(result.Success,
                result.Code == LotteryCommandCode.Updated,
                result.Value?.ToSettingsDto(), result.ToFieldErrors()));
        });
    }

    [HttpPost("pot")]
    public Task<IActionResult> CorrectPot([FromBody] PotCorrectionRequest request)
    {
        return WithActorAsync(async actor =>
        {
            var result = await _admin.CorrectPotAsync(request.Amount, request.Direction, request.Reason,
                request.IdempotencyKey, actor, Aborted);
            var correction = result.Value;

            return Command(result, new PotCorrectionResponse(
                result.Success,
                correction?.Replayed ?? false,
                correction?.Balance ?? 0,
                request.Amount,
                correction?.Entry.Amount ?? 0,
                correction?.Entry.ToLedgerEntryDto(),
                result.ToFieldErrors()));
        });
    }

    [HttpGet("ledger")]
    public async Task<IActionResult> GetLedger([FromQuery] string? cursor = null, [FromQuery] int? limit = null)
    {
        var result = await _admin.GetLedgerAsync(cursor, limit, Aborted);

        if (result.InvalidCursor)
            return BadRequest(new LotteryErrorResponse("invalid_cursor", result.CursorError!));

        return Ok(new LotteryLedgerPage(result.Items.Select(entry => entry.ToLedgerEntryDto()).ToList(),
            result.NextCursor));
    }

    [HttpGet("payouts")]
    public async Task<IActionResult> GetPayouts([FromQuery] string? status = null, [FromQuery] string? cursor = null,
        [FromQuery] int? limit = null)
    {
        var result = await _admin.GetPayoutsAsync(status, cursor, limit, Aborted);

        if (result.InvalidStatus)
            return BadRequest(new LotteryErrorResponse("invalid_status", result.StatusError!));

        if (result.InvalidCursor)
            return BadRequest(new LotteryErrorResponse("invalid_cursor", result.CursorError!));

        return Ok(new LotteryPayoutPage(result.Items.Select(row => row.ToPayoutDto()).ToList(), result.NextCursor,
            result.PendingCount));
    }

    [HttpPatch("winners/{roundKey}/{winnerId}/payout")]
    public Task<IActionResult> UpdatePayout(string roundKey, string winnerId, [FromBody] PayoutUpdateRequest request)
    {
        return WithActorAsync(async actor =>
        {
            var result = await _admin.UpdatePayoutAsync(roundKey, winnerId, request.Status, request.Note, actor,
                Aborted);

            return Command(result, new PayoutUpdateResponse(result.Success, result.Code, result.Message,
                result.Value?.Row.ToPayoutDto(),
                result.Value?.ReturnedPrizes.Select(prize => prize.Name).ToList() ?? []));
        });
    }

    [HttpGet("prizes")]
    public async Task<IActionResult> GetPrizes()
    {
        var pool = await _admin.GetPrizesAsync(Aborted);
        return Ok(new LotteryPrizePool(pool.Items.Select(prize => prize.ToPrizePoolItem()).ToList(), pool.InPoolCount,
            pool.AwardedCount));
    }

    [HttpPost("prizes")]
    public Task<IActionResult> AddPrize([FromBody] CreatePrizeRequest request)
    {
        return WithActorAsync(async actor =>
        {
            var result = await _admin.AddPrizeAsync(request.Name, actor, Aborted);
            var body = result.ToPrizeResponse(result.Value, null);

            return result.Success
                ? Created($"/api/lottery/admin/prizes/{result.Value?.Id}", body)
                : Command(result, body);
        });
    }

    [HttpDelete("prizes/{id}")]
    public Task<IActionResult> RemovePrize(string id)
    {
        return WithActorAsync(async actor =>
        {
            var result = await _admin.RemovePrizeAsync(id, actor, Aborted);
            return result.Success ? NoContent() : Command(result, result.ToPrizeResponse(result.Value, null));
        });
    }

    [HttpPost("prizes/{id}/assign")]
    public Task<IActionResult> AssignPrize(string id, [FromBody] AssignPrizeRequest request)
    {
        return WithActorAsync(async actor =>
        {
            var result = await _admin.AssignPrizeAsync(id, request.RoundKey, request.WinnerId, actor, Aborted);
            return Command(result, result.ToPrizeResponse(result.Value?.Prize, result.Value?.Winner));
        });
    }

    [HttpGet("optins")]
    public async Task<IActionResult> GetOptIns()
    {
        var optIns = await _admin.GetOptInsAsync(Aborted);

        return Ok(new LotteryOptIns(
            optIns.Items.Select(row => row.ToOptInDto()).ToList(),
            optIns.OptedIn,
            optIns.Eligible));
    }

    [HttpDelete("optins/{discordId}")]
    public Task<IActionResult> RemoveOptIn(string discordId)
    {
        if (!ulong.TryParse(discordId, out var parsed))
            return Task.FromResult<IActionResult>(
                BadRequest(new LotteryErrorResponse("invalid_id", $"'{discordId}' is not a Discord id.")));

        return WithActorAsync(async actor =>
        {
            var result = await _admin.RemoveOptInAsync(parsed, actor, Aborted);
            return result.Success ? NoContent() : Command(result, new LotteryErrorResponse(result.Code, result.Message));
        });
    }

    [HttpPost("reminders/test")]
    public Task<IActionResult> SendTestReminder()
    {
        return WithActorAsync(async actor =>
        {
            var outcome = await _admin.SendTestReminderAsync(actor, Aborted);
            return Ok(new ReminderTestResponse(outcome.Posted, outcome.Disposition, outcome.Message,
                outcome.RoundKey, outcome.Recipients));
        });
    }

    [HttpGet("preview")]
    public async Task<IActionResult> GetPreview([FromQuery] string? result = null)
    {
        var variant = string.IsNullOrWhiteSpace(result) ? LotteryAnnouncementVariant.NoWin : result.Trim();
        if (!LotteryAnnouncementVariant.IsKnown(variant))
            return BadRequest(new LotteryErrorResponse("invalid_variant",
                $"'{result}' is not an announcement result. Use '{LotteryAnnouncementVariant.Win}' or " +
                $"'{LotteryAnnouncementVariant.NoWin}'."));

        var preview = await _admin.RenderPreviewAsync(variant, Aborted);
        return Ok(new LotteryAnnouncementPreviewDto(preview.Variant, preview.Text, preview.VisibleLength,
            preview.RawLength));
    }

    [HttpPost("run")]
    public Task<IActionResult> Run()
    {
        return WithActorAsync(async actor => ToActionResult(await _runner.RunNowAsync(actor, Aborted)));
    }

    [HttpPost("skip")]
    public Task<IActionResult> Skip([FromBody] ManualActionRequest? request)
    {
        return WithActorAsync(async actor =>
            ToActionResult(await _runner.SkipAsync(actor, request?.Reason, Aborted)));
    }

    [HttpPost("retry")]
    public Task<IActionResult> Retry()
    {
        return WithActorAsync(async actor => ToActionResult(await _runner.RetryAsync(actor, Aborted)));
    }

    [HttpPost("dry-run")]
    public async Task<IActionResult> DryRun()
    {
        return ToActionResult(await _runner.PreviewAsync(Aborted));
    }

    [HttpPost("void")]
    public async Task<IActionResult> Void([FromBody] ManualActionRequest? request)
    {
        var reason = request?.Reason?.Trim();
        if (string.IsNullOrEmpty(reason))
            // A missing reason is a malformed request, not a state conflict: the shared mapping answers it with a 400.
            return ToActionResult(new LotteryRunResult(LotteryRunDisposition.InvalidRequest,
                "A reason is required to void a draw: it goes on the round and in the audit trail."));

        // "Void last draw": the newest round is the one the page means when no key is sent.
        var roundKey = request?.RoundKey?.Trim() is { Length: > 0 } requested
            ? requested
            : (await _runner.GetStatusAsync(Aborted)).LatestRound?.RoundKey;

        if (string.IsNullOrEmpty(roundKey))
            return ToActionResult(new LotteryRunResult(LotteryRunDisposition.NotFound, "There is no draw to void."));

        return await WithActorAsync(async actor =>
            ToActionResult(await _runner.VoidAsync(roundKey, actor, reason, Aborted)));
    }

    /// <summary>
    ///     Moves one scheduled round to a new instant (spec §5.1 "Reschedule"). The round key follows the new local date
    ///     and the guesses stay; the pot is untouched until the run. A target date that already has a round is a typed
    ///     conflict, not a silent merge.
    /// </summary>
    [HttpPost("reschedule")]
    public Task<IActionResult> Reschedule([FromBody] RescheduleRequest request)
    {
        return WithActorAsync(async actor => request.ScheduledAtUtc is not { } scheduledAt
            ? ToActionResult(new LotteryRunResult(LotteryRunDisposition.InvalidRequest,
                "A new scheduled instant is required to move a round."))
            : ToActionResult(await _runner.RescheduleAsync(scheduledAt.UtcDateTime, actor, request.RoundKey,
                Aborted)));
    }

    /// <summary>
    ///     Runs a mutation as the signed-in admin. An unresolvable Discord id is a typed 401, never actor 0 in the audit
    ///     trail.
    /// </summary>
    private async Task<IActionResult> WithActorAsync(Func<ulong, Task<IActionResult>> action)
    {
        var actor = await _currentMemberAccessor.TryGetActorIdAsync();
        return actor is null ? this.MissingActor() : await action(actor.Value);
    }

    /// <summary>
    ///     The one status mapping for every admin command code, so the endpoints cannot drift apart: an unknown target is
    ///     a 404, an invalid request a 400, a state conflict a 409, and every success a 200.
    /// </summary>
    private ObjectResult Command<T>(LotteryCommandResult<T> result, object body)
    {
        return StatusCode(result.Code switch
        {
            LotteryCommandCode.NotFound => StatusCodes.Status404NotFound,
            LotteryCommandCode.Invalid or LotteryCommandCode.InvalidStatus => StatusCodes.Status400BadRequest,
            LotteryCommandCode.Duplicate or LotteryCommandCode.Awarded or LotteryCommandCode.InvalidTransition =>
                StatusCodes.Status409Conflict,
            _ => StatusCodes.Status200OK
        }, body);
    }

    /// <summary>
    ///     Maps a typed disposition to HTTP without changing its meaning: a state conflict is a 409, a missing target a
    ///     404, a hard failure a 500, everything else a 200. The body is always the same shape, so the page reads
    ///     <c>Disposition</c> and never parses prose.
    /// </summary>
    private IActionResult ToActionResult(LotteryRunResult result)
    {
        var body = new ManualActionResponse(result.Disposition, result.Success, result.Message, result.RoundKey,
            result.Pot);

        return result.Disposition switch
        {
            LotteryRunDisposition.NotFound => NotFound(body),
            LotteryRunDisposition.InvalidRequest => BadRequest(body),
            LotteryRunDisposition.Failed => StatusCode(StatusCodes.Status500InternalServerError, body),
            LotteryRunDisposition.Blocked or LotteryRunDisposition.AlreadyRunning or
                LotteryRunDisposition.AlreadyRun or LotteryRunDisposition.NotAllowed or
                LotteryRunDisposition.RescheduleConflict => Conflict(body),
            _ => Ok(body)
        };
    }
}
