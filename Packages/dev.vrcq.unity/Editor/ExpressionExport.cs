#if UNITY_EDITOR_WIN
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace VRCQ.Editor
{
    // Keep menu identity and order. Two folders may share a submenu, and a
    // navigation button can lead back to an ancestor.
    internal sealed class ExpressionExport
    {
        private const int Limit = 8 * 1024 * 1024;
        private readonly List<VRCExpressionsMenu> pending = new List<VRCExpressionsMenu>();
        private readonly Dictionary<VRCExpressionsMenu, int> ids = new Dictionary<VRCExpressionsMenu, int>();

        private int Index(VRCExpressionsMenu menu)
        {
            if (ids.TryGetValue(menu, out int id)) return id;
            if (pending.Count >= 1024) throw new InvalidDataException("Too many expression menus.");
            ids.Add(menu, pending.Count);
            pending.Add(menu);
            return pending.Count - 1;
        }

        internal static JObject Capture(VRCAvatarDescriptor avatar, ExpressionIcons icons)
        {
            var export = new ExpressionExport();
            var menus = new JArray();
            var types = new JObject();
            var result = new JObject
            {
                ["version"] = 1, ["menus"] = menus, ["types"] = types, ["icons"] = icons.Table
            };
            var root = avatar.expressionsMenu;
            if (!avatar.customExpressions || root == null || root.controls == null || root.controls.Count == 0)
                return result;
            var parameters = avatar.expressionParameters;
            if (parameters != null && parameters.parameters != null)
                foreach (var parameter in parameters.parameters)
                    if (parameter != null && !string.IsNullOrWhiteSpace(parameter.name))
                        types[parameter.name] = parameter.valueType.ToString();

            int count = 0;
            export.Index(root);
            for (int i = 0; i < export.pending.Count; i++)
            {
                var controls = new JArray();
                menus.Add(controls);
                var menu = export.pending[i];
                if (menu.controls == null) continue;
                foreach (var control in menu.controls)
                {
                    if (control == null) continue;
                    if (++count > 4096) throw new InvalidDataException("Too many expression controls.");
                    string label = control.name ?? "";
                    var item = new JObject { ["label"] = label, ["kind"] = control.type.ToString() };
                    if (!string.IsNullOrWhiteSpace(control.parameter?.name))
                    {
                        item["parameter"] = control.parameter.name;
                        item["value"] = control.value;
                    }
                    if (control.type == VRCExpressionsMenu.Control.ControlType.SubMenu && control.subMenu != null)
                        item["menu"] = export.Index(control.subMenu);
                    if (control.subParameters != null && control.subParameters.Length > 0)
                        item["axes"] = new JArray(control.subParameters.Select(p => p?.name ?? ""));
                    if (control.labels != null && control.labels.Length > 0)
                        item["labels"] = new JArray(control.labels.Select(p => p.name ?? ""));
                    if (control.icon != null) icons.Add(control.icon, item);
                    controls.Add(item);
                }
            }
            return result;
        }

        // The caller has checked the final blueprint ID against the build snapshot.
        internal static void Save(string root, string avatar, JObject menu)
        {
            if (!VRCQBundle.ValidId(avatar)) throw new InvalidDataException("Invalid avatar ID.");
            string directory = Path.Combine(root, "Expressions");
            string path = Path.Combine(directory, avatar + ".json");
            bool replace = File.Exists(path);
            if (replace)
            {
                if (new FileInfo(path).Length > Limit) throw new InvalidDataException("Existing menu is too large.");
                var old = JObject.Parse(File.ReadAllText(path));
                if ((int?)old["version"] != 1 || (string)old["avatar"] != avatar || !(old["menus"] is JArray))
                    throw new InvalidDataException("Existing file is not this avatar's expression menu.");
            }
            if (!menu["menus"].HasValues)
            {
                if (replace) File.Delete(path);
                return;
            }
            menu["avatar"] = avatar;
            var bytes = Encoding.UTF8.GetBytes(menu.ToString(Formatting.None));
            if (bytes.Length > Limit) throw new InvalidDataException("Expression data exceeds 8 MiB.");
            Directory.CreateDirectory(directory);
            string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(tmp, bytes);
                if (replace) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
    }
}
#endif
