using Microsoft.Extensions.Caching.Memory;
using System;
using System.Linq;

namespace osafw;

public class FwCache
{
    public static IMemoryCache MemoryCache { get; set; } = new MemoryCache(new MemoryCacheOptions());

    public FwDict request_cache = []; // request level cache

    // ******** application-level cache with IMemoryCache ***********

    public static object? getValue(string key)
    {
        return MemoryCache.Get(key);
    }

    /// <summary>
    /// Stores a cache value, defaulting expiration to 3600 seconds. Zero disables timed expiration; removal, eviction and cache clear still apply.
    /// </summary>
    public static void setValue(string key, object? value, int expire_seconds = 3600)
    {
        if (expire_seconds == 0)
            MemoryCache.Set(key, value);
        else
            MemoryCache.Set(key, value, TimeSpan.FromSeconds(expire_seconds));
    }

    // Session flags must survive the regular cache reset until their expiration.
    internal static void setRetainedValue(string key, object value, TimeSpan expiration)
    {
        MemoryCache.Set(key, value, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = expiration,
            Priority = CacheItemPriority.NeverRemove
        });
    }

    // remove one key from cache
    public static void remove(string key)
    {
        MemoryCache.Remove(key);
    }

    // clear whole cache
    public static void clear()
    {
        if (MemoryCache is MemoryCache memoryCache)
        {
            memoryCache.Compact(1.0); // Preserve unexpired retained entries.
        }
    }

    protected static object? serialize(object? data)
    {
        if (data == null)
            return null;

        try
        {
            // serialize in cache because when read - need object clone, not original object
            return Utils.serialize(data);
        }
        catch (Exception)
        {
            // If serialization fails, store the original value.
            return data;
        }
    }

    protected static object? deserialize(object? data)
    {
        if (data == null)
        {
            return null;
        }
        // Check if the result is a string - it might be a serialized object.
        if (data is string serialized_string)
        {
            try
            {
                // Attempt to deserialize the string back into an object.
                return Utils.deserialize(serialized_string);
            }
            catch (Exception)
            {
                // If deserialization fails, return the serialized string as is.
                return serialized_string;
            }
        }
        return data;
    }

    // ******** request-level cache ***********

    /// <summary>
    /// Reads a value from the per-request cache.
    /// </summary>
    /// <returns>FwRow, FwList, other value or null - since objects in cache serialized using json when stored</returns>
    public object? getRequestValue(string key)
    {
        var result = request_cache[key];
        return deserialize(result);
    }
    private sealed record CachedRow(FwDict Values);

    // Database row values are scalar, except binary columns, which need a separate buffer.
    private static FwDict copyRowValues(FwDict values)
    {
        var copy = new FwDict(values);
        foreach (var key in copy.Keys.ToArray())
        {
            if (copy[key] is byte[] bytes)
                copy[key] = bytes.Clone();
        }
        return copy;
    }

    /// <summary>Caches a detached database-row snapshot without applying JSON attributes or changing scalar types.</summary>
    public void setRequestRow(string key, object row)
    {
        try
        {
            request_cache[key] = new CachedRow(copyRowValues(row.toFwDict()));
        }
        catch (Exception)
        {
            // A DTO with an indexer, unreadable property or throwing getter can still be read from the DB.
            request_cache.Remove(key);
        }
    }

    /// <summary>Materializes a fresh DTO using the same property mapping as database reads, or null on a cache miss.</summary>
    public T? getRequestRow<T>(string key) where T : class, new()
    {
        try
        {
            return request_cache[key] is CachedRow row ? copyRowValues(row.Values).to<T>() : null;
        }
        catch (Exception)
        {
            request_cache.Remove(key);
            return null;
        }
    }

    public void setRequestValue(string key, object? value)
    {
        request_cache[key] = serialize(value);
    }
    // remove one key from request cache
    public void requestRemove(string key)
    {
        request_cache.Remove(key);
    }


    /// <summary>
    /// remove all keys with prefix from the request cache
    /// </summary>
    /// <param name="prefix">prefix key</param>
    public void requestRemoveWithPrefix(string prefix)
    {
        var plen = prefix.Length;
        var keys = new StrList(request_cache.Keys);
        foreach (string key in keys)
        {
            if (key.Length > plen && key[..plen] == prefix)
            {
                request_cache.Remove(key);
            }
        }
    }

    // clear whole request cache
    public void requestClear()
    {
        request_cache.Clear();
    }
}
