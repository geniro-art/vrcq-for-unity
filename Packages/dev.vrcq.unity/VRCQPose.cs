using UnityEngine;
using VRC.SDKBase;

namespace VRCQ
{
    // Scene setting only. The receiver is generated on the NDMF build copy.
    [DisallowMultipleComponent, AddComponentMenu("Geniro/VRCQ/Runtime Pose")]
    public sealed class VRCQPose : MonoBehaviour, IEditorOnly
    {
        public bool local;
    }
}
