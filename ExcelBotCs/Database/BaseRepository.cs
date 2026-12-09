using System.Linq.Expressions;
using ExcelBotCs.Database.Interfaces;
using ExcelBotCs.Models.Config;
using ExcelBotCs.Models.Database;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ExcelBotCs.Database;

public abstract class BaseRepository<T> : IBaseRepository<T>, IIndexedRepository where T : BaseEntity
{
    protected readonly IMongoClient Client;
    protected readonly IMongoCollection<T> Collection;
    protected readonly IMongoDatabase Database;
    private readonly string? _collectionName;

    /// <param name="collectionName">The collection; defaults to the entity's type name.</param>
    protected BaseRepository(IMongoClient mongoClient, IOptions<DatabaseOptions> databaseOptions,
        string? collectionName = null)
    {
        Client = mongoClient;
        _collectionName = collectionName;

        EnsureDatabaseExists(Client, databaseOptions.Value.DatabaseName, GetCollectionName());

        Database = Client.GetDatabase(databaseOptions.Value.DatabaseName);
        Collection = Database.GetCollection<T>(GetCollectionName());
    }

    public virtual async Task<List<T>> GetAsync()
    {
        return await Collection.Find(entity => true).ToListAsync();
    }

    public virtual async Task<T?> GetAsync(string id)
    {
        return await Collection.Find(entity => entity.Id == id).FirstOrDefaultAsync();
    }

    public async Task CreateAsync(T entity)
    {
        entity.DateCreated = DateTime.UtcNow;
        entity.DateModified = DateTime.UtcNow;
        await Collection.InsertOneAsync(entity);
    }

    public async Task UpdateAsync(string id, T updatedEntity)
    {
        updatedEntity.DateModified = DateTime.UtcNow;
        await Collection.ReplaceOneAsync(entity => entity.Id == id, updatedEntity);
    }

    public async Task DeleteAsync(string id)
    {
        await Collection.DeleteOneAsync(entity => entity.Id == id);
    }

    public async Task UpsertAsync(T entity)
    {
        entity.DateModified = DateTime.UtcNow;
        await Collection.ReplaceOneAsync(e => e.Id == entity.Id, entity, new ReplaceOptions { IsUpsert = true });
    }

    /// <summary>
    ///     The indexes this collection needs. Empty by default; collections that need indexes override it.
    /// </summary>
    protected virtual IReadOnlyList<CreateIndexModel<T>> GetIndexModels()
    {
        return [];
    }

    /// <summary>
    ///     Creates the collection's indexes if they are missing. Idempotent: creating an index that already exists
    ///     with the same name and key is a no-op, so this is safe to run on every deployment.
    /// </summary>
    public async Task EnsureIndexesAsync()
    {
        var indexModels = GetIndexModels();
        if (indexModels.Count > 0) await Collection.Indexes.CreateManyAsync(indexModels);

        await DropObsoleteIndexesAsync();
    }

    /// <summary>
    ///     Names of indexes an earlier version created that a newer, compound index now makes redundant. They are
    ///     dropped after the replacement exists, so a query is never left without an index.
    /// </summary>
    protected virtual IReadOnlyList<string> GetObsoleteIndexNames()
    {
        return [];
    }

    private async Task DropObsoleteIndexesAsync()
    {
        var obsolete = GetObsoleteIndexNames();
        if (obsolete.Count == 0) return;

        using var cursor = await Collection.Indexes.ListAsync();
        var existing = (await cursor.ToListAsync())
            .Select(index => index.GetValue("name", "").AsString)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var name in obsolete.Where(existing.Contains))
            await Collection.Indexes.DropOneAsync(name);
    }

    /// <summary>Builds an ascending key definition; use <see cref="Combine" /> for compound indexes.</summary>
    protected static IndexKeysDefinition<T> Ascending(Expression<Func<T, object>> field)
    {
        return Builders<T>.IndexKeys.Ascending(field);
    }

    /// <summary>Builds a descending key definition; use <see cref="Combine" /> for compound indexes.</summary>
    protected static IndexKeysDefinition<T> Descending(Expression<Func<T, object>> field)
    {
        return Builders<T>.IndexKeys.Descending(field);
    }

    /// <summary>Combines key definitions into a compound key, in the order given.</summary>
    protected static IndexKeysDefinition<T> Combine(params IndexKeysDefinition<T>[] keys)
    {
        return Builders<T>.IndexKeys.Combine(keys);
    }

    /// <summary>Builds an index model with an explicit, deterministic name.</summary>
    protected static CreateIndexModel<T> Index(string name, IndexKeysDefinition<T> keys, bool unique = false)
    {
        return new CreateIndexModel<T>(keys, new CreateIndexOptions { Name = name, Unique = unique });
    }

    /// <summary>Builds a unique index that only covers documents matching <paramref name="partialFilter" />.</summary>
    protected static CreateIndexModel<T> PartialUniqueIndex(string name, IndexKeysDefinition<T> keys,
        FilterDefinition<T> partialFilter)
    {
        return new CreateIndexModel<T>(keys,
            new CreateIndexOptions<T> { Name = name, Unique = true, PartialFilterExpression = partialFilter });
    }

    private void EnsureDatabaseExists(IMongoClient client, string databaseName, string collectionName)
    {
        // Check if the database already exists by listing database names.
        var dbExists = client.ListDatabaseNames().ToList().Contains(databaseName);
        var db = client.GetDatabase(databaseName);

        if (!dbExists)
        {
            // Create the database by creating the initial collection.
            db.CreateCollection(collectionName);
            return;
        }

        // If the DB exists but the target collection is missing, create it as well.
        var existingCollections = db.ListCollectionNames().ToList();
        if (!existingCollections.Contains(collectionName)) db.CreateCollection(collectionName);
    }

    protected virtual string GetCollectionName()
    {
        return _collectionName ?? typeof(T).Name;
    }

    #region Conditional-write helpers

    /// <summary>Shorthand for <c>Builders&lt;T&gt;.Filter</c>.</summary>
    protected static FilterDefinitionBuilder<T> Filter => Builders<T>.Filter;

    /// <summary>Shorthand for <c>Builders&lt;T&gt;.Update</c>.</summary>
    protected static UpdateDefinitionBuilder<T> Update => Builders<T>.Update;

    /// <summary>
    ///     Applies <paramref name="update" /> to the first document matching <paramref name="filter" />. The filter
    ///     carries the precondition (a compare-and-set), so <c>false</c> means it no longer held.
    /// </summary>
    protected async Task<bool> TryUpdateAsync(FilterDefinition<T> filter, UpdateDefinition<T> update)
    {
        var result = await Collection.UpdateOneAsync(filter, update);
        return result.MatchedCount > 0;
    }

    /// <summary>
    ///     <see cref="TryUpdateAsync" /> that returns the document as it is after the update, or <c>null</c> when the
    ///     precondition no longer held.
    /// </summary>
    protected Task<T?> TryUpdateAndGetAsync(FilterDefinition<T> filter, UpdateDefinition<T> update)
    {
        return Collection.FindOneAndUpdateAsync<T?>(filter, update,
            new FindOneAndUpdateOptions<T, T?> { ReturnDocument = ReturnDocument.After });
    }

    /// <summary>
    ///     Upserts on <paramref name="filter" />. A duplicate-key error — two callers inserting the same unique key at
    ///     once — is a lost race, not a failure: the other caller's document stands.
    /// </summary>
    /// <returns>The update result, or <c>null</c> when the upsert lost a race on a unique index.</returns>
    protected async Task<UpdateResult?> UpsertIgnoringDuplicateAsync(FilterDefinition<T> filter,
        UpdateDefinition<T> update)
    {
        try
        {
            return await Collection.UpdateOneAsync(filter, update, new UpdateOptions { IsUpsert = true });
        }
        catch (MongoWriteException exception) when (MongoDuplicateKey.IsDuplicate(exception))
        {
            return null;
        }
    }

    #endregion

    /// <summary>How many documents share each value of <paramref name="key" />, counted by the database.</summary>
    protected async Task<Dictionary<TKey, int>> CountByAsync<TKey>(Expression<Func<T, TKey>> key) where TKey : notnull
    {
        var counts = await Collection.Aggregate()
            .Group(key, group => new { group.Key, Count = group.Count() })
            .ToListAsync();
        return counts.ToDictionary(row => row.Key, row => row.Count);
    }
}
