using System.Collections.Generic;
using UnityEngine;
using VRC.SDKBase;

namespace VRCQ
{
    // The Expression Menu is part of every build. Add this only to leave
    // it, or some of its controls, out.
    [DisallowMultipleComponent, AddComponentMenu("Geniro/VRCQ/Expression Menu")]
    public sealed class VRCQExpressions : MonoBehaviour, IEditorOnly
    {
        public bool include = true;
        // What ExpressionExport.Key gives for each control left out. New controls are included.
        public List<string> hidden = new List<string>();
    }
}
