#if UNITY_EDITOR_WIN
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;
using VRC.SDK3.Avatars.ScriptableObjects;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using VRC.Core;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3A.Editor;
using VRC.SDKBase.Editor;
using VRC.SDKBase.Editor.BuildPipeline;

namespace VRCQ.Editor
{
    // Read the final menu after NDMF and any remaining SDK preprocessors.
    // An invalid build configuration must not silently produce a broken avatar.
    internal sealed class VRCQFinalMenu : IVRCSDKPreprocessAvatarCallback
    {
        public int callbackOrder => int.MaxValue;
        public bool OnPreprocessAvatar(GameObject avatarGameObject)
        {
            try
            {
                VRCQUpload.CaptureMenu(avatarGameObject);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[VRCQ] " + e.Message, avatarGameObject);
                return false;
            }
        }
    }

    [InitializeOnLoad]
    internal static class VRCQUpload
    {
        private static string buildingId;
        private static IVRCSdkAvatarBuilderApi builder;
        private static VRCQBundle pending;
        // Bridge NDMF and the final SDK callback by build copy. A failed build
        // cannot leak its output into a later build of the same blueprint.
        private sealed class Prepared
        {
            internal VRCExpressionParameters parameters;
            internal Action<JObject> shapes;
            internal bool menu;
            internal HashSet<string> hidden;
        }
        private static readonly ConditionalWeakTable<GameObject, Prepared> prepared =
            new ConditionalWeakTable<GameObject, Prepared>();
        private const int ChunkSize = 208;
        // VRCQ 0.0.10 and earlier reject a menu above this count.
        private const int CompatibleChunks = 256;
        private const string Prefix = "VRCQ_M1_";

        static VRCQUpload()
        {
            VRCSdkControlPanel.OnSdkPanelEnable += (_, _) => Attach();
            EditorApplication.delayCall += Attach;
        }

        private static void Attach()
        {
            try
            {
                if (VRCSdkControlPanel.window != null &&
                    VRCSdkControlPanel.TryGetBuilder<IVRCSdkAvatarBuilderApi>(out var next))
                    Bind(next);
            }
            catch (Exception e) { Warn(e); }
        }

        private static void Bind(IVRCSdkAvatarBuilderApi next)
        {
            if (next == null || ReferenceEquals(builder, next)) return;

            if (builder != null)
            {
                builder.OnSdkBuildStart -= Capture;
                builder.OnSdkBuildSuccess -= Reset;
                builder.OnSdkBuildError -= Reset;
            }
            Reset();
            builder = next;
            builder.OnSdkBuildStart += Capture;
            builder.OnSdkBuildSuccess += Reset;
            builder.OnSdkBuildError += Reset;
        }

        private static void Reset(object sender = null, string message = null)
        {
            buildingId = null;
            pending = null;
        }

        internal static void Prepare(GameObject copy, VRCExpressionParameters parameters, Action<JObject> shapes,
            bool menu = true, HashSet<string> hidden = null)
        {
            prepared.Remove(copy);
            prepared.Add(copy, new Prepared { parameters = parameters, shapes = shapes, menu = menu, hidden = hidden });
        }

        private static void Capture(object sender, object target)
        {
            Reset();
            try
            {
                if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64 ||
                    !(target is GameObject root)) return;
                buildingId = root.GetComponent<PipelineManager>()?.blueprintId ?? "";
                // Broken author presets must not suppress the generated menu.
                try { pending = Collect(root); }
                catch (Exception e) { Warn(e); }
            }
            catch (Exception e) { Reset(); Warn(e); }
        }

        internal static void CaptureMenu(GameObject copy)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64) return;
            var avatar = copy.GetComponent<VRCAvatarDescriptor>();
            if (!avatar) return;
            string id = copy.GetComponent<PipelineManager>()?.blueprintId;
            if (string.IsNullOrEmpty(id)) id = buildingId ?? "";
            if (id.Length != 0 && !VRCQBundle.ValidId(id)) return;
            if (!string.IsNullOrEmpty(buildingId) && buildingId != id) return;

            if (!prepared.TryGetValue(copy, out var output))
            {
                if (buildingId != null)
                    throw new InvalidOperationException("NDMF did not process this avatar. Enable Apply on Build in NDMF.");
                return;
            }
            prepared.Remove(copy);
            var icons = new ExpressionIcons();
            var menu = ExpressionExport.Capture(avatar, icons, output.menu, output.hidden);
            output.shapes?.Invoke(menu);
            menu["avatar"] = id;
            var controls = pending?.Manifests ?? new JArray();
            Reset();
            if (!menu["menus"].HasValues && !controls.HasValues) return;
            if (controls.Any(m => !string.IsNullOrEmpty((string)m["avatar"]) && (string)m["avatar"] != id))
                throw new InvalidDataException("Manifest belongs to a different avatar.");

            // The SDK may assign a new blueprint after preprocessing. In that case
            // the reader binds this document to the ID from the same OSCQuery tree.
            var document = new JObject {
                ["version"] = 1, ["avatar"] = id, ["manifests"] = controls,
                ["expressions"] = menu["menus"].HasValues ? menu : null
            };
            var original = avatar.customExpressions && avatar.expressionParameters
                ? avatar.expressionParameters
                : AssetDatabase.LoadAssetAtPath<VRCExpressionParameters>(ShapeKeys.Samples + "Expressions Menu/DefaultExpressionParameters.asset");
            if (!original) throw new InvalidDataException("Missing expression parameters.");
            var existing = original.parameters ?? Array.Empty<VRCExpressionParameters.Parameter>();
            if (existing.Any(p => p?.name?.StartsWith(Prefix, StringComparison.Ordinal) == true))
                throw new InvalidDataException(Prefix + " is reserved for the VRCQ avatar manifest.");
            int available = ShapeKeys.MaxParameters - existing.Length;
            string encoded = icons.Fit(Math.Min(CompatibleChunks, available) * ChunkSize, available * ChunkSize,
                () => Encode(document));
            int count = (encoded.Length + ChunkSize - 1) / ChunkSize;
            if (count > available)
                throw new InvalidDataException($"VRCQ avatar manifest needs {count} local parameters, {available} available.");

            // A later plugin may have replaced the parameter asset. Keep all its
            // final fields and append metadata only to our own NDMF asset.
            var parameters = output.parameters;
            if (!parameters) throw new InvalidDataException("Missing NDMF parameter asset.");
            if (original != parameters) EditorUtility.CopySerialized(original, parameters);
            var parts = Fragments(Prefix, encoded);
            parameters.parameters = existing.Concat(parts).ToArray();
            EditorUtility.SetDirty(parameters);
            AssetDatabase.SaveAssetIfDirty(parameters);
            if (!avatar.customExpressions)
                avatar.expressionsMenu = AssetDatabase.LoadAssetAtPath<VRCExpressionsMenu>(ShapeKeys.Samples + "Expressions Menu/DefaultExpressionsMenu.asset");
            avatar.expressionParameters = parameters;
            avatar.customExpressions = true;
            if (count > CompatibleChunks)
                Debug.LogWarning($"[VRCQ] This menu uses {count} local parameters. VRCQ 0.0.10 and earlier cannot read it.");
            Debug.Log($"[VRCQ] Embedded avatar manifest in {count} local parameters ({controls.Count} presets, {icons.Table.Count} icons).", copy);
        }

        internal static IEnumerable<VRCExpressionParameters.Parameter> Fragments(string prefix, string encoded)
        {
            int count = (encoded.Length + ChunkSize - 1) / ChunkSize;
            return Enumerable.Range(0, count).Select(i => new VRCExpressionParameters.Parameter {
                name = $"{prefix}{i:D4}_{count:D4}_" + encoded.Substring(i * ChunkSize, Math.Min(ChunkSize, encoded.Length - i * ChunkSize)),
                valueType = VRCExpressionParameters.ValueType.Bool, networkSynced = false, saved = false
            });
        }

        internal static string Encode(JObject document)
        {
            var bytes = Encoding.UTF8.GetBytes(document.ToString(Formatting.None));
            if (bytes.Length > 8 * 1024 * 1024) return null;
            using var stream = new MemoryStream();
            using (var gzip = new GZipStream(stream, System.IO.Compression.CompressionLevel.Optimal, true))
                gzip.Write(bytes, 0, bytes.Length);
            return Convert.ToBase64String(stream.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static void Warn(Exception e) => Debug.LogWarning("[VRCQ] " + e.Message);

        private static string LocalDirectory()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(local)) throw new IOException("LocalAppData is unavailable.");
            return Path.Combine(local, "VRCQ");
        }

        private static void Save(VRCQBundle snapshot, string id)
        {
            if (snapshot.Save(Path.Combine(LocalDirectory(), "Avatars"), id))
                Debug.Log("[VRCQ] Updated local controls for this avatar.");
        }

        private static VRCQBundle Collect(GameObject root)
        {
            var result = new VRCQBundle(root.GetComponent<PipelineManager>()?.blueprintId);
            var seen = new HashSet<TextAsset>();
            void Add(TextAsset asset)
            {
                if (!asset) throw new InvalidDataException("Missing VRCQ manifest reference.");
                if (!seen.Add(asset)) return;
                try { result.Add(VRCQBundle.Parse(asset.text)); }
                catch (Exception e) { throw new InvalidDataException(asset.name + " — " + e.Message, e); }
            }

            foreach (var marker in root.GetComponentsInChildren<VRCQManifest>(true))
            {
                if (!marker.isActiveAndEnabled) continue;
                if (marker.controls.Length != 0) result.Add(FromInspector(marker));
                foreach (var asset in marker.manifests) Add(asset);
            }

            // Authors can ship a companion JSON without a dependency on VRCQ scripts.
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!t.gameObject.activeInHierarchy || !PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)) continue;
                string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject);
                if (string.IsNullOrEmpty(path)) continue;
                var companion = AssetDatabase.LoadAssetAtPath<TextAsset>(Path.ChangeExtension(path, ".vrcq.json"));
                if (companion) Add(companion);
            }
            return result;
        }

        internal static JObject FromInspector(VRCQManifest marker)
        {
            var controls = new JArray();
            var parameters = new JArray();
            foreach (var c in marker.controls)
            {
                string name = c.parameter ?? "";
                if (name.StartsWith(VRCQBundle.Prefix, StringComparison.Ordinal))
                    name = name.Substring(VRCQBundle.Prefix.Length);
                parameters.Add(name);
                var control = new JObject
                {
                    ["label"] = string.IsNullOrWhiteSpace(c.label) ? name : c.label,
                    ["address"] = VRCQBundle.Prefix + name,
                    ["kind"] = c.kind.ToString().ToLowerInvariant()
                };
                if (c.kind == VRCQManifest.Kind.Int || c.kind == VRCQManifest.Kind.Float)
                {
                    control["min"] = c.min;
                    control["max"] = c.max;
                }
                else if (c.key != VRCQManifest.Key.None) control["key"] = c.key.ToString();
                controls.Add(control);
            }
            return new JObject
            {
                ["version"] = 1,
                ["name"] = string.IsNullOrWhiteSpace(marker.displayName) ? marker.name : marker.displayName,
                ["requires"] = parameters,
                ["controls"] = controls
            };
        }

        // Update hand-written controls on this PC without another upload.
        internal static void Sync(VRCAvatarDescriptor avatar)
        {
            try
            {
                var id = avatar.GetComponent<PipelineManager>()?.blueprintId;
                Save(Collect(avatar.gameObject), id);
            }
            catch (Exception e) { Warn(e); }
        }
    }
}
#endif
