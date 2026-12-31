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
                    animator.GetLayerName(control.layer).StartsWith("VRCQ Pose Motion"), "Layer control target");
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
                    track.trackingRightFoot == Of(29) && track.trackingLeftHand == Of(37) &&
                    track.trackingRightHand == Of(48) && track.trackingLeftFingers == Of(59) && track.trackingRightFingers == Of(79), name + ": tracking");
                if (!gesture) KeepsEmotes(copy, name);
                // Others see only the chosen hand turn.
                int hands = new[] { 59, 79 }.Count(moved.Contains);
                var turned = copy.GetComponentsInChildren<VRCRotationConstraint>(true).Select(c => c.name).ToArray();
                CheckThat(turned.Length == (global ? hands * 15 : 0), $"{name}: {turned.Length} finger constraints");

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

        // Local and Global each move their own parts. The wearer sees both.
        static void Independent(VRCAvatarDescriptor original, VRCQPose config)
        {
            // Settings from 0.0.7 have one set of parts for both.
            config.separate = false;
            config.local = config.global = true;
            config.legs = false;
            CheckThat(!PoseScope.Global(config).Has(21) && PoseScope.Global(config).Has(48), "Old settings changed");
            config.separate = true;
            void Case(string name, bool local, string mine, string theirs, VRCQPose.Side side = VRCQPose.Side.Both,
                int left = PoseScope.AsOne, int right = PoseScope.AsOne)
            {
                bool Mine(string part) => mine.Contains(part);
                bool Theirs(string part) => theirs.Contains(part);
                VRCQPose.Fingers Digits(bool on) => on ? VRCQPose.Fingers.Curl : VRCQPose.Fingers.Off;
                config.local = local;
                config.body = Mine("body"); config.head = Mine("head"); config.arms = Mine("arms");
                config.legs = config.toes = Mine("legs"); config.fingers = Digits(Mine("fingers"));
                var all = config.everyone;
                all.body = Theirs("body"); all.head = Theirs("head"); all.arms = Theirs("arms");
                all.legs = all.toes = Theirs("legs"); all.fingers = Digits(Theirs("fingers"));
                all.armSide = all.legSide = all.toeSide = all.fingerSide = side;
                (all.leftDigits, all.rightDigits) = (left, right);
                bool gesture = theirs == "fingers";
                bool wearerGesture = gesture && (!local || mine == "fingers");
                var others = PoseScope.Global(config);
                // A hand needs the inputs of every joint.
                bool Seen(int i) => others.Has(PoseScope.Of(i)) || (local && PoseScope.Local(config).Has(i));
                var sync = PoseSync.From(config);
                var copy = UnityEngine.Object.Instantiate(original);
                AvatarProcessor.ProcessAvatar(copy.gameObject);
                var parameters = copy.expressionParameters.parameters;
                CheckThat(parameters.Select(p => p.name).Distinct().Count() == parameters.Length, name + ": repeated parameter");
                CheckThat(parameters.Where(p => p.name.StartsWith(Prefix) && int.TryParse(p.name.Substring(Prefix.Length), out _))
                    .Select(p => int.Parse(p.name.Substring(Prefix.Length))).OrderBy(i => i).SequenceEqual(Enumerable.Range(0, 105).Where(Seen)),
                    name + ": channels");
                var hidden = parameters.Where(p => p.name.StartsWith(PoseBuild.Hidden)).Select(p => p.name.Substring(PoseBuild.Hidden.Length)).ToArray();
                var expected = new[] { ("body", 0), ("head", 12), ("leftArm", 37), ("rightArm", 46), ("leftFingers", 55), ("rightFingers", 75),
                    ("leftLeg", 21), ("rightLeg", 29), ("leftToes", 28), ("rightToes", 36) }
                    .Where(part => Seen(part.Item2) && PoseScope.Wearer(config).Channels().Any(i => PoseScope.Of(i) == PoseScope.Of(part.Item2) && !others.Has(i))).Select(part => part.Item1).ToArray();
                CheckThat(hidden.OrderBy(p => p).SequenceEqual(expected.OrderBy(p => p)), $"{name}: hidden {string.Join(",", hidden)}");
                foreach (var l in copy.baseAnimationLayers.Select(l => l.animatorController).OfType<AnimatorController>())
                    CheckThat(l.parameters.Select(p => p.name).Distinct().Count() == l.parameters.Length &&
                        l.layers.Select(x => x.name).Distinct().Count() == l.layers.Length, name + ": repeated input or layer");

                var action = VRCAvatarDescriptor.AnimLayerType.Action;
                var hands = VRCAvatarDescriptor.AnimLayerType.Gesture;
                var viewer = new Client(UnityEngine.Object.Instantiate(copy), false, gesture ? hands : action);
                // The other side of every controller has to stay idle.
                var bystander = gesture == wearerGesture ? null : new Client(UnityEngine.Object.Instantiate(copy), false, action);
                var wearer = new Client(copy, true, wearerGesture ? hands : action);
                string suffix = viewer.animator.GetLayerIndex("VRCQ Pose Others") < 0 ? "" : " Others";
                CheckThat((suffix == "") == PoseScope.Wearer(config).Channels().SequenceEqual(others.Channels()), name + ": receivers");
                foreach (int i in Enumerable.Range(0, 95).Where(i => PoseScope.Wearer(config).Has(i) && (i < 6 || i > 8)))
                    wearer.Set(Prefix + i, i < 55 ? -.2f : -.4f);
                if (Seen(104)) wearer.Set(Prefix + 104, 1);
                wearer.Set(Prefix + "On", 1);
                var names = parameters.Where(p => p.networkSynced && p.name.StartsWith(Prefix)).Select(p => p.name).ToArray();
                int ticks = Mathf.CeilToInt((sync.Cycle * 1.3f + 1) / .02f);
                for (int tick = 0; tick < ticks; tick++)
                {
                    if (tick % 25 == 0) wearer.Set(Prefix + "Beat", tick / 25 % 2);
                    wearer.Update();
                    if (tick % 5 == 0) viewer.Receive(wearer, names);
                    viewer.Update();
                    bystander?.Update();
                }
                CheckThat(viewer.In("VRCQ Pose" + suffix, "Remote"), name + ": not shown to others");
                if (suffix != "" && !gesture)
                    CheckThat(viewer.In("VRCQ Pose", "Idle") && wearer.In("VRCQ Pose Others", "Idle"), name + ": wrong receiver started");
                if (bystander != null) CheckThat(bystander.In("VRCQ Pose", "Idle"), name + ": the wearer's receiver started for others");
                float[] a = wearer.Pose().muscles, b = viewer.Pose().muscles;
                foreach (var (i, stand) in new[] { (12, 0f), (21, .54f), (29, .54f), (39, -.69f), (48, -.69f), (59, .436f), (79, .436f) })
                {
                    float value = -.4f;
                    if (!wearerGesture || i >= 55)
                        CheckThat(Mathf.Abs(a[i] - (PoseScope.Wearer(config).Has(i) ? value : stand)) < .05f, $"{name}: wearer {HumanTrait.MuscleName[i]} {a[i]}");
                    // One curl per finger gives this joint another share of the bend.
                    if (i >= 55 && others.Together(i)) value = -1f + (value + 1f) * 1.67f / 1.81f;
                    if (!gesture || others.Has(i))
                        CheckThat(Mathf.Abs(b[i] - (others.Has(i) ? value : stand)) < .05f, $"{name}: others {HumanTrait.MuscleName[i]} {b[i]}");
                }
                var tracking = ((AnimatorController)copy.baseAnimationLayers.Single(l => l.type == (gesture ? hands : action)).animatorController)
                    .layers.Single(l => l.name == "VRCQ Pose" + suffix).stateMachine.states.Single(s => s.state.name == "Remote").state.behaviours
                    .OfType<VRCAnimatorTrackingControl>().Single();
                CheckThat((tracking.trackingLeftFoot == VRCAnimatorTrackingControl.TrackingType.Animation) == others.Has(21) &&
                    (tracking.trackingLeftHand == VRCAnimatorTrackingControl.TrackingType.Animation) == others.Has(37) &&
                    (tracking.trackingRightHand == VRCAnimatorTrackingControl.TrackingType.Animation) == others.Has(48), name + ": tracking for others");
                wearer.Set(Prefix + "On", 0);
                for (int tick = 0; tick < 60; tick++) { wearer.Update(); viewer.Receive(wearer, names); viewer.Update(); }
                CheckThat(viewer.In("VRCQ Pose" + suffix, "Idle") && wearer.In("VRCQ Pose", "Idle"), name + ": not released");
                foreach (var c in new[] { viewer, bystander, wearer }) if (c != null) UnityEngine.Object.DestroyImmediate(c.animator.gameObject);
                Debug.Log("VRCQ Pose independent " + name);
            }
            const string whole = "body head arms legs fingers";
            Case("whole for me, arms for others", true, whole, "arms");
            Case("whole for me, fingers for others", true, whole, "fingers");
            Case("legs for me, arms and fingers for others", true, "legs", "arms fingers");
            Case("only Global", false, whole, "head arms");
            Case("the same parts", true, "arms legs", "arms legs");
            Case("both sides for me, the left one for others", true, "arms legs fingers", "arms legs fingers", VRCQPose.Side.Left);
            Case("each hand with its own fingers", true, "arms", "arms fingers", VRCQPose.Side.Each, right: PoseScope.EachJoint);
            // Index finger: the first joint alone on the left, the other two on the right.
            Case("some joints of each hand", false, "", "body fingers", VRCQPose.Side.Each, 0x00121, 0x008C1);
            (config.leftDigits, config.rightDigits) = (0x00101, 0x00020);
            Case("other joints for me", true, "body fingers", "body fingers", VRCQPose.Side.Each, 0x00121, 0x00010);
            (config.leftDigits, config.rightDigits) = (-1, -1);
            Case("some joints and nothing else", false, "", "fingers", VRCQPose.Side.Each, 0x01020, 0x000C0);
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
            // One side only. The other one stays with VRChat.
            Only(false, false, true, false, VRCQPose.Fingers.Off);
            config.armSide = VRCQPose.Side.Left;
            Scoped(original, config, "left arm", From((37, 9)));
            Only(false, false, false, true, VRCQPose.Fingers.Joints);
            config.legSide = VRCQPose.Side.Right;
            config.toeSide = config.fingerSide = VRCQPose.Side.Left;
            Scoped(original, config, "right leg and left fingers", From((29, 7), (55, 20)));
            Only(false, false, false, false, VRCQPose.Fingers.Curl);
            config.fingerSide = VRCQPose.Side.Right;
            Scoped(original, config, "right fingers", From((75, 20)));
            config.armSide = config.legSide = config.toeSide = config.fingerSide = VRCQPose.Side.Both;
            Only(true, true, true, true, VRCQPose.Fingers.Joints);
            Shared(original, config, new PoseSync(PoseScope.Global(config), 4).width);
            config.fingers = VRCQPose.Fingers.Curl;
        }

        // Automatic takes what the other parameters leave, and no more.
        static void Automatic(VRCAvatarDescriptor original, VRCQPose config)
        {
            var parameters = original.expressionParameters;
            bool custom = original.customExpressions;
            config.size = PoseSync.Auto;
            foreach (int others in new[] { 0, 56, 200, 240 })
            {
                var list = ScriptableObject.CreateInstance<VRCExpressionParameters>();
                list.parameters = Enumerable.Range(0, others / 8).Select(i => new VRCExpressionParameters.Parameter {
                    name = "Other" + i, valueType = VRCExpressionParameters.ValueType.Float, networkSynced = true
                }).ToArray();
                original.expressionParameters = list;
                original.customExpressions = true;
                var copy = UnityEngine.Object.Instantiate(original);
                AvatarProcessor.ProcessAvatar(copy.gameObject);
                int cost = copy.expressionParameters.CalcTotalCost();
                int room = 256 - others, best = PoseSync.Sizes(PoseScope.Global(config))
                    .Select(size => new PoseSync(PoseScope.Global(config), size).Bits).Where(b => b <= room).Max();
                CheckThat(cost == others + best, $"Automatic with {others} bits in use: {cost}, expected {others + best}");
                Debug.Log($"VRCQ Pose automatic {others} + {cost - others} bits");
                UnityEngine.Object.DestroyImmediate(copy.gameObject);
            }
            original.expressionParameters = parameters;
            original.customExpressions = custom;
            config.size = 3;
        }

        // Every size of the Global shape keys reaches the others, and an
        // automatic one shares the free bits with an automatic pose.
        public static void CheckShapeSizes()
        {
            var original = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Sample)).AddComponent<VRCAvatarDescriptor>();
            original.ViewPosition = new Vector3(0, 1.72f, .12f);
            original.customizeAnimationLayers = true;
            original.baseAnimationLayers = new[] { VRCAvatarDescriptor.AnimLayerType.Action, VRCAvatarDescriptor.AnimLayerType.FX }
                .Select(type => new VRCAvatarDescriptor.CustomAnimLayer { type = type, isDefault = true }).ToArray();
            var config = original.gameObject.AddComponent<VRCQPose>();
            const int count = 40;
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.right } };
            for (int i = 0; i < count; i++) mesh.AddBlendShapeFrame("Key " + i, 100, new[] { Vector3.up, Vector3.zero }, null, null);
            AssetDatabase.CreateAsset(mesh, "Assets/VRCQ Shape Sizes.asset");
            var body = new GameObject("Shapes");
            body.transform.SetParent(original.transform);
            var renderer = body.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            renderer.SetBlendShapeWeight(3, 50);
            var keys = original.gameObject.AddComponent<VRCQShapeKeys>();
            keys.global = keys.separate = true;
            keys.globalKeys.AddRange(Enumerable.Range(0, count).Select(i => new VRCQShapeKeys.Selection { renderer = renderer, key = "Key " + i }));
            try
            {
                config.enabled = false;
                CheckThat(ShapeSync.Sizes(1).Single() == ShapeSync.Direct && ShapeSync.Sizes(0).Single() == ShapeSync.Direct, "One key needs no steps");
                foreach (int size in ShapeSync.Sizes(count).Append(ShapeSync.Auto))
                {
                    keys.size = size;
                    keys.globalKeys = keys.globalKeys.Take(size == ShapeSync.Direct ? 20 : count).ToList();
                    int n = keys.globalKeys.Count;
                    var copy = UnityEngine.Object.Instantiate(original);
                    AvatarProcessor.ProcessAvatar(copy.gameObject);
                    var all = copy.expressionParameters.parameters.Where(p => p.name.StartsWith("VRCQ_SK_")).ToArray();
                    int cost = copy.expressionParameters.CalcTotalCost();
                    // The sample avatar has the default parameters of the SDK.
                    int others = copy.expressionParameters.parameters.Except(all).Where(p => p.networkSynced).Sum(p => VRCExpressionParameters.TypeCost(p.valueType));
                    int chosen = ShapeSync.Plan(n, size, null, 256 - others).size;
                    CheckThat(cost - others == ShapeSync.Bits(n, chosen) && cost <= 256, $"Shape size {size}: {cost - others} bits");
                    CheckThat(all.Count(p => p.name.StartsWith("VRCQ_SK_G_") && p.valueType == VRCExpressionParameters.ValueType.Float &&
                        p.networkSynced == (chosen == ShapeSync.Direct)) == n, $"Shape size {size}: floats");
                    if (size == ShapeSync.Auto) CheckThat(chosen != ShapeSync.Direct && ShapeSync.Cycle(n, chosen) < 1, "Automatic size is slow");
                    var wearer = new Client(copy, true, VRCAvatarDescriptor.AnimLayerType.FX);
                    var viewer = new Client(UnityEngine.Object.Instantiate(copy), false, VRCAvatarDescriptor.AnimLayerType.FX);
                    var synced = all.Where(p => p.networkSynced).Select(p => p.name).ToArray();
                    string Name(int i) => new ShapeKeys(original).keys.Single(k => k.id.key == "Key " + i).Parameter(true);
                    string first = Name(0), last = Name(n - 1);
                    void Run(float seconds)
                    {
                        for (int i = 0; i < Mathf.CeilToInt(seconds / .02f); i++)
                        {
                            wearer.Update();
                            if (i % 5 == 0) viewer.Receive(wearer, synced);
                            viewer.Update();
                        }
                    }
                    float Weight(Client client, int i) => client.animator.transform.Find("Shapes").GetComponent<SkinnedMeshRenderer>().GetBlendShapeWeight(i);
                    foreach (var (a, b) in new[] { (1f, .25f), (0f, .8f) })
                    {
                        wearer.Set(first, a);
                        wearer.Set(last, b);
                        Run(ShapeSync.Cycle(n, chosen) * 1.3f + .5f);
                        foreach (var client in new[] { wearer, viewer })
                            CheckThat(Mathf.Abs(Weight(client, 0) - a * 100) < 1 && Mathf.Abs(Weight(client, n - 1) - b * 100) < 1 && Mathf.Abs(Weight(client, 3) - 50) < 1,
                                $"Shape size {size}, {(client == wearer ? "wearer" : "viewer")}: {Weight(client, 0)} {Weight(client, n - 1)} {Weight(client, 3)}");
                    }
                    Debug.Log($"VRCQ Pose probe: {n} shape keys with {cost - others} bits in {ShapeSync.Cycle(n, chosen)} s");
                    UnityEngine.Object.DestroyImmediate(viewer.animator.gameObject);
                    UnityEngine.Object.DestroyImmediate(copy.gameObject);
                    if (size == ShapeSync.Direct)
                        keys.globalKeys = Enumerable.Range(0, count).Select(i => new VRCQShapeKeys.Selection { renderer = renderer, key = "Key " + i }).ToList();
                }
                config.enabled = config.local = config.global = true;
                config.size = PoseSync.Auto;
                var both = UnityEngine.Object.Instantiate(original);
                AvatarProcessor.ProcessAvatar(both.gameObject);
                var names = both.expressionParameters.parameters.Where(p => p.networkSynced).ToArray();
                int total = both.expressionParameters.CalcTotalCost();
                CheckThat(total <= 256 && names.Count(p => p.name.StartsWith("VRCQ_SK_Sync/Value")) > 1 && names.Count(p => p.name.StartsWith(Prefix + "Sync/Value")) > 1,
                    $"Automatic pose and shape keys: {total} bits");
                Debug.Log($"VRCQ Pose probe: automatic pose and shape keys use {total} bits");
                UnityEngine.Object.DestroyImmediate(both.gameObject);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(original.gameObject);
                AssetDatabase.DeleteAsset("Assets/VRCQ Shape Sizes.asset");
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
            foreach (int size in PoseSync.Sizes(PoseScope.Global(config))) Shared(descriptor, config, size);
            Automatic(descriptor, config);
            Scopes(descriptor, config);
            Independent(descriptor, config);
            UnityEngine.Object.DestroyImmediate(source);
            Debug.Log("VRCQ Pose checks passed");
        }
    }
}
#endif
