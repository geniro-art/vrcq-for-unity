#if UNITY_EDITOR_WIN
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using Bone = UnityEngine.HumanBodyBones;
using Object = UnityEngine.Object;

namespace VRCQ.Editor
{
    // An isolated reference pose keeps the build copy and authoring avatar untouched.
    internal static class PoseCalibration
    {
        internal static void WithAvatar(Animator source, Action<Animator, HumanPoseHandler, HumanPose> read)
        {
            if (!source || !source.avatar || !source.isHuman)
                throw new InvalidOperationException("Runtime Pose requires a Humanoid avatar.");
            var avatar = Object.Instantiate(source);
            try
            {
                avatar.gameObject.hideFlags = HideFlags.HideAndDontSave;
                avatar.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                avatar.transform.localScale = source.transform.lossyScale;
                avatar.gameObject.SetActive(true);
                avatar.enabled = true;
                avatar.runtimeAnimatorController = null;
                avatar.Rebind();
                using var handler = new HumanPoseHandler(avatar.avatar, avatar.transform);
                var pose = new HumanPose {
                    bodyPosition = Vector3.up, bodyRotation = Quaternion.identity,
                    muscles = new float[HumanTrait.MuscleCount]
                };
                for (int i = 0; i < 2; i++)
                {
                    Array.Copy(new float[] { .6f, 0, 0, 1, 0, 0, 0, 0 }, 0, pose.muscles, 21 + i * 8, 8);
                    Array.Copy(new float[] { 0, 0, .386f, .312f, -.065f, 1, .122f, 0, 0 }, 0, pose.muscles, 37 + i * 9, 9);
                    Array.Copy(new float[] { -.68f, 0, .25f, .51f }, 0, pose.muscles, 55 + i * 20, 4);
                    for (int j = 0; j < 4; j++)
                        Array.Copy(new float[] { .67f, -.5f, .81f, .81f }, 0, pose.muscles, 59 + i * 20 + j * 4, 4);
                }
                handler.SetHumanPose(ref pose);
                read(avatar, handler, pose);
            }
            finally { Object.DestroyImmediate(avatar.gameObject); }
        }

        private static List<(string key, Transform bone, Vector3 pos)> Joints(Animator avatar)
        {
            var joints = new List<(string, Transform, Vector3)>();
            Transform Get(Bone id) => avatar.GetBoneTransform(id);
            void Add(string key, Bone id, Vector3? fallback = null)
            {
                var bone = Get(id);
                var pos = bone ? bone.position : fallback ?? throw new InvalidOperationException("Missing " + id);
                joints.Add((key, bone, pos));
            }
            Add("hips", Bone.Hips);
            Add("spine", Bone.Spine);
            var head = Get(Bone.Head).position;
            var spine = Get(Bone.Spine).position;
            Add("chest", Bone.Chest, Vector3.Lerp(spine, head, .45f));
            Add("neck", Bone.Neck, Vector3.Lerp(spine, head, .9f));
            Add("head", Bone.Head);
            foreach (string side in new[] { "left", "right" })
            {
                Bone Id(string name) => (Bone)Enum.Parse(typeof(Bone), side + name, true);
                var shoulder = Get(Id("UpperArm")).position;
                Add(side + "Shoulder", Id("Shoulder"), new Vector3(shoulder.x * .35f, shoulder.y, shoulder.z));
                Add(side + "Arm", Id("UpperArm"));
                Add(side + "Elbow", Id("LowerArm"));
                Add(side + "Hand", Id("Hand"));
                Add(side + "Leg", Id("UpperLeg"));
                Add(side + "Knee", Id("LowerLeg"));
                Add(side + "Foot", Id("Foot"));
            }
            return joints;
        }

        static float Round(float v) => (float)Math.Round(v, 6);
        static JArray Vector(Vector3 v) => new JArray(Round(v.x), Round(v.y), Round(v.z));

        internal static JObject Measure(VRCAvatarDescriptor root)
        {
            JObject result = null;
            WithAvatar(root.GetComponent<Animator>(), (avatar, handler, pose) => {
                var joints = Joints(avatar);
                var rig = new JObject();
                foreach (var (key, _, pos) in joints) rig[key] = Vector(pos);
                float eye = avatar.transform.TransformPoint(root.ViewPosition).y;
                var arms = new JArray();
                for (int i = 0; i < 2; i++) arms.Add(Arm(avatar, handler, pose, i));
                result = new JObject {
                    ["rig"] = rig, ["scale"] = Round(avatar.humanScale), ["arms"] = arms,
                    ["eye"] = eye > .1f ? Round(eye) : null,
                    ["mass"] = Mass(avatar, handler, pose, joints)
                };
            });
            return result;
        }

        // Sample rotations on the clone. Shoulders with different rest rolls
        // can have the same endpoints but very different elbow bending planes.
        static JObject Arm(Animator avatar, HumanPoseHandler handler, HumanPose pose, int side)
        {
            var arm = avatar.GetBoneTransform(side == 0 ? Bone.LeftUpperArm : Bone.RightUpperArm);
            var hand = avatar.GetBoneTransform(side == 0 ? Bone.LeftHand : Bone.RightHand);
            int first = 39 + side * 9;
            pose.muscles = (float[])pose.muscles.Clone();
            Vector3 Axis(Transform bone, int slot, float step)
            {
                handler.SetHumanPose(ref pose);
                var before = bone.rotation;
                pose.muscles[slot] += step;
                handler.SetHumanPose(ref pose);
                pose.muscles[slot] -= step;
                var delta = bone.rotation * Quaternion.Inverse(before);
                return new Vector3(delta.x, delta.y, delta.z).normalized * Mathf.Sign(step * delta.w);
            }

            var hinge = Axis(hand, first + 3, -.5f);
            var roll = Axis(hand, first + 4, .5f);
            Array.Clear(pose.muscles, first, 3);
            var up = Axis(arm, first, .5f);
            var back = Axis(arm, first + 1, .5f);
            var v = up * Mathf.Tan(19.3f * Mathf.Deg2Rad) + back * Mathf.Tan(15.6f * Mathf.Deg2Rad);
            var bind = new Quaternion(v.x, v.y, v.z, 1).normalized;
            return new JObject {
                ["up"] = Vector(bind * up), ["back"] = Vector(bind * back),
                ["hinge"] = Vector(hinge), ["roll"] = Vector(roll)
            };
        }

        // With HumanPose.bodyPosition fixed, the weighted sum of pivot
        // displacements is zero. Fit the weights from independent poses. Use
        // the hips as origin to constrain their sum to one. A small diagonal
        // term handles coincident pivots and missing optional joints.
        static JObject Mass(Animator avatar, HumanPoseHandler handler, HumanPose pose,
            List<(string key, Transform bone, Vector3 pos)> joints)
        {
            int n = joints.Count - 1;
            var normal = new double[n, n + 1];
            for (int i = 0; i < n; i++) normal[i, i] = .001;
            var random = new System.Random(417);
            pose.muscles = (float[])pose.muscles.Clone();
            var row = new Vector3[n];
            for (int sample = 0; sample < 64; sample++)
            {
                for (int i = 0; i < 55; i++)
                    if (i < 15 || i >= 21) pose.muscles[i] = (float)random.NextDouble() * 2 - 1;
                handler.SetHumanPose(ref pose);
                var hips = joints[0].bone.position - joints[0].pos;
                for (int i = 0; i < n; i++)
                {
                    var (_, bone, pos) = joints[i + 1];
                    row[i] = bone ? (bone.position - pos - hips) / avatar.humanScale : Vector3.zero;
                }
                for (int i = 0; i < n; i++)
                {
                    for (int j = 0; j < n; j++) normal[i, j] += Vector3.Dot(row[i], row[j]);
                    normal[i, n] -= Vector3.Dot(row[i], hips) / avatar.humanScale;
                }
            }
            for (int i = 0; i < n; i++)
            {
                double pivot = normal[i, i];
                for (int j = i; j <= n; j++) normal[i, j] /= pivot;
                for (int k = 0; k < n; k++)
                {
                    if (k == i) continue;
                    double f = normal[k, i];
                    for (int j = i; j <= n; j++) normal[k, j] -= f * normal[i, j];
                }
            }
            var result = new JObject();
            float sum = 0;
            for (int i = 0; i < n; i++)
            {
                float weight = Round((float)normal[i, n]);
                result[joints[i + 1].key] = weight;
                sum += weight;
            }
            result["hips"] = Round(1 - sum);
            return result;
        }
    }
}
#endif
