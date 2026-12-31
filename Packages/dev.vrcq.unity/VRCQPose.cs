using UnityEngine;
using VRC.SDKBase;

namespace VRCQ
{
    // Scene setting only. The receiver is generated on the NDMF build copy.
    [DisallowMultipleComponent, AddComponentMenu("Geniro/VRCQ/Runtime Pose")]
    public sealed class VRCQPose : MonoBehaviour, IEditorOnly
    {
        public enum Fingers { Off, Curl, Joints }
        // Which of the two arms, legs, feet or hands a part that is on covers.
        // Each is both of them too, chosen one by one.
        public enum Side { Both, Left, Right, Each }

        // Local shows its parts only to the wearer. Global shows its own parts to
        // everyone. The wearer sees both.
        public bool local, global;
        // Pose values sent in each network step. More values use more synced
        // bits and repeat the whole pose sooner. 0 takes as many as the avatar has
        // left. See PoseSync.Sizes.
        public int size = 3;
        // What Local takes over. VRChat keeps moving the rest.
        public bool body = true, head = true, arms = true, legs = true, toes = true;
        public Fingers fingers = Fingers.Curl;
        // The fingers that move, four bits each from the thumb on: the whole finger,
        // or its joints 1 to 3. See PoseScope. -1 follows fingers.
        public int leftDigits = -1, rightDigits = -1;
        public Side armSide, legSide, toeSide, fingerSide;

        [System.Serializable]
        public sealed class Parts
        {
            public bool body = true, head = true, arms = true, legs = true, toes = true;
            // Curl shares one bend per finger with others. Joints shares them all.
            public Fingers fingers = Fingers.Curl;
            // The same, where a whole finger is shared as one bend.
            public int leftDigits = -1, rightDigits = -1;
            public Side armSide, legSide, toeSide, fingerSide;
        }

        // Up to 0.0.7, Global used the parts above. The window copies them here
        // with the first change, and sets separate.
        public Parts everyone = new Parts();
        public bool separate;
    }
}
