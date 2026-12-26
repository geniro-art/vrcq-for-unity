#if UNITY_EDITOR_WIN
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace VRCQ.Editor
{
    // Only the final manifest size tells us how many icons fit alongside the
    // processed menu, presets and ShapeKeys. Keep the menu rows across trials.
    internal sealed class ExpressionIcons
    {
        private const int Size = 64;
        private const int MaxBytes = 24576; // 32768 Base64 characters
        private sealed class Image
        {
            internal readonly List<JObject> Items = new List<JObject>();
            internal string Data;
            internal bool Vector;

            internal void TryPng(Texture2D texture, int resolution)
            {
                string png = Png(texture, resolution);
                if (png != null && (Data == null || png.Length < Data.Length)) Data = png;
            }
        }

        private readonly Dictionary<Texture2D, Image> images = new Dictionary<Texture2D, Image>();
        internal readonly JArray Table = new JArray();

        internal void Add(Texture2D texture, JObject item)
        {
            if (!images.TryGetValue(texture, out var image))
                images.Add(texture, image = new Image());
            image.Items.Add(item);
        }

        // Stay readable by older desktop versions when every image fits within
        // their budget. Otherwise start again at full quality with all free slots.
        internal string Fit(int compatible, int budget, Func<string> encode)
        {
            string required = encode() ?? throw new InvalidDataException("Avatar manifest exceeds 8 MiB.");
            if (images.Count == 0 || required.Length > budget) return required;
            return (compatible < budget ? Pack(compatible, required, encode, false) : null)
                ?? Pack(budget, required, encode, true);
        }

        private string Pack(int budget, string required, Func<string> encode, bool partial)
        {

            // A shared texture is read once per resolution. Different assets
            // with identical encoded content also share one table entry.
            var groups = new List<IGrouping<string, Image>>();
            string TryPack(int count)
            {
                Table.Clear();
                foreach (var image in images.Values)
                    foreach (var item in image.Items) item.Remove("icon");
                if (count == 0) return required;
                if (groups.Take(count).Sum(group => group.Key.Length) > 8 * 1024 * 1024) return null;
                for (int i = 0; i < count; i++)
                {
                    Table.Add(groups[i].Key);
                    foreach (var image in groups[i])
                        foreach (var item in image.Items) item["icon"] = i;
                }
                var text = encode();
                return text != null && text.Length <= budget ? text : null;
            }

            string TryAll()
            {
                groups = images.Values.Where(image => image.Data != null)
                    .GroupBy(image => image.Data, StringComparer.Ordinal).ToList();
                return TryPack(groups.Count);
            }

            foreach (var pair in images)
            {
                var image = pair.Value;
                image.Data = Svg(pair.Key);
                image.Vector = image.Data != null;
                if (!image.Vector) image.TryPng(pair.Key, Size);
            }
            var encoded = TryAll();
            if (encoded != null) return encoded;

            // Exhaust raster reductions before considering any SVG replacement.
            var rasters = images.Where(pair => !pair.Value.Vector).ToList();
            if (rasters.Count > 0)
            {
                foreach (int resolution in new[] { 32, 16 })
                {
                    foreach (var pair in rasters) pair.Value.TryPng(pair.Key, resolution);
                    encoded = TryAll();
                    if (encoded != null) return encoded;
                }
            }
            if (rasters.Count < images.Count)
            {
                foreach (var pair in images)
                    if (pair.Value.Vector) pair.Value.TryPng(pair.Key, 16);
                encoded = TryAll();
                if (encoded != null) return encoded;
            }

            if (!partial) return null;
            // Even the lightest set overflowed. Prefer images covering more
            // controls per byte, checking the actual gzip size at each step.
            groups = groups.OrderBy(group => (double)group.Key.Length / group.Sum(i => i.Items.Count)).ToList();
            int low = 0, high = groups.Count;
            while (high - low > 1)
            {
                int mid = (low + high) / 2;
                if (TryPack(mid) != null) low = mid;
                else high = mid;
            }
            Debug.LogWarning($"[VRCQ] Only {low} of {groups.Count} menu icons fit. All controls are preserved.");
            return TryPack(low);
        }

        private static string Svg(Texture2D source)
        {
            try
            {
                string path = AssetDatabase.GetAssetPath(source);
                if (string.IsNullOrEmpty(path)) return null;
                if (path.StartsWith("Packages/", StringComparison.Ordinal))
                {
                    var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(path);
                    if (package == null || !path.StartsWith(package.assetPath + "/", StringComparison.Ordinal))
                        return null;
                    path = Path.Combine(package.resolvedPath, path.Substring(package.assetPath.Length + 1));
                }
                else if (!path.StartsWith("Assets/", StringComparison.Ordinal)) return null;
                // An explicit sidecar works even if Unity imports only the PNG.
                if (!path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
                    path = Path.ChangeExtension(path, "vrcq.svg");
                if (!File.Exists(path)) return null;
                if (new FileInfo(path).Length <= MaxBytes)
                {
                    var data = StaticSvg(File.ReadAllText(path, new UTF8Encoding(false, true)));
                    if (data != null) return data;
                }
                Debug.LogWarning("[VRCQ] Oversized or unsupported menu SVG. Using the texture instead.");
            }
            catch (Exception e) { Debug.LogWarning("[VRCQ] Could not read a menu SVG. " + e.Message); }
            return null;
        }

        // Match the desktop reader's static SVG subset. Never embed files with
        // external resources, executable content or a document type declaration.
        private static readonly HashSet<string> Elements = new HashSet<string>(StringComparer.Ordinal) {
            "svg", "g", "path", "line", "polyline", "polygon", "rect", "circle", "ellipse",
            "title", "desc", "defs", "clipPath", "linearGradient", "radialGradient", "stop"
        };

        private static string StaticSvg(string text)
        {
            const string ns = "http://www.w3.org/2000/svg";
            var settings = new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true
            };
            using var reader = XmlReader.Create(new StringReader(text), settings);
            var doc = XDocument.Load(reader);
            if (doc.Root?.Name != XName.Get("svg", ns) || doc.DescendantNodes().Count() >= 1024 ||
                doc.DescendantNodes().OfType<XProcessingInstruction>().Any()) return null;
            foreach (var node in doc.Descendants())
            {
                if (node.Name.NamespaceName != ns || !Elements.Contains(node.Name.LocalName)) return null;
                foreach (var attr in node.Attributes())
                {
                    string name = attr.Name.LocalName.ToLowerInvariant();
                    if (name.StartsWith("on", StringComparison.Ordinal) || name == "style" ||
                        name == "href" || name == "base") return null;
                    string value = attr.Value;
                    if (value.Contains("\\")) return null;
                    if (value.IndexOf("url(", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (!value.StartsWith("url(#", StringComparison.Ordinal) ||
                        !value.EndsWith(")", StringComparison.Ordinal) || value.Length <= 6 ||
                        !value.Substring(5, value.Length - 6).All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_'))
                        return null;
                }
            }
            var bytes = Encoding.UTF8.GetBytes(doc.Root.ToString(SaveOptions.DisableFormatting));
            return bytes.Length <= MaxBytes ? Convert.ToBase64String(bytes) : null;
        }

        // Downsample only under pressure, then repeat pixels so the wire format
        // stays 64x64. The repeated runs compress well in PNG and remain compatible
        // with existing desktop readers. Never change the source importer.
        private static string Png(Texture2D source, int resolution)
        {
            RenderTexture previous = null, target = null;
            Texture2D sample = null, preview = null;
            try
            {
                if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                {
                    previous = RenderTexture.active;
                    target = RenderTexture.GetTemporary(resolution, resolution, 0,
                        RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    Graphics.Blit(source, target);
                    RenderTexture.active = target;
                    sample = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false);
                    sample.ReadPixels(new Rect(0, 0, resolution, resolution), 0, 0);
                }
                var raster = sample ?? source;
                if (resolution != Size || sample == null)
                {
                    var pixels = raster.GetPixels32();
                    var expanded = new Color32[Size * Size];
                    for (int y = 0; y < Size; y++)
                    {
                        int row = y * resolution / Size * raster.height / resolution;
                        for (int x = 0; x < Size; x++)
                        {
                            int col = x * resolution / Size * raster.width / resolution;
                            expanded[y * Size + x] = pixels[row * raster.width + col];
                        }
                    }
                    preview = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
                    preview.SetPixels32(expanded);
                }
                var bytes = (preview ?? sample).EncodeToPNG();
                return bytes.Length > 0 && bytes.Length <= MaxBytes ? Convert.ToBase64String(bytes) : null;
            }
            catch (Exception e)
            {
                if (resolution == Size) Debug.LogWarning("[VRCQ] Could not read a menu texture. " + e.Message);
                return null;
            }
            finally
            {
                if (target != null)
                {
                    RenderTexture.active = previous;
                    RenderTexture.ReleaseTemporary(target);
                }
                if (sample != null) UnityEngine.Object.DestroyImmediate(sample);
                if (preview != null) UnityEngine.Object.DestroyImmediate(preview);
            }
        }
    }
}
#endif
