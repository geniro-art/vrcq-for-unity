#if UNITY_EDITOR_WIN
using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using nadena.dev.ndmf;
using Layer = VRC.SDK3.Avatars.Components.VRCAvatarDescriptor.AnimLayerType;
using Slot = VRC.SDK3.Avatars.Components.VRCAvatarDescriptor.CustomAnimLayer;
using Parameters = VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters;

namespace VRCQ.Editor
{
    internal static class PoseBuild
    {
        internal const string Prefix = "VRCQ/Pose/";
        internal const string Calibration = "VRCQ_C1_";
        internal const string Enabled = Prefix + "On", Beat = Prefix + "Beat", View = Prefix + "View";
        const string Constant = Prefix + "Weight", Rotation = Prefix + "RotationWeight";
        const float RotationWeight = 65536f;
        // Tells the desktop that others see every finger joint too.
        internal const string Joints = Prefix + "Joints";
        // Names a part that only the wearer sees.
        internal const string Hidden = Prefix + "Hidden/";
        // On for other players while they see the pose.
        internal const string Shown = Prefix + "Shown";

        static Slot DefaultLayer(Layer type) => new Slot { type = type, isDefault = true };

        // One set of layers that poses the avatar on somebody's screen. The wearer
        // and the others share one when they see the same parts.
        readonly struct Receiver
        {
            internal readonly PoseScope scope;
            internal readonly bool wearer, others;
            internal readonly string suffix;
            internal Receiver(PoseScope scope, bool wearer, bool others, string suffix = "")
            {
                this.scope = scope;
                this.wearer = wearer;
                this.others = others;
                this.suffix = suffix;
            }
            internal Layer Playable => scope.OnlyFingers ? Layer.Gesture : Layer.Action;
        }

        // The parameters of a pose, without the calibration that only a build can measure.
        internal static List<Parameters.Parameter> Added(PoseScope scope, PoseSync sync)
        {
            var list = new List<Parameters.Parameter>();
            foreach (var name in new[] { Enabled, Beat }.Concat(scope.Inputs().Select(i => Prefix + i)))
                list.Add(new Parameters.Parameter {
                    name = name, saved = false, networkSynced = false, defaultValue = name == Prefix + 104 ? 1 : 0,
                    valueType = name == Enabled || name == Beat ? Parameters.ValueType.Bool : Parameters.ValueType.Float
                });
            if (scope.Body) list.Add(new Parameters.Parameter {
                name = View, saved = false, networkSynced = false, valueType = Parameters.ValueType.Int
            });
            if (sync != null)
            {
                list.AddRange(sync.Parameters());
                void Flag(string name) => list.Add(new Parameters.Parameter {
                    name = name, saved = false, networkSynced = false, valueType = Parameters.ValueType.Bool
                });
                if (sync.scope.AllDetailed) Flag(Joints);
                if (sync.scope.Fingers) Flag(Shown);
                for (var part = PoseScope.Part.Body; part < PoseScope.Part.None; part++)
                    if (scope.Has(part) && scope.Channels().Any(i => PoseScope.Of(i) == part && !sync.scope.Has(i))) Flag(Hidden + char.ToLowerInvariant(part.ToString()[0]) + part.ToString().Substring(1));
            }
            return list;
        }

        // scope: what the wearer sees. It includes all that sync shares.
        internal static void Install(BuildContext context, VRCAvatarDescriptor copy, PoseScope scope, PoseSync sync)
        {
            var receivers = sync != null && !sync.scope.Channels().SequenceEqual(scope.Channels())
                ? new[] { new Receiver(scope, true, false), new Receiver(sync.scope, false, true, " Others") }
                : new[] { new Receiver(scope, true, sync != null) };
            // Append to a private controller. Existing state machines, clips and
            // behaviours remain shared and read-only, just like Runtime ShapeKey.
            var slots = copy.customizeAnimationLayers && copy.baseAnimationLayers?.Length > 0
                ? copy.baseAnimationLayers.ToArray()
                : new[] { Layer.Base, Layer.Additive, Layer.Gesture, Layer.Action, Layer.FX }.Select(DefaultLayer).ToArray();
            var targets = receivers.GroupBy(r => r.Playable).Select(group => {
                var type = group.Key;
                int index = Array.FindIndex(slots, l => l.type == type);
                if (index < 0) throw new InvalidOperationException($"Runtime Pose requires the {type} layer.");
                var slot = slots[index];
                var source = slot.isDefault || !slot.animatorController
                    ? AssetDatabase.LoadAssetAtPath<AnimatorController>(ShapeKeys.Samples + "Animation/Controllers/vrc_AvatarV3"
                        + (type == Layer.Gesture ? "Hands" : "Action") + "Layer.controller")
                    : slot.animatorController as AnimatorController;
                if (!source) throw new InvalidOperationException($"Runtime Pose requires an Animator Controller in {type}.");
                return (type, index, source, receivers: group.ToArray());
            }).ToArray();
            var parameters = copy.customExpressions && copy.expressionParameters ? copy.expressionParameters
                : AssetDatabase.LoadAssetAtPath<Parameters>(ShapeKeys.Samples + "Expressions Menu/DefaultExpressionParameters.asset");
            if (!parameters) throw new InvalidOperationException("Missing expression parameters.");
            var list = (parameters.parameters ?? Array.Empty<Parameters.Parameter>()).ToList();
            // Its replacement is newer than the oldest supported SDK.
#pragma warning disable 618
            int Cost() => list.Where(p => p != null && p.networkSynced && !string.IsNullOrEmpty(p.name)).Sum(p => Parameters.TypeCost(p.valueType));
#pragma warning restore 618
            bool Reserved(string key) => key != null && (key.StartsWith(Prefix, StringComparison.Ordinal)
                || key.StartsWith(Calibration, StringComparison.Ordinal));
            foreach (var (type, _, source, _) in targets)
                if (list.Any(p => Reserved(p?.name)) || source.parameters.Any(p => Reserved(p.name)) ||
                    source.parameters.Any(p => p.name == "IsLocal" && p.type != AnimatorControllerParameterType.Bool))
                    throw new InvalidOperationException($"Reserved Runtime Pose parameter or incompatible IsLocal in {type}.");

            list.AddRange(Added(scope, sync));
            // A separate sequence keeps the existing menu readable on older clients.
            var encoded = VRCQUpload.Encode(PoseCalibration.Measure(copy));
            list.AddRange(VRCQUpload.Fragments(Calibration, encoded));
            if (list.Count > ShapeKeys.MaxParameters)
                throw new InvalidOperationException($"Runtime Pose needs {list.Count}/{ShapeKeys.MaxParameters} expression parameters.");
            int cost = Cost();
            if (sync != null && cost > Parameters.MAX_PARAMETER_COST)
                throw new InvalidOperationException($"Runtime Pose needs {cost}/{Parameters.MAX_PARAMETER_COST} synced bits. " +
                    "Choose a smaller size, fewer body parts or Local only in Geniro/VRCQ.");

            foreach (var (_, index, source, added) in targets)
            {
                var controller = new AnimatorController { name = source.name, layers = source.layers, parameters = source.parameters };
                foreach (var receiver in added) AddReceiver(controller, receiver, sync);
                context.AssetSaver.SaveAsset(controller);
                slots[index].isDefault = false;
                slots[index].animatorController = controller;
            }
            if (sync != null && sync.scope.Fingers)
            {
                int face = Array.FindIndex(slots, l => l.type == Layer.FX);
                if (face < 0 || !(new ShapeKeys(copy).fx is AnimatorController current))
                    throw new InvalidOperationException("Runtime Pose requires an Animator Controller in FX to show fingers to others.");
                var fx = FingerBuild.Install(copy, current, sync.scope);
                context.AssetSaver.SaveAsset(fx);
                slots[face].isDefault = false;
                slots[face].animatorController = fx;
            }
            if (!copy.customizeAnimationLayers || copy.specialAnimationLayers == null || copy.specialAnimationLayers.Length == 0)
                copy.specialAnimationLayers = new[] { Layer.Sitting, Layer.TPose, Layer.IKPose }.Select(DefaultLayer).ToArray();
            copy.baseAnimationLayers = slots;
            copy.customizeAnimationLayers = true;
            var output = UnityEngine.Object.Instantiate(parameters);
            output.parameters = list.ToArray();
            copy.expressionParameters = output;
            if (!copy.customExpressions)
                copy.expressionsMenu = AssetDatabase.LoadAssetAtPath<VRCExpressionsMenu>(ShapeKeys.Samples + "Expressions Menu/DefaultExpressionsMenu.asset");
            copy.customExpressions = true;
        }

        // Each child controls one HumanTrait curve. Direct blend trees with
        // normalization off sum the curves without a layer per muscle.
        static string Curve(int index)
        {
            if (index >= 95) return new[] { "RootT.x", "RootT.y", "RootT.z" }[index - 95];
            if (index < 55) return HumanTrait.MuscleName[index];
            int digit = (index - 55) % 20;
            return (index < 75 ? "LeftHand." : "RightHand.")
                + new[] { "Thumb", "Index", "Middle", "Ring", "Little" }[digit / 4]
                + new[] { ".1 Stretched", ".Spread", ".2 Stretched", ".3 Stretched" }[digit % 4];
        }

        static void PrepareClip(AnimationClip clip)
        {
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.keepOriginalOrientation = settings.keepOriginalPositionXZ = settings.keepOriginalPositionY = true;
            settings.loopBlendOrientation = settings.loopBlendPositionXZ = settings.loopBlendPositionY = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
        }

        internal static void DirectInputs(BlendTree tree, List<ChildMotion> inputs)
        {
            tree.children = inputs.ToArray();
            var data = new SerializedObject(tree);
            data.FindProperty("m_NormalizedBlendValues").boolValue = false;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        static readonly int[] Channels = Enumerable.Range(0, 98).Where(i => i < 15 || i >= 21).ToArray();

        // The Action layer replaces the whole body. What the pose leaves alone
        // stands still there, wherever VRChat does not track it. These are the
        // muscles of the desktop's standing pose. The rest of them are zero.
        static AnimationClip Stand(PoseScope scope)
        {
            var clip = new AnimationClip { name = "Stand" };
            foreach (int i in Channels.Where(i => !scope.Has(i)))
            {
                float[] leg = { .54f, .07f, .084f, .926f, -.002f, -.06f, -.134f, 0f };
                float[] arm = { 0f, 0f, -.69f, .214f, .474f, .738f, 0f, -.062f, 0f };
                float[] fingers = { -.744f, .16f, 0f, .208f, .436f, -.26f, .557f, .557f, .336f, -.26f, .448f, .448f,
                    .219f, -.26f, .321f, .321f, .119f, -.26f, .213f, .213f };
                float value = i < 21 ? 0f : i < 37 ? leg[(i - 21) % 8] : i < 55 ? arm[(i - 37) % 9]
                    : i < 95 ? fingers[(i - 55) % 20] : i == 96 ? .976f : 0f;
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), Curve(i)),
                    AnimationCurve.Constant(0f, 2.5f, value));
            }
            PrepareClip(clip);
            return clip;
        }

        static BlendTree Motion(PoseScope scope)
        {
            var result = new BlendTree { name = "VRCQ Pose", blendType = BlendTreeType.Direct };
            var inputs = new List<ChildMotion>();
            foreach (int i in scope.Channels().Where(i => i < 98))
            {
                string curve = Curve(i);
                var axis = new BlendTree {
                    name = curve, blendType = BlendTreeType.Simple1D,
                    blendParameter = Prefix + i, useAutomaticThresholds = false
                };
                foreach (float v in new[] { -1f, 1f })
                {
                    var clip = new AnimationClip { name = curve + (v > 0 ? "+" : "-") };
                    var binding = EditorCurveBinding.FloatCurve("", typeof(Animator), curve);
                    // The desktop halves body muscle values on the wire so
                    // overhead reaches fit in a local expression float.
                    float value = i < 55 ? 2f * v : i == 96 ? v + 1f : v;
                    AnimationUtility.SetEditorCurve(clip, binding, AnimationCurve.Constant(0f, 2.5f, value));

                    PrepareClip(clip);
                    axis.AddChild(clip, v);
                }
                inputs.Add(new ChildMotion { motion = axis, directBlendParameter = Constant, timeScale = 1f });
            }
            if (Channels.Any(i => i < 98 && !scope.Has(i) && (!scope.OnlyFingers || scope.Has(PoseScope.Of(i)))))
                inputs.Add(new ChildMotion { motion = Stand(scope), directBlendParameter = Constant, timeScale = 1f });
            if (!scope.Body)
            {
                DirectInputs(result, inputs);
                return result;
            }
            // Unity normalizes the quaternion even when it sums scalar curves.
            // Give the seven basis rotations a single large weight to suppress
            // the identity rotations contributed by the other clips.
            var rotation = new BlendTree { name = "Orientation", blendType = BlendTreeType.Direct };
            var basis = new List<ChildMotion>();
            for (int i = 0; i < 7; i++)
            {
                var clip = new AnimationClip { name = "RootQ." + "xyzw"[i / 2] + (i % 2 == 0 ? "+" : "-") };
                for (int k = 0; k < 4; k++)
                {
                    var binding = EditorCurveBinding.FloatCurve("", typeof(Animator), "RootQ." + "xyzw"[k]);
                    float v = k == i / 2 ? (i % 2 == 0 ? 1f : -1f) : 0f;
                    AnimationUtility.SetEditorCurve(clip, binding, AnimationCurve.Constant(0f, 2.5f, v));
                }
                PrepareClip(clip);
                basis.Add(new ChildMotion { motion = clip, directBlendParameter = Prefix + (98 + i), timeScale = 1f });
            }
            DirectInputs(rotation, basis);
            inputs.Add(new ChildMotion { motion = rotation, directBlendParameter = Rotation, timeScale = 1f });
            DirectInputs(result, inputs);
            return result;
        }

        // A state without a clip still replaces the humanoid pose of the layers
        // below with zero muscles. An empty mask keeps emotes and AFK visible.
        internal static AnimatorStateMachine AddLogicLayer(AnimatorController controller, string name) =>
            AddLayer(controller, name, 1f, Mask(name, default));

        static AvatarMask Mask(string name, PoseScope fingers)
        {
            var mask = new AvatarMask { name = name };
            for (var part = AvatarMaskBodyPart.Root; part < AvatarMaskBodyPart.LastBodyPart; part++)
                mask.SetHumanoidBodyPartActive(part,
                    part == AvatarMaskBodyPart.LeftFingers && fingers.Has(PoseScope.Part.LeftFingers) ||
                    part == AvatarMaskBodyPart.RightFingers && fingers.Has(PoseScope.Part.RightFingers));
            return mask;
        }

        internal static AnimatorStateMachine AddLayer(AnimatorController controller, string name, float weight, AvatarMask mask)
        {
            controller.AddLayer(name);
            var layers = controller.layers;
            var layer = layers.Last();
            layer.defaultWeight = weight;
            layer.avatarMask = mask;
            controller.layers = layers;
            return layer.stateMachine;
        }

        // Shows or hides the motion layer together with the tracking.
        static void Tracking(AnimatorState state, bool active, int motion, PoseScope scope)
        {
            var weight = state.AddStateMachineBehaviour<VRCAnimatorLayerControl>();
            weight.playable = scope.OnlyFingers ? VRCAnimatorLayerControl.BlendableLayer.Gesture : VRCAnimatorLayerControl.BlendableLayer.Action;
            weight.layer = motion;
            weight.goalWeight = active ? 1f : 0f;
            weight.blendDuration = 0f;
            // Gesture is always on. Action has to come up and go away again.
            if (!scope.OnlyFingers)
            {
                var layer = state.AddStateMachineBehaviour<VRCPlayableLayerControl>();
                layer.layer = VRCPlayableLayerControl.BlendableLayer.Action;
                layer.goalWeight = active ? 1f : 0f;
                layer.blendDuration = 0f;
            }
            var control = state.AddStateMachineBehaviour<VRCAnimatorTrackingControl>();
            // VRChat keeps tracking what the pose leaves alone.
            VRCAnimatorTrackingControl.TrackingType Of(PoseScope.Part part) => !scope.Has(part) ? VRCAnimatorTrackingControl.TrackingType.NoChange
                : active ? VRCAnimatorTrackingControl.TrackingType.Animation : VRCAnimatorTrackingControl.TrackingType.Tracking;
            control.trackingHead = Of(PoseScope.Part.Head);
            control.trackingHip = Of(PoseScope.Part.Body);
            control.trackingLeftHand = Of(PoseScope.Part.LeftArm);
            control.trackingRightHand = Of(PoseScope.Part.RightArm);
            control.trackingLeftFoot = Of(PoseScope.Part.LeftLeg);
            control.trackingRightFoot = Of(PoseScope.Part.RightLeg);
            control.trackingLeftFingers = Of(PoseScope.Part.LeftFingers);
            control.trackingRightFingers = Of(PoseScope.Part.RightFingers);
        }

        internal static AnimatorStateTransition Edge(AnimatorState from, AnimatorState to, string key, bool value)
        {
            var edge = from.AddTransition(to);
            edge.hasExitTime = false;
            edge.duration = 0;
            edge.AddCondition(value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0, key);
            return edge;
        }

        // VRChat measures the head once, when it enters the pose space. The
        // desktop changes between 1 and 2 to measure it again at a new height.
        static void AddView(AnimatorController controller)
        {
            controller.AddParameter(View, AnimatorControllerParameterType.Int);
            var machine = AddLogicLayer(controller, "VRCQ Pose View");
            var idle = machine.AddState("Idle", new Vector3(260, 0));
            var states = new[] { "Leave", "Follow 1", "Follow 2" }
                .Select((name, i) => machine.AddState(name, new Vector3(260 + i * 240, 90))).ToArray();
            machine.defaultState = idle;
            idle.writeDefaultValues = false;
            void To(AnimatorState from, int step)
            {
                var edge = from.AddTransition(states[step]);
                edge.hasExitTime = false;
                edge.duration = 0;
                edge.AddCondition(AnimatorConditionMode.Equals, step, View);
                if (step > 0) edge.AddCondition(AnimatorConditionMode.If, 0, "IsLocal");
            }
            for (int i = 0; i < states.Length; i++)
            {
                states[i].writeDefaultValues = false;
                var space = states[i].AddStateMachineBehaviour<VRCAnimatorTemporaryPoseSpace>();
                space.enterPoseSpace = i > 0;
                space.fixedDelay = true;
                space.delayTime = 0f;
                if (i > 0) To(idle, i);
            }
            To(states[1], 0);
            To(states[1], 2);
            To(states[2], 0);
            To(states[2], 1);
            var done = states[0].AddTransition(idle);
            done.hasExitTime = true;
            done.exitTime = .1f;
            done.duration = 0;
        }

        // Two receivers may share a controller and its parameters.
        internal static void Input(AnimatorController controller, string name, AnimatorControllerParameterType type, float value = 0f)
        {
            if (!controller.parameters.Any(p => p.name == name))
                controller.AddParameter(new AnimatorControllerParameter { name = name, type = type, defaultFloat = value });
        }

        static void AddReceiver(AnimatorController controller, Receiver receiver, PoseSync sync)
        {
            var scope = receiver.scope;
            Input(controller, Enabled, AnimatorControllerParameterType.Bool);
            Input(controller, Beat, AnimatorControllerParameterType.Bool);
            Input(controller, "IsLocal", AnimatorControllerParameterType.Bool);
            Input(controller, Constant, AnimatorControllerParameterType.Float, 1f);
            Input(controller, Rotation, AnimatorControllerParameterType.Float, RotationWeight);
            foreach (int i in scope.Channels()) Input(controller, Prefix + i, AnimatorControllerParameterType.Float, i == 104 ? 1 : 0);

            if (receiver.wearer) sync?.AddSender(controller);
            if (receiver.others) sync.AddReceiver(controller);
            if (receiver.wearer && scope.Body) AddView(controller);
            // The pose covers every layer below it, so it has no weight until a
            // session starts. The states that decide this are on a masked layer.
            int motion = controller.layers.Length;
            var show = AddLayer(controller, "VRCQ Pose Motion" + receiver.suffix, 0f,
                scope.OnlyFingers ? Mask("VRCQ Pose Motion", scope) : null).AddState("Pose");
            show.writeDefaultValues = true;
            show.motion = Motion(scope);
            var machine = AddLogicLayer(controller, "VRCQ Pose" + receiver.suffix);
            var idle = machine.AddState("Idle", new Vector3(260, 0));
            var release = machine.AddState("Release", new Vector3(520, 0));
            machine.defaultState = idle;
            idle.writeDefaultValues = release.writeDefaultValues = false;
            Tracking(release, false, motion, scope);
            Edge(release, idle, Enabled, false);
            if (receiver.wearer) AddWearer(machine, idle, release, motion, scope, sync != null);
            if (receiver.others) AddOthers(controller, machine, idle, release, motion, sync);
        }

        static void AddWearer(AnimatorStateMachine machine, AnimatorState idle, AnimatorState release, int motion, PoseScope scope, bool shared)
        {
            var low = machine.AddState("Hold 0", new Vector3(260, 90));
            var high = machine.AddState("Hold 1", new Vector3(520, 90));
            low.writeDefaultValues = high.writeDefaultValues = false;
            Edge(idle, low, Enabled, true).AddCondition(AnimatorConditionMode.If, 0, "IsLocal");
            foreach (var state in new[] { low, high })
            {
                Tracking(state, true, motion, scope);
                Edge(state, release, Enabled, false);
                Edge(state, state == low ? high : low, Beat, state == low);
                // No fresh heartbeat for 2.5 seconds. Restore tracking, and wait
                // for On to be cleared before another session may start. A state
                // without a clip lasts one second.
                var timeout = state.AddTransition(release);
                timeout.hasExitTime = true;
                timeout.duration = 0;
                timeout.exitTime = 2.5f;
            }
            // Give the viewpoint back after a lost heartbeat too.
            if (scope.Body) StepSync.Drive(release, true, StepSync.Set(View, 0));
            if (!shared) return;
            StepSync.Drive(low, true, StepSync.Set(PoseSync.Live, 1));
            StepSync.Drive(high, true, StepSync.Set(PoseSync.Live, 1));
            StepSync.Drive(release, true, StepSync.Set(PoseSync.Live, 0));
        }

        // Other players see the pose once every part of it has arrived.
        // The sender also clears it after a lost heartbeat.
        static void AddOthers(AnimatorController controller, AnimatorStateMachine machine, AnimatorState idle, AnimatorState release,
            int motion, PoseSync sync)
        {
            var remote = machine.AddState("Remote", new Vector3(0, 90));
            remote.writeDefaultValues = false;
            Tracking(remote, true, motion, sync.scope);
            var arrived = Edge(idle, remote, "IsLocal", false);
            for (int step = 1; step <= sync.Steps; step++)
                arrived.AddCondition(AnimatorConditionMode.If, 0, PoseSync.Seen + step);
            Edge(remote, release, PoseSync.Seen + 1, false);
            if (!sync.scope.Fingers) return;
            Input(controller, Shown, AnimatorControllerParameterType.Bool);
            StepSync.Drive(remote, false, StepSync.Set(Shown, 1));
            StepSync.Drive(release, false, StepSync.Set(Shown, 0));
        }
    }
}
#endif
