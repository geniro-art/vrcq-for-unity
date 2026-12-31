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
        // Global keys sent at a time. 0 picks what fits, -1 gives each its own synced Float.
        public int size;
        // A key may be in both lists: the wearer then sees the Local value and
        // others the Global one. Up to 0.0.7, Global took such keys from Local.
        public bool separate;
        public List<Selection> localKeys = new List<Selection>();
        public List<Selection> globalKeys = new List<Selection>();
    }
}
