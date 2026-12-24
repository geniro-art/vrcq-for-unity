using System;
using System.Collections.Generic;
using UnityEngine;
using VRC.SDKBase;

namespace VRCQ
{
    // Stored on the scene avatar. The SDK strips this component from the build.
    [DisallowMultipleComponent, AddComponentMenu("Geniro/VRCQ/Runtime ShapeKey")]
    public sealed class VRCQShapeKeys : MonoBehaviour, IEditorOnly
    {
        [Serializable]
        public struct Selection
        {
            public SkinnedMeshRenderer renderer;
            public string key;
        }

        public bool local, global;
        public bool initializedLocal;
        public List<Selection> localKeys = new List<Selection>();
        public List<Selection> globalKeys = new List<Selection>();
    }
}
