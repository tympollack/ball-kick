using System;
using System.Collections.Generic;

namespace BallKick.SimCore.Materials
{
    /// <summary>
    /// Data-driven lookup matrix of physical material properties governing bounce,
    /// roll drag, spin grip, shatter velocity thresholds, and ballistic pass-through.
    /// </summary>
    public sealed class SurfaceMaterialMatrix
    {
        private readonly Dictionary<string, SurfaceMaterial> _materials;

        public IReadOnlyCollection<SurfaceMaterial> All => _materials.Values;

        public SurfaceMaterialMatrix(IEnumerable<SurfaceMaterial> materials)
        {
            _materials = new Dictionary<string, SurfaceMaterial>(StringComparer.OrdinalIgnoreCase);
            foreach (var mat in materials)
            {
                _materials[mat.Id] = mat;
            }
        }

        public SurfaceMaterial Get(string id)
        {
            if (_materials.TryGetValue(id, out var mat))
            {
                return mat;
            }
            return _materials["wood"];
        }

        public bool Contains(string id) => _materials.ContainsKey(id);

        public static SurfaceMaterialMatrix CreateDefault()
        {
            return new SurfaceMaterialMatrix(new[]
            {
                new SurfaceMaterial("glass",       0.30f, 0.08f, 0.25f,  4.2f, passThroughOnShatter: true,  shatterSpeedRetention: 0.84f),
                new SurfaceMaterial("ceramic",     0.25f, 0.14f, 0.35f,  5.0f, passThroughOnShatter: true,  shatterSpeedRetention: 0.72f),
                new SurfaceMaterial("porcelain",   0.18f, 0.12f, 0.30f,  3.6f, passThroughOnShatter: true,  shatterSpeedRetention: 0.80f),
                new SurfaceMaterial("electronics", 0.20f, 0.20f, 0.45f,  5.8f, passThroughOnShatter: false, shatterSpeedRetention: 0.45f),
                new SurfaceMaterial("drywall",     0.32f, 0.22f, 0.40f,  9.5f, passThroughOnShatter: false, shatterSpeedRetention: 0.55f),
                new SurfaceMaterial("wood",        0.58f, 0.20f, 0.55f, 99.0f),
                new SurfaceMaterial("brick",       0.68f, 0.16f, 0.60f, 99.0f),
                new SurfaceMaterial("chain_link",  0.80f, 0.12f, 0.45f, 99.0f),
                new SurfaceMaterial("turf",        0.48f, 0.38f, 0.75f, 99.0f),
                new SurfaceMaterial("asphalt",     0.64f, 0.18f, 0.65f, 99.0f),
                new SurfaceMaterial("fabric",      0.82f, 0.28f, 0.80f, 99.0f),
                new SurfaceMaterial("metal",       0.74f, 0.10f, 0.35f, 99.0f),
                new SurfaceMaterial("plastic",     0.62f, 0.22f, 0.50f,  3.8f, passThroughOnShatter: false, shatterSpeedRetention: 0.88f),
            });
        }
    }
}
