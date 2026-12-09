namespace ExcelBotCs.Database.Interfaces;

/// <summary>
///     Creates the indexes of every registered <see cref="IIndexedRepository" />. Collections are created by the
///     repositories; the indexes need an explicit, idempotent migration step, so this runs from the one-shot
///     maintenance command and from tests.
/// </summary>
public interface IRepositoryIndexInitializer
{
    Task EnsureIndexesAsync();
}
