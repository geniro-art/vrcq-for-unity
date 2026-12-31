using System.Collections.Generic;
using UnityEngine;
using VRC.SDKBase;

namespace VRCQ
{
    // Objects that VRCQ turns on and off. Stored on the scene avatar and
    // stripped from the build. An object may be in both lists: the wearer then
    // sees the Local state and others the Global one.
    [DisallowMultipleComponent, AddComponentMenu("Geniro/VRCQ/Runtime Object")]
    public sealed class VRCQObjects : MonoBehaviour, IEditorOnly
    {
        public bool local, global;
        public bool initializedLocal;
        public List<GameObject> localObjects = new List<GameObject>();
        public List<GameObject> globalObjects = new List<GameObject>();
    }
}
