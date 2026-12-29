#if UNITY_EDITOR_WIN
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using Selection = VRCQ.VRCQShapeKeys.Selection;

namespace VRCQ.Editor
{
    // Resolve the same selection against the authoring avatar and the processed
    // copy. Paths can change during a build, so store renderer references.
    internal sealed class ShapeKeys
    {
        internal const string Samples = "Packages/com.vrchat.avatars/Samples/AV3 Demo Assets/";
        internal const int FloatBits = 8;
        internal const int MaxParameters = 8192;

        internal sealed class Key
        {
            internal Selection id;
            internal string path;
            internal float initial;
            internal bool reserved;
            internal string Parameter(bool global) => "VRCQ_SK_" + (global ? "G_" : "L_") +
                Hash128.Compute(path.Length + ":" + path + id.key).ToString().Substring(0, 16);
        }

        internal readonly List<Key> keys = new List<Key>();
        internal readonly VRCExpressionParameters parameters;
        internal readonly int used, count;
        internal readonly RuntimeAnimatorController fx;

        // Avatars group their keys with headings such as "-----ARKit-----". Exported
        // headings can keep tiny deltas, so ignore motion under 0.1% of the mesh size.
        // A real key with an unusual name stays available.
        private static bool IsSeparator(Mesh mesh, int index, string name)
        {
            if (name.Length < 2 || char.IsLetterOrDigit(name[0]) || name[0] != name[1]) return false;
            var deltas = new Vector3[mesh.vertexCount];
            float limit = mesh.bounds.size.sqrMagnitude * 1e-6f;
            for (int frame = 0; frame < mesh.GetBlendShapeFrameCount(index); frame++)
            {
                mesh.GetBlendShapeFrameVertices(index, frame, deltas, null, null);
                if (deltas.Any(d => d.sqrMagnitude > limit)) return false;
            }
            return true;
        }

        internal ShapeKeys(VRCAvatarDescriptor avatar)
        {
            parameters = avatar.customExpressions && avatar.expressionParameters
                ? avatar.expressionParameters
                : AssetDatabase.LoadAssetAtPath<VRCExpressionParameters>(Samples + "Expressions Menu/DefaultExpressionParameters.asset");
            // The build removes the component before reading the real parameters.
            used = parameters ? parameters.CalcTotalCost() : 0;
            count = parameters ? parameters.parameters.Count(p => !string.IsNullOrWhiteSpace(p?.name)) : 0;
            var layers = avatar.baseAnimationLayers ?? Array.Empty<VRCAvatarDescriptor.CustomAnimLayer>();
            var layer = layers.FirstOrDefault(l => l.type == VRCAvatarDescriptor.AnimLayerType.FX);
            fx = avatar.customizeAnimationLayers && !layer.isDefault ? layer.animatorController :
                AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(Samples + "Animation/Controllers/vrc_AvatarV3FaceLayer.controller");

            var animated = new HashSet<(string, string)>();
            var controllers = layers.Concat(avatar.specialAnimationLayers ?? Array.Empty<VRCAvatarDescriptor.CustomAnimLayer>())
                .Where(l => avatar.customizeAnimationLayers && !l.isDefault)
                .Select(l => l.animatorController).Append(fx).Where(c => c).Distinct();
            foreach (var clip in controllers.SelectMany(c => c.animationClips).Where(c => c).Distinct())
                foreach (var b in AnimationUtility.GetCurveBindings(clip))
                    if (b.type == typeof(SkinnedMeshRenderer) && b.propertyName.StartsWith("blendShape.", StringComparison.Ordinal))
                        animated.Add((b.path, b.propertyName.Substring("blendShape.".Length)));

            var eyes = avatar.customEyeLookSettings;
            foreach (var renderer in avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = renderer.sharedMesh;
                if (!mesh || mesh.blendShapeCount == 0) continue;
                string path = AnimationUtility.CalculateTransformPath(renderer.transform, avatar.transform);
                var target = path.Length == 0 ? avatar.transform : avatar.transform.Find(path);
                bool ambiguous = target != renderer.transform || target.GetComponents<SkinnedMeshRenderer>().Length != 1;
                for (int i = 0; i < mesh.blendShapeCount; i++)
                {
                    string name = mesh.GetBlendShapeName(i);
                    if (IsSeparator(mesh, i, name)) continue;
                    float weight = renderer.GetBlendShapeWeight(i);
                    bool lip = avatar.VisemeSkinnedMesh == renderer &&
                        (avatar.MouthOpenBlendShapeName == name || avatar.VisemeBlendShapes?.Contains(name) == true);
                    bool blink = avatar.enableEyeLook && eyes.eyelidsSkinnedMesh == renderer &&
                        eyes.eyelidsBlendshapes?.Contains(i) == true;
                    keys.Add(new Key {
                        id = new Selection { renderer = renderer, key = name }, path = path, initial = weight / 100f,
                        reserved = ambiguous || lip || blink || animated.Contains((path, name)) ||
                            !(weight >= 0 && weight <= 100) || string.IsNullOrWhiteSpace(name)
                    });
                }
            }
        }
    }
}
#endif
