#if UNITY_EDITOR_WIN
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using Change = VRC.SDKBase.VRC_AvatarParameterDriver.Parameter;
using ChangeType = VRC.SDKBase.VRC_AvatarParameterDriver.ChangeType;
using Expression = VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters;

namespace VRCQ.Editor
{
    // The body parts that a pose moves. The setting itself is gone by the time
    // the receiver is generated, so keep a copy.
    internal readonly struct PoseScope
    {
        internal readonly bool body, head, arms, legs, toes, joints, fingers;

        internal PoseScope(VRCQPose pose)
        {
            body = pose.body;
            head = pose.head;
            arms = pose.arms;
            legs = pose.legs;
            toes = pose.legs && pose.toes;
            fingers = pose.fingers != VRCQPose.Fingers.Off;
            joints = pose.fingers == VRCQPose.Fingers.Joints;
        }

        // Fingers alone go to the Gesture layer, which covers only the hands.
        internal bool OnlyFingers => fingers && !body && !head && !arms && !legs;
        internal bool Any => body || head || arms || legs || fingers;

        // HumanTrait muscles, then RootT (95-97) and RootQ (98-104). Eyes and jaw stay with VRChat.
        internal bool Has(int channel) =>
            channel < 9 ? body : channel < 15 ? head : channel < 21 ? false
            : channel == 28 || channel == 36 ? toes : channel < 37 ? legs
            : channel < 55 ? arms : channel < 95 ? fingers : body;

        internal int[] Channels() => Enumerable.Range(0, 105).Where(Has).ToArray();
    }

    // A whole pose does not fit in the 256 synced bits. The wearer's Animator
    // sends a few values at a time with the number of the step, and everyone
    // else's Animator puts them back. The desktop writes the same local values
    // either way.
    internal sealed class PoseSync
    {
        internal const string Live = PoseBuild.Prefix + "Live", Seen = PoseBuild.Prefix + "Seen/";
        const string Index = PoseBuild.Prefix + "Sync/Index", Value = PoseBuild.Prefix + "Sync/Value";
        internal const float Seconds = .25f;

        // One synced value feeds one or more pose channels. min and max are the
        // results for -1 and 1 in the first channel, the one that is sent.
        readonly struct Target
        {
            internal readonly int channel;
            internal readonly float min, max;
            internal Target(int channel, float min = -1f, float max = 1f) { this.channel = channel; this.min = min; this.max = max; }
        }

        readonly Target[][] values;
        // Values sent in each step.
        internal readonly int width;

        internal PoseSync(PoseScope scope, int size)
        {
            values = Pack(scope).ToArray();
            // The sizes change with the scope. Between two equally close ones, take the faster.
            width = Sizes(scope).OrderBy(n => Math.Abs(n - size)).ThenByDescending(n => n).First();
        }

        // Null unless the pose is shown to others.
        internal static PoseSync From(VRCQPose pose)
        {
            if (!pose || !pose.enabled || !pose.global) return null;
            var scope = new PoseScope(pose);
            return scope.Any ? new PoseSync(scope, pose.size) : null;
        }

        // Each size gets the most out of its number of index bits.
        internal static int[] Sizes(PoseScope scope)
        {
            int count = Pack(scope).Count();
            return Enumerable.Range(2, 6).Select(bits => (count + (1 << bits) - 2) / ((1 << bits) - 1)).Distinct().OrderBy(n => n).ToArray();
        }

        static IEnumerable<Target[]> Pack(PoseScope scope)
        {
            // Root first, then body.
            foreach (int i in Enumerable.Range(95, 10).Concat(Enumerable.Range(0, 55)).Where(scope.Has))
                yield return new[] { new Target(i) };
            if (!scope.fingers) yield break;
            if (scope.joints)
            {
                for (int i = 55; i < 95; i++) yield return new[] { new Target(i) };
                yield break;
            }
            // With one curl per finger, the desktop derives its three joints from
            // it and all five spreads from one value (Rig::channels). Send each
            // once, using the joint with the widest range.
            for (int hand = 55; hand < 95; hand += 20)
            {
                for (int finger = 0; finger < 5; finger++)
                {
                    int k = hand + finger * 4;
                    Target Joint(int offset, float range, float widest) => new Target(k + offset, -1f, 2f * range / widest - 1f);
                    yield return finger == 0
                        ? new[] { new Target(k + 3), Joint(0, .32f, 1.51f), Joint(2, 1.25f, 1.51f) }
                        : new[] { new Target(k + 2), Joint(0, 1.67f, 1.81f), new Target(k + 3) };
                }
                yield return new[] { new Target(hand + 1) }
                    .Concat(Enumerable.Range(1, 4).Select(f => new Target(hand + f * 4 + 1, -2f, 1f))).ToArray();
            }
        }

        internal int Steps => (values.Length + width - 1) / width;
        int IndexBits
        {
            get
            {
                int bits = 0;
                // Step 0 means that no pose is being sent.
                while (1 << bits <= Steps) bits++;
                return bits;
            }
        }
        internal int Bits => IndexBits + 8 * width;
        internal float Cycle => Steps * Seconds;

        internal IEnumerable<Expression.Parameter> Parameters()
        {
            Expression.Parameter Synced(string name, Expression.ValueType type) => new Expression.Parameter {
                name = name, valueType = type, saved = false, networkSynced = true, defaultValue = 0
            };
            for (int i = 0; i < IndexBits; i++) yield return Synced(Index + i, Expression.ValueType.Bool);
            // VRChat blends synced floats over time, which would mix two steps.
            // Integers change at once.
            for (int i = 0; i < width; i++) yield return Synced(Value + i, Expression.ValueType.Int);
        }

        internal static Change Set(string name, float value) => new Change { type = ChangeType.Set, name = name, value = value };

        static Change Copy(string source, string name, float sourceMin, float sourceMax, float min, float max) => new Change {
            type = ChangeType.Copy, source = source, name = name, convertRange = true,
            sourceMin = sourceMin, sourceMax = sourceMax, destMin = min, destMax = max
        };

        internal static void Drive(AnimatorState state, bool local, params Change[] changes)
        {
            var driver = state.AddStateMachineBehaviour<VRCAvatarParameterDriver>();
            driver.localOnly = local;
            driver.parameters = changes.ToList();
        }

        static AnimatorState AddState(AnimatorStateMachine machine, string name, int step)
        {
            var state = machine.AddState(name, new Vector3(260 + step / 12 * 240, step % 12 * 60));
            state.writeDefaultValues = false;
            return state;
        }

        internal void AddLayers(AnimatorController controller)
        {
            int steps = Steps, bits = IndexBits;
            controller.AddParameter(Live, AnimatorControllerParameterType.Bool);
            for (int i = 1; i <= steps; i++) controller.AddParameter(Seen + i, AnimatorControllerParameterType.Bool);
            for (int i = 0; i < bits; i++) controller.AddParameter(Index + i, AnimatorControllerParameterType.Bool);
            for (int i = 0; i < width; i++) controller.AddParameter(Value + i, AnimatorControllerParameterType.Int);
            IEnumerable<Change> Number(int step) => Enumerable.Range(0, bits).Select(b => Set(Index + b, step >> b & 1));
            IEnumerable<(Target[] targets, string name)> Part(int step) =>
                values.Skip((step - 1) * width).Take(width).Select((v, i) => (v, Value + i));

            var send = PoseBuild.AddLogicLayer(controller, "VRCQ Pose Send");
            var idle = AddState(send, "Idle", 0);
            send.defaultState = idle;
            Drive(idle, true, Number(0).ToArray());
            var sending = Enumerable.Range(1, steps).Select(i => AddState(send, "Send " + i, i)).ToArray();
            PoseBuild.Edge(idle, sending[0], Live, true);
            for (int i = 1; i <= steps; i++)
            {
                var state = sending[i - 1];
                // A copy to an integer rounds down. Shift by half a unit.
                Drive(state, true, Part(i).Select(p =>
                    Copy(PoseBuild.Prefix + p.targets[0].channel, p.name, -1f, 1f, .5f, 254.5f)).Concat(Number(i)).ToArray());
                PoseBuild.Edge(state, idle, Live, false);
                // A state without a clip lasts one second.
                var next = state.AddTransition(sending[i % steps]);
                next.hasExitTime = true;
                next.exitTime = Seconds;
                next.duration = 0;
            }

            var receive = PoseBuild.AddLogicLayer(controller, "VRCQ Pose Receive");
            receive.defaultState = AddState(receive, "Wait", 0);
            for (int i = 0; i <= steps; i++)
            {
                var state = AddState(receive, i == 0 ? "Clear" : "Receive " + i, i + 1);
                Drive(state, false, i == 0
                    ? Enumerable.Range(1, steps).Select(n => Set(Seen + n, 0)).ToArray()
                    : Part(i).SelectMany(p => p.targets.Select(t =>
                        Copy(p.name, PoseBuild.Prefix + t.channel, 0f, 254f, t.min, t.max))).Append(Set(Seen + i, 1)).ToArray());
                var enter = receive.AddAnyStateTransition(state);
                enter.hasExitTime = false;
                enter.duration = 0;
                enter.canTransitionToSelf = false;
                enter.AddCondition(AnimatorConditionMode.IfNot, 0, "IsLocal");
                for (int b = 0; b < bits; b++)
                    enter.AddCondition((i >> b & 1) != 0 ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0, Index + b);
            }
        }
    }
}
#endif
