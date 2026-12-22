#if UNITY_EDITOR_WIN
using System;
using System.Collections.Generic;
using System.IO;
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
    // Read the processed build copy after tools such as Modular Avatar. Never
    // mutate the avatar or cancel a build if a local export cannot be made.
    internal sealed class VRCQFinalMenu : IVRCSDKPreprocessAvatarCallback
    {
        public int callbackOrder => int.MaxValue;
        public bool OnPreprocessAvatar(GameObject avatarGameObject)
        {
            VRCQUpload.CaptureMenu(avatarGameObject);
            return true;
        }
    }

    [InitializeOnLoad]
    internal static class VRCQUpload
    {
        private static string buildingId;
        private static bool built;
        private static IVRCSdkAvatarBuilderApi builder;
        private static VRCQBundle pending;
        private static string testId;
        private static bool uploading;
        private static JObject expressions;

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
                builder.OnSdkBuildSuccess -= Built;
                builder.OnSdkBuildError -= Cancel;
                builder.OnSdkUploadStart -= Uploading;
                builder.OnSdkUploadSuccess -= Uploaded;
                builder.OnSdkUploadFinish -= Cancel;
                builder.OnSdkUploadError -= Cancel;
            }
            Reset();
            builder = next;
            builder.OnSdkBuildStart += Capture;
            builder.OnSdkBuildSuccess += Built;
            builder.OnSdkBuildError += Cancel;
            builder.OnSdkUploadStart += Uploading;
            builder.OnSdkUploadSuccess += Uploaded;
            builder.OnSdkUploadFinish += Cancel;
            builder.OnSdkUploadError += Cancel;
        }

        private static void Cancel(object sender, string message) => Reset();

        private static void Reset()
        {
            buildingId = null;
            built = false;
            pending = null;
            expressions = null;
            testId = null;
            uploading = false;
        }

        private static void Capture(object sender, object target)
        {
            Reset();
            try
            {
                if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64 ||
                    !(target is GameObject root)) return;
                buildingId = root.GetComponent<PipelineManager>()?.blueprintId ?? "";
                // The SDK assigns a test blueprint before OnSdkBuildStart.
                // A publish build must wait for its separate upload-success event.
                if (VRC_SdkBuilder.ActiveBuildType == VRC_SdkBuilder.BuildType.Test)
                    testId = buildingId;
                // Broken author presets must not suppress the generated menu.
                try { pending = Collect(root); }
                catch (Exception e) { Warn(e); }
            }
            catch (Exception e) { Reset(); Warn(e); }
        }

        internal static void CaptureMenu(GameObject copy)
        {
            try
            {
                if (buildingId == null || built || uploading) return;
                var descriptor = copy.GetComponent<VRCAvatarDescriptor>();
                if (descriptor == null) return;
                var id = copy.GetComponent<PipelineManager>()?.blueprintId;
                if (!string.IsNullOrEmpty(id) && buildingId.Length != 0 && buildingId != id) return;
                expressions = ExpressionExport.Capture(descriptor);
            }
            catch (Exception e) { expressions = null; Warn(e); }
        }

        private static void Built(object sender, string bundlePath)
        {
            built = buildingId != null;
            if (testId != null) Complete(testId);
        }

        private static void Uploading(object sender, EventArgs args) => uploading = built;

        private static void Uploaded(object sender, string id)
        {
            if (uploading) Complete(id);
            else Reset();
        }

        private static void Complete(string id)
        {
            var expected = buildingId;
            var snapshot = pending;
            var menu = expressions;
            Reset();
            if (expected == null || (expected.Length != 0 && expected != id) || !VRCQBundle.ValidId(id)) return;
            try { if (snapshot != null) Save(snapshot, id); }
            catch (Exception e) { Warn(e); }
            try { if (menu != null) ExpressionExport.Save(LocalDirectory(), id, menu); }
            catch (Exception e) { Warn(e); }
        }

        private static void Warn(Exception e) =>
            Debug.LogWarning("[VRCQ] Local settings were not updated. " + e.Message);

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

        [MenuItem("Geniro/VRCQ/Sync manual controls on selected avatar")]
        private static void Sync()
        {
            try
            {
                var avatar = Selection.activeGameObject?.GetComponentInParent<VRCAvatarDescriptor>(true);
                if (!avatar) throw new InvalidOperationException("Select an uploaded avatar in the hierarchy.");
                var id = avatar.GetComponent<PipelineManager>()?.blueprintId;
                Save(Collect(avatar.gameObject), id);
            }
            catch (Exception e) { Warn(e); }
        }
    }
}
#endif
