using System;
using System.Collections.Generic;

namespace BallKick.SimCore.Assets
{
    public enum AssetResolutionSource : byte
    {
        LocalCache = 0,
        RemoteCdn = 1,
        GreyboxFallback = 2
    }

    public readonly struct CachedAssetEntry
    {
        public string AssetKey { get; }
        public string ResolvedUrl { get; }
        public string ContentHash { get; }
        public string LocalPath { get; }

        public CachedAssetEntry(string assetKey, string resolvedUrl, string contentHash, string localPath)
        {
            AssetKey = assetKey;
            ResolvedUrl = resolvedUrl;
            ContentHash = contentHash;
            LocalPath = localPath;
        }
    }

    public readonly struct AssetResolveResult
    {
        public AssetResolutionSource Source { get; }
        public string AssetKey { get; }
        public string Location { get; }
        public string ContentHash { get; }

        public AssetResolveResult(AssetResolutionSource source, string assetKey, string location, string contentHash)
        {
            Source = source;
            AssetKey = assetKey;
            Location = location;
            ContentHash = contentHash;
        }
    }

    /// <summary>
    /// Local-cache-first asset resolver backed by Cloudflare R2 CDN URLs with graceful
    /// greybox primitive fallback when offline (airplane mode). Zero UnityEngine imports.
    /// </summary>
    public sealed class RemoteAssetCache
    {
        public const string DefaultCdnBase = "https://cdn.sunshade.icu/assets/ball-kick";

        private readonly Dictionary<string, CachedAssetEntry> _cache =
            new Dictionary<string, CachedAssetEntry>(StringComparer.Ordinal);

        public string CdnBaseUrl { get; }
        public int CachedCount => _cache.Count;

        public RemoteAssetCache(string cdnBaseUrl = DefaultCdnBase)
        {
            CdnBaseUrl = string.IsNullOrWhiteSpace(cdnBaseUrl)
                ? DefaultCdnBase
                : cdnBaseUrl.TrimEnd('/');
        }

        public string BuildCdnUrl(string category, string keyWithExt)
        {
            string cat = (category ?? string.Empty).Trim('/');
            string key = (keyWithExt ?? string.Empty).Trim('/');
            return $"{CdnBaseUrl}/{cat}/{key}";
        }

        public void StoreLocal(string assetKey, string resolvedUrl, string contentHash, string localPath)
        {
            if (string.IsNullOrWhiteSpace(assetKey)) return;
            _cache[assetKey] = new CachedAssetEntry(
                assetKey,
                resolvedUrl ?? string.Empty,
                contentHash ?? string.Empty,
                localPath ?? string.Empty);
        }

        public bool Invalidate(string assetKey) => _cache.Remove(assetKey);

        public bool TryGetCached(string assetKey, out CachedAssetEntry entry) =>
            _cache.TryGetValue(assetKey, out entry);

        /// <summary>
        /// Checks local disk cache first (requiring matching hash when expectedHash is given),
        /// then CDN when online, otherwise falls back cleanly to greybox primitives.
        /// </summary>
        public AssetResolveResult Resolve(
            string assetKey,
            string category,
            string keyWithExt,
            bool isOnline,
            string expectedHash = "",
            string overrideUrl = "")
        {
            if (_cache.TryGetValue(assetKey, out CachedAssetEntry cached))
            {
                bool hashMatches = string.IsNullOrEmpty(expectedHash)
                    || string.Equals(cached.ContentHash, expectedHash, StringComparison.Ordinal);
                if (hashMatches)
                {
                    return new AssetResolveResult(AssetResolutionSource.LocalCache, assetKey, cached.LocalPath, cached.ContentHash);
                }
                // Hash changed -> invalidate stale cache entry cleanly.
                _cache.Remove(assetKey);
            }

            if (isOnline)
            {
                string url = !string.IsNullOrWhiteSpace(overrideUrl)
                    ? overrideUrl
                    : BuildCdnUrl(category, keyWithExt);
                return new AssetResolveResult(AssetResolutionSource.RemoteCdn, assetKey, url, expectedHash);
            }

            return new AssetResolveResult(AssetResolutionSource.GreyboxFallback, assetKey, $"greybox://{assetKey}", string.Empty);
        }
    }
}
