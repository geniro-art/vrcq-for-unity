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
    // Shares many values through a few synced bits. The wearer's Animator sends
    // some of them at a time with the number of the step, and everyone else's
    // Animator puts them back.
    internal sealed class StepSync
    {
        const string Index = "Sync/Index", Value = "Sync/Value";
        const float Seconds = .25f;

        // One synced value feeds one or more local floats. min and max are the
        // results for the ends of the first one, the one that is sent.
        internal readonly struct Target
        {
            internal readonly string name;
            internal readonly float min, max;
            internal Target(string name, float min, float max) { this.name = name; this.min = min; this.max = max; }
        }

        readonly string prefix, title, live, seen;
        readonly Target[][] values;
        // Values sent in each step.
        internal readonly int width;

        // live: the Bool that starts sending, or null to send all the time.
        // seen: marks each step that has arrived, or null.
        internal StepSync(string prefix, string title, Target[][] values, int width, string live = null, string seen = null)
        {
            this.prefix = prefix;
            this.title = title;
            this.values = values;
            this.width = width;
            this.live = live;
            this.seen = seen;
        }

        // Each size gets the most out of its number of index bits. With a single
        // step, nothing would tell the others that a value changed.
        internal static int[] Sizes(int count, int most) => Enumerable.Range(2, most - 1)
            .Select(bits => (count + (1 << bits) - 2) / ((1 << bits) - 1))
            .Where(n => StepsOf(count, n) > 1).Distinct().OrderBy(n => n).ToArray();

        internal int Steps => StepsOf(values.Length, width);
        int IndexBits => IndexOf(Steps);
        internal int Bits => Cost(values.Length, width);
        internal float Cycle => CycleOf(values.Length, width);

        static int StepsOf(int count, int width) => (count + width - 1) / width;
        static int IndexOf(int steps)
        {
            int bits = 0;
            // Step 0 means that nothing is being sent.
            while (1 << bits <= steps) bits++;
            return bits;
        }
        internal static int Cost(int count, int width) => IndexOf(StepsOf(count, width)) + 8 * width;
        internal static float CycleOf(int count, int width) => StepsOf(count, width) * Seconds;

        internal IEnumerable<Expression.Parameter> Parameters()
        {
            Expression.Parameter Synced(string name, Expression.ValueType type) => new Expression.Parameter {
                name = prefix + name, valueType = type, saved = false, networkSynced = true, defaultValue = 0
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

        IEnumerable<(Target[] targets, string name)> Part(int step) =>
            values.Skip((step - 1) * width).Take(width).Select((v, i) => (v, prefix + Value + i));

        void AddInputs(AnimatorController controller)
        {
            for (int i = 0; i < IndexBits; i++) PoseBuild.Input(controller, prefix + Index + i, AnimatorControllerParameterType.Bool);
            for (int i = 0; i < width; i++) PoseBuild.Input(controller, prefix + Value + i, AnimatorControllerParameterType.Int);
        }

        // The wearer's half.
        internal void AddSender(AnimatorController controller)
        {
            int steps = Steps, bits = IndexBits;
            AddInputs(controller);
            PoseBuild.Input(controller, live ?? "IsLocal", AnimatorControllerParameterType.Bool);
            IEnumerable<Change> Number(int step) => Enumerable.Range(0, bits).Select(b => Set(prefix + Index + b, step >> b & 1));

            var send = PoseBuild.AddLogicLayer(controller, title + " Send");
            var idle = AddState(send, "Idle", 0);
            send.defaultState = idle;
            Drive(idle, true, Number(0).ToArray());
            var sending = Enumerable.Range(1, steps).Select(i => AddState(send, "Send " + i, i)).ToArray();
            PoseBuild.Edge(idle, sending[0], live ?? "IsLocal", true);
            for (int i = 1; i <= steps; i++)
            {
                var state = sending[i - 1];
                // A copy to an integer rounds down. Shift by half a unit.
                Drive(state, true, Part(i).Select(p =>
                    Copy(p.targets[0].name, p.name, p.targets[0].min, p.targets[0].max, .5f, 254.5f)).Concat(Number(i)).ToArray());
                if (live != null) PoseBuild.Edge(state, idle, live, false);
                // A state without a clip lasts one second.
                var next = state.AddTransition(sending[i % steps]);
                next.hasExitTime = true;
                next.exitTime = Seconds;
                next.duration = 0;
            }
        }

        // Everyone else's half.
        internal void AddReceiver(AnimatorController controller)
        {
            int steps = Steps, bits = IndexBits;
            AddInputs(controller);
            PoseBuild.Input(controller, "IsLocal", AnimatorControllerParameterType.Bool);
            for (int i = 1; seen != null && i <= steps; i++) PoseBuild.Input(controller, seen + i, AnimatorControllerParameterType.Bool);
            var receive = PoseBuild.AddLogicLayer(controller, title + " Receive");
            receive.defaultState = AddState(receive, "Wait", 0);
            // Without a session there is nothing to clear.
            for (int i = seen != null ? 0 : 1; i <= steps; i++)
            {
                var state = AddState(receive, i == 0 ? "Clear" : "Receive " + i, i + 1);
                Drive(state, false, i == 0
                    ? Enumerable.Range(1, steps).Select(n => Set(seen + n, 0)).ToArray()
                    : Part(i).SelectMany(p => p.targets.Select(t =>
                        Copy(p.name, t.name, 0f, 254f, t.min, t.max))).Concat(seen != null ? new[] { Set(seen + i, 1) } : new Change[0]).ToArray());
                var enter = receive.AddAnyStateTransition(state);
                enter.hasExitTime = false;
                enter.duration = 0;
                enter.canTransitionToSelf = false;
                enter.AddCondition(AnimatorConditionMode.IfNot, 0, "IsLocal");
                for (int b = 0; b < bits; b++)
                    enter.AddCondition((i >> b & 1) != 0 ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0, prefix + Index + b);
            }
        }
    }
}
#endif
