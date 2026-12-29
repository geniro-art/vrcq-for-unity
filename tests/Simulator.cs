// Run the production event handlers against an in-memory SDK, outside Unity.
// check.py also compiles the two real assemblies against Unity + VRChat.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEditor;
using VRC.Core;
using VRC.SDK3A.Editor;
using VRC.SDKBase.Editor;
using VRCQ;
using VRCQ.Editor;
using VRC.SDK3.Avatars.ScriptableObjects;
using VRC.SDK3.Avatars.Components;
using MenuItemData = VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu.Control;

namespace VRCQ.Editor
{
    internal static class ShapeKeys
    {
        internal const int MaxParameters = 8192;
        internal const string Samples = "Samples/";
    }

}

internal static class Simulator
{
    private const string Id = "avtr_12345678-1234-1234-1234-123456789abc";
    private const string Other = "avtr_12345678-1234-1234-1234-123456789def";
    private static int checks;

    private static void Check(bool success, string name)
    {
        if (!success) throw new Exception(name);
        checks++;
    }

    private static void Reject(Action action, string name)
    {
        try { action(); }
        catch (Exception) { checks++; return; }
        throw new Exception(name);
    }

    public static void Main(string[] args)
    {
        var data = args[0];
        VRCQ.Editor.Environment.LocalDirectory = data;
        if (data == System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData))
            throw new Exception("Refusing to use real user data");
        string dir = Path.Combine(data, "VRCQ", "Avatars");
        string path = Path.Combine(dir, Id + ".json");
        string other = Path.Combine(dir, Other + ".json");
        string companion = File.ReadAllText(args[1]);
        var sdk = VRCSdkControlPanel.builder;
        var root = new GameObject { manager = new PipelineManager { blueprintId = Id } };
        var child = new GameObject { path = "Assets/VRCQ Emotes.prefab" };
        var inactive = new GameObject { path = "Assets/Disabled.prefab", activeInHierarchy = false };
        root.components.AddRange(new object[] { new Transform(child), new Transform(child), new Transform(inactive) });
        var final = new VRCQFinalMenu();
        Check(final.callbackOrder == int.MaxValue, "Last possible preprocessing priority");
        var menuPath = Path.Combine(data, "VRCQ", "Expressions", Id + ".json");
        var mod = new GameObject { manager = root.manager };
        var tree = new VRCExpressionsMenu();
        var sub = new VRCExpressionsMenu();
        var descriptor = new VRCAvatarDescriptor {
            customExpressions = true, expressionsMenu = tree,
            expressionParameters = new VRCExpressionParameters {
                parameters = new[] { new VRCExpressionParameters.Parameter {
                    name = "Expression", valueType = VRCExpressionParameters.ValueType.Int } }
            }
        };
        mod.components.Add(descriptor);
        var marker = new VRCQManifest
        {
            displayName = "Light",
            manifests = new [] { new TextAsset(companion) },
            controls = new [] { new VRCQManifest.Control
                { parameter = "Lamp", kind = VRCQManifest.Kind.Hold, key = VRCQManifest.Key.MouseLeft } }
        };
        AssetDatabase.files["Assets/Disabled.vrcq.json"] = new TextAsset("{}");
        AssetDatabase.files["Assets/VRCQ Emotes.vrcq.json"] = new TextAsset(companion);
        RuntimeHelpers.RunClassConstructor(typeof(VRCQUpload).TypeHandle);
        EditorApplication.delayCall();
        VRCSdkControlPanel.Open();

        sdk.Begin(root, true);
        tree.controls.Add(new MenuItemData { name = "Faces", type = MenuItemData.ControlType.SubMenu, subMenu = sub });
        tree.controls.Add(new MenuItemData { name = "Also faces", type = MenuItemData.ControlType.SubMenu, subMenu = sub });
        sub.controls.Add(new MenuItemData { name = "Smile", type = MenuItemData.ControlType.Toggle,
            parameter = new MenuItemData.Parameter { name = "Expression" }, value = 3 });
        sub.controls.Add(new MenuItemData { name = "Back", type = MenuItemData.ControlType.SubMenu, subMenu = tree });
        var source = descriptor.expressionParameters;
        bool Process()
        {
            if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.StandaloneWindows64)
                VRCQUpload.Prepare(mod, new VRCExpressionParameters(), null);
            return final.OnPreprocessAvatar(mod);
        }
        JObject ReadCopy(int existing = 1)
        {
            Check(source.parameters.Length == existing && descriptor.expressionParameters != source, "Source asset untouched");
            var parts = descriptor.expressionParameters.parameters.Skip(existing).ToArray();
            Check(parts.Length > 0 && parts.All(p => !p.networkSynced && !p.saved &&
                p.valueType == VRCExpressionParameters.ValueType.Bool && p.name.Length <= 226), "Local metadata");
            var text = string.Concat(parts.Select((part, index) => {
                var header = $"VRCQ_M1_{index:D4}_{parts.Length:D4}_";
                Check(part.name.StartsWith(header, StringComparison.Ordinal), "Contiguous chunk");
                return part.name.Substring(header.Length);
            })).Replace('-', '+').Replace('_', '/');
            using var stream = new MemoryStream(Convert.FromBase64String(text.PadRight((text.Length + 3) / 4 * 4, '=')));
            using var gzip = new GZipStream(stream, CompressionMode.Decompress);
            using var reader = new StreamReader(gzip);
            var result = JObject.Parse(reader.ReadToEnd());
            descriptor.expressionParameters = source;
            return result;
        }
        Check(Process(), "Test preprocessing");
        sdk.BuildError();
        descriptor.expressionParameters = source;
        Check(!File.Exists(path) && !File.Exists(menuPath), "Failed build has no side effects");
        // A different build copy with the same blueprint must never inherit a failed build's state.
        sdk.Begin(root, true);
        var abandoned = new GameObject { manager = root.manager };
        VRCQUpload.Prepare(abandoned, new VRCExpressionParameters(), null);
        sdk.BuildError();
        sdk.Begin(root, true);
        Reject(() => final.OnPreprocessAvatar(mod), "Missing NDMF pass not reported");
        Check(descriptor.expressionParameters == source, "Unrelated copy modified");
        sdk.BuildError();

        // A post-NDMF plugin can replace the parameter asset before the final SDK callback.
        sdk.Begin(root, true);
        var output = new VRCExpressionParameters();
        VRCQUpload.Prepare(mod, output, null);
        var late = new VRCExpressionParameters { parameters = new[] { new VRCExpressionParameters.Parameter {
            name = "Expression", valueType = VRCExpressionParameters.ValueType.Float } } };
        descriptor.expressionParameters = late;
        Check(final.OnPreprocessAvatar(mod), "Final menu failed");
        Check(descriptor.expressionParameters == output && late.parameters.Length == 1 &&
            output.parameters[0].valueType == VRCExpressionParameters.ValueType.Float, "Overwrote or dropped late parameters");
        Check((string)ReadCopy()["expressions"]["types"]["Expression"] == "Float", "Stale parameter type");
        Check(final.OnPreprocessAvatar(mod) && descriptor.expressionParameters == source, "NDMF output used twice");
        sdk.Built();
        sdk.Begin(root, true);
        Process();
        sub.controls[0].value = 9;
        sdk.Built();
        var bundle = ReadCopy();
        var menuData = bundle["expressions"];
        Check((string)menuData["avatar"] == Id && (string)menuData["types"]["Expression"] == "Int", "Types and ID exported");
        var menus = menuData["menus"];
        Check(menus.Count() == 2 && (int)menus[0][0]["menu"] == 1 && (int)menus[0][1]["menu"] == 1 &&
            (int)menus[1][1]["menu"] == 0, "Shared and recursive menus exported once");
        Check((string)menus[1][0]["label"] == "Smile" && (float)menus[1][0]["value"] == 3, "Snapshot of final copy");
        Check((string)bundle["avatar"] == Id && (int)bundle["version"] == 1, "Build and Test linked");
        Check(bundle["manifests"].Count() == 1 && (string)bundle["manifests"][0]["name"] == "Emotes",
            "Only one active companion, no component");
        root.components.Add(marker);
        sdk.Begin(root, false);
        marker.controls[0].parameter = "ChangedAfterBuild";
        Process();
        sdk.Built();
        sdk.Uploading();
        sdk.Uploaded(Id);
        var manifests = ReadCopy()["manifests"];
        Check(manifests.Count() == 2, "Marker and companion combined");
        Check((string)manifests[0]["controls"][0]["address"] == "/avatar/parameters/Lamp" &&
            (string)manifests[0]["controls"][0]["key"] == "MouseLeft", "Pre-build snapshot used");
        Check(!File.Exists(path) && !File.Exists(menuPath), "No desktop export even on successful upload");
        root.manager.blueprintId = "";
        sdk.Begin(root, false);
        Process();
        sdk.Built();
        sdk.Uploading();
        sdk.Uploaded(Other);
        Check((string)ReadCopy()["avatar"] == "" && !File.Exists(other), "New ID resolved by the reader");
        root.manager.blueprintId = Id;
        marker.isActiveAndEnabled = false;
        AssetDatabase.files["Assets/VRCQ Emotes.vrcq.json"] = new TextAsset("{");
        sdk.Begin(root, true);
        Process();
        sdk.Built();
        bundle = ReadCopy();
        Check(!bundle["manifests"].HasValues && (int)bundle["expressions"]["menus"][1][0]["value"] == 9,
            "A broken hand-written manifest cannot block the final menu");
        AssetDatabase.files.Clear();
        // Real SDK event path with synthetic texture data and different numbers of free slots.
        var artwork = new VRCExpressionsMenu();
        descriptor.expressionsMenu = artwork;
        var original = source.parameters;
        JObject WithIcons(int slots, bool beyond = false)
        {
            int existing = ShapeKeys.MaxParameters - slots;
            source.parameters = new VRCExpressionParameters.Parameter[existing];
            source.parameters[0] = original[0];
            sdk.Begin(root, true);
            Check(Process(), "Menu with icons");
            sdk.Built();
            int count = descriptor.expressionParameters.parameters.Length - existing;
            Check(count <= slots && beyond == count > 256, "Respected parameter budget");
            if (slots == 256) Check(count > 64, "Uses available capacity beyond the old cutoff");
            var menu = (JObject)ReadCopy(existing)["expressions"];
            source.parameters = original;
            Check(menu["menus"][0].Count() == artwork.controls.Count &&
                menu["menus"][0].All(row => row["icon"] == null ||
                    ((int)row["icon"] >= 0 && (int)row["icon"] < menu["icons"].Count())), "No lost rows or dangling icons");
            return menu;
        }
        for (int i = 0; i < 6; i++)
            artwork.controls.Add(new MenuItemData { name = "Face " + i, icon = Texture2D.Noise(i) });
        artwork.controls.Add(new MenuItemData { name = "Same texture", icon = artwork.controls[0].icon });
        artwork.controls.Add(new MenuItemData { name = "Same pixels", icon = Texture2D.Noise(0) });
        var full = WithIcons(256);
        Check(full["icons"].Count() == 6 && (int)full["menus"][0][6]["icon"] == 0 &&
            (int)full["menus"][0][7]["icon"] == 0 &&
            (string)full["icons"][0] == Convert.ToBase64String(artwork.controls[0].icon.EncodeToPNG()),
            "Full quality and both kinds of deduplication");
        var smaller = WithIcons(70);
        Check(smaller["icons"].Count() == 6 && (string)smaller["icons"][0] != (string)full["icons"][0],
            "Reduce previews before dropping images");
        var partial = WithIcons(12);
        Check(partial["icons"].Count() > 0 && partial["icons"].Count() < 6 &&
            partial["menus"][0][0]["icon"] != null, "Keep shared artwork when space is scarce");
        Check(!WithIcons(3)["icons"].HasValues, "Controls survive without artwork");
        // More artwork than 256 parameters can carry. Keep it all, at full quality.
        var few = artwork.controls.ToArray();
        for (int i = 100; i < 300; i++)
            artwork.controls.Add(new MenuItemData { name = "Extra " + i, icon = Texture2D.Noise(i) });
        var large = WithIcons(ShapeKeys.MaxParameters - 1, true);
        Check(large["icons"].Count() == 206 && (string)large["icons"][0] == (string)full["icons"][0],
            "All artwork at full quality beyond the compatible size");
        artwork.controls.Clear();
        artwork.controls.AddRange(few);
        source.parameters = new VRCExpressionParameters.Parameter[ShapeKeys.MaxParameters];
        sdk.Begin(root, true);
        Reject(() => Process(), "No room for required fields");
        sdk.BuildError();
        source.parameters = original;

        UnityEditor.PackageManager.PackageInfo.Root = data;
        const string svg = "<svg xmlns='http://www.w3.org/2000/svg'><path fill='url(#a)' d='M0 0h1'/></svg>";
        File.WriteAllText(Path.Combine(data, "Fear.vrcq.svg"), svg);
        File.WriteAllText(Path.Combine(data, "Smile.svg"), svg);
        artwork.controls.Clear();
        foreach (var name in new[] { "Fear.png", "Smile.svg", "Unsafe.png", "Broken.png", "Missing.png" })
        {
            var texture = Texture2D.Noise(12);
            texture.path = "Packages/test/" + name;
            artwork.controls.Add(new MenuItemData { name = name, icon = texture });
        }
        File.WriteAllText(Path.Combine(data, "Unsafe.vrcq.svg"), svg.Replace("url(#a)", "url(https://invalid.example)"));
        File.WriteAllText(Path.Combine(data, "Broken.vrcq.svg"), "<!DOCTYPE svg>" + svg);
        UnityEngine.SystemInfo.graphicsDeviceType = UnityEngine.Rendering.GraphicsDeviceType.Null;
        var vectors = WithIcons(128);
        Check(vectors["icons"].Count() == 2 && (int)vectors["menus"][0][1]["icon"] == 0 &&
            System.Text.Encoding.UTF8.GetString(Convert.FromBase64String((string)vectors["icons"][0])).Contains("url(#a)"),
            "SVG asset and explicit sidecar precede PNG");
        Check(vectors["menus"][0].Skip(2).All(row => (int)row["icon"] == 1) &&
            (string)vectors["icons"][1] == Convert.ToBase64String(artwork.controls[2].icon.EncodeToPNG()),
            "Unsafe, invalid and absent SVG use readable textures without graphics");
        descriptor.expressionsMenu = tree;
        EditorUserBuildSettings.activeBuildTarget = BuildTarget.Android;
        sdk.Begin(root, true);
        Process();
        sdk.Built();
        Check(descriptor.expressionParameters == source, "Android ignored");
        EditorUserBuildSettings.activeBuildTarget = BuildTarget.StandaloneWindows64;
        descriptor.expressionsMenu = null;
        sdk.Begin(root, true);
        Process();
        sdk.Built();
        Check(descriptor.expressionParameters == source, "No empty manifest");
        child.path = "Assets/Sample/Sample.prefab";
        var sample = File.ReadAllText(args[2]);
        AssetDatabase.files[Path.ChangeExtension(child.path, "vrcq.json")] = new TextAsset(sample);
        sdk.Begin(root, false);
        Process();
        sdk.Built();
        sdk.Uploading();
        sdk.Uploaded(Id);
        bundle = ReadCopy();
        var weapons = bundle["manifests"];
        Check(bundle["expressions"].Type == JTokenType.Null && weapons.Count() == 1 &&
            JToken.DeepEquals(weapons[0], JObject.Parse(sample)), "Preset-only avatar");
        Directory.CreateDirectory(dir);
        File.WriteAllText(path, companion);
        sdk.Begin(root, true);
        sdk.Built();
        Check(File.ReadAllText(path) == companion, "Non-bridge file retained");
        var clean = new VRCQBundle(Id);
        Check((string)weapons[0]["bindings"]["Sample/Near"] == "H" &&
            (string)weapons[0]["bindings"]["Sample/Far"] == "J" &&
            (string)weapons[0]["bindings"]["Sample/Zoom"] == "Alt" &&
            (string)weapons[0]["bindings"]["Sample/Action"]["pulses"][1]["key"] == "T", "Unified defaults");
        Reject(() => clean.Add(VRCQBundle.Parse(sample.Replace("\"Alt\"", "\"Run\""))), "Unknown key");
        foreach (string key in new[] { "R", "V", "Digit4", "F24", "Numpad0", "ShiftLeft", "VK_E2" })
            new VRCQBundle(Id).Add(VRCQBundle.Parse(sample.Replace("\"Alt\"", "\"" + key + "\"")));
        for (int code = 1; code <= 254; ++code)
        {
            var raw = new VRCQBundle(Id);
            string key = $"VK_{code:X2}";
            raw.Add(VRCQBundle.Parse(sample.Replace("\"Alt\"", "\"" + key + "\"")));
            Check((string)raw.Manifests[0]["bindings"]["Sample/Zoom"] == key, "Virtual key " + key);
        }
        foreach (string invalid in new[] { "None", "0", "27", "F25", "VK_00", "VK_FF", "VK_123", "VK_G1" })
            Reject(() => clean.Add(VRCQBundle.Parse(sample.Replace("\"Alt\"", "\"" + invalid + "\""))), "Invalid key " + invalid);
        Reject(() => clean.Add(VRCQBundle.Parse(sample.Replace("\"MouseLeft\"", "\"VK_02\""))), "Duplicate by code");
        Reject(() => clean.Add(VRCQBundle.Parse(sample.Replace("\"MouseLeft\"", "\"MouseRight\""))), "Repeated key");
        Reject(() => clean.Add(VRCQBundle.Parse(sample.Replace("\"modified\":4", "\"modified\":9"))), "Bad pulse");
        foreach (var (field, bad) in new[]
        {
            ("when", "{\"Sample/On\":[]}"), ("when", "{\"Sample/On\":{}}"), ("when", "{\"Sample/On\":{\"min\":2,\"max\":1}}"),
            ("when", "{\"Sample/*\":[1]}"), ("when", "{\"Sample/On\":{\"above\":1}}"), ("controls[7].when", "{\"Sample/Tool\":[\"2\"]}"),
            ("desktop", "false"), ("sidestep.left", "\"Sample/Right\""), ("sidestep.left", "\"Sample/Unknown\""),
            ("sidestep.offset", "\"Sample/Zoom\""), ("sidestep.range", "2"), ("sidestep.reach", "[]"),
            ("sidestep.reach[0].metres", "0.5"), ("sidestep.reach[0].upright", "0.9"),
        })
        {
            var changed = JObject.Parse(sample);
            changed.SelectToken(field).Replace(JToken.Parse(bad));
            Reject(() => new VRCQBundle(Id).Add(changed), field + " " + bad);
        }
        Reject(() => clean.Save(dir, "../bad"), "Traversal");
        Reject(() => clean.Add(VRCQBundle.Parse(companion.Replace("VRCEmote", "bad*"))), "Wildcard");
        Reject(() => clean.Add(VRCQBundle.Parse(companion.Replace("/avatar/parameters/", "/input/"))), "Wrong path");
        Reject(() => clean.Add(VRCQBundle.Parse(companion.Replace("\"int\"", "\"start\""))), "Unknown operation");
        Reject(() => clean.Add(VRCQBundle.Parse(companion.Replace("\"max\": 8", "\"max\": 0"))), "Empty range");
        Reject(() => clean.Add(VRCQBundle.Parse(companion.Replace("\"max\": 8", "\"max\": 1.5"))), "Fractional int");
        Reject(() => clean.Add(VRCQBundle.Parse(companion.Replace("\"max\": 8", "\"program\": \"test\""))), "Unknown field");
        Reject(() => clean.Add(VRCQBundle.Parse(companion.Replace("\"version\": 1", "\"version\":1,\"version\":2"))), "Duplicate name");
        Reject(() => clean.Add(VRCQBundle.Parse(new string(' ', 524289))), "Size cap");
        Check(Directory.GetFiles(dir, "*.tmp").Length == 0, "Temporary files removed");
        Console.WriteLine("PASS " + checks + " offline bridge checks");
    }
}

// Minimal test doubles. These are excluded from the distributed package.
namespace VRCQ.Editor
{
    internal static class Environment
    {
        public enum SpecialFolder { LocalApplicationData }
        public static string LocalDirectory;
        public static string GetFolderPath(SpecialFolder folder) => LocalDirectory;
    }
}
namespace UnityEngine
{
    public class DisallowMultipleComponent : Attribute {}
    public class AddComponentMenu : Attribute { public AddComponentMenu(string path) {} }
    public class Tooltip : Attribute { public Tooltip(string text) {} }
    public class MonoBehaviour
    {
        public bool isActiveAndEnabled = true;
        public string name;
        public GameObject gameObject;
        public T GetComponent<T>() where T:class => gameObject.GetComponent<T>();
        public static implicit operator bool(MonoBehaviour o) => o != null;
    }
    public class TextAsset : MonoBehaviour { public string text; public TextAsset(string s) => text = s; }
    public class Transform : MonoBehaviour { public Transform(GameObject go) => gameObject = go; }
    public class GameObject
    {
        public bool activeInHierarchy = true;
        public string path;
        public PipelineManager manager;
        public List<object> components = new List<object>();
        public T GetComponent<T>() where T:class => manager as T ?? components.OfType<T>().FirstOrDefault();
        public T GetComponentInParent<T>(bool all) where T:class => default;
        public T[] GetComponentsInChildren<T>(bool all) => components.OfType<T>().ToArray();
    }
    public static class Debug { public static void LogError(string s,GameObject context) => throw new Exception(s); public static void Log(string s, GameObject context = null) {} public static void LogWarning(string s) {} }
}
namespace UnityEditor
{
    public class InitializeOnLoad : Attribute {}
    public class MenuItem : Attribute { public MenuItem(string path, bool check = false) {} }
    public static class Menu { public static void SetChecked(string path, bool b) {} }
    public static class EditorApplication { public static Action delayCall; }
    public static class Selection { public static GameObject activeGameObject => null; }
    public static class PrefabUtility
    {
        public static bool IsAnyPrefabInstanceRoot(GameObject g) => g.path != null;
        public static string GetPrefabAssetPathOfNearestInstanceRoot(GameObject g) => g.path;
    }
    public static class EditorUtility
    {
        public static void SetDirty(object asset) {}
        public static void CopySerialized(VRCExpressionParameters from, VRCExpressionParameters to) =>
            to.parameters = from.parameters.ToArray();
    }
    public static class AssetDatabase
    {
        public static string GetAssetPath(Texture2D asset) => asset.path;
        public static void SaveAssetIfDirty(object asset) {}
        public static Dictionary<string, TextAsset> files = new Dictionary<string, TextAsset>();
        public static T LoadAssetAtPath<T>(string path) where T:class =>
            files.TryGetValue(path, out var value) ? value as T : null;
    }
    public enum BuildTarget { StandaloneWindows64, Android }
    public static class EditorUserBuildSettings { public static BuildTarget activeBuildTarget = BuildTarget.StandaloneWindows64; }
}
namespace VRC.SDKBase { public interface IEditorOnly {} }
namespace VRC.SDKBase.Editor
{
    public static class VRC_SdkBuilder { public enum BuildType { Test, Publish } public static BuildType ActiveBuildType; }
}
namespace VRC.Core { public class PipelineManager { public string blueprintId; } }
namespace VRC.SDK3.Avatars.Components { public class VRCAvatarDescriptor : MonoBehaviour {
    public bool customExpressions;
    public VRCExpressionsMenu expressionsMenu;
    public VRCExpressionParameters expressionParameters;
} }
namespace VRC.SDK3A.Editor
{
    public class IVRCSdkAvatarBuilderApi
    {
        public event EventHandler<object> OnSdkBuildStart;
        public event EventHandler OnSdkUploadStart;
        public event EventHandler<string> OnSdkBuildSuccess, OnSdkBuildError, OnSdkUploadSuccess, OnSdkUploadFinish, OnSdkUploadError;
        public void Begin(GameObject root, bool test)
        {
            VRC_SdkBuilder.ActiveBuildType = test ? VRC_SdkBuilder.BuildType.Test : VRC_SdkBuilder.BuildType.Publish;
            OnSdkBuildStart(this, root);
        }
        public void Built() => OnSdkBuildSuccess(this, "path");
        public void BuildError() => OnSdkBuildError(this, "error");
        public void Uploading() => OnSdkUploadStart?.Invoke(this, EventArgs.Empty);
        public void UploadError() => OnSdkUploadError?.Invoke(this, "error");
        public void Uploaded(string id) { OnSdkUploadSuccess?.Invoke(this, id); OnSdkUploadFinish?.Invoke(this, ""); }
    }
}
public static class VRCSdkControlPanel
{
    public static object window = new object();
    public static IVRCSdkAvatarBuilderApi builder = new IVRCSdkAvatarBuilderApi();
    public static event EventHandler OnSdkPanelEnable;
    public static void Open() => OnSdkPanelEnable(null, EventArgs.Empty);
    public static bool TryGetBuilder<T>(out T instance) where T:class { instance = builder as T; return true; }
}

namespace VRC.SDKBase.Editor.BuildPipeline
{
    public interface IVRCSDKPreprocessAvatarCallback { int callbackOrder {get;} bool OnPreprocessAvatar(GameObject root); }
}
namespace VRC.SDK3.Avatars.ScriptableObjects
{
    public class VRCExpressionsMenu
    {
        public List<Control> controls = new List<Control>();
        public class Control {
            public enum ControlType { Button, Toggle, SubMenu, RadialPuppet, TwoAxisPuppet, FourAxisPuppet }
            public class Parameter { public string name; }
            public string name;
            public ControlType type;
            public Parameter parameter;
            public float value;
            public VRCExpressionsMenu subMenu;
            public Texture2D icon;
            public Parameter[] subParameters, labels;
        }
    }
    public class VRCExpressionParameters
    {
        public enum ValueType { Int, Bool, Float }
        public static implicit operator bool(VRCExpressionParameters asset) => asset != null;
        public class Parameter { public string name; public ValueType valueType; public bool saved; public bool networkSynced; }
        public Parameter[] parameters;
    }
}
namespace UnityEditor.PackageManager
{
    public class PackageInfo
    {
        public static string Root;
        public static PackageInfo FindForAssetPath(string path) => new PackageInfo();
        public string resolvedPath => Root;
        public string assetPath => "Packages/test";
    }
}
namespace UnityEngine.Rendering { public enum GraphicsDeviceType { Mock, Null } }
namespace UnityEngine
{
    public static class SystemInfo { public static Rendering.GraphicsDeviceType graphicsDeviceType; }
    public static class Object
    {
        public static void DestroyImmediate(Texture2D t) {}
    }
    public enum RenderTextureFormat {ARGB32}
    public enum RenderTextureReadWrite {sRGB}
    public enum TextureFormat {RGBA32}
    public class Rect { public Rect(int a, int b, int c, int d) {} }
    public struct Color32 { public byte value; }
    public class Texture2D
    {
        public string path;
        public int width, height;
        private Color32[] pixels;
        public Texture2D(int w, int h, TextureFormat format, bool mipmaps) { width = w; height = h; }
        public static Texture2D Noise(int seed)
        {
            var bytes = new byte[64 * 64];
            new Random(seed).NextBytes(bytes);
            return new Texture2D(64, 64, TextureFormat.RGBA32, false) {
                pixels = bytes.Select(b => new Color32 { value = b }).ToArray()
            };
        }
        public Color32[] GetPixels32() => pixels;
        public void SetPixels32(Color32[] data) => pixels = data;
        public void ReadPixels(Rect r, int a, int b)
        {
            var source = RenderTexture.active.source;
            pixels = Enumerable.Range(0, width * height)
                .Select(i => source.pixels[(i / width * source.height / height) * source.width +
                    i % width * source.width / width]).ToArray();
        }
        // Simulate PNG's lossless compression. Only Unity encodes actual PNGs.
        public byte[] EncodeToPNG()
        {
            if (width != 64 || height != 64) throw new Exception("Wrong wire size");
            using var buffer = new MemoryStream();
            using (var zip = new DeflateStream(buffer, CompressionLevel.Optimal, true))
                foreach (var pixel in pixels) zip.WriteByte(pixel.value);
            return buffer.ToArray();
        }
    }
    public class RenderTexture
    {
        public static RenderTexture active;
        public Texture2D source;
        public static RenderTexture GetTemporary(int a, int b, int c, RenderTextureFormat d, RenderTextureReadWrite e) => new RenderTexture();
        public static void ReleaseTemporary(RenderTexture t) {}
    }
    public static class Graphics { public static void Blit(Texture2D s, RenderTexture t) => t.source = s; }
}
