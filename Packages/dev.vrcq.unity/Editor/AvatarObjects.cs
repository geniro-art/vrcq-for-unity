#if UNITY_EDITOR_WIN
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace VRCQ.Editor
{
    // The objects of an avatar that can be turned on and off, parents first.
    // Works on the authoring avatar and on the processed copy.
    internal sealed class AvatarObjects
    {
        internal sealed class Item
        {
            internal GameObject target;
            // The closest parent in the list.
            internal Item parent;
            internal string path, place;
            internal int depth;
            internal bool reserved;
            internal bool Active => target.activeSelf;
            internal string Parameter(bool global) => "VRCQ_OB_" + (global ? "G_" : "L_") + Hash128.Compute(path).ToString().Substring(0, 16);
        }

        internal readonly List<Item> items = new List<Item>();

        internal AvatarObjects(VRCAvatarDescriptor avatar)
        {
            var root = avatar.transform;
            // Turning off a humanoid bone, or what holds the skeleton, breaks the body.
            var body = new HashSet<Transform>();
            var animator = avatar.GetComponent<Animator>();
            if (animator && animator.avatar && animator.isHuman)
                for (var bone = HumanBodyBones.Hips; bone < HumanBodyBones.LastBone; bone++)
                    for (var t = animator.GetBoneTransform(bone); t && t != root; t = t.parent) body.Add(t);
            var animated = Animated(avatar);

            // Bones without any component have nothing to turn off.
            var useful = new HashSet<Transform>();
            foreach (var component in avatar.GetComponentsInChildren<Component>(true))
                if (component && !(component is Transform))
                    for (var t = component.transform; t && t != root && useful.Add(t); t = t.parent) { }

            void Visit(Transform parent, Item above, int depth)
            {
                foreach (Transform child in parent)
                {
                    // The SDK removes these from the build.
                    if (!useful.Contains(child) || child.CompareTag("EditorOnly")) continue;
                    if (body.Contains(child)) { Visit(child, above, depth); continue; }
                    string path = AnimationUtility.CalculateTransformPath(child, root);
                    var item = new Item {
                        target = child.gameObject, parent = above, path = path, depth = depth,
                        // Names the bone, since bones have no line of their own.
                        place = body.Contains(parent) ? parent.name : "",
                        // Two objects of the same path cannot be told apart.
                        reserved = root.Find(path) != child || animated.Contains(path)
                    };
                    items.Add(item);
                    Visit(child, item, depth + 1);
                }
            }
            Visit(root, null, 0);
        }

        // Paths whose state an animation already sets.
        private static HashSet<string> Animated(VRCAvatarDescriptor avatar)
        {
            var found = new HashSet<string>();
            void Add(RuntimeAnimatorController controller, string prefix)
            {
                foreach (var clip in controller.animationClips.Where(c => c).Distinct())
                    foreach (var b in AnimationUtility.GetCurveBindings(clip))
                        if (b.type == typeof(GameObject) && b.propertyName == "m_IsActive")
                            found.Add(prefix.Length == 0 ? b.path : b.path.Length == 0 ? prefix : prefix + "/" + b.path);
            }
            if (avatar.customizeAnimationLayers)
                foreach (var layer in (avatar.baseAnimationLayers ?? Array.Empty<VRCAvatarDescriptor.CustomAnimLayer>())
                    .Concat(avatar.specialAnimationLayers ?? Array.Empty<VRCAvatarDescriptor.CustomAnimLayer>()))
                    if (!layer.isDefault && layer.animatorController) Add(layer.animatorController, "");
            foreach (var animator in avatar.GetComponentsInChildren<Animator>(true))
                if (animator.runtimeAnimatorController)
                    Add(animator.runtimeAnimatorController, AnimationUtility.CalculateTransformPath(animator.transform, avatar.transform));
            return found;
        }
    }
}
#endif
