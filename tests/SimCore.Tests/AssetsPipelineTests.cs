using BallKick.SimCore.Assets;
using Xunit;

namespace BallKick.SimCore.Tests
{
    public class AssetsPipelineTests
    {
        [Fact]
        public void RemoteAssetCache_PrefersLocalCache_ThenCdn_ThenGreyboxOfflineFallback()
        {
            var cache = new RemoteAssetCache();

            // Cold offline -> greybox primitive fallback.
            AssetResolveResult offline = cache.Resolve("ball_standard", "balls", "ball_standard.png", isOnline: false);
            Assert.Equal(AssetResolutionSource.GreyboxFallback, offline.Source);
            Assert.StartsWith("greybox://", offline.Location);

            // Cold online -> canonical Cloudflare R2 CDN URL.
            AssetResolveResult online = cache.Resolve("ball_standard", "balls", "ball_standard.png", isOnline: true, expectedHash: "h1");
            Assert.Equal(AssetResolutionSource.RemoteCdn, online.Source);
            Assert.Equal("https://cdn.sunshade.icu/assets/ball-kick/balls/ball_standard.png", online.Location);

            // Warm cache -> local disk served even in airplane mode!
            cache.StoreLocal("ball_standard", online.Location, "h1", "/cache/ball_standard_h1.png");
            AssetResolveResult cached = cache.Resolve("ball_standard", "balls", "ball_standard.png", isOnline: false, expectedHash: "h1");
            Assert.Equal(AssetResolutionSource.LocalCache, cached.Source);
            Assert.Equal("/cache/ball_standard_h1.png", cached.Location);
        }

        [Fact]
        public void AssetHotSwapResolver_FiltersByAppScope_AndInvalidatesOnUrlHashChange()
        {
            var cache = new RemoteAssetCache();
            var resolver = new AssetHotSwapResolver(cache);

            // Seed v1 manifest + warm local cache.
            resolver.ApplyCatalogRefresh(new[]
            {
                new CatalogAssetRecord("other-app", "ball_skin_magic", "balls", "https://cdn.sunshade.icu/other.png", "other-h"),
                new CatalogAssetRecord("ball-kick", "ball_skin_magic", "balls", "https://cdn.sunshade.icu/assets/ball-kick/balls/magic_v1.png", "hash-v1"),
            });
            Assert.Equal(1, resolver.ActiveAssetCount);

            cache.StoreLocal("ball_skin_magic", "https://cdn.sunshade.icu/assets/ball-kick/balls/magic_v1.png", "hash-v1", "/cache/magic_v1.png");
            Assert.Equal(AssetResolutionSource.LocalCache, resolver.ResolveActive("ball_skin_magic", isOnline: true).Source);

            // Swap URL hash -> cache invalidated cleanly, next refresh returns v2 URL without rebuild.
            int invalidated = resolver.ApplyCatalogRefresh(new[]
            {
                new CatalogAssetRecord("ball-kick", "ball_skin_magic", "balls", "https://cdn.sunshade.icu/assets/ball-kick/balls/magic_v2.png", "hash-v2"),
            });
            Assert.Equal(1, invalidated);
            Assert.Equal(1, resolver.InvalidationsCount);

            AssetResolveResult swapped = resolver.ResolveActive("ball_skin_magic", isOnline: true);
            Assert.Equal(AssetResolutionSource.RemoteCdn, swapped.Source);
            Assert.Equal("https://cdn.sunshade.icu/assets/ball-kick/balls/magic_v2.png", swapped.Location);
            Assert.Equal("hash-v2", swapped.ContentHash);
        }
    }
}
