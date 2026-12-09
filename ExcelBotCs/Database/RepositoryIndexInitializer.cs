using ExcelBotCs.Database.Interfaces;

namespace ExcelBotCs.Database;

/// <summary>
///     The index migration (see docs/lottery/operations.md): every repository registered as an
///     <see cref="IIndexedRepository" /> creates its indexes and drops the ones it made obsolete. A new collection joins
///     the migration by being registered, not by being added here.
/// </summary>
public class RepositoryIndexInitializer : IRepositoryIndexInitializer
{
    private readonly ILogger<RepositoryIndexInitializer> _logger;
    private readonly IEnumerable<IIndexedRepository> _repositories;

    public RepositoryIndexInitializer(IEnumerable<IIndexedRepository> repositories,
        ILogger<RepositoryIndexInitializer> logger)
    {
        _repositories = repositories;
        _logger = logger;
    }

    public async Task EnsureIndexesAsync()
    {
        foreach (var repository in _repositories) await repository.EnsureIndexesAsync();

        _logger.LogInformation("Repository indexes are in place");
    }
}
