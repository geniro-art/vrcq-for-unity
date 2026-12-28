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
        const string Enabled = Prefix + "On", Beat = Prefix + "Beat";
        const string Constant = Prefix + "Weight", Rotation = Prefix + "RotationWeight";
        const float RotationWeight = 65536f;
        static readonly int[] Channels = Enumerable.Range(0, 105).Where(i => i < 15 || i >= 21).ToArray();

        static Slot DefaultLayer(Layer type) => new Slot { type = type, isDefault = true };

        internal static void Install(BuildContext context, VRCAvatarDescriptor copy)
        {
            // Append to a private controller. Existing state machines, clips and
            // behaviours remain shared and read-only, just like Runtime ShapeKey.
            var slots = copy.customizeAnimationLayers && copy.baseAnimationLayers?.Length > 0
                ? copy.baseAnimationLayers.ToArray()
                : new[] { Layer.Base, Layer.Additive, Layer.Gesture, Layer.Action, Layer.FX }.Select(DefaultLayer).ToArray();
            int index = Array.FindIndex(slots, l => l.type == Layer.Action);
            if (index < 0) throw new InvalidOperationException("Runtime Pose requires an Action layer.");
            var slot = slots[index];
            var action = slot.isDefault || !slot.animatorController
                ? AssetDatabase.LoadAssetAtPath<AnimatorController>(ShapeKeys.Samples + "Animation/Controllers/vrc_AvatarV3ActionLayer.controller")
                : slot.animatorController as AnimatorController;
            if (!action) throw new InvalidOperationException("Runtime Pose requires an Animator Controller in Action.");
            var parameters = copy.customExpressions && copy.expressionParameters ? copy.expressionParameters
                : AssetDatabase.LoadAssetAtPath<Parameters>(ShapeKeys.Samples + "Expressions Menu/DefaultExpressionParameters.asset");
            if (!parameters) throw new InvalidOperationException("Missing expression parameters.");
            var list = (parameters.parameters ?? Array.Empty<Parameters.Parameter>()).ToList();
            bool Reserved(string key) => key != null && (key.StartsWith(Prefix, StringComparison.Ordinal)
                || key.StartsWith(Calibration, StringComparison.Ordinal));
            if (list.Any(p => Reserved(p?.name)) || action.parameters.Any(p => Reserved(p.name)) ||
                action.parameters.Any(p => p.name == "IsLocal" && p.type != AnimatorControllerParameterType.Bool))
                throw new InvalidOperationException("Reserved Runtime Pose parameter or incompatible IsLocal in Action.");

            foreach (var name in new[] { Enabled, Beat }.Concat(Channels.Select(i => Prefix + i)))
                list.Add(new Parameters.Parameter {
                    name = name, saved = false, networkSynced = false, defaultValue = name == Prefix + 104 ? 1 : 0,
                    valueType = name == Enabled || name == Beat ? Parameters.ValueType.Bool : Parameters.ValueType.Float
                });
            // A separate sequence keeps the existing menu readable on older clients.
            var encoded = VRCQUpload.Encode(PoseCalibration.Measure(copy));
            list.AddRange(VRCQUpload.Fragments(Calibration, encoded));
            if (list.Count > ShapeKeys.MaxParameters)
                throw new InvalidOperationException($"Runtime Pose needs {list.Count}/{ShapeKeys.MaxParameters} expression parameters.");

            var controller = new AnimatorController { name = action.name, layers = action.layers, parameters = action.parameters };
            AddReceiver(controller);
            context.AssetSaver.SaveAsset(controller);
            slots[index].isDefault = false;
            slots[index].animatorController = controller;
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

        static void DirectInputs(BlendTree tree, List<ChildMotion> inputs)
        {
            tree.children = inputs.ToArray();
            var data = new SerializedObject(tree);
            data.FindProperty("m_NormalizedBlendValues").boolValue = false;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        static BlendTree Motion()
        {
            var result = new BlendTree { name = "VRCQ Pose", blendType = BlendTreeType.Direct };
            var inputs = new List<ChildMotion>();
            foreach (int i in Channels.Where(i => i < 98))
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

        static void Tracking(AnimatorState state, bool active)
        {
            var layer = state.AddStateMachineBehaviour<VRCPlayableLayerControl>();
            layer.layer = VRCPlayableLayerControl.BlendableLayer.Action;
            layer.goalWeight = active ? 1f : 0f;
            layer.blendDuration = 0f;
            var control = state.AddStateMachineBehaviour<VRCAnimatorTrackingControl>();
            control.trackingHead = control.trackingHip =
                control.trackingLeftHand = control.trackingRightHand =
                control.trackingLeftFoot = control.trackingRightFoot =
                control.trackingLeftFingers = control.trackingRightFingers =
                    active ? VRCAnimatorTrackingControl.TrackingType.Animation
                           : VRCAnimatorTrackingControl.TrackingType.Tracking;
        }

        static AnimatorStateTransition Edge(AnimatorState from, AnimatorState to, string key, bool value)
        {
            var edge = from.AddTransition(to);
            edge.hasExitTime = false;
            edge.duration = 0;
            edge.AddCondition(value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0, key);
            return edge;
        }

        static void AddReceiver(AnimatorController controller)
        {
            controller.AddParameter(Enabled, AnimatorControllerParameterType.Bool);
            controller.AddParameter(Beat, AnimatorControllerParameterType.Bool);
            if (!controller.parameters.Any(p => p.name == "IsLocal")) controller.AddParameter("IsLocal", AnimatorControllerParameterType.Bool);
            controller.AddParameter(new AnimatorControllerParameter {
                name = Constant, type = AnimatorControllerParameterType.Float, defaultFloat = 1f
            });
            controller.AddParameter(new AnimatorControllerParameter {
                name = Rotation, type = AnimatorControllerParameterType.Float, defaultFloat = RotationWeight
            });
            foreach (int i in Channels) controller.AddParameter(new AnimatorControllerParameter {
                name = Prefix + i, type = AnimatorControllerParameterType.Float, defaultFloat = i == 104 ? 1 : 0
            });

            controller.AddLayer("VRCQ Pose");
            var layers = controller.layers;
            var layer = layers.Last();
            layer.defaultWeight = 1f;
            controller.layers = layers;
            var machine = layer.stateMachine;
            var idle = machine.AddState("Idle", new Vector3(260, 0));
            var low = machine.AddState("Hold 0", new Vector3(260, 90));
            var high = machine.AddState("Hold 1", new Vector3(520, 90));
            var release = machine.AddState("Release", new Vector3(520, 0));
            machine.defaultState = idle;
            idle.writeDefaultValues = release.writeDefaultValues = false;
            low.writeDefaultValues = high.writeDefaultValues = true;
            low.motion = high.motion = Motion();
            // Direct blends sum the weighted clip lengths. The seven basis
            // weights sum to 1, keeping the watchdog at 2.5 seconds.
            low.speed = high.speed = Channels.Length - 7 + RotationWeight;
            Edge(idle, low, Enabled, true).AddCondition(AnimatorConditionMode.If, 0, "IsLocal");
            foreach (var state in new[] { low, high })
            {
                Tracking(state, true);
                Edge(state, release, Enabled, false);
                Edge(state, state == low ? high : low, Beat, state == low);
                // No fresh heartbeat for a clip length. Restore tracking, and
                // wait for On to be cleared before another session may start.
                var timeout = state.AddTransition(release);
                timeout.hasExitTime = true;
                timeout.duration = 0;
                timeout.exitTime = 1;
            }
            Tracking(release, false);
            Edge(release, idle, Enabled, false);
        }
    }
}
#endif
