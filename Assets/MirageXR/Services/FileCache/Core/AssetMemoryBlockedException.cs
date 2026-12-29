using System;

namespace MirageXR.FileCache
{
    /// <summary>
    /// Thrown by a <see cref="CachedFileProvider.LoadAsync{T}"/> loader when an asset is valid on disk
    /// but rejected by the platform memory guard so the cache entry is neither deleted nor re-downloaded.
    /// </summary>
    public sealed class AssetMemoryBlockedException : Exception
    {
        public AssetMemoryBlockedException(string message) : base(message)
        {
        }
    }
}
