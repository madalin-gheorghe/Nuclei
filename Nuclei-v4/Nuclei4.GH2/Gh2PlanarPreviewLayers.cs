using System.Linq;
using Grasshopper2.Doc;
using Rhino.Display;

namespace Nuclei4.GH2
{
    /// <summary>Compose 2D previews once, independently of component insertion order.</summary>
    internal static class Gh2PlanarPreviewLayers
    {
        static readonly PlanarConduit conduit = new PlanarConduit();
        internal static void EnsureEnabled() => conduit.Enabled = true;

        internal static bool HasPlanarVoxelBackground(Document doc) => doc != null &&
            doc.Objects.PrimaryAndSecondary.OfType<Gh2VoxelPreviewComponent>().Any(v =>
                v.Display != ObjectDisplay.Hidden && v.HasPlanarFrame);

        sealed class PlanarConduit : DisplayConduit
        {
            protected override void PostDrawObjects(DrawEventArgs e)
            {
                foreach (Document doc in Document.AllDocuments)
                {
                    if (doc.State != DocumentState.Active || !doc.Display.Enabled || !doc.Display.DrawMeshes) continue;
                    var objects = doc.Objects.PrimaryAndSecondary.Where(o =>
                        o.ParentObject == null && o.Display != ObjectDisplay.Hidden
                        && (!doc.Display.OnlySelected || o.Selected)).ToArray();
                    var voxels = objects.OfType<Gh2VoxelPreviewComponent>().Where(o => o.HasPlanarFrame).ToArray();
                    foreach (var voxel in voxels) voxel.DrawFrame(e.Display);
                    // CPU fallbacks use the same overlay semantics as D3D particles/trails.
                    e.Display.PushDepthTesting(false);
                    e.Display.PushDepthWriting(false);
                    try
                    {
                        foreach (var trail in objects.OfType<ParticleTrailPreview>().Where(o => o.HasPlanarFrame))
                            trail.DrawFrame(e.Display, voxels.Length == 0);
                        foreach (var particle in objects.OfType<Gh2ParticlePreviewComponent>().Where(o => o.HasPlanarFrame))
                            particle.DrawFrame(e.Display);
                    }
                    finally
                    {
                        e.Display.PopDepthWriting();
                        e.Display.PopDepthTesting();
                    }
                }
            }
        }
    }
}
