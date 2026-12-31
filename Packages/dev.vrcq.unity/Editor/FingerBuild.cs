#if UNITY_EDITOR_WIN
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.Constraint.Components;

namespace VRCQ.Editor
{
    // VRChat puts its own hand pose on other players after their Animator has
    // run, so finger muscles never show there. Constraints run later still.
    // Each finger joint gets a hidden sibling that FX turns with the received
    // values, and a constraint that copies it while the pose is shown.
    internal static class FingerBuild
    {
        internal const string Layer = "VRCQ Pose Fingers";
        const string One = PoseBuild.Prefix + "Weight";

        internal sealed class Joint
        {
            internal Transform bone;
            // The muscles that turn it: the bend, and the spread of the first joint.
            internal int bend, spread = -1;
            internal Quaternion[,] samples;
        }

        // Bending turns a joint by up to 110 degrees. More steps would not be visible.
        static readonly float[] Bends = { -1f, 0f, 1f }, Spreads = { -1f, 1f };

        static HumanBodyBones Bone(int side, int finger, int joint) =>
            (HumanBodyBones)((int)(side == 0 ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal) + finger * 3 + joint);

        internal static List<Joint> Measure(Animator source, PoseScope scope)
        {
            var joints = new List<Joint>();
            PoseCalibration.WithAvatar(source, (clone, handler, pose) => {
                for (int side = 0; side < 2; side++)
                {
                    if (!scope.Has(PoseScope.Part.LeftFingers + side)) continue;
                    for (int finger = 0; finger < 5; finger++)
                        for (int i = 0; i < 3; i++)
                        {
                            var id = Bone(side, finger, i);
                            var bone = source.GetBoneTransform(id);
                            var copy = clone.GetBoneTransform(id);
                            int first = 55 + side * 20 + finger * 4;
                            if (!bone || !copy || !scope.Has(i == 0 ? first : first + i + 1)) continue;
                            var joint = new Joint { bone = bone, bend = i == 0 ? first : first + i + 1, spread = i == 0 ? first + 1 : -1 };
                            joint.samples = new Quaternion[joint.spread < 0 ? 1 : Spreads.Length, Bends.Length];
                            float bend = pose.muscles[joint.bend], spread = joint.spread < 0 ? 0 : pose.muscles[joint.spread];
                            for (int s = 0; s < joint.samples.GetLength(0); s++)
                                for (int b = 0; b < Bends.Length; b++)
                                {
                                    pose.muscles[joint.bend] = Bends[b];
                                    if (joint.spread >= 0) pose.muscles[joint.spread] = Spreads[s];
                                    handler.SetHumanPose(ref pose);
                                    var turn = copy.localRotation;
                                    // Blending needs all of them on the same side.
                                    if (Quaternion.Dot(turn, joint.samples[0, 0]) < 0)
                                        turn = new Quaternion(-turn.x, -turn.y, -turn.z, -turn.w);
                                    joint.samples[s, b] = turn;
                                }
                            pose.muscles[joint.bend] = bend;
                            if (joint.spread >= 0) pose.muscles[joint.spread] = spread;
                            joints.Add(joint);
                        }
                }
            });
            return joints;
        }

        internal static AnimatorController Install(VRCAvatarDescriptor copy, AnimatorController source, PoseScope scope)
        {
            if (source.parameters.Any(p => p.name.StartsWith(PoseBuild.Prefix, StringComparison.Ordinal)))
                throw new InvalidOperationException("Reserved Runtime Pose parameter in FX.");
            var joints = Measure(copy.GetComponent<Animator>(), scope);
            var fx = new AnimatorController { name = source.name, layers = source.layers, parameters = source.parameters };
            if (joints.Count == 0) return fx;
            fx.AddParameter(PoseBuild.Shown, AnimatorControllerParameterType.Bool);
            fx.AddParameter(new AnimatorControllerParameter { name = One, type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            foreach (int i in joints.SelectMany(j => new[] { j.bend, j.spread }).Where(i => i >= 0).Distinct())
                fx.AddParameter(PoseBuild.Prefix + i, AnimatorControllerParameterType.Float);

            AnimationClip on = new AnimationClip { name = "On" }, off = new AnimationClip { name = "Off" };
            var inputs = new List<ChildMotion>();
            foreach (var joint in joints)
            {
                var guide = new GameObject("VRCQ " + joint.bone.name).transform;
                guide.SetParent(joint.bone.parent, false);
                guide.localPosition = joint.bone.localPosition;
                guide.localRotation = joint.bone.localRotation;
                // Two bones of the same name would share a path.
                guide.name = GameObjectUtility.GetUniqueNameForSibling(joint.bone.parent, guide.name);
                var constraint = joint.bone.gameObject.AddComponent<VRCRotationConstraint>();
                constraint.enabled = false;
                // Both have the same parent, so this does not depend on any other joint.
                constraint.SolveInLocalSpace = true;
                constraint.Sources.Add(new VRCConstraintSource(guide, 1f));
                constraint.RotationAtRest = joint.bone.localEulerAngles;
                constraint.RotationOffset = Vector3.zero;
                constraint.GlobalWeight = 1f;
                constraint.Locked = true;
                constraint.IsActive = true;
                var enabled = EditorCurveBinding.FloatCurve(AnimationUtility.CalculateTransformPath(joint.bone, copy.transform),
                    typeof(VRCRotationConstraint), "m_Enabled");
                AnimationUtility.SetEditorCurve(on, enabled, AnimationCurve.Constant(0f, 1f, 1f));
                AnimationUtility.SetEditorCurve(off, enabled, AnimationCurve.Constant(0f, 1f, 0f));
                inputs.Add(new ChildMotion {
                    motion = Motion(joint, AnimationUtility.CalculateTransformPath(guide, copy.transform)),
                    directBlendParameter = One, timeScale = 1f
                });
            }
            inputs.Add(new ChildMotion { motion = on, directBlendParameter = One, timeScale = 1f });
            var tree = new BlendTree { name = Layer, blendType = BlendTreeType.Direct };
            PoseBuild.DirectInputs(tree, inputs);

            var machine = PoseBuild.AddLayer(fx, Layer, 1f, null);
            var idle = machine.AddState("Idle", new Vector3(260, 0));
            var show = machine.AddState("Show", new Vector3(260, 90));
            machine.defaultState = idle;
            idle.motion = off;
            idle.writeDefaultValues = false;
            show.motion = tree;
            show.writeDefaultValues = true;
            PoseBuild.Edge(idle, show, PoseBuild.Shown, true);
            PoseBuild.Edge(show, idle, PoseBuild.Shown, false);
            return fx;
        }

        static Motion Motion(Joint joint, string path)
        {
            BlendTree Axis(string name, int muscle) => new BlendTree {
                name = name, blendType = BlendTreeType.Simple1D, useAutomaticThresholds = false,
                blendParameter = PoseBuild.Prefix + muscle
            };
            BlendTree Bend(int s)
            {
                var tree = Axis(joint.bone.name, joint.bend);
                for (int b = 0; b < Bends.Length; b++)
                {
                    var clip = new AnimationClip { name = $"{joint.bone.name} {s} {b}" };
                    var turn = joint.samples[s, b];
                    for (int k = 0; k < 4; k++)
                        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalRotation." + "xyzw"[k]),
                            AnimationCurve.Constant(0f, 1f, turn[k]));
                    tree.AddChild(clip, Bends[b]);
                }
                return tree;
            }
            if (joint.spread < 0) return Bend(0);
            var spread = Axis(joint.bone.name + " spread", joint.spread);
            for (int s = 0; s < Spreads.Length; s++) spread.AddChild(Bend(s), Spreads[s]);
            return spread;
        }
    }
}
#endif
