#if UNITY_EDITOR_WIN
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace VRCQ.Editor
{
    // Turns X.vrcq.json into X.vrcq.asset, a list of local parameters that carry
    // the manifest. A product adds them to the avatar with its own parameters, so
    // its users do not need this package.
    public static class VRCQProduct
    {
        internal const string Prefix = "VRCQ_P1_";
        private const string Extension = ".vrcq.json", Menu = "Assets/VRCQ/Create embeddable parameters";
        private const int ChunkSize = 208, MaxChunks = 8192;

        public static VRCExpressionParameters Export(string manifestPath)
        {
            if (manifestPath?.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) != true)
                throw new ArgumentException("Select a *.vrcq.json file.");
            var manifest = Read(manifestPath);
            var names = Encode(manifest);
            string path = Target(manifestPath);
            var asset = AssetDatabase.LoadAssetAtPath<VRCExpressionParameters>(path);
            bool created = !asset;
            if (created) asset = ScriptableObject.CreateInstance<VRCExpressionParameters>();
            asset.parameters = names.Select(name => new VRCExpressionParameters.Parameter {
                name = name, valueType = VRCExpressionParameters.ValueType.Bool, networkSynced = false, saved = false
            }).ToArray();
            if (created) AssetDatabase.CreateAsset(asset, path);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            Debug.Log($"[VRCQ] Saved {names.Length} local parameters to {path}", asset);
            return asset;
        }

        private static string Target(string manifestPath) => Path.ChangeExtension(manifestPath, ".asset");

        private static JObject Read(string path)
        {
            var manifest = VRCQBundle.Parse(File.ReadAllText(path));
            new VRCQBundle(null).Add(manifest);
            if (!string.IsNullOrEmpty((string)manifest["avatar"]))
                throw new InvalidDataException("Remove the avatar ID. A product manifest must fit every avatar.");
            return manifest;
        }

        internal static string[] Encode(JObject manifest)
        {
            var bytes = Encoding.UTF8.GetBytes(manifest.ToString(Formatting.None));
            using var stream = new MemoryStream();
            using (var gzip = new GZipStream(stream, System.IO.Compression.CompressionLevel.Optimal, true))
                gzip.Write(bytes, 0, bytes.Length);
            var data = stream.ToArray();
            string text = Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            int count = (text.Length + ChunkSize - 1) / ChunkSize;
            if (count > MaxChunks) throw new InvalidDataException("The manifest is too large to embed.");
            // The ID keeps the fragments of different products apart.
            using var sha = SHA256.Create();
            string id = string.Concat(sha.ComputeHash(data).Take(4).Select(b => b.ToString("x2")));
            return Enumerable.Range(0, count).Select(i => $"{Prefix}{id}_{i:D4}_{count:D4}_" +
                text.Substring(i * ChunkSize, Math.Min(ChunkSize, text.Length - i * ChunkSize))).ToArray();
        }

        internal static JObject Decode(IEnumerable<string> names)
        {
            int header = Prefix.Length + 9 + 10;
            string text = string.Concat(names.OrderBy(n => n, StringComparer.Ordinal).Select(n => n.Substring(header)))
                .Replace('-', '+').Replace('_', '/');
            text += new string('=', (4 - text.Length % 4) % 4);
            using var gzip = new GZipStream(new MemoryStream(Convert.FromBase64String(text)), CompressionMode.Decompress);
            using var reader = new StreamReader(gzip, Encoding.UTF8);
            return JObject.Parse(reader.ReadToEnd());
        }

        private static string[] Selected() => Selection.GetFiltered<TextAsset>(SelectionMode.Assets)
            .Select(AssetDatabase.GetAssetPath)
            .Where(p => p.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)).ToArray();

        [MenuItem(Menu, true)]
        private static bool CanCreate() => Selected().Length != 0;

        [MenuItem(Menu)]
        private static void Create()
        {
            foreach (string path in Selected())
            {
                try { EditorGUIUtility.PingObject(Export(path)); }
                catch (Exception e) { EditorUtility.DisplayDialog("VRCQ", path + "\n" + e.Message, "OK"); }
            }
        }

        // Keep an existing asset in step with its JSON.
        private sealed class Watcher : AssetPostprocessor
        {
            private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] from)
            {
                var changed = imported.Where(p => p.StartsWith("Assets/", StringComparison.Ordinal) &&
                    p.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (changed.Length != 0) EditorApplication.delayCall += () => { foreach (string path in changed) Update(path); };
            }
        }

        internal static void Update(string path)
        {
            var asset = AssetDatabase.LoadAssetAtPath<VRCExpressionParameters>(Target(path));
            if (!asset || !File.Exists(path)) return;
            try
            {
                var names = (asset.parameters ?? Array.Empty<VRCExpressionParameters.Parameter>()).Select(p => p.name).ToArray();
                // Leave other people's parameter assets alone.
                if (names.Length == 0 || names.Any(n => n?.StartsWith(Prefix, StringComparison.Ordinal) != true)) return;
                if (!JToken.DeepEquals(Decode(names), Read(path))) Export(path);
            }
            catch (Exception e) { Debug.LogWarning($"[VRCQ] {path} — {e.Message}", asset); }
        }
    }
}
#endif
