using ExcelBotCs.Database;
using ExcelBotCs.Models.Database;
using ExcelBotCs.Utilities;
using MongoDB.Bson.Serialization.Attributes;

namespace ExcelBotCs.Modules.Lottery;

/// <summary>
///     One append-only change to the pot. The current pot is the <see cref="BalanceAfter" /> of the newest entry;
///     there is no separate balance document. <see cref="IdempotencyKey" /> is unique so a retried write cannot
///     double-count.
/// </summary>
public class LotteryPotLedgerEntry : BaseEntity
{
    /// <summary><c>null</c> for the opening balance, which belongs to no round.</summary>
    public LotteryRoundKey? RoundKey { get; set; }

    [BsonSerializer(typeof(WireValueEnumSerializer<LotteryPotLedgerType>))]
    public LotteryPotLedgerType Type { get; set; }

    /// <summary>The admin's own type name; set only when <see cref="Type" /> is <see cref="LotteryPotLedgerType.Custom" />.</summary>
    [BsonIgnoreIfNull]
    public string? CustomType { get; set; }

    /// <summary>Signed amount: <c>payout</c> is negative, other types are positive unless a correction is negative.</summary>
    public long Amount { get; set; }

    public string Reason { get; set; } = string.Empty;
    public ulong? ActorDiscordId { get; set; }

    /// <summary>The pot after applying <see cref="Amount" />.</summary>
    public long BalanceAfter { get; set; }

    /// <summary>Unique per entry; a retried operation reuses its key instead of appending a second entry.</summary>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>
    ///     The entry's position in the ledger chain: the previous head's sequence plus one, unique. Two writers that read
    ///     the same head both try to take the same sequence and the unique index rejects one of them, so no two
    ///     <see cref="BalanceAfter" /> values are ever computed from the same balance. <c>null</c> (not stored) for
    ///     entries written before the sequence existed, such as the hand-inserted opening balance.
    /// </summary>
    [BsonIgnoreIfNull]
    public long? Sequence { get; set; }
}
