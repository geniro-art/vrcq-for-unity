// Copy into Packages/dev.vrcq.unity/Editor in a disposable Unity project.
// Run -executeMethod VRCQ.Editor.ShapeKeyProbe.Check on a Windows target.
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
using Object = UnityEngine.Object;
using EP = VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters;
using Menu = VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu;

namespace VRCQ.Editor
{
    public static class ShapeKeyProbe
    {
        static void Require(bool valid, string message)
        {
            if (!valid) throw new Exception(message);
        }

        public static void Check()
        {
            var root = new GameObject("Test");
            var controller = new AnimatorController();
            var parameters = ScriptableObject.CreateInstance<EP>();
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.right } };
            var folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", "VRCQ Shape Probe"));
            try
            {
                var descriptor = root.AddComponent<VRCAvatarDescriptor>();
                if (!root.GetComponent<Animator>()) root.AddComponent<Animator>();
                descriptor.customExpressions = descriptor.customizeAnimationLayers = true;
                descriptor.baseAnimationLayers = new[] { new VRCAvatarDescriptor.CustomAnimLayer {
                    type = VRCAvatarDescriptor.AnimLayerType.FX, animatorController = controller
                }};
                descriptor.expressionParameters = parameters;
                parameters.parameters = Array.Empty<EP.Parameter>();
                var config = root.AddComponent<VRCQShapeKeys>();
                mesh.AddBlendShapeFrame("Test", 100, new[] { Vector3.right, Vector3.zero }, null, null);
                mesh.AddBlendShapeFrame("-----Heading-----", 100, new[] { Vector3.up * .0001f, Vector3.zero }, null, null);
                mesh.AddBlendShapeFrame("--Moves", 100, new[] { Vector3.up, Vector3.zero }, null, null);
                // NDMF considers unsaved assets part of the generated build output.
                AssetDatabase.CreateAsset(mesh, folder + "/Source.asset");
                AssetDatabase.CreateAsset(controller, folder + "/FX.controller");
                AssetDatabase.CreateAsset(parameters, folder + "/Parameters.asset");
                foreach (var name in new[] { "Left", "Right" })
                {
                    var obj = new GameObject(name);
                    obj.transform.SetParent(root.transform);
                    var renderer = obj.AddComponent<SkinnedMeshRenderer>();
                    renderer.sharedMesh = mesh;
                    renderer.SetBlendShapeWeight(0, 25);
                    config.localKeys.Add(new VRCQShapeKeys.Selection { renderer = renderer, key = "Test" });
                }
                config.globalKeys.Add(config.localKeys.First());
                Require(new ShapeKeys(descriptor).keys.Select(k => k.id.key).SequenceEqual(new[] { "Test", "--Moves", "Test", "--Moves" }),
                    "Only empty headings must be hidden");
                foreach (int mode in new[] { 0, 1, 2, 3 })
                {
                    config.local = (mode & 1) != 0;
                    config.global = (mode & 2) != 0;
                    var copy = Object.Instantiate(descriptor);
                    var context = new BuildContext(copy.gameObject, folder);
                    ShapeBuild.Capture(context);
                    Require(!copy.GetComponent<VRCQShapeKeys>() && config, "Configuration must be stripped only on the build copy");
                    copy.transform.GetChild(0).name = "Renamed";
                    ShapeBuild.Generate(context);
                    var ep = copy.expressionParameters;
                    Require((ep == parameters) == (mode == 0), "Unexpected activation");
                    Require(ep.parameters.Length == (config.local ? 2 : config.global ? 1 : 0), "Unexpected count");
                    Require(ep.CalcTotalCost() == (config.global ? 8 : 0), "Unexpected cost");
                    Require(ep.parameters.All(p => !p.saved && p.defaultValue == .25f), "Initial value or persistence");
                    if (mode != 0)
                    {
                        var fx = (AnimatorController)copy.baseAnimationLayers[0].animatorController;
                        Require(fx != controller && context.IsTemporaryAsset(fx) && context.IsTemporaryAsset(ep), "Unowned generated assets");
                        Require(fx.layers.Length == (mode == 3 ? 2 : 1), "Missing layer");
                        Require(fx.parameters.Any(p => p.name == "IsLocal") == config.local, "Local gate mismatch");
                        Require(fx.animationClips.SelectMany(AnimationUtility.GetCurveBindings)
                            .Any(b => b.path == "Renamed" && b.propertyName == "blendShape.Test"), "Stale FX path");
                    }
                    context.Serialize();
                    // A menu may be installed after NDMF has finished, even with no ShapeKeys.
                    if (mode == 0)
                    {
                        copy.expressionsMenu = ScriptableObject.CreateInstance<Menu>();
                        copy.expressionsMenu.controls = new System.Collections.Generic.List<Menu.Control> {
                            new Menu.Control { name = "Late", type = Menu.Control.ControlType.Button }
                        };
                    }
                    VRCQUpload.CaptureMenu(copy.gameObject);
                    if (mode == 0)
                    {
                        Require(copy.expressionParameters != parameters && context.IsTemporaryAsset(copy.expressionParameters) &&
                            copy.expressionParameters.parameters.Any(p => p.name.StartsWith("VRCQ_M1_")), "Missing menu-only output");
                        Object.DestroyImmediate(copy.expressionsMenu);
                    }
                    else
                    {
                        var parts = ep.parameters.Where(p => p.name.StartsWith("VRCQ_M1_")).ToArray();
                        Require(parts.Length > 0 && parts.All(p => !p.saved && !p.networkSynced), "Missing or synced metadata");
                        var payload = string.Concat(parts.Select(p => p.name.Substring(18))).Replace('-', '+').Replace('_', '/');
                        using var stream = new MemoryStream(Convert.FromBase64String(payload.PadRight((payload.Length + 3) / 4 * 4, '=')));
                        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
                        using var reader = new StreamReader(gzip);
                        var menu = JObject.Parse(reader.ReadToEnd())["expressions"];
                        var items = menu["menus"].SelectMany(m => m).ToArray();
                        Require(items.Any(i => (string)i["label"] == "Renamed"), "Stale renderer path");
                        var keys = ep.parameters.Where(p => p.name.StartsWith("VRCQ_SK_")).ToArray();
                        Require(items.Count(i => (string)i["kind"] == "ShapeKey") == keys.Length, "Wrong menu");
                        Require(keys.All(p => (string)menu["types"][p.name] == "Float"), "Missing type");
                    }
                    Object.DestroyImmediate(copy.gameObject);
                    Require(parameters.parameters.Length == 0 && controller.layers.Length == 0, "Edited source assets");
                    Require(descriptor.expressionParameters == parameters &&
                        descriptor.baseAnimationLayers[0].animatorController == controller && config.localKeys.Count == 2,
                        "Edited authoring descriptor or selection");
                }

                // The same key in both lists: the wearer sees Local, others see Global.
                config.local = config.global = config.separate = true;
                foreach (bool wearer in new[] { true, false })
                {
                    var both = Object.Instantiate(descriptor);
                    var context = new BuildContext(both.gameObject, folder);
                    ShapeBuild.Capture(context);
                    ShapeBuild.Generate(context);
                    var added = both.expressionParameters.parameters;
                    Require(added.Length == 3 && both.expressionParameters.CalcTotalCost() == 8, "Independent selections");
                    var animator = both.GetComponent<Animator>();
                    animator.runtimeAnimatorController = both.baseAnimationLayers[0].animatorController;
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    animator.Rebind();
                    animator.SetBool("IsLocal", wearer);
                    foreach (var p in added) animator.SetFloat(p.name, p.name.StartsWith("VRCQ_SK_L_") ? .8f : .4f);
                    for (int i = 0; i < 5; i++) animator.Update(.02f);
                    float Weight(string name) => both.transform.Find(name).GetComponent<SkinnedMeshRenderer>().GetBlendShapeWeight(0);
                    Require(Mathf.Abs(Weight("Left") - (wearer ? 80 : 40)) < .5f && Mathf.Abs(Weight("Right") - (wearer ? 80 : 25)) < .5f,
                        $"Wearer {wearer}: {Weight("Left")} {Weight("Right")}");
                    context.Serialize();
                    Object.DestroyImmediate(both.gameObject);
                }
                config.separate = false;

                // Exercise actual discovery and pass ordering, including projects without MA.
                config.global = false;
                var built = Object.Instantiate(descriptor);
                try
                {
                    AvatarProcessor.ProcessAvatar(built.gameObject);
                    VRCQUpload.CaptureMenu(built.gameObject);
                    var result = built.expressionParameters.parameters;
                    Require(!built.GetComponent<VRCQShapeKeys>() && built.expressionParameters != parameters &&
                        result.Count(p => p.name.StartsWith("VRCQ_SK_L_")) == 2 &&
                        result.Any(p => p.name.StartsWith("VRCQ_M1_")), "NDMF plugin discovery or SDK handoff");
                    Require(parameters.parameters.Length == 0 && controller.layers.Length == 0 && config.localKeys.Count == 2,
                        "NDMF modified the authoring avatar");
                }
                finally { Object.DestroyImmediate(built.gameObject); }

                // Other plugins can consume the remaining bits after selection.
                config.global = true;
                var over = Object.Instantiate(descriptor);
                var overflow = new BuildContext(over.gameObject, null);
                ShapeBuild.Capture(overflow);
                parameters.parameters = Enumerable.Range(0, 32).Select(i => new EP.Parameter {
                    name = "Existing" + i, networkSynced = true, valueType = EP.ValueType.Float
                }).ToArray();
                bool rejected = false;
                try { ShapeBuild.Generate(overflow); }
                catch (InvalidOperationException e) { rejected = e.Message.Contains("264/256"); }
                Require(rejected && over.expressionParameters == parameters &&
                    over.baseAnimationLayers[0].animatorController == controller, "Over-budget build modified the avatar");
                Object.DestroyImmediate(over.gameObject);
                Debug.Log("VRCQ SHAPE PASS disabled, Local, Global, both, independent, duplicates, rename, strip, NDMF assets, plugin discovery, overflow");
            }
            finally
            {
                Object.DestroyImmediate(root);
                if (AssetDatabase.IsValidFolder(folder)) AssetDatabase.DeleteAsset(folder);
            }
        }
    }
}
