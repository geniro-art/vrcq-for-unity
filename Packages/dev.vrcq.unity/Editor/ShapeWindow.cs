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
            if (GUILayout.Button("Runtime ShapeKey…")) ShapeWindow.Open(avatar);
        }
    }

    internal sealed class ShapeWindow : EditorWindow
    {
        [SerializeField] private VRCAvatarDescriptor avatar;
        [SerializeField] private Vector2 scroll;
        [SerializeField] private bool expandLocal, expandGlobal, showProtected;
        private readonly HashSet<(bool, string)> collapsed = new HashSet<(bool, string)>();
        private ShapeKeys model;
        private VRCQShapeKeys config;
        private string search = "";
        private static readonly Color Blue = new Color(.42f, .52f, .60f), Sand = new Color(.58f, .52f, .40f),
            Red = new Color(.66f, .33f, .33f), Rim = new Color(0, 0, 0, .35f), Track = new Color(0, 0, 0, .18f);
        private static string T(string en, string ja) => Application.systemLanguage == SystemLanguage.Japanese ? ja : en;

        [MenuItem("Geniro/VRCQ/Runtime ShapeKey", false, 1)]
        private static void ShowWindow()
        {
            var selected = Selection.activeGameObject;
            var target = selected ? selected.GetComponentInParent<VRCAvatarDescriptor>(true) : null;
            Open(target ? target : FindObjectsOfType<VRCAvatarDescriptor>(true).FirstOrDefault(d => d.gameObject.activeInHierarchy));
        }

        internal static void Open(VRCAvatarDescriptor target)
        {
            var window = GetWindow<ShapeWindow>();
            window.avatar = target;
            window.Invalidate();
            window.Show();
        }

        private void OnEnable()
        {
            titleContent = new GUIContent("Geniro • VRCQ");
            minSize = new Vector2(540, 330);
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
        private void Invalidate() { model = null; Repaint(); }

        private void Edit(Action<VRCQShapeKeys> change)
        {
            if (!config) config = Undo.AddComponent<VRCQShapeKeys>(avatar.gameObject);
            Undo.RecordObject(config, "VRCQ Runtime ShapeKey");
            change(config);
            PrefabUtility.RecordPrefabInstancePropertyModifications(config);
            EditorUtility.SetDirty(config);
            Repaint();
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                var next = (VRCAvatarDescriptor)EditorGUILayout.ObjectField(T("Avatar", "導入先アバター"),
                    avatar, typeof(VRCAvatarDescriptor), true);
                if (next != avatar) { avatar = next; Invalidate(); search = ""; collapsed.Clear(); }
            }
            if (!avatar || !avatar.gameObject.scene.IsValid())
            {
                EditorGUILayout.HelpBox(T("Choose a scene avatar.", "シーン上のアバターを選択してください。"), MessageType.Info);
                return;
            }
            model ??= new ShapeKeys(avatar);
            config = avatar.GetComponent<VRCQShapeKeys>();
            var local = config ? config.localKeys.ToHashSet() : new HashSet<KeyId>();
            var global = config ? config.globalKeys.ToHashSet() : new HashSet<KeyId>();
            bool sync = config && config.enabled && config.global;
            int synced = sync ? model.keys.Count(k => !k.reserved && global.Contains(k.id)) : 0;
            int own = config && config.enabled && config.local
                ? model.keys.Count(k => !k.reserved && local.Contains(k.id) && !(sync && global.Contains(k.id))) : 0;
            int bits = model.used + synced * ShapeKeys.FloatBits;
            int total = model.count + own + synced;
            EditorGUILayout.Space(8);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Runtime ShapeKey", EditorStyles.boldLabel, GUILayout.Width(122));
                ParameterBar(synced, own, bits);
            }
            if (bits > VRCExpressionParameters.MAX_PARAMETER_COST || total > ShapeKeys.MaxParameters)
                EditorGUILayout.HelpBox(T("Over budget. Reduce the selection before building.", "上限を超えています。ビルド前に選択数を減らしてください。"), MessageType.Error);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling))
            {
                if (config && !config.enabled && GUILayout.Button(T("Enable component", "コンポーネントを有効化")))
                    Edit(c => c.enabled = true);
                EditorGUILayout.Space(3);
                using (new EditorGUILayout.HorizontalScope())
                {
                    var term = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
                    if (search != term) { search = term; collapsed.Clear(); }
                    int hidden = model.keys.Count(k => k.reserved);
                    if (hidden > 0)
                    {
                        string title = T("Show protected", "保護中も表示") + " (" + hidden + ")";
                        bool ticked = Check(showProtected, title);
                        if (GUILayout.Button(title, EditorStyles.miniLabel, GUILayout.ExpandWidth(false))) ticked = !ticked;
                        showProtected = ticked;
                    }
                }
                EditorGUILayout.Space(4);
                scroll = EditorGUILayout.BeginScrollView(scroll);
                using (new EditorGUI.DisabledScope(config && !config.enabled))
                {
                    Card(false, ref expandLocal, local, sync ? global : null, own, bits);
                    Card(true, ref expandGlobal, global, null, synced, bits);
                }
                EditorGUILayout.Space(6);
                EditorGUILayout.LabelField(T("Save the scene and run Build & Test or upload to update VRCQ.",
                    "シーンを保存し、Build & Test またはアップロードで VRCQ に反映します。"), EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.EndScrollView();
            }
        }

        private void Card(bool sync, ref bool expanded, HashSet<KeyId> choices, HashSet<KeyId> promoted, int count, int bits)
        {
            bool active = config && (sync ? config.global : config.local);
            using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (Check(active, ShapeBuild.Title(sync)) != active)
                {
                    Edit(c => {
                        if (sync) c.global = !active;
                        else {
                            c.local = !active;
                            if (c.local && !c.initializedLocal)
                            {
                                c.localKeys = model.keys.Where(k => !k.reserved).Select(k => k.id).ToList();
                                c.initializedLocal = true;
                            }
                        }
                    });
                    expanded = !active;
                }
                expanded = EditorGUILayout.Foldout(expanded, ShapeBuild.Title(sync), true,
                    new GUIStyle(EditorStyles.foldout) { fontStyle = FontStyle.Bold });
                GUILayout.FlexibleSpace();
                GUILayout.Label(count + T(" params", " 個") + "    " + (sync ? count * ShapeKeys.FloatBits : 0) + " bit",
                    EditorStyles.miniLabel);
            }
            if (!expanded) return;
            EditorGUILayout.Space(3);
            EditorGUILayout.LabelField(sync
                ? T("Visible to others. Select the keys to sync. Global takes priority over Local.",
                    "他の人にも見えるキーを選択します。重複したキーは Global が優先されます。")
                : T("Visible only to you. Keys used by animation or tracking are protected.",
                    "自分にだけ反映されます。既存のアニメーションやトラッキングで使うキーは保護されます。"),
                EditorStyles.wordWrappedMiniLabel);
            if (sync && active && bits + ShapeKeys.FloatBits > VRCExpressionParameters.MAX_PARAMETER_COST)
                EditorGUILayout.HelpBox(T("No space for another 8-bit Float.", "追加の Float に必要な 8 bit の空きがありません。"), MessageType.Info);
            using var disabled = new EditorGUI.DisabledScope(!active);
            var groups = model.keys.Where(k => (showProtected || !k.reserved || search.Length != 0) &&
                (k.path + "/" + k.id.key).IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)
                .GroupBy(k => k.path).ToArray();
            if (groups.Length == 0) EditorGUILayout.LabelField(T("No matching shapes", "該当するキーがありません"), EditorStyles.centeredGreyMiniLabel);
            foreach (var group in groups)
            {
                var path = (sync, group.Key);
                var available = group.Where(k => !k.reserved && promoted?.Contains(k.id) != true).ToArray();
                int n = available.Count(k => choices.Contains(k.id));
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(10);
                    bool canAdd = !sync || bits + (available.Length - n) * ShapeKeys.FloatBits <= VRCExpressionParameters.MAX_PARAMETER_COST;
                    bool remove = n > 0 && (!canAdd || n == available.Length);
                    using (new EditorGUI.DisabledScope(available.Length == 0 || (!canAdd && n == 0)))
                    {
                        if (Check(n > 0, remove ? T("Clear group", "グループを解除") : T("Select group", "グループを選択"),
                            n > 0 && n != available.Length) != (n > 0))
                            UpdateKeys(sync, choices, available, !remove);
                    }
                    string label = group.Key.Length == 0 ? "Root" : group.Key;
                    bool open = EditorGUILayout.Foldout(!collapsed.Contains(path), label, true);
                    if (open) collapsed.Remove(path); else collapsed.Add(path);
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(n + " / " + available.Length, EditorStyles.miniLabel);
                }
                if (collapsed.Contains(path)) continue;
                foreach (var k in group)
                {
                    bool shared = promoted?.Contains(k.id) == true;
                    bool included = !shared && !k.reserved && choices.Contains(k.id);
                    bool full = sync && bits + ShapeKeys.FloatBits > VRCExpressionParameters.MAX_PARAMETER_COST;
                    using var row = new EditorGUILayout.HorizontalScope();
                    GUILayout.Space(32);
                    using var locked = new EditorGUI.DisabledScope(k.reserved || shared || (full && !included));
                    bool check = Check(included, k.id.key);
                    bool clicked = GUILayout.Button(new GUIContent(k.id.key, k.id.key), EditorStyles.label);
                    if (check != included || clicked)
                        UpdateKeys(sync, choices, new[] { k }, !included);
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(k.reserved ? T("Protected", "保護中") : shared ? "Global" : (k.initial * 100).ToString("0.#") + "%",
                        EditorStyles.miniLabel);
                }
            }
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

        private static bool Check(bool value, string title, bool mixed = false)
        {
            var hit = GUILayoutUtility.GetRect(20, 20, GUILayout.Width(20));
            bool next = GUI.Toggle(hit, value, new GUIContent("", title), GUIStyle.none);
            if (GUI.enabled) EditorGUIUtility.AddCursorRect(hit, MouseCursor.Link);
            if (Event.current.type != EventType.Repaint) return next;
            var outer = new Rect(hit.x + 2, hit.y + 2, 16, 16);
            var inner = new Rect(outer.x + 1, outer.y + 1, 14, 14);
            var tint = GUI.enabled ? Color.white : new Color(1, 1, 1, .45f);
            bool hover = GUI.enabled && hit.Contains(Event.current.mousePosition);
            GUI.DrawTexture(outer, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, tint * (hover ? Blue : Rim), 0, 4);
            GUI.DrawTexture(inner, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0,
                tint * (value ? Blue : EditorGUIUtility.isProSkin ? new Color(.18f,.18f,.18f) : new Color(.9f,.9f,.9f)), 0, 3);
            if (value)
            {
                var p = new Vector3(inner.x, inner.y);
                using var drawing = new Handles.DrawingScope(tint);
                Handles.DrawAAPolyLine(2f, p + new Vector3(3, 7), p + new Vector3(6, mixed ? 7 : 10),
                    p + new Vector3(11, mixed ? 7 : 4));
            }
            return next;
        }

        private void ParameterBar(int synced, int local, int bits)
        {
            int limit = VRCExpressionParameters.MAX_PARAMETER_COST;
            int own = synced * ShapeKeys.FloatBits;
            var row = GUILayoutUtility.GetRect(1, 16, GUILayout.ExpandWidth(true));
            row.y += 1;
            var caption = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(2, 6, 0, 1) };
            caption.normal.textColor = EditorStyles.centeredGreyMiniLabel.normal.textColor;
            var count = new GUIContent("Local " + local, (model.count + local + synced) + " / " + ShapeKeys.MaxParameters);
            float left = caption.CalcSize(count).x;
            GUI.Label(new Rect(row.x, row.y, left, row.height), count, caption);
            var total = new GUIContent(bits + " / " + limit + " bit", T("Estimate before build plugins. Checked again during the build.",
                "ビルド処理前の概算です。ビルド時に再確認します。"));
            caption.alignment = TextAnchor.MiddleRight;
            caption.padding = new RectOffset(6, 2, 0, 1);
            if (bits > limit) caption.normal.textColor = Red;
            float right = caption.CalcSize(total).x;
            var rect = new Rect(row.x + left + 2, row.y + 1, row.width - left - right - 4, row.height - 2);
            GUI.Label(new Rect(rect.xMax, row.y, right + 2, row.height), total, caption);
            if (Event.current.type != EventType.Repaint || rect.width < 4) return;
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, false, 0, Rim, 0, 4);
            var inner = new Rect(rect.x + 1, rect.y + 1, rect.width - 2, rect.height - 2);
            GUI.DrawTexture(inner, Texture2D.whiteTexture, ScaleMode.StretchToFill, false, 0, Track, 0, 3);
            float scale = inner.width / Mathf.Max(limit, bits);
            var added = new Rect(inner.x, inner.y, own * scale, inner.height);
            var other = new Rect(added.xMax, inner.y, model.used * scale, inner.height);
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
            Segment(added, bits > limit ? Red : Blue, "VRCQ " + own + " bit / " + synced + T(" params", "個"), own.ToString());
            Segment(other, Sand, T("Others ", "他 ") + model.used, model.used.ToString());
            if (own > 0 && model.used > 0) EditorGUI.DrawRect(new Rect(added.xMax - .5f, inner.y, 1, inner.height), Rim);
            if (bits >= limit) return;
            text.normal.textColor = EditorStyles.centeredGreyMiniLabel.normal.textColor;
            var free = new GUIContent("(+" + (limit - bits) + ")");
            var remaining = new Rect(other.xMax, inner.y, inner.xMax - other.xMax, inner.height);
            if (text.CalcSize(free).x <= remaining.width) GUI.Label(remaining, free, text);
        }
    }
}
#endif
