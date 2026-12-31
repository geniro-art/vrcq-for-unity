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
            public readonly HashSet<GameObject> localObjects = new HashSet<GameObject>();
            public readonly HashSet<GameObject> globalObjects = new HashSet<GameObject>();
            public int size;
            public bool withoutMenu;
            public readonly HashSet<string> hiddenControls = new HashSet<string>();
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
                state.scope = PoseScope.Wearer(pose);
                state.pose = state.scope.Any;
                state.sync = PoseSync.From(pose);
                UnityEngine.Object.DestroyImmediate(pose);
            }
            var expressions = context.AvatarRootObject.GetComponent<VRCQExpressions>();
            if (expressions)
            {
                var state = context.GetState<SelectionState>();
                state.withoutMenu = !expressions.include;
                state.hiddenControls.UnionWith(expressions.hidden);
                UnityEngine.Object.DestroyImmediate(expressions);
            }
            var objects = context.AvatarRootObject.GetComponent<VRCQObjects>();
            if (objects)
            {
                var state = context.GetState<SelectionState>();
                if (objects.enabled && objects.local) state.localObjects.UnionWith(objects.localObjects.Where(o => o));
                if (objects.enabled && objects.global) state.globalObjects.UnionWith(objects.globalObjects.Where(o => o));
                UnityEngine.Object.DestroyImmediate(objects);
            }
            var config = context.AvatarRootObject.GetComponent<VRCQShapeKeys>();
            if (!config) return;
            if (config.enabled)
            {
                var state = context.GetState<SelectionState>();
                if (config.local) state.local.UnionWith(config.localKeys);
                if (config.global) state.global.UnionWith(config.globalKeys);
                state.size = config.size;
                if (!config.separate) state.local.ExceptWith(state.global);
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
            var plan = ShapeSync.Plan(state.global.Count, state.size, state.sync,
                VRCExpressionParameters.MAX_PARAMETER_COST - new ShapeKeys(avatar).used - state.globalObjects.Count);
            if (state.pose) PoseBuild.Install(context, avatar, state.scope, plan.pose);
            if (state.local.Count + state.global.Count != 0)
                shapes += Install(context, avatar, state.local, state.global, plan.size);
            if (state.localObjects.Count + state.globalObjects.Count != 0)
                shapes += ObjectBuild.Install(context, avatar, state.localObjects, state.globalObjects);

            // The last SDK callback runs after NDMF has closed its asset saver.
            // Reserve a private output for menu-only builds too, without changing
            // the descriptor until there is a manifest to embed.
            var output = state.pose || shapes != null ? avatar.expressionParameters :
                ScriptableObject.CreateInstance<VRCExpressionParameters>();
            context.AssetSaver.SaveAsset(output);
            VRCQUpload.Prepare(copy, output, shapes, !state.withoutMenu, state.hiddenControls);
        }

        private static Action<JObject> Install(BuildContext context, VRCAvatarDescriptor avatar,
            HashSet<Selection> local, HashSet<Selection> global, int size)
        {
            var model = new ShapeKeys(avatar);
            // Local comes last, so the wearer sees its value for a key in both.
            var selected = new[] { true, false }.SelectMany(sync => model.keys
                .Where(k => !k.reserved && (sync ? global : local).Contains(k.id)).Select(key => (sync, key))).ToArray();
            int skipped = local.Count + global.Count - selected.Length;
            if (skipped > 0)
                Debug.LogWarning($"[VRCQ] Skipped {skipped} missing or animated ShapeKeys after avatar processing.", avatar);
            if (selected.Length == 0) return null;
            var shared = selected.Where(s => s.sync).Select(s => new[] { new StepSync.Target(s.key.Parameter(true), 0f, 1f) }).ToArray();
            // Some keys may be gone since the size was chosen.
            size = ShapeSync.Allowed(shared.Length, size)[0];
            AddControls(context, avatar, "Runtime ShapeKey", "VRCQ_SK_One", selected.Select(s => new Control {
                sync = s.sync, name = s.key.Parameter(s.sync), initial = s.key.initial, on = 100,
                type = VRCExpressionParameters.ValueType.Float,
                binding = EditorCurveBinding.FloatCurve(s.key.path, typeof(SkinnedMeshRenderer), "blendShape." + s.key.id.key)
            }).ToArray(), shared.Length == 0 || size == ShapeSync.Direct ? null : new StepSync("VRCQ_SK_", "VRCQ ShapeKey", shared, size));

            return menu => {
                var floats = new HashSet<string>(avatar.expressionParameters.parameters
                    .Where(p => p != null && p.valueType == VRCExpressionParameters.ValueType.Float)
                    .Select(p => p.name));
                var menus = (JArray)menu["menus"];
                if (menus.Count == 0) menus.Add(new JArray());
                // Virtual folders only, never insert controls in the VRChat radial menu.
                foreach (var group in selected.GroupBy(k => k.sync, k => k.key).OrderBy(g => g.Key))
                {
                    var folder = Folder(menus, (JArray)menus[0], Title("Runtime ShapeKey", group.Key));
                    foreach (var mesh in group.GroupBy(k => k.path))
                    {
                        var rows = Folder(menus, folder, mesh.Key == "" ? "Root" : mesh.Key);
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

        // A folder in VRCQ only.
        internal static JArray Folder(JArray menus, JArray parent, string label)
        {
            var children = new JArray();
            parent.Add(new JObject { ["label"] = label, ["kind"] = "SubMenu", ["menu"] = menus.Count });
            menus.Add(children);
            return children;
        }

        internal static string Title(string feature, bool sync) => feature + " for " + (sync ? "Global" : "Local");

        // One value that VRCQ writes: 0 sets the property to zero, 1 to `on`.
        internal struct Control
        {
            internal bool sync;
            internal string name;
            internal float initial, on;
            internal VRCExpressionParameters.ValueType type;
            internal EditorCurveBinding binding;
        }

        // steps: sends the Global controls in turns. Otherwise each is synced by itself.
        // Adds the parameters and up to two FX layers. Put Global controls first,
        // so the wearer sees the Local value of a property in both.
        internal static void AddControls(BuildContext context, VRCAvatarDescriptor avatar, string feature, string one, Control[] controls, StepSync steps = null)
        {
            var model = new ShapeKeys(avatar);
            var layers = avatar.baseAnimationLayers?.ToArray() ?? Array.Empty<VRCAvatarDescriptor.CustomAnimLayer>();
            int index = Array.FindIndex(layers, l => l.type == VRCAvatarDescriptor.AnimLayerType.FX);
            if (index < 0 || !(model.fx is AnimatorController source) || !model.parameters)
                throw new InvalidOperationException(feature + " requires FX and Expression Parameters.");
            var parameters = UnityEngine.Object.Instantiate(model.parameters);
            var existing = new HashSet<string>(parameters.parameters.Select(p => p?.name));
            existing.UnionWith(source.parameters.Select(p => p.name));
            if (existing.Contains(one) || (controls.Any(c => !c.sync) && source.parameters.Any(p =>
                p.name == "IsLocal" && p.type != AnimatorControllerParameterType.Bool)))
                throw new InvalidOperationException($"Reserved Animator parameter {one} or incompatible IsLocal.");
            foreach (var control in controls)
                if (!existing.Add(control.name)) throw new InvalidOperationException($"Duplicate {feature} parameter: {control.name}");
            parameters.parameters = parameters.parameters.Concat(controls.Select(c => new VRCExpressionParameters.Parameter {
                valueType = c.type, saved = false, name = c.name, networkSynced = c.sync && steps == null, defaultValue = c.initial
            })).Concat(steps?.Parameters() ?? new VRCExpressionParameters.Parameter[0]).ToArray();
            int cost = parameters.CalcTotalCost();
            if (cost > VRCExpressionParameters.MAX_PARAMETER_COST || parameters.parameters.Length > ShapeKeys.MaxParameters)
                throw new InvalidOperationException($"Expression Parameters: {cost}/{VRCExpressionParameters.MAX_PARAMETER_COST} bits, " +
                    $"{parameters.parameters.Length}/{ShapeKeys.MaxParameters} parameters. Reduce the selection in Geniro/VRCQ.");

            // Existing layers are read-only. Only the new controller and its appended
            // layers are edited. NDMF serializes the reachable machines, trees and clips.
            var fx = new AnimatorController { name = source.name, layers = source.layers, parameters = source.parameters };
            // VRChat writes a Bool to an Animator float as 0 or 1.
            fx.parameters = fx.parameters.Concat(controls.Select(c => new AnimatorControllerParameter {
                type = AnimatorControllerParameterType.Float, name = c.name, defaultFloat = c.initial
            })).ToArray();
            fx.AddParameter(new AnimatorControllerParameter { name = one, type = AnimatorControllerParameterType.Float, defaultFloat = 1 });
            foreach (var group in controls.GroupBy(c => c.sync))
                AddLayer(fx, Title(feature, group.Key), group.Key, one, group.ToArray());
            steps?.AddSender(fx);
            steps?.AddReceiver(fx);
            context.AssetSaver.SaveAsset(fx);
            layers[index].isDefault = false;
            layers[index].animatorController = fx;
            avatar.baseAnimationLayers = layers;
            avatar.customizeAnimationLayers = true;
            if (!avatar.customExpressions)
                avatar.expressionsMenu = AssetDatabase.LoadAssetAtPath<VRCExpressionsMenu>(ShapeKeys.Samples + "Expressions Menu/DefaultExpressionsMenu.asset");
            avatar.expressionParameters = parameters;
            avatar.customExpressions = true;
        }

        private static void AddLayer(AnimatorController fx, string title, bool sync, string one, Control[] controls)
        {
            fx.AddLayer(title);
            var layers = fx.layers;
            var layer = layers.Last();
            layer.defaultWeight = 1;
            fx.layers = layers;
            var tree = new BlendTree { name = title, blendType = BlendTreeType.Direct };
            // A constant zero curve for each binding keeps zero weights writable
            // even after the last non-zero child has stopped contributing.
            var zero = new AnimationClip { name = "Zero" };
            var children = new List<ChildMotion>();
            foreach (var control in controls)
            {
                var clip = new AnimationClip { name = control.name };
                AnimationUtility.SetEditorCurve(clip, control.binding, AnimationCurve.Constant(0, 1, control.on));
                AnimationUtility.SetEditorCurve(zero, control.binding, AnimationCurve.Constant(0, 1, 0));
                children.Add(new ChildMotion { motion = clip, directBlendParameter = control.name, timeScale = 1 });
            }
            children.Add(new ChildMotion { motion = zero, directBlendParameter = one, timeScale = 1 });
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
