#if UNITY_EDITOR_WIN
using System;
using System.Collections.Generic;
using System.Globalization;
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

        // Names a control without its place, because build plugins may move it to
        // another page of the menu.
        internal static string Key(VRCExpressionsMenu.Control control) => string.Join("\n",
            new[] { control.type.ToString(), control.name ?? "", control.parameter?.name ?? "", control.value.ToString("R", CultureInfo.InvariantCulture) }
                .Concat(control.subParameters?.Select(p => p?.name ?? "") ?? new string[0]));

        internal static JObject Capture(VRCAvatarDescriptor avatar, ExpressionIcons icons,
            bool include = true, HashSet<string> hidden = null)
        {
            var export = new ExpressionExport();
            var menus = new JArray();
            var types = new JObject();
            var result = new JObject
            {
                ["version"] = 1, ["menus"] = menus, ["types"] = types, ["icons"] = icons.Table
            };
            var root = avatar.expressionsMenu;
            if (!include || !avatar.customExpressions || root == null || root.controls == null || root.controls.Count == 0)
                return result;
            var parameters = avatar.expressionParameters;
            if (parameters != null && parameters.parameters != null)
                foreach (var parameter in parameters.parameters)
                    if (parameter != null && !string.IsNullOrWhiteSpace(parameter.name))
                        types[parameter.name] = parameter.valueType.ToString();

            int count = 0;
            // For each menu: the one that first leads to it, whether it keeps a
            // control that does something, and whether one was left out.
            var parents = new List<int> { -1 };
            var used = new List<bool>();
            var cut = new List<bool>();
            export.Index(root);
            for (int i = 0; i < export.pending.Count; i++)
            {
                var controls = new JArray();
                menus.Add(controls);
                used.Add(false);
                cut.Add(false);
                var menu = export.pending[i];
                if (menu.controls == null) continue;
                foreach (var control in menu.controls)
                {
                    if (control == null) continue;
                    if (++count > 4096) throw new InvalidDataException("Too many expression controls.");
                    bool folder = control.type == VRCExpressionsMenu.Control.ControlType.SubMenu && control.subMenu != null;
                    if (!folder && hidden != null && hidden.Contains(Key(control))) { cut[i] = true; continue; }
                    string label = control.name ?? "";
                    var item = new JObject { ["label"] = label, ["kind"] = control.type.ToString() };
                    if (!string.IsNullOrWhiteSpace(control.parameter?.name))
                    {
                        item["parameter"] = control.parameter.name;
                        item["value"] = control.value;
                    }
                    if (folder)
                    {
                        item["menu"] = export.Index(control.subMenu);
                        if (export.pending.Count > parents.Count) parents.Add(i);
                    }
                    else if (Parameters(control).Any()) used[i] = true;
                    if (control.subParameters != null && control.subParameters.Length > 0)
                        item["axes"] = new JArray(control.subParameters.Select(p => p?.name ?? ""));
                    if (control.labels != null && control.labels.Length > 0)
                        item["labels"] = new JArray(control.labels.Select(p => p.name ?? ""));
                    if (control.icon != null) icons.Add(control.icon, item);
                    controls.Add(item);
                }
            }
            if (!cut.Contains(true)) return result;
            // Folders with nothing left go too. Children come after their parent.
            for (int i = menus.Count - 1; i > 0; i--)
            {
                if (used[i]) used[parents[i]] = true;
                if (cut[i]) cut[parents[i]] = true;
            }
            foreach (JArray controls in menus)
                foreach (var item in controls.Where(c => c["menu"] != null && !used[(int)c["menu"]] && cut[(int)c["menu"]]).ToArray())
                    item.Remove();
            if (!used[0]) menus.Clear();
            return result;
        }

        internal static IEnumerable<string> Parameters(VRCExpressionsMenu.Control control) =>
            new[] { control.parameter?.name }.Concat(control.subParameters?.Select(p => p?.name) ?? new string[0])
                .Where(n => !string.IsNullOrWhiteSpace(n)).Distinct();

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
