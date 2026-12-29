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
using VRC.SDK3.Dynamics.Constraint.Components;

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
                CheckThat(output != action && output.layers.Length == 4 && output.layers[0].name == "Existing layer", "Lost custom action");
                CheckThat(context.IsTemporaryAsset(output), "Unowned pose controller");
                CheckThat(layers[1].animatorController != fx && ((AnimatorController)layers[1].animatorController).layers.Length == 2, "Lost FX");
                context.Serialize();
                VRCQUpload.CaptureMenu(combined.gameObject);
                var names = combined.expressionParameters.parameters.Select(p => p.name).ToArray();
                CheckThat(names.Count(n => n.StartsWith(Prefix)) == 102 && names.Contains("Existing") &&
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


        static void ApplyWeights(Animator animator, AnimatorState state)
        {
            foreach (var control in state.behaviours.OfType<VRCAnimatorLayerControl>())
            {
                CheckThat(
                    animator.GetLayerName(control.layer) == "VRCQ Pose Motion", "Layer control target");
                animator.SetLayerWeight(control.layer, control.goalWeight);
            }
        }

        // An idle receiver must not change what the other Action layers play.
        static void KeepsEmotes(VRCAvatarDescriptor built, string when)
        {
            var stock = AssetDatabase.LoadAssetAtPath<AnimatorController>(ShapeKeys.Samples + "Animation/Controllers/vrc_AvatarV3ActionLayer.controller");
            var expected = UnityEngine.Object.Instantiate(built);
            expected.baseAnimationLayers = new[] { new VRCAvatarDescriptor.CustomAnimLayer {
                type = VRCAvatarDescriptor.AnimLayerType.Action, animatorController = stock
            }};
            var client = new Client(UnityEngine.Object.Instantiate(built), true);
            var plain = new Client(expected, false);
            void Same(int emote)
            {
                foreach (var c in new[] { client, plain }) c.Set("VRCEmote", emote);
                for (int i = 0; i < 60; i++) { client.Update(); plain.Update(); }
                float[] a = client.Pose().muscles, b = plain.Pose().muscles;
                CheckThat(b.Take(55).Any(v => Mathf.Abs(v) > .3f), when + ": emote did not play");
                for (int i = 0; i < a.Length; i++)
                    CheckThat(Mathf.Abs(a[i] - b[i]) < .01f, $"{when}: emote {emote} {HumanTrait.MuscleName[i]} {a[i]} / {b[i]}");
            }
            Same(2);
            // Also after a session.
            client.Set(Prefix + "On", 1);
            for (int i = 0; i < 20; i++) { client.Update(); plain.Update(); }
            CheckThat(client.animator.GetLayerWeight(client.animator.GetLayerIndex("VRCQ Pose Motion")) == 1, "Pose hidden");
            client.Set(Prefix + "On", 0);
            for (int i = 0; i < 20; i++) { client.Update(); plain.Update(); }
            Same(2);
            UnityEngine.Object.DestroyImmediate(client.animator.gameObject);
            UnityEngine.Object.DestroyImmediate(expected.gameObject);
        }

        // VRChat applies parameter drivers on state entry. Do the same here.
        sealed class Client
        {
            internal readonly Animator animator;
            readonly AnimatorController controller;
            readonly int[] states;
            readonly bool local;

            internal Client(VRCAvatarDescriptor avatar, bool local, VRCAvatarDescriptor.AnimLayerType type = VRCAvatarDescriptor.AnimLayerType.Action)
            {
                this.local = local;
                controller = (AnimatorController)avatar.baseAnimationLayers.Single(l => l.type == type).animatorController;
                avatar.gameObject.SetActive(true);
                animator = avatar.GetComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.applyRootMotion = true;
                animator.Rebind();
                if (animator.parameters.Any(p => p.name == "IsLocal")) animator.SetBool("IsLocal", local);
                states = new int[controller.layers.Length];
            }

            internal bool In(string layer, string state) =>
                animator.GetCurrentAnimatorStateInfo(animator.GetLayerIndex(layer)).IsName(state);

            float Get(string name) => animator.parameters.First(p => p.name == name).type switch {
                AnimatorControllerParameterType.Bool => animator.GetBool(name) ? 1 : 0,
                AnimatorControllerParameterType.Int => animator.GetInteger(name),
                _ => animator.GetFloat(name)
            };

            internal void Set(string name, float value)
            {
                var type = animator.parameters.First(p => p.name == name).type;
                if (type == AnimatorControllerParameterType.Bool) animator.SetBool(name, value != 0);
                else if (type == AnimatorControllerParameterType.Int) animator.SetInteger(name, Mathf.Clamp(Mathf.FloorToInt(value), 0, 255));
                else animator.SetFloat(name, Mathf.Clamp(value, -1, 1));
            }

            internal void Update()
            {
                animator.Update(.02f);
                for (int i = 0; i < states.Length; i++)
                {
                    int hash = animator.GetCurrentAnimatorStateInfo(i).shortNameHash;
                    if (hash == states[i]) continue;
                    states[i] = hash;
                    var state = controller.layers[i].stateMachine.states.FirstOrDefault(s => s.state.nameHash == hash).state;
                    if (!state) continue;
                    ApplyWeights(animator, state);
                    foreach (var driver in state.behaviours.OfType<VRCAvatarParameterDriver>().Where(d => local || !d.localOnly))
                        foreach (var p in driver.parameters)
                        {
                            float value = p.value;
                            if (p.type == VRC.SDKBase.VRC_AvatarParameterDriver.ChangeType.Copy)
                                value = p.destMin + (Get(p.source) - p.sourceMin) / (p.sourceMax - p.sourceMin) * (p.destMax - p.destMin);
                            Set(p.name, value);
                        }
                }
            }

            internal void Receive(Client sender, string[] synced) { foreach (string name in synced) Set(name, sender.Get(name)); }

            internal HumanPose Pose()
            {
                var pose = new HumanPose();
                using (var handler = new HumanPoseHandler(animator.avatar, animator.transform)) handler.GetHumanPose(ref pose);
                return pose;
            }
        }

        static void Shared(VRCAvatarDescriptor original, VRCQPose config, int size)
        {
            config.size = size;
            var sync = PoseSync.From(config);
            CheckThat(sync.width == size, "Size not offered");
            var copy = UnityEngine.Object.Instantiate(original);
            AvatarProcessor.ProcessAvatar(copy.gameObject);
            var synced = copy.expressionParameters.parameters.Where(p => p.name.StartsWith(Prefix) && p.networkSynced).ToArray();
            int bits = synced.Sum(p => VRCExpressionParameters.TypeCost(p.valueType));
            CheckThat(bits == sync.Bits && synced.All(p => !p.saved && p.valueType != VRCExpressionParameters.ValueType.Float), "Synced size");
            KeepsEmotes(copy.GetComponent<VRCAvatarDescriptor>(), "Global size " + size);
            var other = UnityEngine.Object.Instantiate(copy);
            var hands = new Client(UnityEngine.Object.Instantiate(copy), false, VRCAvatarDescriptor.AnimLayerType.FX);
            var wearer = new Client(copy, true);
            var viewer = new Client(other, false);
            var names = synced.Select(p => p.name).ToArray();
            int tick = 0;
            void Run(float seconds, bool alive = true)
            {
                for (int end = tick + Mathf.CeilToInt(seconds / .02f); tick < end; tick++)
                {
                    if (alive && tick % 25 == 0) wearer.Set(Prefix + "Beat", tick / 25 % 2);
                    wearer.Update();
                    if (tick % 5 == 0) viewer.Receive(wearer, names);
                    viewer.Update();
                }
            }
            // Same formulas as the desktop sends (Rig::channels).
            void Pose(float curl, float spread, float arm)
            {
                foreach (int hand in new[] { 55, 75 })
                    for (int f = 0; f < 5; f++)
                    {
                        float Stretch(float scale) => scale * (1 - curl) - 1;
                        int k = hand + f * 4;
                        wearer.Set(Prefix + k, Stretch(f == 0 ? .32f : 1.67f));
                        wearer.Set(Prefix + (k + 1), f == 0 ? spread : 1.5f * spread - .5f);
                        wearer.Set(Prefix + (k + 2), Stretch(f == 0 ? 1.25f : 1.81f));
                        wearer.Set(Prefix + (k + 3), Stretch(f == 0 ? 1.51f : 1.81f));
                    }
                wearer.Set(Prefix + 48, arm);
                wearer.Set(Prefix + 21, -arm);
                wearer.Set(Prefix + 96, -.2f);
                wearer.Set(Prefix + 100, .36f);
                wearer.Set(Prefix + 104, .64f);
            }
            void Same(string when, float arm, float curl)
            {
                HumanPose a = wearer.Pose(), b = viewer.Pose();
                // Two equally wrong poses would match, so check the values first.
                CheckThat(Mathf.Abs(a.muscles[48] - 2 * arm) < .02f && Mathf.Abs(a.muscles[21] + 2 * arm) < .02f &&
                    Mathf.Abs(a.muscles[59] - (1.67f * (1 - curl) - 1)) < .02f && Mathf.Abs(a.bodyPosition.y - .8f) < .02f,
                    $"{when}, size {size}: wearer {a.muscles[48]} {a.muscles[21]} {a.muscles[59]} {a.bodyPosition.y}");
                for (int i = 0; i < a.muscles.Length; i++)
                    CheckThat(Mathf.Abs(a.muscles[i] - b.muscles[i]) < .03f, $"{when}, size {size}: {HumanTrait.MuscleName[i]} {a.muscles[i]} / {b.muscles[i]}");
                CheckThat((a.bodyPosition - b.bodyPosition).magnitude < .03f && Quaternion.Angle(a.bodyRotation, b.bodyRotation) < 2f, when + ": root");
            }
            // VRChat ignores the finger muscles of other players. FX turns the
            // hidden joints instead, and the constraints copy those.
            var fingers = new[] { "Shown" }.Concat(Enumerable.Range(55, 40).Select(i => i.ToString())).Select(n => Prefix + n).ToArray();
            void Hands(string when, bool shown)
            {
                hands.Receive(viewer, fingers);
                for (int i = 0; i < 10; i++) hands.Update();
                var all = hands.animator.GetComponentsInChildren<VRCRotationConstraint>(true);
                CheckThat(all.Length > 20 && all.All(c => c.enabled == shown), $"{when}: {all.Count(c => c.enabled)}/{all.Length} constraints");
                if (!shown) return;
                foreach (var constraint in all)
                {
                    var source = constraint.Sources[0].SourceTransform;
                    var path = AnimationUtility.CalculateTransformPath(constraint.transform, hands.animator.transform);
                    float angle = Quaternion.Angle(source.localRotation, wearer.animator.transform.Find(path).localRotation);
                    CheckThat(source.parent == constraint.transform.parent && angle < 1.5f, $"{when}, size {size}: {path} is off by {angle}");
                }
            }
            Run(.3f);
            CheckThat(viewer.In("VRCQ Pose", "Idle"), "Viewer must start idle");
            Hands("Idle", false);
            Pose(.3f, .2f, .4f);
            wearer.Set(Prefix + "On", 1);
            Run(sync.Cycle * .5f);
            CheckThat(viewer.In("VRCQ Pose", "Idle"), "Partial pose shown");
            Run(sync.Cycle * .7f + .5f);
            CheckThat(viewer.In("VRCQ Pose", "Remote"), "Pose not shown to others");
            Same("First pose", .4f, .3f);
            Hands("First pose", true);
            Pose(.8f, -.1f, -.3f);
            Run(sync.Cycle * 1.2f + .5f);
            Same("Changed pose", -.3f, .8f);
            Hands("Changed pose", true);
            // The desktop vanishes: On stays true and the heartbeat stops.
            Run(3.5f, false);
            CheckThat(wearer.In("VRCQ Pose", "Release") && viewer.In("VRCQ Pose", "Idle"), "Lost sender must release everyone");
            Hands("Lost sender", false);
            wearer.Set(Prefix + "On", 0);
            Run(.3f);
            wearer.Set(Prefix + "On", 1);
            Run(sync.Cycle * 1.2f + .5f);
            Same("Second session", -.3f, .8f);
            Hands("Second session", true);
            wearer.Set(Prefix + "On", 0);
            Run(.6f);
            CheckThat(viewer.In("VRCQ Pose", "Idle") && wearer.In("VRCQ Pose", "Idle"), "Stop must release everyone");
            Hands("Stop", false);
            UnityEngine.Object.DestroyImmediate(hands.animator.gameObject);
            UnityEngine.Object.DestroyImmediate(copy.gameObject);
            UnityEngine.Object.DestroyImmediate(other.gameObject);
            Debug.Log($"VRCQ Pose shared with {bits} bits in {sync.Cycle} s");
        }

        // A pose of some parts sends only those. Fingers alone leave the rest to
        // VRChat, and with any other part the rest stands still.
        static void Scoped(VRCAvatarDescriptor original, VRCQPose config, string name, params int[] moved)
        {
            bool gesture = moved.All(i => i >= 55 && i < 95);
            var type = gesture ? VRCAvatarDescriptor.AnimLayerType.Gesture : VRCAvatarDescriptor.AnimLayerType.Action;
            foreach (bool global in new[] { false, true })
            {
                config.global = global;
                config.size = 3;
                var copy = UnityEngine.Object.Instantiate(original);
                AvatarProcessor.ProcessAvatar(copy.gameObject);
                var channels = copy.expressionParameters.parameters.Where(p => p.name.StartsWith(Prefix) && int.TryParse(p.name.Substring(Prefix.Length), out _))
                    .Select(p => int.Parse(p.name.Substring(Prefix.Length))).OrderBy(i => i).ToArray();
                CheckThat(channels.SequenceEqual(moved), $"{name}: channels {string.Join(",", channels)}");
                var controller = (AnimatorController)copy.baseAnimationLayers.Single(l => l.type == type).animatorController;
                var held = controller.layers.Last().stateMachine.states.Single(s => s.state.name == "Hold 0").state.behaviours;
                CheckThat(held.OfType<VRCPlayableLayerControl>().Any() != gesture, name + ": playable weight");
                var layer = held.OfType<VRCAnimatorLayerControl>().Single();
                CheckThat(layer.playable == (gesture ? VRC.SDKBase.VRC_AnimatorLayerControl.BlendableLayer.Gesture
                    : VRC.SDKBase.VRC_AnimatorLayerControl.BlendableLayer.Action), name + ": layer");
                var track = held.OfType<VRCAnimatorTrackingControl>().Single();
                VRCAnimatorTrackingControl.TrackingType Of(int channel) => moved.Contains(channel)
                    ? VRCAnimatorTrackingControl.TrackingType.Animation : VRCAnimatorTrackingControl.TrackingType.NoChange;
                CheckThat(track.trackingHip == Of(0) && track.trackingHead == Of(12) && track.trackingLeftFoot == Of(21) &&
                    track.trackingRightHand == Of(48) && track.trackingLeftFingers == Of(59), name + ": tracking");
                if (!gesture) KeepsEmotes(copy, name);

                var client = new Client(copy, true, type);
                foreach (int i in moved.Where(i => i < 95 && (i < 6 || i > 8))) client.Set(Prefix + i, i < 55 ? -.2f : -.4f);
                if (moved.Contains(104)) client.Set(Prefix + 104, 1);
                client.Set(Prefix + "On", 1);
                for (int i = 0; i < 30; i++) client.Update();
                var muscles = client.Pose().muscles;
                var wrong = moved.Where(i => i < 95 && (i < 6 || i > 8) && i != 28 && i != 36 && Mathf.Abs(muscles[i] + .4f) > .05f)
                    .Select(i => $"{HumanTrait.MuscleName[i]} {muscles[i]:0.00}").ToArray();
                CheckThat(wrong.Length == 0, $"{name}: {string.Join("; ", wrong)}");
                if (!gesture)
                    foreach (var (i, stand) in new[] { (21, .54f), (24, .926f), (48, -.69f), (51, .738f), (59, .436f) })
                        CheckThat(moved.Contains(i) || Mathf.Abs(muscles[i] - stand) < .05f, $"{name}: {HumanTrait.MuscleName[i]} {muscles[i]:0.00} instead of standing");
                UnityEngine.Object.DestroyImmediate(copy.gameObject);
            }
            Debug.Log("VRCQ Pose scope " + name);
        }

        static void Scopes(VRCAvatarDescriptor original, VRCQPose config)
        {
            void Only(bool body, bool head, bool arms, bool legs, VRCQPose.Fingers fingers)
            {
                config.body = body; config.head = head; config.arms = arms; config.legs = legs; config.fingers = fingers;
            }
            int[] From(params (int start, int count)[] ranges) => ranges.SelectMany(p => Enumerable.Range(p.start, p.count)).ToArray();
            Only(false, false, false, false, VRCQPose.Fingers.Joints);
            Scoped(original, config, "fingers", From((55, 40)));
            Only(false, false, true, false, VRCQPose.Fingers.Curl);
            Scoped(original, config, "arms", From((37, 58)));
            Only(true, false, false, true, VRCQPose.Fingers.Off);
            Scoped(original, config, "lower body", From((0, 9), (21, 16), (95, 10)));
            Only(true, true, true, true, VRCQPose.Fingers.Joints);
            Shared(original, config, new PoseSync(new PoseScope(config), 4).width);
            config.fingers = VRCQPose.Fingers.Curl;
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
            CheckThat(added.Length == 102 && added.All(p => !p.networkSynced && !p.saved), "Expected local parameters");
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
            KeepsEmotes(copy, "Local");
            copy.gameObject.SetActive(true);
            var a = copy.GetComponent<Animator>();
            a.runtimeAnimatorController = controller;
            a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            a.applyRootMotion = true;
            a.Rebind();
            int index = a.layerCount - 1;
            void Step(float seconds = .02f)
            {
                a.Update(seconds);
                a.Update(.02f);
                int hash = a.GetCurrentAnimatorStateInfo(index).shortNameHash;
                ApplyWeights(a, states.Single(s => s.state.nameHash == hash).state);
                a.Update(0);
            }
            int view = Enumerable.Range(0, a.layerCount).Single(i => a.GetLayerName(i) == "VRCQ Pose View");
            var spaces = controller.layers[view].stateMachine.states;
            void View(int value, string name)
            {
                a.SetInteger(Prefix + "View", value);
                a.Update(.02f);
                CheckThat(a.GetCurrentAnimatorStateInfo(view).IsName(name), "Expected view " + name);
                var space = spaces.Single(s => s.state.name == name).state.behaviours.OfType<VRCAnimatorTemporaryPoseSpace>().Single();
                CheckThat(space.enterPoseSpace == value > 0, "Pose space of " + name);
            }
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
            View(1, "Follow 1");
            View(2, "Follow 2");
            View(1, "Follow 1");
            View(0, "Leave");
            a.Update(.2f);
            CheckThat(a.GetCurrentAnimatorStateInfo(view).IsName("Idle"), "Viewpoint not released");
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
            config.global = true;
            foreach (int size in PoseSync.Sizes(new PoseScope(config))) Shared(descriptor, config, size);
            Scopes(descriptor, config);
            UnityEngine.Object.DestroyImmediate(source);
            Debug.Log("VRCQ Pose checks passed");
        }
    }
}
#endif
