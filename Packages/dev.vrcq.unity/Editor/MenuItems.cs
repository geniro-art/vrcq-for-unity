#if UNITY_EDITOR_WIN
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using Kind = VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu.Control.ControlType;

namespace VRCQ.Editor
{
    // The controls of the avatar's Expression Menu before build plugins, in the order of the menu.
    internal sealed class MenuItems
    {
        internal sealed class Item
        {
            // The closest folder, or null at the top.
            internal Item parent;
            internal int depth;
            internal string label, kind, parameter;
            // Null for a folder.
            internal string key;
            internal Texture2D icon;
        }

        internal readonly List<Item> items = new List<Item>();
        private readonly HashSet<VRCExpressionsMenu> seen = new HashSet<VRCExpressionsMenu>();

        internal MenuItems(VRCAvatarDescriptor avatar)
        {
            if (!avatar.customExpressions || !avatar.expressionsMenu) return;
            Add(avatar.expressionsMenu, null);
        }

        // Two folders may share a menu, and one can lead back to its parent. List each once.
        private void Add(VRCExpressionsMenu menu, Item parent)
        {
            if (!seen.Add(menu) || menu.controls == null) return;
            int depth = parent == null ? 0 : parent.depth + 1;
            foreach (var control in menu.controls)
            {
                if (control == null) continue;
                if (control.type == Kind.SubMenu)
                {
                    if (!control.subMenu || seen.Contains(control.subMenu)) continue;
                    var folder = new Item { parent = parent, depth = depth, label = control.name ?? "", kind = "", parameter = "", icon = control.icon };
                    items.Add(folder);
                    Add(control.subMenu, folder);
                    if (items[items.Count - 1] == folder) items.Remove(folder);
                    continue;
                }
                var names = ExpressionExport.Parameters(control).ToArray();
                if (names.Length > 0)
                    items.Add(new Item {
                        parent = parent, depth = depth, label = control.name ?? "", kind = Name(control.type), icon = control.icon,
                        parameter = string.Join("\n", names), key = ExpressionExport.Key(control)
                    });
            }
        }

        // The controls in a folder and its folders.
        internal IEnumerable<Item> In(Item folder)
        {
            for (int i = items.IndexOf(folder) + 1; i < items.Count && items[i].depth > folder.depth; i++)
                if (items[i].key != null) yield return items[i];
        }

        private static string Name(Kind kind) => kind switch
        {
            Kind.Button => VRCQWindow.T("Button", "ボタン"),
            Kind.Toggle => VRCQWindow.T("Toggle", "切り替え"),
            Kind.RadialPuppet => VRCQWindow.T("Slider", "スライダー"),
            _ => VRCQWindow.T("Stick", "スティック")
        };
    }
}
#endif
