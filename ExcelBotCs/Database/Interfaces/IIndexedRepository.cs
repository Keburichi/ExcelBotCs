namespace ExcelBotCs.Database.Interfaces;

/// <summary>A repository whose collection declares indexes; the index migration runs every registered one.</summary>
public interface IIndexedRepository
{
    /// <summary>Creates the collection's indexes if they are missing and drops obsolete ones. Idempotent.</summary>
    Task EnsureIndexesAsync();
}
