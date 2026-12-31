#if UNITY_EDITOR_WIN
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using nadena.dev.ndmf;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace VRCQ.Editor
{
    // Turns objects on and off like an MA Object Toggle: an FX layer animates
    // the active state of each. VRCQ shows them as switches in folders that
    // follow the hierarchy.
    internal static class ObjectBuild
    {
        private static string Label(AvatarObjects.Item item) =>
            item.place.Length == 0 ? item.target.name : $"{item.target.name} ({item.place})";

        internal static Action<JObject> Install(BuildContext context, VRCAvatarDescriptor avatar,
            HashSet<GameObject> local, HashSet<GameObject> global)
        {
            var model = new AvatarObjects(avatar);
            var selected = new[] { true, false }.SelectMany(sync => model.items
                .Where(i => !i.reserved && (sync ? global : local).Contains(i.target)).Select(item => (sync, item))).ToArray();
            int skipped = local.Count + global.Count - selected.Length;
            if (skipped > 0)
                Debug.LogWarning($"[VRCQ] Skipped {skipped} missing or animated objects after avatar processing.", avatar);
            if (selected.Length == 0) return null;
            ShapeBuild.AddControls(context, avatar, "Runtime Object", "VRCQ_OB_One", selected.Select(s => new ShapeBuild.Control {
                sync = s.sync, name = s.item.Parameter(s.sync), initial = s.item.Active ? 1 : 0, on = 1,
                type = VRCExpressionParameters.ValueType.Bool,
                binding = EditorCurveBinding.FloatCurve(s.item.path, typeof(GameObject), "m_IsActive")
            }).ToArray());

            return menu => {
                var bools = new HashSet<string>(avatar.expressionParameters.parameters
                    .Where(p => p != null && p.valueType == VRCExpressionParameters.ValueType.Bool).Select(p => p.name));
                var menus = (JArray)menu["menus"];
                if (menus.Count == 0) menus.Add(new JArray());
                foreach (var group in selected.GroupBy(s => s.sync, s => s.item).OrderBy(g => g.Key))
                {
                    var chosen = group.ToHashSet();
                    var children = group.ToLookup(item => {
                        var parent = item.parent;
                        while (parent != null && !chosen.Contains(parent)) parent = parent.parent;
                        return parent;
                    });
                    void Fill(JArray rows, AvatarObjects.Item parent)
                    {
                        foreach (var item in children[parent])
                        {
                            string name = item.Parameter(group.Key);
                            if (!bools.Contains(name))
                                throw new InvalidOperationException($"Missing Runtime Object Bool after avatar processing: {name}");
                            menu["types"][name] = "Bool";
                            rows.Add(new JObject { ["label"] = Label(item), ["kind"] = "Toggle", ["parameter"] = name, ["value"] = 1 });
                        }
                        // VRCQ finds the children of a switch by its label.
                        foreach (var item in children[parent].Where(children.Contains))
                            Fill(ShapeBuild.Folder(menus, rows, Label(item)), item);
                    }
                    Fill(ShapeBuild.Folder(menus, (JArray)menus[0], ShapeBuild.Title("Runtime Object", group.Key)), null);
                }
            };
        }
    }
}
#endif
