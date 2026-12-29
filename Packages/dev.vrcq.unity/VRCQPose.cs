using UnityEngine;
using VRC.SDKBase;

namespace VRCQ
{
    // Scene setting only. The receiver is generated on the NDMF build copy.
    [DisallowMultipleComponent, AddComponentMenu("Geniro/VRCQ/Runtime Pose")]
    public sealed class VRCQPose : MonoBehaviour, IEditorOnly
    {
        public enum Fingers { Off, Curl, Joints }

        // Global shows the pose to everyone and includes the local receiver.
        public bool local, global;
        // Pose values sent in each network step. More values use more synced
        // bits and repeat the whole pose sooner. See PoseSync.Sizes.
        public int size = 3;
        // What the pose takes over. VRChat keeps moving the rest.
        public bool body = true, head = true, arms = true, legs = true, toes = true;
        // Curl shares one bend per finger with others. Joints shares them all.
        public Fingers fingers = Fingers.Curl;
    }
}
