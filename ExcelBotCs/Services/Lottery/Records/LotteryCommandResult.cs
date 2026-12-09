using ExcelBotCs.Modules.Lottery;

namespace ExcelBotCs.Services.Lottery.Records;

/// <summary>
///     The codes every admin mutation answers with (they are part of the JSON API), so the page reacts to a code and
///     never parses prose. The controller maps each one to its HTTP status in one place.
/// </summary>
public static class LotteryCommandCode
{
    /// <summary>The mutation changed something (a payout moved, settings were saved).</summary>
    public const string Updated = "updated";

    /// <summary>The request asked for the state that is already stored (a second click); nothing changed.</summary>
    public const string Unchanged = "unchanged";

    public const string Created = "created";
    public const string Removed = "removed";
    public const string Assigned = "assigned";

    /// <summary>A pot correction was recorded (possibly clamped, possibly replayed from its idempotency key).</summary>
    public const string Applied = "applied";

    public const string NotFound = "not-found";

    /// <summary>The request failed validation; <see cref="LotteryCommandResult{T}.Errors" /> names the fields.</summary>
    public const string Invalid = "invalid";

    public const string InvalidStatus = "invalid-status";

    /// <summary>An in-pool item with that name already exists.</summary>
    public const string Duplicate = "duplicate";

    /// <summary>The prize already belongs to a winner.</summary>
    public const string Awarded = "awarded";

    /// <summary>The state machine does not allow the move, or another admin moved the record first.</summary>
    public const string InvalidTransition = "invalid-transition";
}

/// <summary>
///     The outcome of one admin mutation: a code from <see cref="LotteryCommandCode" />, the message the page shows
///     verbatim, the resulting value on success and the per-field errors of a rejected form.
/// </summary>
public sealed record LotteryCommandResult<T>(
    bool Success,
    string Code,
    string Message,
    T? Value,
    IReadOnlyList<LotterySettingsValidationError> Errors)
{
    public static implicit operator LotteryCommandResult<T>(LotteryCommandFailure failure)
    {
        return new LotteryCommandResult<T>(false, failure.Code, failure.Message, default, failure.Errors);
    }
}

/// <summary>A rejection that converts to the <see cref="LotteryCommandResult{T}" /> of whichever command returns it.</summary>
public readonly record struct LotteryCommandFailure(
    string Code,
    string Message,
    IReadOnlyList<LotterySettingsValidationError> Errors);

public static class LotteryCommand
{
    public static LotteryCommandResult<T> Ok<T>(string code, string message, T value)
    {
        return new LotteryCommandResult<T>(true, code, message, value, []);
    }

    public static LotteryCommandFailure Fail(string code, string message,
        IReadOnlyList<LotterySettingsValidationError>? errors = null)
    {
        return new LotteryCommandFailure(code, message, errors ?? []);
    }

    /// <summary>A form rejected field by field.</summary>
    public static LotteryCommandFailure Invalid(IReadOnlyList<LotterySettingsValidationError> errors,
        string message = "The request is invalid.")
    {
        return new LotteryCommandFailure(LotteryCommandCode.Invalid, message, errors);
    }
}

/// <summary>A pot correction as recorded: the pot afterwards and the ledger entry (stored or replayed).</summary>
public sealed record LotteryPotCorrection(long Balance, LotteryPotLedgerEntry Entry, bool Replayed);

/// <summary>A settled payout and the pool items a forfeit handed back.</summary>
public sealed record LotteryPayoutUpdate(LotteryPayoutRow Row, IReadOnlyList<LotteryPrize> ReturnedPrizes);

/// <summary>A prize assigned to a winner, and the winner row with the item added.</summary>
public sealed record LotteryPrizeAssignment(LotteryPrize Prize, LotteryPayoutRow Winner);
