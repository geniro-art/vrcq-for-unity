#if UNITY_EDITOR_WIN
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace VRCQ.Editor
{
    [CustomEditor(typeof(VRCQPose))]
    internal sealed class PoseInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var avatar = ((VRCQPose)target).GetComponent<VRCAvatarDescriptor>();
            if (avatar) PoseWindow.Settings(avatar);
            else EditorGUILayout.HelpBox("Place Runtime Pose on the avatar root.", MessageType.Warning);
        }
    }

    internal sealed class PoseWindow : EditorWindow
    {
        [SerializeField] private VRCAvatarDescriptor avatar;
        private static string T(string en, string ja) => Application.systemLanguage == SystemLanguage.Japanese ? ja : en;

        [MenuItem("Geniro/VRCQ/Runtime Pose", false, 2)]
        private static void ShowWindow()
        {
            var selected = Selection.activeGameObject;
            var window = GetWindow<PoseWindow>();
            window.avatar = selected ? selected.GetComponentInParent<VRCAvatarDescriptor>(true) : null;
            if (!window.avatar) window.avatar = FindObjectsOfType<VRCAvatarDescriptor>().FirstOrDefault();
            window.Show();
        }

        private void OnEnable()
        {
            titleContent = new GUIContent("VRCQ • Runtime Pose");
            minSize = new Vector2(415, 260);
            Undo.undoRedoPerformed += Repaint;
        }

        private void OnDisable() => Undo.undoRedoPerformed -= Repaint;

        private void OnGUI()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                avatar = (VRCAvatarDescriptor)EditorGUILayout.ObjectField(T("Avatar", "導入先アバター"),
                    avatar, typeof(VRCAvatarDescriptor), true);
            if (avatar && avatar.gameObject.scene.IsValid()) Settings(avatar);
            else EditorGUILayout.HelpBox(T("Choose a scene avatar.", "シーン上のアバターを選択してください。"), MessageType.Info);
        }

        internal static void Settings(VRCAvatarDescriptor root)
        {
            var animator = root.GetComponent<Animator>();
            if (!animator || !animator.avatar || !animator.isHuman)
            {
                EditorGUILayout.HelpBox(T("A Humanoid Animator is required.", "Humanoid の Animator が必要です。"), MessageType.Warning);
                return;
            }
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling))
            {
                var config = root.GetComponent<VRCQPose>();
                bool current = config && config.enabled && config.local;
                EditorGUILayout.Space();
                bool active = EditorGUILayout.ToggleLeft(T("Runtime Pose • Local only", "ポーズ制御を有効にする（ローカルのみ）"), current, EditorStyles.boldLabel);
                if (active != current)
                {
                    if (!config) config = Undo.AddComponent<VRCQPose>(root.gameObject);
                    Undo.RecordObject(config, "VRCQ Runtime Pose");
                    config.enabled = true;
                    config.local = active;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(config);
                    EditorUtility.SetDirty(config);
                }
                EditorGUILayout.HelpBox(T("Build the avatar for Windows after changing this option. VRCQ detects the receiver and joint measurements over OSCQuery. While sending, the pose takes over tracking on your PC.",
                    "変更後は Windows 向けに再ビルドしてください。VRCQ が OSCQuery から受信設定と関節の計測値を読み取ります。送信中はこの PC でトラッキングを一時的に置き換えます。"), MessageType.Info);
                if (active)
                    EditorGUILayout.LabelField(T("101 controls + calibration data • 0 synced bits", "101 個の制御値 ＋ 補正データ ・ 同期 0 bit"));
            }
        }
    }
}
#endif
