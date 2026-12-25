using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using Eto.Forms;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;
using Nuclei4;

namespace Nuclei4.GH2
{
    /// <summary>Maps an embedded image to a 2D V4 voxel field using the shared V4 GPU mapper.</summary>
    [IoId("d33e509c-f8ae-41b3-83e3-40e33685396f")]
    public sealed class Gh2VoxelImageMapper : NucleiGh2Component, IContextMenuAware
    {
        static readonly Name ImageBytesName = new Name("EmbeddedMapImage");
        static readonly Name ImageNameName = new Name("MapImageName");
        byte[] embeddedImage;
        string imageName;
        string imageError;
        int[] pixels;
        int imageWidth, imageHeight;
        GpuImageMapper gpu;
        float[] mappedValues;
        int cachedX, cachedY, cachedZ;
        double cachedStart, cachedEnd;
        bool cachedClamp;
        VoxelGridData cachedInput, cachedOutput;
        int cachedType = -1;

        public Gh2VoxelImageMapper()
            : base(new Nomen("Image Mapper for Voxels", "Image Mapper", "Nuclei", "Environment"))
        {
            DocumentChanged += OnDocumentChanged;
        }

        public Gh2VoxelImageMapper(IReader reader) : base(reader)
        {
            Gh2VoxelTypeChoices.MigratePresets(this);
            DocumentChanged += OnDocumentChanged;
            RestoreImage(reader);
        }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddGeneric("Voxels", "voxels", "A 2D voxel field in XY, XZ or YZ.", Access.Item);
            Gh2VoxelTypeChoices.AddPresets(adder, "V4 value index: 0–6.");
            adder.AddNumber("Target Start", "targetStart", "Value assigned to black; may exceed Target End to reverse the mapping.", Gh2Input.Number(0), Access.Item, Requirement.MustExist);
            adder.AddNumber("Target End", "targetEnd", "Value assigned to white. Equal endpoints create a constant map.", Gh2Input.Number(1), Access.Item, Requirement.MustExist);
        }

        protected override void AddOutputs(OutputAdder adder) =>
            adder.AddGeneric("Output Voxels", "voxels", "Voxel field with the selected property defined by the remapped image.", Access.Item);

        protected override void Process(IDataAccess access)
        {
            Gh2VoxelTypeChoices.MigrateList(this);
            Label = string.Empty;
            VoxelField field = Gh2DataAccess.GetVoxelField(access, 0, Globals.voxelSize);
            access.GetItem(1, out int type);
            access.GetItem(2, out double start);
            access.GetItem(3, out double end);
            if (field == null)
            {
                // V4 silently returns when its voxel-field adapter cannot resolve the input.
                return;
            }

            VoxelGridData data = field.Data;
            if (data.ResX <= 0 || data.ResY <= 0 || data.ResZ <= 0 || (data.ResX > 1 && data.ResY > 1 && data.ResZ > 1))
            {
                Label = "Only 2D Voxel Field Allowed";
                access.AddError("Only 2D Voxel Field Allowed", "Use a field in the XY, XZ or YZ plane, or a one-dimensional field.");
                return;
            }
            if (data.Count == 0 || data.ActiveCount == 0)
            {
                Label = "Voxel field is empty";
                access.AddWarning("Voxel field is empty", "Provide at least one active voxel.");
                return;
            }
            if ((type < 0 || type > 6) && type != VoxelPreviewField.AntFood)
            {
                Label = "Choose a valid voxel value Type";
                access.AddError("Choose a valid voxel value Type", "Supported V4 values are 0–6.");
                return;
            }
            if (!Finite(start) || !Finite(end))
            {
                Label = "Target values must be finite and within float range";
                access.AddError("Target values must be finite and within float range", "Use finite numeric endpoints.");
                return;
            }
            if (pixels == null)
            {
                string message = imageError ?? "Double-click to choose an image";
                Label = message;
                access.AddWarning(message, "Image data is embedded in the Grasshopper definition.");
                return;
            }

            int horizontal = data.ResZ == 1 || data.ResY == 1 ? data.ResX : data.ResY;
            int vertical = data.ResZ == 1 ? data.ResY : data.ResZ;
            bool stretched = (long)horizontal * imageHeight != (long)vertical * imageWidth;
            bool clamp = type == 0 || type == 1;
            try
            {
                if (mappedValues == null || cachedX != data.ResX || cachedY != data.ResY || cachedZ != data.ResZ
                    || cachedStart != start || cachedEnd != end || cachedClamp != clamp)
                {
                    if (gpu == null) gpu = new GpuImageMapper();
                    mappedValues = gpu.Map(pixels, imageWidth, imageHeight, data.ResX, data.ResY, data.ResZ, (float)start, (float)end, clamp);
                    cachedX = data.ResX; cachedY = data.ResY; cachedZ = data.ResZ;
                    cachedStart = start; cachedEnd = end; cachedClamp = clamp;
                    cachedInput = null; cachedOutput = null;
                }

                if (!ReferenceEquals(cachedInput, data) || cachedType != type)
                {
                    float[] values = mappedValues;
                    if (!data.AllVoxelsActive)
                    {
                        values = data.GetMap((VoxelScalarField)type).ToDenseArray(data.Count);
                        for (int ordinal = 0; ordinal < data.ActiveCount; ordinal++)
                        {
                            int flat = data.ActiveFlatIndexAt(ordinal);
                            values[flat] = mappedValues[flat];
                        }
                    }
                    cachedOutput = data.WithScalarMapValues(type, values);
                    cachedInput = data;
                    cachedType = type;
                }
                access.SetItem(0, field.WithData(cachedOutput));
                Label = stretched ? "Mapping stretched: different aspect ratios" : "GPU Image Mapper";
                if (gpu.SoftwareFallback)
                {
                    access.AddWarning("Hardware GPU unavailable; using software image mapping.", "The image was mapped using the CPU fallback.");
                    Label = stretched ? "Software mapping\nStretched: different aspect ratios" : "Software Image Mapper";
                }
            }
            catch (Exception error)
            {
                ReleaseMapping();
                Label = "Image mapping failed: " + error.Message;
                access.AddError("Image mapping failed: " + error.Message, "Check the image and GPU availability.");
            }
        }

        public void AppendToMenu(ContextMenu menu)
        {
            menu.Items.Add(new ButtonMenuItem((s, e) => ChooseImage()) { Text = "Choose image…" });
            var clear = new ButtonMenuItem((s, e) => ClearImage()) { Text = "Clear image" };
            clear.Enabled = embeddedImage != null;
            menu.Items.Add(clear);
            if (!string.IsNullOrEmpty(imageName)) menu.Items.Add(new SeparatorMenuItem());
            if (!string.IsNullOrEmpty(imageName)) menu.Items.Add(new ButtonMenuItem { Text = imageName, Enabled = false });
        }

        void ChooseImage()
        {
            using (var dialog = new OpenFileDialog { Title = "Choose voxel map image", CheckFileExists = true })
            {
                dialog.Filters.Add(new FileFilter("Images", ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff"));
                if (dialog.ShowDialog(Rhino.UI.RhinoEtoApp.MainWindow) != DialogResult.Ok) return;
                try
                {
                    byte[] bytes = File.ReadAllBytes(dialog.FileName);
                    using (var image = Decode(bytes))
                    {
                        embeddedImage = bytes;
                        imageName = System.IO.Path.GetFileName(dialog.FileName);
                        imageError = null;
                        pixels = image.Pixels;
                        imageWidth = image.Width;
                        imageHeight = image.Height;
                    }
                    InvalidateMapping();
                    Expire();
                }
                catch (Exception error) { imageError = "Cannot load image: " + error.Message; }
            }
        }

        void ClearImage()
        {
            embeddedImage = null; imageName = null; imageError = null;
            pixels = null; imageWidth = imageHeight = 0;
            ReleaseMapping();
            Expire();
        }

        public override void Store(IWriter writer)
        {
            base.Store(writer);
            if (embeddedImage != null) writer.GenericArray(ImageBytesName, embeddedImage);
            if (!string.IsNullOrEmpty(imageName)) writer.String(ImageNameName, imageName);
        }

        void RestoreImage(IReader reader)
        {
            if (!reader.HasItem(ImageBytesName)) return;
            ImportEmbeddedImage(reader.GenericArray<byte>(ImageBytesName),
                reader.HasItem(ImageNameName) ? reader.String(ImageNameName) : "Image");
        }

        internal void ImportEmbeddedImage(byte[] bytes, string name)
        {
            ReleaseMapping();
            embeddedImage = bytes == null ? null : (byte[])bytes.Clone();
            imageName = name;
            imageError = null;
            pixels = null;
            imageWidth = imageHeight = 0;
            if (embeddedImage == null) return;
            try
            {
                using (var image = Decode(embeddedImage))
                {
                    pixels = image.Pixels;
                    imageWidth = image.Width;
                    imageHeight = image.Height;
                }
            }
            catch (Exception error) { imageError = "Cannot read embedded image: " + error.Message; }
        }

        void OnDocumentChanged(object sender, EventArgs args)
        {
            if (Document == null) ReleaseMapping();
        }

        void ReleaseMapping()
        {
            gpu?.Dispose(); gpu = null;
            InvalidateMapping();
        }

        void InvalidateMapping()
        {
            mappedValues = null; cachedInput = null; cachedOutput = null; cachedType = -1;
        }

        static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value) && Math.Abs(value) <= float.MaxValue;

        static DecodedImage Decode(byte[] bytes)
        {
            using (var stream = new MemoryStream(bytes, false))
            using (var source = Image.FromStream(stream, true, true))
            using (var bitmap = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    graphics.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                    graphics.DrawImage(source, 0, 0, source.Width, source.Height);
                }
                int[] data = new int[checked(bitmap.Width * bitmap.Height)];
                BitmapData bits = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    for (int y = 0; y < bitmap.Height; y++)
                        Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), data, y * bitmap.Width, bitmap.Width);
                }
                finally { bitmap.UnlockBits(bits); }
                return new DecodedImage(data, bitmap.Width, bitmap.Height);
            }
        }

        sealed class DecodedImage : IDisposable
        {
            internal readonly int[] Pixels;
            internal readonly int Width, Height;
            internal DecodedImage(int[] pixels, int width, int height) { Pixels = pixels; Width = width; Height = height; }
            public void Dispose() { }
        }
    }
}
