using ExcelBotCs.Models.Database;

namespace ExcelBotCs.Database.Interfaces;

public interface IMemberRepository : IBaseRepository<Member>
{
    Task<Member> GetByDiscordId(string discordId);
    Task<Member> GetByLodestoneId(string lodestoneId);

    /// <summary>The members with any of the given Discord ids; ids without a member are skipped.</summary>
    Task<List<Member>> GetByDiscordIds(IEnumerable<string> discordIds);
}