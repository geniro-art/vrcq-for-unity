#if UNITY_EDITOR_WIN
using System;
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
            if (avatar) PosePanel.Settings(avatar);
            else EditorGUILayout.HelpBox("Place Runtime Pose on the avatar root.", MessageType.Warning);
        }
    }

    // The Runtime Pose section of the VRCQ window. The component shows it too.
    internal static class PosePanel
    {
        private static string T(string en, string ja) => VRCQWindow.T(en, ja);

        internal static bool Humanoid(VRCAvatarDescriptor root)
        {
            var animator = root.GetComponent<Animator>();
            return animator && animator.avatar && animator.isHuman;
        }

        private static string Label(PoseSync sync) => sync.Bits + " bit  •  " +
            T("full update about ", "1周 約") + sync.Cycle.ToString("0.#") + T(" s", " 秒");

        internal static void Settings(VRCAvatarDescriptor root)
        {
            if (!Humanoid(root))
            {
                EditorGUILayout.HelpBox(T("A Humanoid Animator is required.", "Humanoid の Animator が必要です。"), MessageType.Warning);
                return;
            }
            using var locked = new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling);
            var config = root.GetComponent<VRCQPose>();
            bool ready = config && config.enabled;
            int current = ready && config.global ? 2 : ready && config.local ? 1 : 0;
            EditorGUI.BeginChangeCheck();
            int mode = EditorGUILayout.Popup(T("Visible to", "見える相手"), current, new[] {
                T("Off", "オフ"), T("Local (only you)", "Local（自分だけ）"), T("Global (everyone)", "Global（全員）")
            });
            if (EditorGUI.EndChangeCheck())
                Edit(root, c => { c.enabled = true; c.local = mode != 0; c.global = mode == 2; });
            if (mode == 0) return;

            config = root.GetComponent<VRCQPose>();
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField(T("What VRCQ moves", "VRCQ で動かす範囲"), EditorStyles.boldLabel);
            EditorGUILayout.LabelField(new PoseScope(config).OnlyFingers
                ? T("VRChat keeps moving the rest.", "ほかの部位は、VRChat の普段の動きのままです。")
                : T("The rest follows your body tracking, or stands still without it.", "選ばなかった部位は、体のトラッキングに従います。トラッキングがなければ、立った姿勢で止まります。"), EditorStyles.wordWrappedMiniLabel);
            Part(root, T("Body and position", "胴体と位置"), config.body, (c, on) => c.body = on);
            Part(root, T("Head and neck", "頭と首"), config.head, (c, on) => c.head = on);
            Part(root, T("Arms and wrists", "腕と手首"), config.arms, (c, on) => c.arms = on);
            Part(root, T("Legs and feet", "脚と足首"), config.legs, (c, on) => c.legs = on);
            using (new EditorGUI.DisabledScope(!config.legs))
                Part(root, T("Toes", "つま先"), config.legs && config.toes, (c, on) => c.toes = on);
            Fingers(root, config, mode == 2);
            if (!new PoseScope(config).Any)
            {
                EditorGUILayout.HelpBox(T("Choose at least one part.", "1つ以上選択してください。"), MessageType.Warning);
                return;
            }
            if (mode == 2) Size(root, config);
            EditorGUILayout.HelpBox(T("Save the scene and build for Windows after a change.",
                "変更後はシーンを保存し、Windows 向けに再ビルドしてください。"), MessageType.Info);
        }

        private static void Part(VRCAvatarDescriptor root, string name, bool value, Action<VRCQPose, bool> change)
        {
            bool next = EditorGUILayout.ToggleLeft(name, value);
            if (next != value) Edit(root, c => change(c, next));
        }

        private static void Fingers(VRCAvatarDescriptor root, VRCQPose config, bool global)
        {
            // Only you see a Local pose, so every joint is free there.
            if (!global)
            {
                Part(root, T("Fingers (each joint)", "指（関節ごと）"), config.fingers != VRCQPose.Fingers.Off,
                    (c, on) => c.fingers = on ? VRCQPose.Fingers.Joints : VRCQPose.Fingers.Off);
                return;
            }
            int now = (int)config.fingers;
            int next = EditorGUILayout.Popup(T("Fingers", "指"), now, new[] {
                T("Off", "動かさない"), T("One bend per finger", "1本ずつまとめて曲げる"), T("Each joint", "関節ごと")
            });
            if (next != now) Edit(root, c => c.fingers = (VRCQPose.Fingers)next);
        }

        private static void Size(VRCAvatarDescriptor root, VRCQPose config)
        {
            var scope = new PoseScope(config);
            var sizes = PoseSync.Sizes(scope);
            int now = new PoseSync(scope, config.size).width;
            EditorGUILayout.Space(4);
            int next = EditorGUILayout.IntPopup(T("Synced size", "同期サイズ"), now,
                sizes.Select(n => Label(new PoseSync(scope, n))).ToArray(), sizes);
            if (next != now) Edit(root, c => c.size = next);
            EditorGUILayout.LabelField(T("Others see the pose after one full update. A larger size or fewer parts update faster.",
                "ほかの人には、1周ぶん届いてから表示されます。サイズを大きくするか、動かす範囲を減らすと速くなります。"), EditorStyles.wordWrappedMiniLabel);
        }

        private static void Edit(VRCAvatarDescriptor root, Action<VRCQPose> change)
        {
            var config = root.GetComponent<VRCQPose>();
            if (!config) config = Undo.AddComponent<VRCQPose>(root.gameObject);
            Undo.RecordObject(config, "VRCQ Runtime Pose");
            change(config);
            PrefabUtility.RecordPrefabInstancePropertyModifications(config);
            EditorUtility.SetDirty(config);
        }
    }
}
#endif
