#if UNITY_EDITOR_WIN
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using nadena.dev.ndmf;
using Selection = VRCQ.VRCQShapeKeys.Selection;

[assembly: ExportsPlugin(typeof(VRCQ.Editor.ShapeBuild))]

namespace VRCQ.Editor
{
    internal sealed class ShapeBuild : Plugin<ShapeBuild>
    {
        private const string One = "VRCQ_SK_One";
        private const string ModularAvatar = "nadena.dev.modular-avatar";
        public override string QualifiedName => "dev.vrcq.unity";
        public override string DisplayName => "VRCQ";

        // BuildContext owns these references. The same plugin instance can serve many avatars.
        private sealed class SelectionState
        {
            public bool pose;
            public PoseScope scope;
            public PoseSync sync;
            public readonly HashSet<Selection> local = new HashSet<Selection>();
            public readonly HashSet<Selection> global = new HashSet<Selection>();
        }

        protected override void Configure()
        {
            InPhase(BuildPhase.Resolving)
                .BeforePlugin(ModularAvatar)
                .Run("Capture VRCQ options", Capture);
            InPhase(BuildPhase.Transforming)
                .AfterPlugin(ModularAvatar)
                .AfterPlugin(ModularAvatar + ".late-transform-stages")
                .Run("Generate VRCQ controls", Generate);
        }

        internal static void Capture(BuildContext context)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64) return;
            var pose = context.AvatarRootObject.GetComponent<VRCQPose>();
            if (pose)
            {
                var state = context.GetState<SelectionState>();
                state.scope = new PoseScope(pose);
                state.pose = pose.enabled && (pose.local || pose.global) && state.scope.Any;
                state.sync = PoseSync.From(pose);
                UnityEngine.Object.DestroyImmediate(pose);
            }
            var config = context.AvatarRootObject.GetComponent<VRCQShapeKeys>();
            if (!config) return;
            if (config.enabled)
            {
                var state = context.GetState<SelectionState>();
                if (config.local) state.local.UnionWith(config.localKeys);
                if (config.global) state.global.UnionWith(config.globalKeys);
                state.local.ExceptWith(state.global);
            }
            UnityEngine.Object.DestroyImmediate(config);
        }

        internal static void Generate(BuildContext context)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64) return;
            var copy = context.AvatarRootObject;
            var avatar = copy.GetComponent<VRCAvatarDescriptor>();
            if (!avatar) return;
            var state = context.GetState<SelectionState>();
            Action<JObject> shapes = null;
            if (state.pose) PoseBuild.Install(context, avatar, state.scope, state.sync);
            if (state.local.Count + state.global.Count != 0)
                shapes = Install(context, avatar, state.local, state.global);

            // The last SDK callback runs after NDMF has closed its asset saver.
            // Reserve a private output for menu-only builds too, without changing
            // the descriptor until there is a manifest to embed.
            var output = state.pose || shapes != null ? avatar.expressionParameters :
                ScriptableObject.CreateInstance<VRCExpressionParameters>();
            context.AssetSaver.SaveAsset(output);
            VRCQUpload.Prepare(copy, output, shapes);
        }

        private static Action<JObject> Install(BuildContext context, VRCAvatarDescriptor avatar,
            HashSet<Selection> local, HashSet<Selection> global)
        {
            var model = new ShapeKeys(avatar);
            var selected = model.keys.Where(k => !k.reserved && (local.Contains(k.id) || global.Contains(k.id))).ToArray();
            int skipped = local.Count + global.Count - selected.Length;
            if (skipped > 0)
                Debug.LogWarning($"[VRCQ] Skipped {skipped} missing or animated ShapeKeys after avatar processing.", avatar);
            if (selected.Length == 0) return null;
            var layers = avatar.baseAnimationLayers?.ToArray() ?? Array.Empty<VRCAvatarDescriptor.CustomAnimLayer>();
            int index = Array.FindIndex(layers, l => l.type == VRCAvatarDescriptor.AnimLayerType.FX);
            if (index < 0 || !(model.fx is AnimatorController source) || !model.parameters)
                throw new InvalidOperationException("Runtime ShapeKey requires FX and Expression Parameters.");
            var parameters = UnityEngine.Object.Instantiate(model.parameters);
            var existing = new HashSet<string>(parameters.parameters.Select(p => p?.name));
            existing.UnionWith(source.parameters.Select(p => p.name));
            if (existing.Contains(One) || (local.Count > 0 && source.parameters.Any(p =>
                p.name == "IsLocal" && p.type != AnimatorControllerParameterType.Bool)))
                throw new InvalidOperationException("Reserved Animator parameter VRCQ_SK_One or incompatible IsLocal.");
            var added = new List<VRCExpressionParameters.Parameter>();
            foreach (var key in selected)
            {
                bool sync = global.Contains(key.id);
                string name = key.Parameter(sync);
                if (!existing.Add(name)) throw new InvalidOperationException("Duplicate ShapeKey parameter: " + name);
                added.Add(new VRCExpressionParameters.Parameter {
                    valueType = VRCExpressionParameters.ValueType.Float, saved = false,
                    name = name, networkSynced = sync, defaultValue = key.initial
                });
            }
            parameters.parameters = parameters.parameters.Concat(added).ToArray();
            int cost = parameters.CalcTotalCost();
            if (cost > VRCExpressionParameters.MAX_PARAMETER_COST || model.count + added.Count > ShapeKeys.MaxParameters)
                throw new InvalidOperationException($"Expression Parameters: {cost}/{VRCExpressionParameters.MAX_PARAMETER_COST} bits, " +
                    $"{model.count + added.Count}/{ShapeKeys.MaxParameters} parameters. Reduce the selection in Geniro/VRCQ.");

            // Existing layers are read-only. Only the new controller and its appended
            // layers are edited. NDMF serializes the reachable machines, trees and clips.
            var fx = new AnimatorController { name = source.name, layers = source.layers, parameters = source.parameters };
            fx.parameters = fx.parameters.Concat(added.Select(p => new AnimatorControllerParameter {
                type = AnimatorControllerParameterType.Float, name = p.name, defaultFloat = p.defaultValue
            })).ToArray();
            fx.AddParameter(new AnimatorControllerParameter { name = One, type = AnimatorControllerParameterType.Float, defaultFloat = 1 });
            foreach (var group in selected.GroupBy(k => global.Contains(k.id)))
                AddLayer(fx, group.Key, group.ToArray());
            context.AssetSaver.SaveAsset(fx);
            layers[index].isDefault = false;
            layers[index].animatorController = fx;
            avatar.baseAnimationLayers = layers;
            avatar.customizeAnimationLayers = true;
            if (!avatar.customExpressions)
                avatar.expressionsMenu = AssetDatabase.LoadAssetAtPath<VRCExpressionsMenu>(ShapeKeys.Samples + "Expressions Menu/DefaultExpressionsMenu.asset");
            avatar.expressionParameters = parameters;
            avatar.customExpressions = true;

            return menu => {
                var floats = new HashSet<string>(avatar.expressionParameters.parameters
                    .Where(p => p != null && p.valueType == VRCExpressionParameters.ValueType.Float)
                    .Select(p => p.name));
                var menus = (JArray)menu["menus"];
                if (menus.Count == 0) menus.Add(new JArray());
                JArray Folder(JArray parent, string label)
                {
                    var children = new JArray();
                    parent.Add(new JObject { ["label"] = label, ["kind"] = "SubMenu", ["menu"] = menus.Count });
                    menus.Add(children);
                    return children;
                }
                // Virtual folders only, never insert controls in the VRChat radial menu.
                foreach (var group in selected.GroupBy(k => global.Contains(k.id)).OrderBy(g => g.Key))
                {
                    var folder = Folder((JArray)menus[0], Title(group.Key));
                    foreach (var mesh in group.GroupBy(k => k.path))
                    {
                        var rows = Folder(folder, mesh.Key == "" ? "Root" : mesh.Key);
                        foreach (var key in mesh)
                        {
                            string name = key.Parameter(group.Key);
                            if (!floats.Contains(name))
                                throw new InvalidOperationException($"Missing Runtime ShapeKey Float after avatar processing: {name}");
                            menu["types"][name] = "Float";
                            rows.Add(new JObject { ["label"] = key.id.key, ["kind"] = "ShapeKey",
                                ["axes"] = new JArray(name), ["value"] = key.initial });
                        }
                    }
                }
            };
        }

        internal static string Title(bool sync) => "Runtime ShapeKey for " + (sync ? "Global" : "Local");

        private static void AddLayer(AnimatorController fx, bool sync, ShapeKeys.Key[] keys)
        {
            fx.AddLayer(Title(sync));
            var layers = fx.layers;
            var layer = layers.Last();
            layer.defaultWeight = 1;
            fx.layers = layers;
            var tree = new BlendTree { name = Title(sync), blendType = BlendTreeType.Direct };
            // A constant zero curve for each binding keeps zero weights writable
            // even after the last non-zero child has stopped contributing.
            var zero = new AnimationClip { name = "Zero" };
            var children = new List<ChildMotion>();
            foreach (var key in keys)
            {
                string name = key.Parameter(sync);
                var clip = new AnimationClip { name = name };
                var binding = EditorCurveBinding.FloatCurve(key.path, typeof(SkinnedMeshRenderer), "blendShape." + key.id.key);
                AnimationUtility.SetEditorCurve(clip, binding, AnimationCurve.Constant(0, 1, 100));
                AnimationUtility.SetEditorCurve(zero, binding, AnimationCurve.Constant(0, 1, 0));
                children.Add(new ChildMotion { motion = clip, directBlendParameter = name, timeScale = 1 });
            }
            children.Add(new ChildMotion { motion = zero, directBlendParameter = One, timeScale = 1 });
            tree.children = children.ToArray();
            var machine = layer.stateMachine;
            var drive = machine.AddState("Apply");
            drive.motion = tree;
            drive.writeDefaultValues = true;
            machine.defaultState = drive;
            if (!sync)
            {
                if (!fx.parameters.Any(p => p.name == "IsLocal")) fx.AddParameter("IsLocal", AnimatorControllerParameterType.Bool);
                var idle = machine.AddState("Remote");
                idle.writeDefaultValues = false;
                machine.defaultState = idle;
                var transition = idle.AddTransition(drive);
                transition.hasExitTime = false;
                transition.duration = 0;
                transition.AddCondition(AnimatorConditionMode.If, 0, "IsLocal");
            }
        }
    }
}
#endif
