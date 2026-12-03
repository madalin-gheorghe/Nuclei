using System;
using System.Reflection;
using Grasshopper2.Doc;
using Grasshopper2.Doc.Migration;
using Grasshopper2.Interop;

namespace Nuclei4.GH2
{
    /// <summary>Transfers the embedded V4 map image alongside the standard port migration.</summary>
    public sealed class NucleiGh1ImageMapperMigrator : IMigrateComponent, IMigrateBase
    {
        private readonly IMigrateComponent inner;

        public NucleiGh1ImageMapperMigrator(IMigrateComponent inner) =>
            this.inner = inner ?? throw new ArgumentNullException(nameof(inner));

        public Guid Grasshopper1Id => inner.Grasshopper1Id;

        public IDocumentObject Migrate(IGH_Component component)
        {
            if (component == null) throw new ArgumentNullException(nameof(component));
            object legacy = component.UnderlyingObject ??
                throw new InvalidOperationException("The GH1 image mapper is unavailable.");
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo bytesField = legacy.GetType().GetField("embeddedImage", flags);
            FieldInfo nameField = legacy.GetType().GetField("imageName", flags);
            if (bytesField?.FieldType != typeof(byte[]) || nameField?.FieldType != typeof(string))
                throw new InvalidOperationException("The GH1 image mapper image fields were not found.");

            if (!(inner.Migrate(component) is Gh2VoxelImageMapper migrated))
                throw new InvalidOperationException("The GH1 image mapper did not migrate to its GH2 counterpart.");
            migrated.ImportEmbeddedImage((byte[])bytesField.GetValue(legacy), (string)nameField.GetValue(legacy));
            return migrated;
        }
    }
}
