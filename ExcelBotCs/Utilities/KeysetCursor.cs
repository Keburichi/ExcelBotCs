using System.Buffers.Text;
using System.Text.Json;
using MongoDB.Bson;

namespace ExcelBotCs.Utilities;

/// <summary>A page of a keyset-paginated list and the opaque cursor of the page after it (<c>null</c> on the last).</summary>
public sealed record KeysetPage<T>(IReadOnlyList<T> Items, string? NextCursor);

/// <summary>
///     The opaque keyset cursor shared by every paginated lottery list (spec §5.4, §5.8). It carries the previous page's
///     last row — the anchor — as base64url JSON, so the client treats it as opaque and cannot hand-build a position the
///     ordering cannot serve, and it still anchors the page when that row is deleted.
/// </summary>
public static class KeysetCursor
{
    /// <summary>
    ///     Reads the cursor a request sent. No cursor (null or blank) is the first page: <c>true</c> with a <c>null</c>
    ///     anchor. <c>false</c> means the value is not a cursor this endpoint issued, which the caller answers with a
    ///     typed 400 instead of silently starting over.
    /// </summary>
    /// <param name="isValid">Rejects a well-formed anchor whose values the ordering cannot use.</param>
    public static bool TryRead<TAnchor>(string? cursor, out TAnchor? anchor, Func<TAnchor, bool>? isValid = null)
        where TAnchor : class
    {
        anchor = null;
        if (string.IsNullOrWhiteSpace(cursor)) return true;
        if (!Base64Url.IsValid(cursor)) return false;

        try
        {
            anchor = JsonSerializer.Deserialize<TAnchor>(Base64Url.DecodeFromChars(cursor));
        }
        catch (JsonException)
        {
            return false;
        }

        if (anchor is not null && (isValid?.Invoke(anchor) ?? true)) return true;

        anchor = null;
        return false;
    }

    public static string Encode<TAnchor>(TAnchor anchor)
    {
        return Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(anchor));
    }

    /// <summary>
    ///     Turns the rows of a <c>limit + 1</c> query into a page: the extra row only tells that another page exists, and
    ///     the last row kept becomes the next cursor.
    /// </summary>
    public static KeysetPage<T> ToPage<T, TAnchor>(IReadOnlyList<T> rows, int pageSize, Func<T, TAnchor> anchorOf)
    {
        if (rows.Count <= pageSize) return new KeysetPage<T>(rows, null);

        var page = rows.Take(pageSize).ToList();
        return new KeysetPage<T>(page, page.Count == 0 ? null : Encode(anchorOf(page[^1])));
    }

    /// <summary>Whether an anchor id can be a Mongo document id; anything else would make the driver throw.</summary>
    public static bool IsDocumentId(string? id)
    {
        return ObjectId.TryParse(id, out _);
    }
}
