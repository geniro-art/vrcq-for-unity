#if UNITY_EDITOR_WIN
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor.Animations;
using Expression = VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters;

namespace VRCQ.Editor
{
    // The body parts that a pose moves for one audience. The setting itself is
    // gone by the time the receiver is generated, so keep a copy.
    internal readonly struct PoseScope
    {
        // HumanTrait muscles, then RootT (95-97) and RootQ (98-104). Eyes and jaw stay with VRChat.
        // Each part is what VRChat can stop tracking on its own. The right side comes after the left.
        internal enum Part { Body, Head, LeftArm, RightArm, LeftFingers, RightFingers, LeftLeg, RightLeg, LeftToes, RightToes, None }

        // Four bits per finger from the thumb on: one bend for all of it, or joints 1 to 3 on their own.
        internal const int AsOne = 0x11111, EachJoint = 0xEEEEE;

        // Bits of the parts, and the fingers of each hand.
        readonly int parts, leftDigits, rightDigits;

        PoseScope(int parts, int leftDigits, int rightDigits)
        {
            if (leftDigits == 0) parts &= ~Bit(Part.LeftFingers);
            if (rightDigits == 0) parts &= ~Bit(Part.RightFingers);
            this.parts = parts;
            this.leftDigits = (parts & Bit(Part.LeftFingers)) != 0 ? leftDigits : 0;
            this.rightDigits = (parts & Bit(Part.RightFingers)) != 0 ? rightDigits : 0;
        }

        static int Bit(Part part) => 1 << (int)part;

        static PoseScope Of(bool body, bool head, bool arms, VRCQPose.Side armSide, bool legs, VRCQPose.Side legSide,
            bool toes, VRCQPose.Side toeSide, VRCQPose.Fingers fingers, VRCQPose.Side fingerSide, int leftDigits, int rightDigits)
        {
            int parts = (body ? Bit(Part.Body) : 0) | (head ? Bit(Part.Head) : 0);
            void Add(bool on, VRCQPose.Side side, Part left)
            {
                if (on && side != VRCQPose.Side.Right) parts |= Bit(left);
                if (on && side != VRCQPose.Side.Left) parts |= Bit(left + 1);
            }
            Add(arms, armSide, Part.LeftArm);
            Add(fingers != VRCQPose.Fingers.Off, fingerSide, Part.LeftFingers);
            Add(legs, legSide, Part.LeftLeg);
            // Toes move only with their leg.
            int feet = parts >> (int)Part.LeftLeg & 3;
            Add(toes, toeSide, Part.LeftToes);
            parts &= ~(Bit(Part.LeftToes) | Bit(Part.RightToes)) | feet << (int)Part.LeftToes;
            return new PoseScope(parts, leftDigits, rightDigits);
        }

        // The parts that a new component starts with.
        internal static readonly PoseScope All = new PoseScope(Bit(Part.None) - 1, AsOne, AsOne);

        internal static PoseScope Local(VRCQPose p) => !p ? All
            : Of(p.body, p.head, p.arms, p.armSide, p.legs, p.legSide, p.toes, p.toeSide, p.fingers, p.fingerSide,
                Digits(p.leftDigits, p.fingers), Digits(p.rightDigits, p.fingers));

        internal static int Digits(int saved, VRCQPose.Fingers fingers) =>
            saved >= 0 ? saved : fingers == VRCQPose.Fingers.Joints ? EachJoint : AsOne;

        internal static PoseScope Global(VRCQPose p)
        {
            if (!p || !p.separate) return Local(p);
            var e = p.everyone;
            return Of(e.body, e.head, e.arms, e.armSide, e.legs, e.legSide, e.toes, e.toeSide, e.fingers, e.fingerSide,
                Digits(e.leftDigits, e.fingers), Digits(e.rightDigits, e.fingers));
        }

        // Everything that the wearer sees: the parts of each option that is on.
        internal static PoseScope Wearer(VRCQPose p)
        {
            var scope = default(PoseScope);
            if (!p || !p.enabled) return scope;
            if (p.local) scope = Local(p);
            if (!p.global) return scope;
            var all = Global(p);
            return new PoseScope(scope.parts | all.parts, scope.leftDigits | all.leftDigits, scope.rightDigits | all.rightDigits);
        }

        internal bool Has(Part part) => part != Part.None && (parts & Bit(part)) != 0;
        internal bool Body => Has(Part.Body);
        internal bool Fingers => Has(Part.LeftFingers) || Has(Part.RightFingers);
        internal int Digits(Part hand) => hand == Part.LeftFingers ? leftDigits : hand == Part.RightFingers ? rightDigits : 0;
        internal bool AllDetailed => Fingers && ((leftDigits | rightDigits) & AsOne) == 0;
        // Whether a finger channel comes from the one bend of its finger.
        internal bool Together(int channel) => (Digits(Of(channel)) >> (channel - 55) % 20 / 4 * 4 & 1) != 0;
        internal bool Any => parts != 0;
        // Fingers alone go to the Gesture layer, which covers only the hands.
        internal bool OnlyFingers => Any && (parts & ~(Bit(Part.LeftFingers) | Bit(Part.RightFingers))) == 0;

        internal static Part Of(int channel) =>
            channel < 9 ? Part.Body : channel < 15 ? Part.Head : channel < 21 ? Part.None
            : channel == 28 ? Part.LeftToes : channel == 36 ? Part.RightToes : channel < 28 ? Part.LeftLeg : channel < 37 ? Part.RightLeg
            : channel < 46 ? Part.LeftArm : channel < 55 ? Part.RightArm
            : channel < 75 ? Part.LeftFingers : channel < 95 ? Part.RightFingers : Part.Body;

        internal bool Has(int channel)
        {
            var part = Of(channel);
            if (!Has(part) || part != Part.LeftFingers && part != Part.RightFingers) return Has(part);
            // The first joint has the bend and the spread.
            int k = (channel - 55) % 20, joint = Math.Max(1, k % 4);
            return Together(channel) || (Digits(part) >> k / 4 * 4 + joint & 1) != 0;
        }

        // The desktop needs the values of every joint to move a hand at all.
        internal int[] Inputs() => Enumerable.Range(0, 105).Where(InPart).ToArray();
        bool InPart(int channel) => Has(Of(channel));

        internal int[] Channels() => Enumerable.Range(0, 105).Where(Has).ToArray();
    }

    // A whole pose does not fit in the 256 synced bits. The wearer's Animator
    // sends a few values at a time with the number of the step, and everyone
    // else's Animator puts them back. The desktop writes the same local values
    // either way.
    internal sealed class PoseSync
    {
        internal const string Live = PoseBuild.Prefix + "Live", Seen = PoseBuild.Prefix + "Seen/";
        // The size a new component starts with.
        internal const int Default = 3;
        // The largest size that fits into the synced bits left by everything else.
        internal const int Auto = 0;

        internal readonly PoseScope scope;
        readonly StepSync steps;
        internal int width => steps.width;

        readonly int size;

        // room: synced bits that Auto may use. It takes the smallest size if none fits.
        internal PoseSync(PoseScope scope, int size, int room = Expression.MAX_PARAMETER_COST)
        {
            this.scope = scope;
            this.size = size;
            var values = Pack(scope).ToArray();
            // The sizes change with the scope. Between two equally close ones, take the faster.
            var sizes = Sizes(scope);
            int width = size == Auto ? sizes.Where(n => StepSync.Cost(values.Length, n) <= room).DefaultIfEmpty(sizes[0]).Max()
                : sizes.OrderBy(n => Math.Abs(n - size)).ThenByDescending(n => n).First();
            steps = new StepSync(PoseBuild.Prefix, "VRCQ Pose", values, width, Live, Seen);
        }

        // Null unless the pose is shown to others.
        internal static PoseSync From(VRCQPose pose, int room = Expression.MAX_PARAMETER_COST)
        {
            if (!pose || !pose.enabled || !pose.global) return null;
            var scope = PoseScope.Global(pose);
            return scope.Any ? new PoseSync(scope, pose.size, room) : null;
        }

        // This one, or every size when the build may choose.
        internal IEnumerable<PoseSync> Choices() => size == Auto ? Sizes(scope).Select(n => new PoseSync(scope, n)) : new[] { this };

        internal static int[] Sizes(PoseScope scope)
        {
            return StepSync.Sizes(Pack(scope).Count(), 7);
        }

        static IEnumerable<StepSync.Target[]> Pack(PoseScope scope)
        {
            StepSync.Target Of(int channel, float min = -1f, float max = 1f) => new StepSync.Target(PoseBuild.Prefix + channel, min, max);
            // Root first, then body.
            foreach (int i in Enumerable.Range(95, 10).Concat(Enumerable.Range(0, 55)).Where(scope.Has))
                yield return new[] { Of(i) };
            // A finger as one has a single curl. The desktop derives its three joints
            // from it and all five spreads from one value (Rig::channels). Send each
            // once, using the joint with the widest range.
            for (int hand = 55; hand < 95; hand += 20)
            {
                var spread = new List<int>();
                for (int finger = 0; finger < 5; finger++)
                {
                    int k = hand + finger * 4;
                    if (!scope.Together(k))
                    {
                        foreach (int i in Enumerable.Range(k, 4).Where(scope.Has)) yield return new[] { Of(i) };
                        continue;
                    }
                    StepSync.Target Joint(int offset, float range, float widest) => Of(k + offset, -1f, 2f * range / widest - 1f);
                    yield return finger == 0
                        ? new[] { Of(k + 3), Joint(0, .32f, 1.51f), Joint(2, 1.25f, 1.51f) }
                        : new[] { Of(k + 2), Joint(0, 1.67f, 1.81f), Of(k + 3) };
                    spread.Add(k + 1);
                }
                // The thumb covers a different range from the rest.
                if (spread.Count > 0)
                    yield return spread.Select(i => Of(i, spread[0] == hand + 1 && i != spread[0] ? -2f : -1f)).ToArray();
            }
        }

        internal int Steps => steps.Steps;
        internal int Bits => steps.Bits;
        internal float Cycle => steps.Cycle;
        internal IEnumerable<Expression.Parameter> Parameters() => steps.Parameters();
        internal void AddSender(AnimatorController controller) => steps.AddSender(controller);
        internal void AddReceiver(AnimatorController controller) => steps.AddReceiver(controller);
    }
}
#endif
