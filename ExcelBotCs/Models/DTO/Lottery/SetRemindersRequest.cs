using System.ComponentModel.DataAnnotations;

namespace ExcelBotCs.Models.DTO.Lottery;

/// <summary>The reminder toggle request; <c>Enabled</c> is required so a typo cannot silently turn reminders off.</summary>
public sealed record SetRemindersRequest([Required] bool? Enabled);
