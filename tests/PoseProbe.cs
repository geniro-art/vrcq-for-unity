// Copy into Packages/dev.vrcq.unity/Editor in a disposable Unity SDK project.
// Run -batchmode -quit -executeMethod VRCQ.Editor.PoseProbe.Check.
// Exercises an SDK sample on the Windows target without uploading anything.
#if UNITY_EDITOR_WIN
using nadena.dev.ndmf;
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace VRCQ.Editor
{
    public static class PoseProbe
    {
        const string Prefix = "VRCQ/Pose/";
        const string Sample = "Packages/com.vrchat.avatars/Samples/Dynamics/Robot Avatar/Tutorial_Robot_Avatar_Dynamics_Demo_v1.fbx";

        static void CheckThat(bool success, string message)
        {
            if (!success) throw new InvalidOperationException(message);
        }

        // Verify that Pose and Runtime ShapeKey can share the same NDMF pass.
        static void Combined(VRCAvatarDescriptor original)
        {
            var action = new AnimatorController { name = "Custom Action" };
            action.AddLayer("Existing layer");
            action.AddParameter("Existing", AnimatorControllerParameterType.Float);
            var fx = new AnimatorController { name = "Custom FX" };
            fx.AddLayer("Existing FX");
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.right } };
            mesh.AddBlendShapeFrame("PoseTest", 100, new[] { Vector3.right, Vector3.zero }, null, null);
            var parameters = ScriptableObject.CreateInstance<VRCExpressionParameters>();
            parameters.parameters = new[] { new VRCExpressionParameters.Parameter {
                name = "Existing", valueType = VRCExpressionParameters.ValueType.Float, networkSynced = true
            }};
            var folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", "VRCQ Pose Probe"));
            var descriptor = UnityEngine.Object.Instantiate(original);
            try
            {
                AssetDatabase.CreateAsset(action, folder + "/Action.controller");
                AssetDatabase.CreateAsset(fx, folder + "/FX.controller");
                AssetDatabase.CreateAsset(mesh, folder + "/Mesh.asset");
                AssetDatabase.CreateAsset(parameters, folder + "/Parameters.asset");
                var holder = new GameObject("VRCQ test mesh");
                holder.transform.SetParent(descriptor.transform, false);
                var renderer = holder.AddComponent<SkinnedMeshRenderer>();
                renderer.sharedMesh = mesh;
                var shapes = descriptor.gameObject.AddComponent<VRCQShapeKeys>();
                shapes.local = true;
                shapes.localKeys.Add(new VRCQShapeKeys.Selection { renderer = renderer, key = "PoseTest" });
                descriptor.customExpressions = descriptor.customizeAnimationLayers = true;
                descriptor.expressionParameters = parameters;
                descriptor.baseAnimationLayers = new[] {
                    new VRCAvatarDescriptor.CustomAnimLayer { type = VRCAvatarDescriptor.AnimLayerType.Action, animatorController = action },
                    new VRCAvatarDescriptor.CustomAnimLayer { type = VRCAvatarDescriptor.AnimLayerType.FX, animatorController = fx }
                };
                var combined = UnityEngine.Object.Instantiate(descriptor);
                var context = new BuildContext(combined.gameObject, folder);
                ShapeBuild.Capture(context);
                ShapeBuild.Generate(context);
                var layers = combined.baseAnimationLayers;
                var output = (AnimatorController)layers[0].animatorController;
                CheckThat(output != action && output.layers.Length == 2 && output.layers[0].name == "Existing layer", "Lost custom action");
                CheckThat(context.IsTemporaryAsset(output), "Unowned pose controller");
                CheckThat(layers[1].animatorController != fx && ((AnimatorController)layers[1].animatorController).layers.Length == 2, "Lost FX");
                context.Serialize();
                VRCQUpload.CaptureMenu(combined.gameObject);
                var names = combined.expressionParameters.parameters.Select(p => p.name).ToArray();
                CheckThat(names.Count(n => n.StartsWith(Prefix)) == 101 && names.Contains("Existing") &&
                    names.Any(n => n.StartsWith(PoseBuild.Calibration)) && names.Any(n => n.StartsWith("VRCQ_SK_L_")) &&
                    names.Any(n => n.StartsWith("VRCQ_M1_")), "Missing controls after SDK handoff");
                CheckThat(action.layers.Length == 1 && fx.layers.Length == 1 && parameters.parameters.Length == 1 &&
                    parameters.CalcTotalCost() == combined.expressionParameters.CalcTotalCost(), "Mutated input or changed sync cost");
                UnityEngine.Object.DestroyImmediate(combined.gameObject);

                // Conflicting names could activate tracking without the sender.
                parameters.parameters[0].name = Prefix + "On";
                var conflict = UnityEngine.Object.Instantiate(descriptor);
                var bad = new BuildContext(conflict.gameObject, null);
                ShapeBuild.Capture(bad);
                bool rejected = false;
                try { ShapeBuild.Generate(bad); }
                catch (InvalidOperationException e) { rejected = e.Message.Contains("Reserved"); }
                CheckThat(rejected && conflict.expressionParameters == parameters &&
                    conflict.baseAnimationLayers[0].animatorController == action, "Conflict must leave controller alone");
                UnityEngine.Object.DestroyImmediate(conflict.gameObject);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(descriptor.gameObject);
                if (AssetDatabase.IsValidFolder(folder)) AssetDatabase.DeleteAsset(folder);
            }
        }


        public static void Check()
        {
            var source = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Sample));
            var descriptor = source.AddComponent<VRCAvatarDescriptor>();
            var pipeline = source.GetComponent<VRC.Core.PipelineManager>();
            if (!pipeline) pipeline = source.AddComponent<VRC.Core.PipelineManager>();
            pipeline.blueprintId = "avtr_00000000-0000-4000-8000-000000000001";
            descriptor.ViewPosition = new Vector3(0, 1.72f, .12f);
            var originalParameters = descriptor.expressionParameters;
            var originalLayers = descriptor.customizeAnimationLayers;
            var config = source.AddComponent<VRCQPose>();
            CheckThat(!config.local, "Pose must be opt-in");
            var off = UnityEngine.Object.Instantiate(descriptor);
            AvatarProcessor.ProcessAvatar(off.gameObject);
            CheckThat(!off.GetComponent<VRCQPose>() && (!off.expressionParameters ||
                off.expressionParameters.parameters.All(p => !p.name.StartsWith(Prefix) && !p.name.StartsWith(PoseBuild.Calibration))) &&
                !(off.baseAnimationLayers ?? Array.Empty<VRCAvatarDescriptor.CustomAnimLayer>())
                    .Any(l => l.animatorController is AnimatorController c && c.layers.Any(layer => layer.name == "VRCQ Pose")),
                "Inactive option installed a receiver");
            UnityEngine.Object.DestroyImmediate(off.gameObject);

            config.local = true;
            var copy = UnityEngine.Object.Instantiate(descriptor);
            AvatarProcessor.ProcessAvatar(copy.gameObject);
            CheckThat(!copy.GetComponent<VRCQPose>() && config.local && source.activeSelf, "Configuration not stripped from copy");
            CheckThat(copy.GetComponent<VRC.Core.PipelineManager>().blueprintId == pipeline.blueprintId, "Upload ID changed");
            CheckThat(descriptor.expressionParameters == originalParameters && descriptor.customizeAnimationLayers == originalLayers, "Original descriptor changed");
            VRCQUpload.CaptureMenu(copy.gameObject);
            var parts = copy.expressionParameters.parameters.Where(p => p.name.StartsWith(PoseBuild.Calibration)).ToArray();
            CheckThat(parts.Length > 1 && parts.All(p => p.name.Length < 240 && !p.networkSynced && !p.saved), "Calibration missing");
            File.WriteAllLines(Path.Combine("Library", "VRCQCalibration.txt"), parts.Select(p => p.name));
            var added = copy.expressionParameters.parameters.Where(p => p.name.StartsWith(Prefix)).ToArray();
            CheckThat(added.Length == 101 && added.All(p => !p.networkSynced && !p.saved), "Expected local parameters");
            CheckThat(added.Count(p => p.valueType == VRCExpressionParameters.ValueType.Float) == 99, "Unexpected float count");
            var layer = copy.baseAnimationLayers.Single(l => l.type == VRCAvatarDescriptor.AnimLayerType.Action);
            var controller = layer.animatorController as AnimatorController;
            CheckThat(!layer.isDefault && controller && controller.layers.Length > 1, "Default actions missing");
            CheckThat(!AssetDatabase.GetAssetPath(controller).StartsWith("Packages/com.vrchat."), "Action controller was not copied");
            var states = controller.layers.Last().stateMachine.states;
            foreach (string name in new[] { "Hold 0", "Hold 1", "Release" })
            {
                var behaviours = states.Single(s => s.state.name == name).state.behaviours;
                var action = behaviours.OfType<VRCPlayableLayerControl>().Single();
                var track = behaviours.OfType<VRCAnimatorTrackingControl>().Single();
                bool active = name != "Release";
                CheckThat(action.goalWeight == (active ? 1 : 0), "Action weight");
                var wanted = active ? VRCAnimatorTrackingControl.TrackingType.Animation : VRCAnimatorTrackingControl.TrackingType.Tracking;
                CheckThat(track.trackingLeftHand == wanted && track.trackingRightFingers == wanted && track.trackingHip == wanted && track.trackingLeftFoot == wanted, "Tracking mode");
            }
            copy.gameObject.SetActive(true);
            var a = copy.GetComponent<Animator>();
            a.runtimeAnimatorController = controller;
            a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            a.applyRootMotion = true;
            a.Rebind();
            int index = a.layerCount - 1;
            void Step(float seconds = .02f) { a.Update(seconds); a.Update(.02f); }
            void State(string name) => CheckThat(a.GetCurrentAnimatorStateInfo(index).IsName(name), "Expected " + name);
            Step();
            a.SetBool(Prefix + "On", true);
            Step();
            State("Idle");
            a.SetBool("IsLocal", true);
            Step();
            State("Hold 0");
            a.SetBool(Prefix + "Beat", true);
            a.SetFloat(Prefix + 48, .635f);
            a.SetFloat(Prefix + 51, -.375f);
            a.SetFloat(Prefix + 59, .45f);
            a.SetFloat(Prefix + 96, -.4f);
            a.SetFloat(Prefix + 100, .36f);
            a.SetFloat(Prefix + 104, .64f);
            Step();
            State("Hold 1");
            var pose = new HumanPose();
            using (var handler = new HumanPoseHandler(a.avatar, a.transform))
                handler.GetHumanPose(ref pose);
            CheckThat(Mathf.Abs(pose.muscles[48] - 1.27f) < .02f && Mathf.Abs(pose.muscles[51] + .75f) < .02f, "Raised arm mapping");
            CheckThat(Mathf.Abs(pose.muscles[59] - .45f) < .02f, "Finger mapping");
            CheckThat(Mathf.Abs(pose.bodyPosition.y - .6f) < .01f, "Root translation");
            var rotation = new Quaternion(0, .36f, 0, .64f).normalized;
            CheckThat(Quaternion.Angle(rotation, pose.bodyRotation) < .5f, "Root rotation");
            Step(2f);
            State("Hold 1");
            Step(.6f);
            State("Release");
            a.SetBool(Prefix + "On", false);
            Step();
            State("Idle");
            UnityEngine.Object.DestroyImmediate(copy.gameObject);
            Combined(descriptor);
            UnityEngine.Object.DestroyImmediate(source);
            Debug.Log("VRCQ Pose checks passed");
        }
    }
}
#endif
