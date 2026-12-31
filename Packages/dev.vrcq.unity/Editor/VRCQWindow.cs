#if UNITY_EDITOR_WIN
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using KeyId = VRCQ.VRCQShapeKeys.Selection;

namespace VRCQ.Editor
{
    [CustomEditor(typeof(VRCQShapeKeys))]
    internal sealed class ShapeInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var config = (VRCQShapeKeys)target;
            var avatar = config.GetComponent<VRCAvatarDescriptor>();
            if (!avatar)
            {
                EditorGUILayout.HelpBox("Place Runtime ShapeKey on the avatar root.", MessageType.Warning);
                return;
            }
            EditorGUILayout.LabelField("Local", config.local ? "On" : "Off");
            EditorGUILayout.LabelField("Global", config.global ? "On" : "Off");
            if (GUILayout.Button("VRCQ…")) VRCQWindow.Open(avatar, VRCQWindow.ShapePage);
        }
    }

    // Every feature of the package in one dockable panel.
    internal sealed class VRCQWindow : EditorWindow
    {
        [SerializeField] private VRCAvatarDescriptor avatar;
        [SerializeField] private int page = OverviewPage;
        [SerializeField] private Listing localList = new Listing(), globalList = new Listing(), menuList = new Listing(),
            localObjects = new Listing(), globalObjects = new Listing();

        [SerializeField] private PosePanel posePanel = new PosePanel();
        private ShapeKeys model;
        private MenuItems menu;
        private AvatarObjects objects;
        private VRCQShapeKeys config;
        internal const int ShapePage = 0, PosePage = 1, ObjectPage = 2, ExpressionPage = 3, OverviewPage = 4;
        private const float Line = 20;
        // Width of a Local or Global card. 0 when the window is too narrow for two columns.
        private static float column;

        // What one shape key card shows. Local and Global search and scroll on their own.
        [Serializable]
        private sealed class Listing
        {
            [NonSerialized] public string search = "";
            public bool showProtected;
            public Vector2 scroll;
            [NonSerialized] public int first, last;
        }

        private static readonly Color Blue = new Color(.42f, .52f, .60f), Sand = new Color(.58f, .52f, .40f),
            Red = new Color(.66f, .33f, .33f), Track = new Color(0, 0, 0, .18f);
        internal static readonly Color Rim = new Color(0, 0, 0, .35f);
        internal static string T(string en, string ja) => Application.systemLanguage == SystemLanguage.Japanese ? ja : en;

        [MenuItem("Geniro/VRCQ", false, 1)]
        private static void ShowWindow()
        {
            var selected = Selection.activeGameObject;
            var target = selected ? selected.GetComponentInParent<VRCAvatarDescriptor>(true) : null;
            Open(target ? target : FindObjectsOfType<VRCAvatarDescriptor>(true).FirstOrDefault(d => d.gameObject.activeInHierarchy));
        }

        internal static void Open(VRCAvatarDescriptor target, int page = -1)
        {
            var window = GetWindow<VRCQWindow>();
            window.avatar = target;
            if (page >= 0) window.page = page;
            window.Invalidate();
            window.Show();
        }

        private void OnEnable()
        {
            titleContent = new GUIContent("Geniro • VRCQ");
            minSize = new Vector2(440, 480);
            EditorApplication.hierarchyChanged += Invalidate;
            EditorApplication.projectChanged += Invalidate;
            Undo.undoRedoPerformed += Invalidate;
        }

        private void OnDisable()
        {
            EditorApplication.hierarchyChanged -= Invalidate;
            EditorApplication.projectChanged -= Invalidate;
            Undo.undoRedoPerformed -= Invalidate;
        }

        private void OnFocus() => Invalidate();
        private void Invalidate() { model = null; menu = null; objects = null; Repaint(); }

        private void Edit(Action<VRCQShapeKeys> change)
        {
            if (!config) config = Undo.AddComponent<VRCQShapeKeys>(avatar.gameObject);
            Undo.RecordObject(config, "VRCQ Runtime ShapeKey");
            if (!config.separate)
            {
                // Keep what an older selection did.
                config.localKeys = Local(config).ToList();
                config.separate = true;
            }
            // A disabled component keeps its old settings.
            if (!config.enabled) config.local = config.global = false;
            config.enabled = true;
            change(config);
            PrefabUtility.RecordPrefabInstancePropertyModifications(config);
            EditorUtility.SetDirty(config);
            Repaint();
        }

        private static HashSet<KeyId> Local(VRCQShapeKeys config)
        {
            var keys = config.localKeys.ToHashSet();
            if (!config.separate && config.global) keys.ExceptWith(config.globalKeys);
            return keys;
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(4);
            // One line for the avatar and its budget. The budget needs an avatar, so it fills its space later.
            var line = GUILayoutUtility.GetRect(1, 18, GUILayout.ExpandWidth(true));
            line = new Rect(line.x + 4, line.y, line.width - 6, line.height);
            string title = T("Avatar", "アバター");
            float caption = EditorStyles.label.CalcSize(new GUIContent(title)).x + 4;
            // A narrow window has no room for the bars, only for the numbers.
            bool narrow = position.width < 600;
            float half = Mathf.Floor(narrow ? Mathf.Max(80, line.width - caption - 230) : (line.width - caption) * .3f);
            GUI.Label(new Rect(line.x, line.y, caption, line.height), title);
            var next = (VRCAvatarDescriptor)EditorGUI.ObjectField(new Rect(line.x + caption, line.y, half, line.height),
                avatar, typeof(VRCAvatarDescriptor), true);
            if (next != avatar) { avatar = next; Invalidate(); localList = new Listing(); globalList = new Listing(); menuList = new Listing(); localObjects = new Listing(); globalObjects = new Listing(); }
            if (!avatar || !avatar.gameObject.scene.IsValid())
            {
                EditorGUILayout.HelpBox(T("Choose a scene avatar.", "シーン上のアバターを選択してください。"), MessageType.Info);
                return;
            }
            model ??= new ShapeKeys(avatar);
            config = avatar.GetComponent<VRCQShapeKeys>();
            var local = config ? Local(config) : new HashSet<KeyId>();
            var global = config ? config.globalKeys.ToHashSet() : new HashSet<KeyId>();
            bool sync = config && config.enabled && config.global;
            int synced = sync ? model.keys.Count(k => !k.reserved && global.Contains(k.id)) : 0;
            int own = config && config.enabled && config.local
                ? model.keys.Count(k => !k.reserved && local.Contains(k.id)) : 0;
            objects ??= new AvatarObjects(avatar);
            var switches = avatar.GetComponent<VRCQObjects>();
            int Switched(bool shared) => !switches || !switches.enabled || !(shared ? switches.global : switches.local) ? 0
                : objects.items.Count(i => !i.reserved && (shared ? switches.globalObjects : switches.localObjects).Contains(i.target));
            int ownObjects = Switched(false), syncedObjects = Switched(true);
            const int limit = VRCExpressionParameters.MAX_PARAMETER_COST;
            int setting = config ? config.size : ShapeSync.Auto, fixedBits = model.used + syncedObjects;
            var share = PosePanel.Humanoid(avatar) ? PoseSync.From(avatar.GetComponent<VRCQPose>()) : null;
            var plan = ShapeSync.Plan(synced, setting, share, limit - fixedBits);
            share = plan.pose;
            int shapes = ShapeSync.Bits(synced, plan.size), pose = share?.Bits ?? 0;
            int added = shapes + syncedObjects + pose, bits = model.used + added;
            // What is left of an automatic size when something else needs the space.
            int leastShapes = ShapeSync.Least(synced, setting);
            int leastPose = PosePanel.Humanoid(avatar) ? PoseSync.From(avatar.GetComponent<VRCQPose>())?.Choices().Min(p => p.Bits) ?? 0 : 0;
            int total = model.count + own + synced + ownObjects + syncedObjects;
            if (synced > 0 && plan.size != ShapeSync.Direct) total += plan.size;
            var seen = PoseScope.Wearer(avatar.GetComponent<VRCQPose>());
            if (PosePanel.Humanoid(avatar) && seen.Any) total += PoseBuild.Added(seen, share).Count;
            // Both limits of VRChat. Only Global uses synced bits.
            float meter = Mathf.Floor((line.width - caption - half) / 2) - 8, at = line.x + caption + half + 8;
            ParameterBar(new Rect(at, line.y + 1, meter, 16), "bit", added, model.used, VRCExpressionParameters.MAX_PARAMETER_COST,
                T("Synced bits of the whole avatar. Only Global uses them. An estimate: the build checks again.",
                    "アバター全体の同期ビット数です。Global だけが使います。概算で、ビルド時に再確認します。"), !narrow);
            ParameterBar(new Rect(at + meter + 8, line.y + 1, meter, 16), "param", total - model.count, model.count, ShapeKeys.MaxParameters,
                T("Parameters of the whole avatar, Global ones included. Local ones use no synced bits. An estimate: the build adds a few more and checks again.",
                    "アバター全体のパラメーター数です。Global の分も含みます。Local は同期ビットを使いません。概算で、ビルド時に少し増え、上限を再確認します。"), !narrow);
            if (bits > VRCExpressionParameters.MAX_PARAMETER_COST || total > ShapeKeys.MaxParameters)
                EditorGUILayout.HelpBox(T("Over budget. Reduce the selection before building.", "上限を超えています。ビルド前に選択数を減らしてください。"), MessageType.Error);
            EditorGUILayout.Space(4);
            Tabs();
            column = position.width >= 560 ? Mathf.Floor((position.width - 10) / 2) : 0;
            if (page == OverviewPage) Overview(own, synced, ownObjects, syncedObjects);
            else if (page == ShapePage) Shapes(local, global, synced, plan.size, fixedBits + leastPose);
            else if (page == PosePage) posePanel.Draw(avatar, bits - pose, fixedBits + leastShapes);
            else if (page == ObjectPage) Objects(switches, fixedBits + leastShapes + leastPose);
            else Expressions();
            EditorGUILayout.Space(2);
        }

        // One page per feature.
        private void Tabs()
        {
            var tabs = new (int page, Icons.Name icon, string name, string note)[] {
                (OverviewPage, Icons.Name.Overview, "Overview", T("Turn everything on and off in one place", "すべての機能をまとめてオン・オフする")),
                (ShapePage, Icons.Name.Shape, "Runtime ShapeKey", T("Move shape keys that are not in the menu", "メニューにないシェイプキーを動かす")),
                (PosePage, Icons.Name.Pose, "Runtime Pose", T("Pose the body and the fingers", "体と指のポーズを動かす")),
                (ObjectPage, Icons.Name.Object, "Runtime Object", T("Turn objects on and off", "オブジェクトをオン・オフする")),
                (ExpressionPage, Icons.Name.Expression, "Expression Menu", T("Controls of the Expression Menu", "Expression Menu の操作"))
            };
            var row = GUILayoutUtility.GetRect(1, 26, GUILayout.ExpandWidth(true));
            const float symbol = 20;
            float[] Widths(string[] texts) => texts.Select(n => EditorStyles.boldLabel.CalcSize(new GUIContent(n)).x + symbol).ToArray();
            var names = tabs.Select(tab => tab.name).ToArray();
            var widths = Widths(names);
            // A narrow window has the short names of the pages in VRCQ.
            if (widths.Sum() > row.width)
            {
                names = names.Select(n => n.Replace("Runtime ", "").Replace(" Menu", "")).ToArray();
                widths = Widths(names);
            }
            float spare = (row.width - widths.Sum()) / names.Length, x = row.x;
            for (int i = 0; i < names.Length; i++)
            {
                var tab = new Rect(x, row.y, widths[i] + spare, row.height);
                x = tab.xMax;
                bool on = page == tabs[i].page, hover = tab.Contains(Event.current.mousePosition);
                var style = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter };
                style.padding.left += (int)symbol;
                if (!on && !hover) style.normal.textColor = EditorStyles.centeredGreyMiniLabel.normal.textColor;
                EditorGUIUtility.AddCursorRect(tab, MouseCursor.Link);
                if (GUI.Button(tab, new GUIContent(names[i], tabs[i].note), style) && !on)
                {
                    Go(tabs[i].page);
                }
                if (Event.current.type != EventType.Repaint) continue;
                Icons.Draw(tabs[i].icon, new Rect(Mathf.Round(tab.x + spare / 2) + 1, tab.y + 5, 16, 16), style.normal.textColor);
                EditorGUI.DrawRect(new Rect(tab.x, tab.yMax - 1, tab.width, 1), Rim);
                if (on) EditorGUI.DrawRect(new Rect(tab.x, tab.yMax - 2, tab.width, 2), Blue);
            }
            EditorGUILayout.Space(4);
        }

        private void Go(int next)
        {
            page = next;
            GUI.FocusControl(null);
            Repaint();
            GUIUtility.ExitGUI();
        }

        // Local and Global of every feature, and all of them at once. The counts are
        // what is chosen on each page and turned on.
        private void Overview(int ownKeys, int syncedKeys, int ownObjects, int syncedObjects)
        {
            using var locked = new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling);
            using var card = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            var switches = avatar.GetComponent<VRCQObjects>();
            var pose = avatar.GetComponent<VRCQPose>();
            var menuSetting = avatar.GetComponent<VRCQExpressions>();
            bool human = PosePanel.Humanoid(avatar);
            var rows = new (int page, Icons.Name icon, string name, bool ready, bool local, bool global, bool own, bool shared, Action<bool, bool> turn)[] {
                (ShapePage, Icons.Name.Shape, "Runtime ShapeKey", true,
                    config && config.enabled && config.local, config && config.enabled && config.global,
                    ownKeys > 0, syncedKeys > 0, TurnShapes),
                (PosePage, Icons.Name.Pose, "Runtime Pose", human,
                    human && pose && pose.enabled && pose.local, human && pose && pose.enabled && pose.global,
                    PoseScope.Local(pose).Any, PoseScope.Global(pose).Any, (sync, on) => PosePanel.Turn(avatar, sync, on)),
                (ObjectPage, Icons.Name.Object, "Runtime Object", true,
                    switches && switches.enabled && switches.local, switches && switches.enabled && switches.global,
                    ownObjects > 0, syncedObjects > 0, TurnObjects)
            };
            const float cell = 84;
            Rect Column(Rect row, int n) => new Rect(row.xMax - (2 - n) * cell, row.y, cell, row.height);
            Rect Middle(Rect area) => new Rect(area.center.x - 10, area.center.y - 10, 20, 20);
            Rect Next(float height) => GUILayoutUtility.GetRect(1, height, GUILayout.ExpandWidth(true));

            var titles = Next(24);
            for (int n = 0; n < 2; n++)
            {
                var place = Column(titles, n);
                string title = n == 0 ? "Local" : "Global";
                float width = EditorStyles.boldLabel.CalcSize(new GUIContent(title)).x;
                GUI.Label(new Rect(place.center.x - width / 2, place.y + 2, width, 20), title, EditorStyles.boldLabel);
                Info(new Rect(place.center.x + width / 2, place.y + 2, 20, 20), n == 0
                    ? T("Only you see it.", "自分にだけ見えます。")
                    : T("Others see it too. Uses synced bits.", "他の人にも見えます。同期ビットを使います。"));
            }
            var all = Next(30);
            GUI.Label(new Rect(all.x + 6, all.y, all.width - 2 * cell, all.height), T("Everything", "すべて"),
                new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleLeft });
            for (int n = 0; n < 2; n++)
            {
                bool sync = n == 1;
                var free = rows.Where(row => row.ready).ToArray();
                int on = free.Count(row => sync ? row.global : row.local);
                string tip = (sync ? "Global: " : "Local: ") + (on == free.Length ? T("turn all off", "すべてオフにする") : T("turn all on", "すべてオンにする"));
                if (Check(Middle(Column(all, n)), on > 0, tip, on > 0 && on < free.Length) == on > 0) continue;
                // One step to undo.
                Undo.IncrementCurrentGroup();
                int group = Undo.GetCurrentGroup();
                foreach (var row in free) if ((sync ? row.global : row.local) != on < free.Length) row.turn(sync, on < free.Length);
                Undo.SetCurrentGroupName("VRCQ " + (sync ? "Global" : "Local"));
                Undo.CollapseUndoOperations(group);
                Repaint();
            }

            // The name leads to the page of the feature.
            Rect Feature(int target, Icons.Name icon, string name, string warning)
            {
                var row = Next(32);
                if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(new Rect(row.x, row.y, row.width, 1), Rim);
                var style = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleLeft };
                var link = new Rect(row.x + 6, row.y + 1, 26 + style.CalcSize(new GUIContent(name)).x, row.height - 1);
                bool hover = link.Contains(Event.current.mousePosition);
                EditorGUIUtility.AddCursorRect(link, MouseCursor.Link);
                Icons.Draw(icon, new Rect(link.x, link.y + 6, 18, 18), hover ? EditorStyles.boldLabel.normal.textColor : EditorStyles.label.normal.textColor);
                if (GUI.Button(new Rect(link.x + 26, link.y, link.width - 26, link.height), new GUIContent(name, T("Choose what it covers", "対象を選ぶ")), style)) Go(target);
                var note = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
                note.normal.textColor = Red;
                GUI.Label(new Rect(link.xMax + 8, link.y, Mathf.Max(0, row.xMax - 2 * cell - link.xMax - 8), link.height), new GUIContent(warning, warning), note);
                return row;
            }
            foreach (var row in rows)
            {
                // Something that is on does nothing until its page has a choice.
                string empty = string.Join(" / ", new[] { row.local && !row.own ? "Local" : null, row.global && !row.shared ? "Global" : null }.Where(n => n != null));
                var line = Feature(row.page, row.icon, row.name, !row.ready ? T("Needs a Humanoid", "Humanoid が必要です")
                    : empty.Length > 0 ? empty + T(": nothing selected", "：未選択") : "");
                using var off = new EditorGUI.DisabledScope(!row.ready);
                if (Check(Middle(Column(line, 0)), row.local, row.name + " Local") != row.local) row.turn(false, !row.local);
                if (Check(Middle(Column(line, 1)), row.global, row.name + " Global") != row.global) row.turn(true, !row.global);
            }
            bool include = !menuSetting || menuSetting.include;
            var last = Feature(ExpressionPage, Icons.Name.Expression, "Expression Menu", "");
            // The menu of the avatar is the same for everyone, so it has one switch.
            if (Check(Middle(new Rect(last.xMax - 2 * cell, last.y, 2 * cell, last.height)), include,
                T("Show the menu in VRCQ", "VRCQ にメニューを表示する")) != include) EditMenu(c => c.include = !include);
        }

        private void TurnShapes(bool sync, bool on) => Edit(c => {
            if (sync) c.global = on;
            else {
                c.local = on;
                if (on && !c.initializedLocal)
                {
                    c.localKeys = model.keys.Where(k => !k.reserved).Select(k => k.id).ToList();
                    c.initializedLocal = true;
                }
            }
        });

        private void TurnObjects(bool sync, bool on) => EditObjects(c => {
            if (sync) c.global = on;
            else {
                c.local = on;
                if (on && !c.initializedLocal)
                {
                    c.localObjects = objects.items.Where(i => !i.reserved).Select(i => i.target).ToList();
                    c.initializedLocal = true;
                }
            }
        });

        private void EditObjects(Action<VRCQObjects> change) => EditSetting<VRCQObjects>("VRCQ Runtime Object", c => {
            // A disabled component keeps its old settings.
            if (!c.enabled) c.local = c.global = false;
            c.enabled = true;
            change(c);
        });

        private void EditMenu(Action<VRCQExpressions> change) => EditSetting("VRCQ Expression Menu", change);

        private void EditSetting<Setting>(string name, Action<Setting> change) where Setting : MonoBehaviour
        {
            var setting = avatar.GetComponent<Setting>();
            if (!setting) setting = Undo.AddComponent<Setting>(avatar.gameObject);
            Undo.RecordObject(setting, name);
            change(setting);
            PrefabUtility.RecordPrefabInstancePropertyModifications(setting);
            EditorUtility.SetDirty(setting);
            Repaint();
        }

        private void Shapes(HashSet<KeyId> local, HashSet<KeyId> global, int synced, int size, int bits)
        {
            using var locked = new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling);
            Pair(sync => Card(sync, sync ? globalList : localList, sync ? global : local, synced, size, bits));
        }

        // The rows that every section shares.
        // Local and Global: side by side, or stacked in a narrow window.
        internal static void Pair(Action<bool> card)
        {
            using (column > 0 ? (IDisposable)new EditorGUILayout.HorizontalScope() : new EditorGUILayout.VerticalScope())
                foreach (bool sync in new[] { false, true })
                    using (column > 0 ? new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(column), GUILayout.ExpandHeight(true))
                        : new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.ExpandHeight(true)))
                        card(sync);
        }

        // The first line of a card, with what it does behind the info icon and its
        // search field on the right. True when it was pressed.
        internal static bool Header(bool active, string title, string tip, Action tools = null, string warning = null)
        {
            using var row = new EditorGUILayout.HorizontalScope(GUILayout.Height(Line));
            bool pressed = Check(active, title) != active;
            pressed |= GUILayout.Button(title, EditorStyles.boldLabel, GUILayout.ExpandWidth(false));
            Info(tip);
            if (tools != null) tools();
            else GUILayout.FlexibleSpace();
            if (warning == null) return pressed;
            var style = new GUIStyle(EditorStyles.miniLabel);
            style.normal.textColor = Red;
            GUILayout.Label(warning, style);
            return pressed;
        }

        private static void Info(string tip)
        {
            Info(GUILayoutUtility.GetRect(20, 20, GUILayout.Width(20)), tip);
        }

        internal static void Info(Rect hit, string tip)
        {
            GUI.Label(hit, new GUIContent("", tip));
            if (Event.current.type != EventType.Repaint) return;
            var color = hit.Contains(Event.current.mousePosition) ? EditorStyles.label.normal.textColor : EditorStyles.centeredGreyMiniLabel.normal.textColor;
            using var drawing = new Handles.DrawingScope(color);
            var middle = new Vector3(hit.x + 9, hit.y + 10);
            Handles.DrawWireDisc(middle, Vector3.forward, 6, 1.4f);
            EditorGUI.DrawRect(new Rect(middle.x - .75f, middle.y - 1, 1.5f, 4.5f), color);
            EditorGUI.DrawRect(new Rect(middle.x - .75f, middle.y - 3.5f, 1.5f, 1.5f), color);
        }

        internal static void Note(string text)
        {
            EditorGUILayout.Space(3);
            GUILayout.Label(text, EditorStyles.wordWrappedMiniLabel);
        }

        // The title above some rows. With a total, it has a checkbox for all of them. True when it was pressed.
        internal static bool Group(string label, string info, int n = 0, int total = 0, string tip = "", bool locked = false, int depth = 0)
        {
            using var row = new EditorGUILayout.HorizontalScope(GUILayout.Height(Line));
            if (depth > 0) GUILayout.Space(depth * 14);
            using var disabled = new EditorGUI.DisabledScope(locked);
            bool pressed = false;
            if (total > 0)
            {
                pressed = Check(n > 0, tip, n > 0 && n != total) != n > 0;
                pressed |= GUILayout.Button(new GUIContent(label, tip), EditorStyles.boldLabel, GUILayout.MinWidth(0));
            }
            else GUILayout.Label(label, EditorStyles.boldLabel, GUILayout.MinWidth(0));
            GUILayout.FlexibleSpace();
            GUILayout.Label(info, EditorStyles.miniLabel);
            return pressed;
        }

        // One choice below a group. True when it was pressed. blackTexture leaves room for an icon.
        internal static bool Row(bool on, string label, string info, bool locked = false, bool radio = false, string tip = null, int depth = 0,
            Texture icon = null, bool mixed = false)
        {
            using var row = new EditorGUILayout.HorizontalScope(GUILayout.Height(Line));
            GUILayout.Space(Line + depth * 14);
            using var disabled = new EditorGUI.DisabledScope(locked);
            bool pressed = Check(on, label, mixed, radio) != on;
            if (icon)
            {
                var place = GUILayoutUtility.GetRect(20, 20, GUILayout.Width(20));
                if (icon != Texture2D.blackTexture) GUI.DrawTexture(new Rect(place.x + 1, place.y + 1, 18, 18), icon, ScaleMode.ScaleToFit);
            }
            pressed |= GUILayout.Button(new GUIContent(label, tip ?? label), EditorStyles.label, GUILayout.MinWidth(0));
            GUILayout.FlexibleSpace();
            GUILayout.Label(info, EditorStyles.miniLabel);
            return pressed;
        }

        internal static string Search(string term) => EditorGUILayout.TextField(term, EditorStyles.toolbarSearchField, GUILayout.MinWidth(40));

        private void Card(bool sync, Listing list, HashSet<KeyId> choices, int synced, int size, int bits)
        {
            bool active = config && config.enabled && (sync ? config.global : config.local);
            string tip = sync
                ? T("Visible to others. For a key in both lists, you see its Local value.",
                    "他の人にも見えるキーを選択します。「Local」でも選んだキーは、自分には「Local」の値が見えます。")
                : T("Visible only to you. Keys used by animation or tracking are protected.",
                    "自分にだけ反映されます。既存のアニメーションやトラッキングで使うキーは保護されます。");
            if (Header(active, sync ? "Global" : "Local", tip, () => Filter(list, model.keys.Any(k => k.reserved))))
                TurnShapes(sync, !active);
            var lines = new List<(ShapeKeys.Key[] group, ShapeKeys.Key key)>();
            if (model.keys.Count > 0 && list.search.Length == 0) lines.Add((model.keys.ToArray(), null));
            bool everything = lines.Count > 0;
            foreach (var group in model.keys.Where(k => (list.showProtected || !k.reserved || list.search.Length != 0) &&
                (k.path + "/" + k.id.key).IndexOf(list.search, StringComparison.OrdinalIgnoreCase) >= 0).GroupBy(k => k.path))
            {
                lines.Add((group.ToArray(), null));
                lines.AddRange(group.Select(k => ((ShapeKeys.Key[])null, k)));
            }
            using var off = new EditorGUI.DisabledScope(!active);
            // Whether the size setting leaves room for more keys.
            bool Fits(int more) => bits + ShapeSync.Least(synced + more, config ? config.size : ShapeSync.Auto) <= VRCExpressionParameters.MAX_PARAMETER_COST;
            Lines(list, lines.Count, T("No matching shapes", "該当するキーがありません"), i => Draw(sync, everything && i == 0, lines[i].group, lines[i].key, choices, Fits));
            if (sync) Sharing(choices.Count == 0 ? 0 : synced, size, VRCExpressionParameters.MAX_PARAMETER_COST - bits);
        }

        // How fast the Global keys reach the others, for how many synced bits.
        private void Sharing(int count, int size, int room)
        {
            int setting = config ? config.size : ShapeSync.Auto;
            // Only what fits, and the current one so that it does not vanish.
            var sizes = count == 0 ? new int[0] : ShapeSync.Sizes(count).Where(n => n == size || ShapeSync.Bits(count, n) <= room).ToArray();
            if (Size(setting == ShapeSync.Auto, Array.IndexOf(sizes, size), sizes.Select(n => (ShapeSync.Bits(count, n), ShapeSync.Cycle(count, n))).ToArray()) is int next)
                Edit(c => c.size = next < 0 ? ShapeSync.Auto : sizes[next]);
        }

        // How many synced bits to use, from the slowest to the fastest. Gives
        // the size that was picked, -1 for automatic, or null.
        internal static int? Size(bool auto, int index, (int bits, float seconds)[] sizes)
        {
            int? picked = null;
            EditorGUILayout.Space(3);
            using var row = new EditorGUILayout.HorizontalScope(GUILayout.Height(Line));
            GUILayout.Label(T("Synced size", "同期サイズ"), EditorStyles.boldLabel, GUILayout.ExpandWidth(false));
            Info(T("How soon others see a change. Fewer bits take longer. Automatic uses what everything else leaves free, and gives it back when you add more.",
                "ほかの人に反映されるまでの速さです。ビットを減らすと遅くなります。「自動」は、ほかで使っていない分に合わせて増減します。"));
            GUILayout.Space(4);
            string name = T("Automatic", "自動");
            bool pressed = Check(auto, name) != auto;
            pressed |= GUILayout.Button(name, EditorStyles.label, GUILayout.ExpandWidth(false));
            if (pressed && (!auto || index >= 0)) picked = auto ? index : -1;
            GUILayout.Space(4);
            using (new EditorGUI.DisabledScope(sizes.Length < 2))
            {
                EditorGUI.BeginChangeCheck();
                float at = GUILayout.HorizontalSlider(Mathf.Max(0, index), 0, Mathf.Max(1, sizes.Length - 1),
                    GUILayout.MinWidth(30), GUILayout.ExpandWidth(true), GUILayout.Height(Line));
                // Moving the slider also turns automatic off.
                if (EditorGUI.EndChangeCheck() && Mathf.RoundToInt(at) is int next && (auto || next != index)) picked = next;
            }
            // As wide as the longest one, so that the slider keeps its length.
            var numbers = new GUIStyle(EditorStyles.centeredGreyMiniLabel) { alignment = TextAnchor.MiddleRight };
            string Number(int n) => sizes[n].bits + " bit  " + (sizes[n].seconds == 0 ? T("at once", "即時") : sizes[n].seconds.ToString("0.#") + T(" s", " 秒"));
            float width = sizes.Length == 0 ? 0 : Enumerable.Range(0, sizes.Length).Max(n => numbers.CalcSize(new GUIContent(Number(n))).x);
            GUILayout.Label(index < 0 ? "" : Number(index), numbers, GUILayout.Width(width), GUILayout.Height(Line));
            return picked;
        }

        // The search field of a list, and the switch that also lists what cannot be chosen.
        private void Filter(Listing list, bool hidden = false)
        {
            string term = Search(list.search);
            bool ticked = list.showProtected;
            if (hidden)
            {
                string title = T("Protected", "保護中"), tip = T("Also list what cannot be chosen, because an animation of the avatar moves it already",
                    "アバターのアニメーションなどがすでに動かしていて、選べないものも表示します");
                ticked = Check(ticked, tip);
                if (GUILayout.Button(new GUIContent(title, tip), EditorStyles.miniLabel, GUILayout.ExpandWidth(false))) ticked = !ticked;
            }
            if (term == list.search && ticked == list.showProtected) return;
            list.search = term;
            list.showProtected = ticked;
            list.scroll = Vector2.zero;
            Repaint();
            // The rows below no longer match this event's layout.
            GUIUtility.ExitGUI();
        }

        // Avatars can have over a thousand keys, so draw only the lines in view.
        private void Lines(Listing list, int count, string empty, Action<int> draw)
        {
            // A list scrolls even while its card is off.
            bool enabled = GUI.enabled;
            GUI.enabled = true;
            list.scroll = EditorGUILayout.BeginScrollView(list.scroll, GUILayout.ExpandHeight(true));
            GUI.enabled = enabled;
            if (Event.current.type == EventType.Layout)
            {
                list.first = Mathf.Clamp((int)(list.scroll.y / Line), 0, count);
                list.last = Mathf.Min(count, list.first + Mathf.CeilToInt(position.height / Line) + 1);
            }
            if (count == 0) EditorGUILayout.LabelField(empty, EditorStyles.centeredGreyMiniLabel);
            GUILayout.Space(list.first * Line);
            for (int i = list.first; i < Mathf.Min(list.last, count); i++) draw(i);
            GUILayout.Space(Mathf.Max(0, count - list.last) * Line);
            GUI.enabled = true;
            EditorGUILayout.EndScrollView();
            GUI.enabled = enabled;
        }

        private void Objects(VRCQObjects switches, int bits)
        {
            using var locked = new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling);
            Pair(sync => {
                bool active = switches && switches.enabled && (sync ? switches.global : switches.local);
                var list = sync ? globalObjects : localObjects;
                var free = objects.items.Where(i => !i.reserved).ToArray();
                string tip = sync
                    ? T("Others see these turn on and off too, for 1 synced bit each. For an object in both lists, you see its Local state.",
                        "他の人にも、オン・オフが見えます。1個につき 1 bit 使います。「Local」でも選んだオブジェクトは、自分には「Local」の状態が見えます。")
                    : T("Only you see these turn on and off. Each starts as it is in the scene. Objects that an animation already switches are protected.",
                        "自分にだけ、オン・オフが反映されます。最初は今のシーンの状態です。既存のアニメーションが切り替えるオブジェクトは保護されます。");
                if (Header(active, sync ? "Global" : "Local", tip, () => Filter(list, free.Length < objects.items.Count)))
                    TurnObjects(sync, !active);
                var chosen = (switches ? sync ? switches.globalObjects : switches.localObjects : new List<GameObject>()).ToHashSet();
                void Choose(IEnumerable<AvatarObjects.Item> items, bool add) => EditObjects(c => {
                    foreach (var item in items) if (add) chosen.Add(item.target); else chosen.Remove(item.target);
                    var updated = free.Where(i => chosen.Contains(i.target)).Select(i => i.target).ToList();
                    if (sync) c.globalObjects = updated; else c.localObjects = updated;
                });
                using var off = new EditorGUI.DisabledScope(!active);
                int n = free.Count(i => chosen.Contains(i.target)), room = VRCExpressionParameters.MAX_PARAMETER_COST - bits;
                bool canAdd = !sync || free.Length - n <= room, remove = n > 0 && (!canAdd || n == free.Length);
                if (Group(T("Everything", "すべて"), "", n, Mathf.Max(1, free.Length),
                    !canAdd && n == 0 ? T("Not enough synced space for all of them.", "すべてを選ぶには、同期パラメーターの空きが足りません。")
                        : remove ? T("Clear all", "すべて解除") : T("Select all", "すべて選択"), free.Length == 0 || (!canAdd && n == 0)))
                    Choose(free, !remove);
                bool searching = list.search.Length != 0;
                // Parents stay in the list, so every line shows where it belongs.
                var visible = new HashSet<AvatarObjects.Item>();
                foreach (var item in objects.items.Where(i => (list.showProtected || !i.reserved || searching) &&
                    i.target && i.target.name.IndexOf(list.search, StringComparison.OrdinalIgnoreCase) >= 0))
                    for (var i = item; i != null && visible.Add(i); i = i.parent) { }
                var lines = objects.items.Where(visible.Contains).ToArray();
                Lines(list, lines.Length, T("No matching objects", "該当するオブジェクトがありません"), i => {
                    var item = lines[i];
                    bool on = !item.reserved && chosen.Contains(item.target), full = sync && !on && room < 1;
                    string state = item.reserved ? T("Protected", "保護中") : item.Active ? "" : T("Starts off", "最初はオフ");
                    if (item.place.Length > 0) state = item.place + (state.Length > 0 ? "    " + state : "");
                    if (Row(on, item.target.name, state, item.reserved || full, false,
                        full ? T("No synced space left.", "同期パラメーターの空きがありません。") : item.path, item.depth)) Choose(new[] { item }, !on);
                });
            });
        }

        // What the Expression Menu puts into VRCQ.
        private void Expressions()
        {
            menu ??= new MenuItems(avatar);
            var list = menuList;
            using var card = new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.ExpandHeight(true));
            var setting = avatar.GetComponent<VRCQExpressions>();
            bool include = !setting || setting.include;
            using var locked = new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling);
            if (Header(include, T("Controls", "操作"),
                T("Everything is included until you turn it off. This only changes VRCQ, never the menu in VRChat. Controls that Modular Avatar adds during the build are included too, but not listed here.",
                    "最初はすべて VRCQ に入ります。オフにした操作は VRCQ に表示しません。VRChat のメニューは変わりません。Modular Avatar がビルド時に追加する操作も入りますが、ここには表示されません。"),
                () => Filter(list)))
                EditMenu(c => c.include = !include);
            using var off = new EditorGUI.DisabledScope(!include);
            var controls = menu.items.Where(i => i.key != null).ToArray();
            var hidden = setting ? setting.hidden.ToHashSet() : new HashSet<string>();
            bool Match(MenuItems.Item item) => item.label.IndexOf(list.search, StringComparison.OrdinalIgnoreCase) >= 0
                || item.parent != null && Match(item.parent);
            var visible = new HashSet<MenuItems.Item>();
            foreach (var item in menu.items.Where(Match))
                for (var i = item; i != null && visible.Add(i); i = i.parent) { }
            var lines = menu.items.Where(visible.Contains).ToArray();
            // Turns all of them on, or off when they are on already.
            void Press(MenuItems.Item[] items, int on) => EditMenu(c => {
                if (on == items.Length) hidden.UnionWith(items.Select(i => i.key));
                else hidden.ExceptWith(items.Select(i => i.key));
                c.hidden = hidden.OrderBy(k => k, StringComparer.Ordinal).ToList();
            });
            int all = controls.Count(i => !hidden.Contains(i.key));
            if (controls.Length > 0 && Group(T("Everything", "すべて"), "", all, controls.Length,
                all == controls.Length ? T("Clear all", "すべて解除") : T("Select all", "すべて選択"))) Press(controls, all);
            Lines(list, lines.Length, controls.Length == 0 ? T("The Expression Menu is empty", "Expression Menu に操作がありません")
                : T("No matching controls", "該当する操作がありません"), i => {
                var item = lines[i];
                var inside = item.key == null ? menu.In(item).ToArray() : new[] { item };
                int on = inside.Count(c => !hidden.Contains(c.key));
                if (Row(on > 0, item.label, item.kind, false, false, item.key == null ? item.label : item.parameter, item.depth,
                    item.icon ? item.icon : item.key == null ? EditorGUIUtility.IconContent("Folder Icon").image : Texture2D.blackTexture,
                    on > 0 && on < inside.Length)) Press(inside, on);
            });
        }

        private void Draw(bool sync, bool everything, ShapeKeys.Key[] group, ShapeKeys.Key key, HashSet<KeyId> choices, Func<int, bool> fits)
        {
            if (group == null)
            {
                bool included = !key.reserved && choices.Contains(key.id);
                bool full = sync && !included && !fits(1);
                if (Row(included, key.id.key, key.reserved ? T("Protected", "保護中") : "", key.reserved || full, false,
                    full ? T("Not enough synced space. A smaller synced size makes room.", "同期の空きが足りません。同期サイズを小さくすると増やせます。") : null, 1))
                    UpdateKeys(sync, choices, new[] { key }, !included);
                return;
            }
            var available = group.Where(k => !k.reserved).ToArray();
            int n = available.Count(k => choices.Contains(k.id));
            bool canAdd = !sync || fits(available.Length - n);
            bool remove = n > 0 && (!canAdd || n == available.Length);
            string path = group[0].path;
            if (Group(everything ? T("Everything", "すべて") : path.Length == 0 ? "Root" : path, "", n, Mathf.Max(1, available.Length),
                !canAdd && n == 0 ? T("Not enough synced space for this group.", "同期パラメーターの空きが足りません。")
                    : remove ? T("Clear all", "すべて解除") : T("Select all", "すべて選択"),
                available.Length == 0 || (!canAdd && n == 0), everything ? 0 : 1))
                UpdateKeys(sync, choices, available, !remove);
        }

        private void UpdateKeys(bool sync, HashSet<KeyId> choices, ShapeKeys.Key[] keys, bool add)
        {
            foreach (var k in keys)
                if (add) choices.Add(k.id); else choices.Remove(k.id);
            Edit(c => {
                var updated = model.keys.Where(k => !k.reserved && choices.Contains(k.id)).Select(k => k.id).ToList();
                if (sync) c.globalKeys = updated; else c.localKeys = updated;
            });
        }

        // The outline and fill of a cell or checkbox.
        internal static void Box(Rect rect, bool on, bool hover, float round = 4) => Box(rect, on, hover, Vector4.one * round);

        // round: from the upper left corner, clockwise.
        internal static void Box(Rect rect, bool on, bool hover, Vector4 round)
        {
            var tint = GUI.enabled ? Color.white : new Color(1, 1, 1, .45f);
            var inner = new Rect(rect.x + 1, rect.y + 1, rect.width - 2, rect.height - 2);
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, tint * (hover && GUI.enabled ? Blue : Rim), Vector4.zero, round);
            GUI.DrawTexture(inner, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0,
                tint * (on ? Blue : EditorGUIUtility.isProSkin ? new Color(.18f,.18f,.18f) : new Color(.9f,.9f,.9f)), Vector4.zero, Vector4.Max(Vector4.zero, round - Vector4.one));
        }

        internal static bool Check(bool value, string title, bool mixed = false, bool radio = false) =>
            Check(GUILayoutUtility.GetRect(20, 20, GUILayout.Width(20)), value, title, mixed, radio);

        private static bool Check(Rect hit, bool value, string title, bool mixed = false, bool radio = false)
        {
            bool next = GUI.Toggle(hit, value, new GUIContent("", title), GUIStyle.none);
            if (GUI.enabled) EditorGUIUtility.AddCursorRect(hit, MouseCursor.Link);
            if (Event.current.type != EventType.Repaint) return next;
            var outer = new Rect(hit.x + 2, hit.y + 2, 16, 16);
            var inner = new Rect(outer.x + 1, outer.y + 1, 14, 14);
            var tint = GUI.enabled ? Color.white : new Color(1, 1, 1, .45f);
            Box(outer, value, hit.Contains(Event.current.mousePosition), radio ? 8 : 4);
            if (value && radio)
                GUI.DrawTexture(new Rect(inner.x + 4, inner.y + 4, 6, 6), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, tint, 0, 3);
            else if (value)
            {
                var p = new Vector3(inner.x, inner.y);
                using var drawing = new Handles.DrawingScope(tint);
                Handles.DrawAAPolyLine(2f, p + new Vector3(3, 7), p + new Vector3(6, mixed ? 7 : 10),
                    p + new Vector3(11, mixed ? 7 : 4));
            }
            return next;
        }

        // What VRCQ and the rest of the avatar use of a limit.
        private static void ParameterBar(Rect row, string name, int own, int others, int limit, string tip, bool bar)
        {
            int used = own + others;
            var caption = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(0, 4, 0, 1) };
            var heading = new GUIContent(name, tip);
            float left = caption.CalcSize(heading).x;
            GUI.Label(new Rect(row.x, row.y, left, row.height), heading, caption);
            caption.alignment = TextAnchor.MiddleRight;
            caption.padding = new RectOffset(4, 0, 0, 1);
            caption.normal.textColor = used > limit ? Red : EditorStyles.centeredGreyMiniLabel.normal.textColor;
            var total = new GUIContent(used + " / " + limit, tip);
            float right = caption.CalcSize(total).x;
            var rect = new Rect(row.x + left, row.y + 1, bar ? row.width - left - right : 0, row.height - 2);
            GUI.Label(new Rect(rect.xMax, row.y, right, row.height), total, caption);
            if (Event.current.type != EventType.Repaint || !bar || rect.width < 4) return;
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, false, 0, Rim, 0, 4);
            var inner = new Rect(rect.x + 1, rect.y + 1, rect.width - 2, rect.height - 2);
            GUI.DrawTexture(inner, Texture2D.whiteTexture, ScaleMode.StretchToFill, false, 0, Track, 0, 3);
            float scale = inner.width / Mathf.Max(limit, used);
            var added = new Rect(inner.x, inner.y, own * scale, inner.height);
            var other = new Rect(added.xMax, inner.y, others * scale, inner.height);
            var text = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter,
                clipping = TextClipping.Clip, padding = new RectOffset(2, 2, 0, 1) };
            text.normal.textColor = new Color(.93f, .93f, .93f, .92f);
            void Segment(Rect part, Color color, string label, string compact)
            {
                if (part.width <= 0) return;
                float start = part.x == inner.x ? 3 : 0;
                float end = part.xMax >= inner.xMax - .5f ? 3 : 0;
                GUI.DrawTexture(part, Texture2D.whiteTexture, ScaleMode.StretchToFill, false, 0, color,
                    Vector4.zero, new Vector4(start, end, end, start));
                var content = new GUIContent(label, label);
                if (text.CalcSize(content).x > part.width) content.text = compact;
                if (text.CalcSize(content).x > part.width) content.text = "";
                GUI.Label(part, content, text);
            }
            Segment(added, used > limit ? Red : Blue, "VRCQ " + own, own.ToString());
            Segment(other, Sand, T("Others ", "他 ") + others, others.ToString());
            if (own > 0 && others > 0) EditorGUI.DrawRect(new Rect(added.xMax - .5f, inner.y, 1, inner.height), Rim);
            if (used >= limit) return;
            text.normal.textColor = EditorStyles.centeredGreyMiniLabel.normal.textColor;
            var free = new GUIContent("(+" + (limit - used) + ")");
            var remaining = new Rect(other.xMax, inner.y, inner.xMax - other.xMax, inner.height);
            if (text.CalcSize(free).x <= remaining.width) GUI.Label(remaining, free, text);
        }
    }
}
#endif
