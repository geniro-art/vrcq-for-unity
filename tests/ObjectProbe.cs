// Copy into Packages/dev.vrcq.unity/Editor in a disposable Unity SDK project.
// Run -batchmode -quit -executeMethod VRCQ.Editor.ObjectProbe.Check on a Windows target.
#if UNITY_EDITOR_WIN
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using nadena.dev.ndmf;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using Object = UnityEngine.Object;

namespace VRCQ.Editor
{
    public static class ObjectProbe
    {
        const string Sample = "Packages/com.vrchat.avatars/Samples/Dynamics/Robot Avatar/Tutorial_Robot_Avatar_Dynamics_Demo_v1.fbx";

        static void Require(bool valid, string message)
        {
            if (!valid) throw new Exception("Runtime Object: " + message);
        }

        static JToken Manifest(VRCAvatarDescriptor avatar)
        {
            var parts = avatar.expressionParameters.parameters.Where(p => p.name.StartsWith("VRCQ_M1_")).ToArray();
            if (parts.Length == 0) return null;
            var payload = string.Concat(parts.Select(p => p.name.Substring(18))).Replace('-', '+').Replace('_', '/');
            using var stream = new MemoryStream(Convert.FromBase64String(payload.PadRight((payload.Length + 3) / 4 * 4, '=')));
            using var gzip = new GZipStream(stream, CompressionMode.Decompress);
            using var reader = new StreamReader(gzip);
            return JObject.Parse(reader.ReadToEnd())["expressions"];
        }

        public static void Check()
        {
            var source = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Sample));
            var folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", "VRCQ Object Probe"));
            try
            {
                var avatar = source.AddComponent<VRCAvatarDescriptor>();
                avatar.ViewPosition = new Vector3(0, 1.7f, .1f);
                GameObject Add(Transform parent, string name, bool active = true, bool content = true)
                {
                    var o = new GameObject(name);
                    o.transform.SetParent(parent, false);
                    if (content) o.AddComponent<BoxCollider>();
                    o.SetActive(active);
                    return o;
                }
                var outfit = Add(source.transform, "Outfit", true, false);
                var hat = Add(outfit.transform, "Hat", false);
                var shoes = Add(outfit.transform, "Shoes");
                var empty = Add(source.transform, "Empty", true, false);
                var head = source.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
                var ribbon = Add(head, "Ribbon");
                var gone = Add(source.transform, "Editor thing");
                gone.tag = "EditorOnly";
                var taken = Add(source.transform, "Taken");
                Add(source.transform, "Twin");
                var twin = Add(source.transform, "Twin");

                var clip = new AnimationClip { name = "Existing" };
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Taken", typeof(GameObject), "m_IsActive"), AnimationCurve.Constant(0, 1, 1));
                AssetDatabase.CreateAsset(clip, folder + "/Clip.anim");
                var fx = AnimatorController.CreateAnimatorControllerAtPath(folder + "/FX.controller");
                fx.AddMotion(clip);
                avatar.customizeAnimationLayers = avatar.customExpressions = true;
                avatar.baseAnimationLayers = new[] { new VRCAvatarDescriptor.CustomAnimLayer {
                    type = VRCAvatarDescriptor.AnimLayerType.FX, animatorController = fx
                }};
                var parameters = ScriptableObject.CreateInstance<VRCExpressionParameters>();
                parameters.parameters = new[] { new VRCExpressionParameters.Parameter { name = "Wave", networkSynced = false, valueType = VRCExpressionParameters.ValueType.Bool } };
                AssetDatabase.CreateAsset(parameters, folder + "/Parameters.asset");
                var menu = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
                menu.controls.Add(new VRCExpressionsMenu.Control { name = "Wave", type = VRCExpressionsMenu.Control.ControlType.Toggle,
                    parameter = new VRCExpressionsMenu.Control.Parameter { name = "Wave" } });
                AssetDatabase.CreateAsset(menu, folder + "/Menu.asset");
                avatar.expressionParameters = parameters;
                avatar.expressionsMenu = menu;

                var items = new AvatarObjects(avatar).items;
                AvatarObjects.Item Of(GameObject o) => items.SingleOrDefault(i => i.target == o);
                Require(Of(outfit) != null && Of(hat).parent == Of(outfit) && Of(hat).depth == 1, "hierarchy");
                Require(Of(ribbon) != null && Of(ribbon).place == head.name && Of(ribbon).parent == null, "object in a bone");
                Require(Of(empty) == null && Of(gone) == null && Of(head.gameObject) == null && Of(source) == null, "listed what must stay");
                Require(Of(taken).reserved && Of(twin).reserved && !Of(shoes).reserved, "protection");

                var config = source.AddComponent<VRCQObjects>();
                config.localObjects.AddRange(new[] { outfit, hat, ribbon, taken });
                config.globalObjects.AddRange(new[] { hat, shoes });
                foreach (int mode in new[] { 0, 1, 2, 3 })
                    foreach (bool wearer in new[] { true, false })
                    {
                        config.local = (mode & 1) != 0;
                        config.global = (mode & 2) != 0;
                        var copy = Object.Instantiate(avatar);
                        AvatarProcessor.ProcessAvatar(copy.gameObject);
                        Require(!copy.GetComponent<VRCQObjects>() && config, "settings in the build");
                        var added = copy.expressionParameters.parameters.Where(p => p.name.StartsWith("VRCQ_OB_")).ToArray();
                        Require(added.Length == (config.local ? 3 : 0) + (config.global ? 2 : 0), $"mode {mode}: {added.Length} parameters");
                        Require(added.All(p => !p.saved && p.valueType == VRCExpressionParameters.ValueType.Bool && p.networkSynced == p.name.StartsWith("VRCQ_OB_G_")) &&
                            copy.expressionParameters.CalcTotalCost() == (config.global ? 2 : 0), $"mode {mode}: parameters");
                        Transform Find(string path) => copy.transform.Find(path);
                        string bone = AnimationUtility.CalculateTransformPath(ribbon.transform, source.transform);
                        if (mode != 0)
                        {
                            var animator = copy.GetComponent<Animator>();
                            animator.runtimeAnimatorController = copy.baseAnimationLayers.Single(l => l.type == VRCAvatarDescriptor.AnimLayerType.FX).animatorController;
                            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                            animator.Rebind();
                            if (animator.parameters.Any(p => p.name == "IsLocal")) animator.SetBool("IsLocal", wearer);
                            void Run() { for (int i = 0; i < 5; i++) animator.Update(.02f); }
                            bool On(string path) => Find(path).gameObject.activeSelf;
                            Run();
                            Require(!On("Outfit/Hat") && On("Outfit") && On("Outfit/Shoes") && On(bone), $"mode {mode}: start");
                            var names = new AvatarObjects(avatar).items.ToDictionary(i => i.target);
                            void Set(GameObject o, bool shared, bool on)
                            {
                                string name = names[o].Parameter(shared);
                                if (added.Any(p => p.name == name)) animator.SetFloat(name, on ? 1 : 0);
                            }
                            // The hat goes on for others only when Global has it, the ribbon goes off for the wearer.
                            Set(hat, true, true);
                            Set(hat, false, false);
                            Set(shoes, true, false);
                            Set(ribbon, false, false);
                            Run();
                            bool mine = config.local && wearer;
                            Require(On("Outfit/Hat") == (config.global && !mine), $"mode {mode}, wearer {wearer}: hat");
                            Require(On("Outfit/Shoes") == !config.global && On(bone) == !mine, $"mode {mode}, wearer {wearer}: shoes or ribbon");
                            Set(ribbon, false, true);
                            Set(shoes, true, true);
                            Run();
                            Require(On("Outfit/Shoes") && On(bone) && On("Taken"), $"mode {mode}: turned on again");
                        }
                        VRCQUpload.CaptureMenu(copy.gameObject);
                        var tree = Manifest(copy);
                        var rows = tree["menus"].SelectMany(m => m).ToArray();
                        Require(rows.Any(r => (string)r["label"] == "Wave"), "avatar menu missing");
                        Require(rows.Count(r => ((string)r["parameter"])?.StartsWith("VRCQ_OB_") == true) == added.Length, $"mode {mode}: rows");
                        Require(added.All(p => (string)tree["types"][p.name] == "Bool"), "types");
                        if (config.local)
                        {
                            var top = (int)tree["menus"][0].Single(r => (string)r["label"] == "Runtime Object for Local")["menu"];
                            Require(tree["menus"][top].Select(r => (string)r["label"]).SequenceEqual(
                                items.Where(i => new[] { outfit, ribbon }.Contains(i.target)).Select(i => i.target == ribbon ? $"Ribbon ({head.name})" : "Outfit").Append("Outfit")),
                                "folders: " + string.Join(",", tree["menus"][top].Select(r => (string)r["label"])));
                        }
                        Object.DestroyImmediate(copy.gameObject);
                    }

                // The Expression Menu can stay out while the switches remain.
                source.AddComponent<VRCQExpressions>().include = false;
                foreach (bool on in new[] { true, false })
                {
                    config.local = config.global = on;
                    var copy = Object.Instantiate(avatar);
                    AvatarProcessor.ProcessAvatar(copy.gameObject);
                    VRCQUpload.CaptureMenu(copy.gameObject);
                    var tree = Manifest(copy);
                    Require(!copy.GetComponent<VRCQExpressions>() && copy.expressionsMenu == menu, "menu in VRChat changed");
                    Require(on ? tree["menus"].SelectMany(m => m).All(r => (string)r["label"] != "Wave") : tree == null, "menu not left out");
                    Object.DestroyImmediate(copy.gameObject);
                }
                // Leave out single controls, and folders once nothing is left in them.
                config.local = config.global = false;
                VRCExpressionsMenu.Control Make(string name, string parameter, VRCExpressionsMenu sub = null) => new VRCExpressionsMenu.Control {
                    name = name, subMenu = sub, value = 1, type = sub ? VRCExpressionsMenu.Control.ControlType.SubMenu : VRCExpressionsMenu.Control.ControlType.Toggle,
                    parameter = new VRCExpressionsMenu.Control.Parameter { name = parameter } };
                VRCExpressionsMenu Folder(params VRCExpressionsMenu.Control[] controls)
                {
                    var made = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
                    made.controls.AddRange(controls);
                    AssetDatabase.CreateAsset(made, folder + "/" + Guid.NewGuid().ToString("N") + ".asset");
                    return made;
                }
                var inner = Folder(Make("Red", "Red"), Make("Blue", "Blue"));
                var wear = Folder(Make("Color", "", inner), Make("Hat", "Hat"));
                inner.controls.Add(Make("Top", "", menu));
                menu.controls.Add(Make("Wear", "", wear));
                menu.controls.Add(Make("Wear again", "", wear));
                parameters.parameters = new[] { "Wave", "Red", "Blue", "Hat" }.Select(n => new VRCExpressionParameters.Parameter {
                    name = n, networkSynced = false, valueType = VRCExpressionParameters.ValueType.Bool }).ToArray();
                var listed = new MenuItems(avatar).items;
                Require(string.Join(",", listed.Select(i => i.depth + i.label)) == "0Wave,0Wear,1Color,2Red,2Blue,1Hat", "tree: " + string.Join(",", listed.Select(i => i.depth + i.label)));
                var choice = source.GetComponent<VRCQExpressions>();
                choice.include = true;
                foreach (var (off, expected) in new[] {
                    ("", "Wave,Wear,Wear again,Color,Hat,Red,Blue,Top"), ("Red", "Wave,Wear,Wear again,Color,Hat,Blue,Top"),
                    ("Red,Blue", "Wave,Wear,Wear again,Hat"), ("Red,Blue,Hat", "Wave"), ("Wave", "Wear,Wear again,Color,Hat,Red,Blue,Top"),
                    ("Wave,Red,Blue,Hat", null) })
                {
                    choice.hidden = listed.Where(i => i.key != null && off.Split(',').Contains(i.label)).Select(i => i.key).ToList();
                    var copy = Object.Instantiate(avatar);
                    AvatarProcessor.ProcessAvatar(copy.gameObject);
                    VRCQUpload.CaptureMenu(copy.gameObject);
                    var tree = Manifest(copy);
                    // Follow the menu as VRCQ does.
                    var seen = new System.Collections.Generic.List<int> { 0 };
                    var labels = new System.Collections.Generic.List<string>();
                    for (int i = 0; tree != null && i < seen.Count; i++)
                        foreach (var row in tree["menus"][seen[i]])
                        {
                            labels.Add((string)row["label"]);
                            if (row["menu"] != null && !seen.Contains((int)row["menu"])) seen.Add((int)row["menu"]);
                        }
                    Require(expected == null ? tree == null : string.Join(",", labels) == expected, $"without {off}: {string.Join(",", labels)}");
                    Require(copy.expressionsMenu.controls.Count == 3, "menu in VRChat changed");
                    Object.DestroyImmediate(copy.gameObject);
                }
                parameters.parameters = parameters.parameters.Take(1).ToArray();
                Require(fx.layers.Length == 1 && parameters.parameters.Length == 1, "edited source assets");
                Debug.Log("VRCQ OBJECT PASS list, protection, Local, Global, both, folders, menu off, menu choices");
            }
            finally
            {
                Object.DestroyImmediate(source);
                if (AssetDatabase.IsValidFolder(folder)) AssetDatabase.DeleteAsset(folder);
            }
        }
    }
}
#endif
