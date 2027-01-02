using System;
using System.Collections.Generic;

namespace BallKick.SimCore.Assets
{
    /// <summary>
    /// Row projection of public/catalog.assets filtered by app_scope = 'ball-kick'.
    /// </summary>
    public readonly struct CatalogAssetRecord
    {
        public string AppScope { get; }
        public string AssetKey { get; }
        public string Category { get; }
        public string Url { get; }
        public string UrlHash { get; }

        public CatalogAssetRecord(
            string appScope,
            string assetKey,
            string category,
            string url,
            string urlHash)
        {
            AppScope = appScope ?? string.Empty;
            AssetKey = assetKey ?? string.Empty;
            Category = category ?? string.Empty;
            Url = url ?? string.Empty;
            UrlHash = urlHash ?? string.Empty;
        }
    }

    /// <summary>
    /// Runtime catalog.assets hot-swap resolver. Tracks versioned URL hashes for
    /// app_scope = 'ball-kick' and invalidates RemoteAssetCache entries automatically
    /// when a remote URL hash changes — zero app rebuild required.
    /// </summary>
    public sealed class AssetHotSwapResolver
    {
        public const string RequiredAppScope = "ball-kick";

        private readonly RemoteAssetCache _cache;
        private readonly Dictionary<string, CatalogAssetRecord> _activeManifest =
            new Dictionary<string, CatalogAssetRecord>(StringComparer.Ordinal);

        public int ActiveAssetCount => _activeManifest.Count;
        public int InvalidationsCount { get; private set; }

        public AssetHotSwapResolver(RemoteAssetCache cache)
        {
            _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        }

        /// <summary>
        /// Refreshes active manifest from catalog.assets rows (ignoring other app_scopes)
        /// and invalidates any cached entry whose URL hash changed.
        /// </summary>
        public int ApplyCatalogRefresh(IEnumerable<CatalogAssetRecord> rows)
        {
            if (rows == null) throw new ArgumentNullException(nameof(rows));
            int invalidatedThisPass = 0;

            foreach (CatalogAssetRecord row in rows)
            {
                if (!string.Equals(row.AppScope, RequiredAppScope, StringComparison.Ordinal))
                {
                    continue;
                }
                if (string.IsNullOrWhiteSpace(row.AssetKey))
                {
                    continue;
                }

                if (_activeManifest.TryGetValue(row.AssetKey, out CatalogAssetRecord prev)
                    && !string.Equals(prev.UrlHash, row.UrlHash, StringComparison.Ordinal))
                {
                    if (_cache.Invalidate(row.AssetKey))
                    {
                        invalidatedThisPass++;
                        InvalidationsCount++;
                    }
                }
                else if (_cache.TryGetCached(row.AssetKey, out CachedAssetEntry cached)
                    && !string.Equals(cached.ContentHash, row.UrlHash, StringComparison.Ordinal))
                {
                    _cache.Invalidate(row.AssetKey);
                    invalidatedThisPass++;
                    InvalidationsCount++;
                }

                _activeManifest[row.AssetKey] = row;
            }

            return invalidatedThisPass;
        }

        public AssetResolveResult ResolveActive(string assetKey, bool isOnline)
        {
            if (_activeManifest.TryGetValue(assetKey, out CatalogAssetRecord rec))
            {
                return _cache.Resolve(
                    rec.AssetKey,
                    rec.Category,
                    rec.AssetKey,
                    isOnline,
                    expectedHash: rec.UrlHash,
                    overrideUrl: rec.Url);
            }

            return _cache.Resolve(assetKey, "misc", assetKey, isOnline);
        }
    }
}
