#if UNITY_EDITOR_WIN
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using VRC.Core;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace VRCQ.Editor
{
    [CustomEditor(typeof(VRCQManifest))]
    internal sealed class VRCQManifestInspector : UnityEditor.Editor
    {
        private string search = "";

        public override void OnInspectorGUI()
        {
            var marker = (VRCQManifest)target;
            serializedObject.Update();
            Field(serializedObject.FindProperty("displayName"), T("Name in VRCQ", "VRCQ での名前"));
            Controls(serializedObject.FindProperty("controls"));
            Files(serializedObject.FindProperty("manifests"));
            serializedObject.ApplyModifiedProperties();
            var avatar = marker.GetComponentInParent<VRCAvatarDescriptor>(true);
            var choices = avatar?.expressionParameters?.parameters?
                .Where(p => p != null && !string.IsNullOrWhiteSpace(p.name))
                .Where(p => !marker.controls.Any(c => c.parameter == p.name)).ToArray();
            if (choices != null && choices.Length > 0 && GUILayout.Button(T("Add from avatar parameters…", "アバターのパラメーターから追加…")))
            {
                var menu = new GenericMenu();
                foreach (var p in choices)
                    menu.AddItem(new GUIContent(p.name), false, () => Add(marker, p));
                menu.ShowAsContext();
            }
            bool uploaded = !string.IsNullOrEmpty(avatar?.GetComponent<PipelineManager>()?.blueprintId);
            using (new EditorGUI.DisabledScope(!uploaded))
                if (GUILayout.Button(new GUIContent(T("Sync to VRCQ on this PC", "この PC の VRCQ に反映"),
                    uploaded ? T("Update these controls without uploading again.", "アップロードし直さずに操作を更新します。")
                        : T("Upload the avatar once first.", "先にアバターを一度アップロードしてください。"))))
                    VRCQUpload.Sync(avatar);
            if (marker.controls.Length == 0)
            {
                VRCQWindow.Note(T("Add controls or assign manifest files. For distribution, save a companion file and remove this component.",
                    "操作を追加するか、マニフェストファイルを指定してください。配布するときは、操作をファイルに保存してからこのコンポーネントを外します。"));
                return;
            }
            try
            {
                var data = VRCQUpload.FromInspector(marker);
                new VRCQBundle(null).Add(data);
                string prefab = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(marker.gameObject);
                if (string.IsNullOrEmpty(prefab)) prefab = AssetDatabase.GetAssetPath(marker.gameObject);
                if (prefab.StartsWith("Assets/", StringComparison.Ordinal) &&
                    prefab.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) &&
                    GUILayout.Button(T("Save controls beside prefab…", "プレハブの隣に操作を保存…")))
                {
                    string path = Path.ChangeExtension(prefab, ".vrcq.json");
                    if (EditorUtility.DisplayDialog("VRCQ", T("Save these controls to " + path +
                        "? This replaces any existing file there. Linked manifest files are separate.",
                        "操作を " + path + " に保存しますか？ 既存のファイルは置き換わります。リンクしたマニフェストファイルは含みません。"),
                        T("Save", "保存"), T("Cancel", "キャンセル")))
                    {
                        File.WriteAllText(path, data.ToString(), new UTF8Encoding(false));
                        AssetDatabase.ImportAsset(path);
                        EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<TextAsset>(path));
                    }
                }
                VRCQWindow.Note(T("For a script-free prefab, ship the companion file and leave this component off the distributed prefab.",
                    "スクリプトなしで配布するには、保存したファイルをプレハブに添え、配布用のプレハブからこのコンポーネントを外します。"));
            }
            catch (Exception e) { EditorGUILayout.HelpBox(e.Message, MessageType.Warning); }
        }

        private static string T(string en, string ja) => VRCQWindow.T(en, ja);

        private static void Field(SerializedProperty property, string label) =>
            EditorGUILayout.PropertyField(property, new GUIContent(label, property.tooltip), true);

        // One field per file and an empty one to add another.
        private static void Files(SerializedProperty list)
        {
            EditorGUILayout.Space(6);
            VRCQWindow.Group(T("Manifest files", "マニフェストファイル"), "");
            int removed = -1;
            for (int i = 0; i <= list.arraySize; i++)
            {
                using var row = new EditorGUILayout.HorizontalScope();
                GUILayout.Space(20);
                bool extra = i == list.arraySize;
                var old = extra ? null : list.GetArrayElementAtIndex(i).objectReferenceValue;
                var file = EditorGUILayout.ObjectField(old, typeof(TextAsset), false);
                if (!extra && GUILayout.Button(T("Remove", "削除"), EditorStyles.miniButton, GUILayout.ExpandWidth(false))) removed = i;
                if (file == old) continue;
                if (extra) list.arraySize++;
                list.GetArrayElementAtIndex(i).objectReferenceValue = file;
                break;
            }
            if (removed < 0) return;
            // Deleting a filled element only clears it.
            list.GetArrayElementAtIndex(removed).objectReferenceValue = null;
            list.DeleteArrayElementAtIndex(removed);
        }

        // The same list as Runtime ShapeKey, with the settings of each control below its name.
        private void Controls(SerializedProperty list)
        {
            EditorGUILayout.Space(6);
            VRCQWindow.Group(T("Controls", "操作"), "");
            string term = VRCQWindow.Search(search);
            if (term != search)
            {
                search = term;
                Repaint();
                GUIUtility.ExitGUI();
            }
            string[] kinds = { T("Toggle", "切り替え"), T("Hold", "押している間"), T("Slider (Float)", "スライダー（Float）"), T("Integer (Int)", "整数（Int）") };
            Action change = null;
            for (int i = 0; i < list.arraySize; i++)
            {
                int at = i;
                var control = list.GetArrayElementAtIndex(i);
                var parameter = control.FindPropertyRelative("parameter");
                var label = control.FindPropertyRelative("label");
                var kind = control.FindPropertyRelative("kind");
                string name = label.stringValue.Length > 0 ? label.stringValue
                    : parameter.stringValue.Length > 0 ? parameter.stringValue : T("New control", "新しい操作");
                if ((label.stringValue + "\n" + parameter.stringValue).IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                VRCQWindow.Group(name, kinds[kind.enumValueIndex]);
                Field(parameter, T("Parameter", "パラメーター"));
                Field(label, T("Label", "表示名"));
                kind.enumValueIndex = EditorGUILayout.Popup(T("Kind", "種類"), kind.enumValueIndex, kinds);
                bool number = kind.enumValueIndex >= (int)VRCQManifest.Kind.Float;
                using (new EditorGUI.DisabledScope(number)) Field(control.FindPropertyRelative("key"), T("Key", "キー"));
                using (new EditorGUI.DisabledScope(!number))
                {
                    Field(control.FindPropertyRelative("min"), T("Minimum", "最小値"));
                    Field(control.FindPropertyRelative("max"), T("Maximum", "最大値"));
                }
                using var buttons = new EditorGUILayout.HorizontalScope();
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(i == 0))
                    if (GUILayout.Button(T("Up", "上へ"), EditorStyles.miniButtonLeft)) change = () => list.MoveArrayElement(at, at - 1);
                using (new EditorGUI.DisabledScope(i == list.arraySize - 1))
                    if (GUILayout.Button(T("Down", "下へ"), EditorStyles.miniButtonMid)) change = () => list.MoveArrayElement(at, at + 1);
                if (GUILayout.Button(T("Remove", "削除"), EditorStyles.miniButtonRight)) change = () => list.DeleteArrayElementAtIndex(at);
            }
            if (GUILayout.Button(T("Add control", "操作を追加")))
                change = () => {
                    search = "";
                    // A focused text field would keep showing the old term.
                    GUIUtility.keyboardControl = 0;
                    // Unity copies the previous element, so set every value.
                    list.arraySize++;
                    var added = list.GetArrayElementAtIndex(list.arraySize - 1);
                    foreach (string text in new[] { "parameter", "label" }) added.FindPropertyRelative(text).stringValue = "";
                    foreach (string number in new[] { "kind", "key" }) added.FindPropertyRelative(number).intValue = 0;
                    added.FindPropertyRelative("min").floatValue = 0;
                    added.FindPropertyRelative("max").floatValue = 1;
                };
            change?.Invoke();
        }

        private static void Add(VRCQManifest marker, VRCExpressionParameters.Parameter parameter)
        {
            var control = new VRCQManifest.Control { parameter = parameter.name };
            switch (parameter.valueType)
            {
                case VRCExpressionParameters.ValueType.Int:
                    control.kind = VRCQManifest.Kind.Int;
                    control.max = 255;
                    break;
                case VRCExpressionParameters.ValueType.Float:
                    control.kind = VRCQManifest.Kind.Float;
                    control.min = -1;
                    break;
            }
            Undo.RecordObject(marker, "Add VRCQ control");
            marker.controls = marker.controls.Append(control).ToArray();
            PrefabUtility.RecordPrefabInstancePropertyModifications(marker);
        }
    }
}
#endif
