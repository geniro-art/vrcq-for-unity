#if UNITY_EDITOR_WIN
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace VRCQ.Editor
{
    [CustomEditor(typeof(VRCQPose))]
    internal sealed class PoseInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var config = (VRCQPose)target;
            var avatar = config.GetComponent<VRCAvatarDescriptor>();
            if (!avatar)
            {
                EditorGUILayout.HelpBox("Place Runtime Pose on the avatar root.", MessageType.Warning);
                return;
            }
            EditorGUILayout.LabelField("Local", config.enabled && config.local ? "On" : "Off");
            EditorGUILayout.LabelField("Global", config.enabled && config.global ? "On" : "Off");
            if (GUILayout.Button("VRCQ…")) VRCQWindow.Open(avatar, VRCQWindow.PosePage);
        }
    }

    // The Runtime Pose section of the VRCQ window, laid out like Runtime ShapeKey.
    [Serializable]
    internal sealed class PosePanel
    {
        [SerializeField] private Vector2 localScroll, globalScroll;

        private static string T(string en, string ja) => VRCQWindow.T(en, ja);

        internal static bool Humanoid(VRCAvatarDescriptor root)
        {
            var animator = root.GetComponent<Animator>();
            return animator && animator.avatar && animator.isHuman;
        }

        // others: synced bits in use besides the pose.
        internal void Draw(VRCAvatarDescriptor root, int others, int least)
        {
            if (!Humanoid(root))
            {
                EditorGUILayout.HelpBox(T("A Humanoid Animator is required.", "Humanoid の Animator が必要です。"), MessageType.Warning);
                GUILayout.FlexibleSpace();
                return;
            }
            using var locked = new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling);
            var config = root.GetComponent<VRCQPose>();
            bool ready = config && config.enabled;
            VRCQWindow.Pair(sync => {
                if (sync) Card(root, config, true, ready && config.global, ref globalScroll, others, least);
                else Card(root, config, false, ready && config.local, ref localScroll, 0, 0);
            });
        }

        internal static void Turn(VRCAvatarDescriptor root, bool sync, bool on) => Edit(root, c => {
            // A disabled component keeps its old settings.
            if (!c.enabled) c.local = c.global = false;
            c.enabled = true;
            if (sync) c.global = on; else c.local = on;
        });

        private void Card(VRCAvatarDescriptor root, VRCQPose config, bool sync, bool active, ref Vector2 scroll, int others, int least)
        {
            var scope = sync ? PoseScope.Global(config) : PoseScope.Local(config);
            // With nothing to share, show the choices of a whole pose.
            var shown = scope.Any ? scope : PoseScope.All;
            var current = new PoseSync(shown, config ? config.size : PoseSync.Default, VRCExpressionParameters.MAX_PARAMETER_COST - others);
            bool used = active && scope.Any;
            string tip = sync
                ? T("Visible to others and to you. Select the parts to share. A larger size updates faster.",
                    "他の人にも自分にも見えます。共有する部位を選択します。サイズが大きいほど速く更新されます。")
                : T("Visible only to you. Parts selected under Global move for you too.",
                    "自分にだけ反映されます。「Global」で選んだ部位は、ここで選ばなくても自分に見えます。");
            if (VRCQWindow.Header(active, sync ? "Global" : "Local", tip,
                null, active && !used ? T("Choose at least one part", "部位を1つ以上選択してください") : null))
                Turn(root, sync, !active);
            scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.ExpandHeight(true));
            using (new EditorGUI.DisabledScope(!active))
            {
                Parts(root, scope, sync);
                if (sync) Sharing(root, scope, shown, current, config && config.size == PoseSync.Auto, least);
            }
            EditorGUILayout.EndScrollView();
        }

        // From head to toe. A part with two sides has a column for the left, both and the right,
        // like the part list on the Pose page of VRCQ.
        private static void Parts(VRCAvatarDescriptor root, PoseScope scope, bool sync)
        {
            var every = Enumerable.Range(0, (int)PoseScope.Part.None).Select(i => (PoseScope.Part)i).ToArray();
            // Toes need their leg.
            bool Free(PoseScope.Part part) => part < PoseScope.Part.LeftToes || scope.Has(part - 2);
            int total = every.Count(Free), n = every.Count(p => scope.Has(p));
            if (VRCQWindow.Group(T("Everything", "すべて"), "", n, total, n == total ? T("Clear all", "すべて解除") : T("Select all", "すべて選択")))
                Edit(root, c => {
                    bool on = n != total;
                    Set(c, sync, PoseScope.Part.Body, on);
                    Set(c, sync, PoseScope.Part.Head, on);
                    // Two sides that are on already keep their settings.
                    for (var left = PoseScope.Part.LeftArm; left < PoseScope.Part.None; left += 2)
                        if (!on || !scope.Has(left) || !scope.Has(left + 1)) SetPair(c, sync, left, on, on, true);
                });
            var titles = GUILayoutUtility.GetRect(1, 16, GUILayout.ExpandWidth(true));
            string[] sides = { T("Left", "左"), T("Both", "両方"), T("Right", "右") };
            for (int i = 0; i < 3; i++) GUI.Label(PartPicker.Cell(titles, i), sides[i], EditorStyles.centeredGreyMiniLabel);

            void Single(PoseScope.Part part, string name, string full)
            {
                bool on = scope.Has(part);
                if (PartPicker.Draw(PartPicker.Row(), part, true, true, on, name, full)) Edit(root, c => Set(c, sync, part, !on));
            }
            // Left, both and right are one control. Both goes without the other
            // two. Those can be on together, each with a setting of its own.
            void Pair(PoseScope.Part left, string name, string full)
            {
                var (l, r, both) = Chosen(root, scope, sync, left);
                var row = PartPicker.Row();
                bool Cell(int column, bool on, string title, bool enabled)
                {
                    using var off = new EditorGUI.DisabledScope(!enabled);
                    return PartPicker.Draw(PartPicker.Cell(row, column), left, column < 2, column > 0, on, name,
                        enabled ? title : T("Select the leg first.", "先に脚を選択してください。"), column, both && column != 1);
                }
                var right = left + 1;
                if (Cell(0, l, T("Left: ", "左の") + full, Free(left))) Edit(root, c => SetPair(c, sync, left, both || !l, !both && r, false));
                if (Cell(1, both, T("Both: ", "左右の") + full, Free(left) && Free(right))) Edit(root, c => SetPair(c, sync, left, !both, !both, true));
                if (Cell(2, r, T("Right: ", "右の") + full, Free(right))) Edit(root, c => SetPair(c, sync, left, !both && l, both || !r, false));
            }
            // Below the hand: all of it, then a column for each finger with all of it
            // and its joints. Two hands chosen one by one have half the width each.
            void Digits()
            {
                var (l, r, both) = Chosen(root, scope, sync, PoseScope.Part.LeftFingers);
                var area = PartPicker.Digits();
                bool two = l && r;
                VRCQWindow.Info(new Rect(area.xMax - 19, area.y, 20, 20), T("Drag across the cells to set several.\n\n", "なぞると、まとめて切り替えられます。\n\n") + (sync
                    ? T("All: a finger bends as a whole. Reaches others sooner.\n1–3: joints on their own, from the base. Takes longer.\n\nAll sends one value per finger, and one for the spread of those fingers. Joint 1 sends its bend and spread, 2 and 3 one value each.",
                        "All：指をまとめて曲げます。反映が速めです。\n1〜3：根元からの関節を別々に動かします。反映は遅めです。\n\n「All」は指ごとに 1 個と、それらの指の開きに 1 個の値を送ります。関節 1 は曲げと開きの 2 個、2 と 3 は 1 個ずつです。")
                    : T("All: the whole finger moves.\n1–3: only the chosen joints move, from the base.", "All：指全体を動かします。\n1〜3：選んだ関節だけを動かします。1 が根元です。")));
                using var off = new EditorGUI.DisabledScope(!l && !r && !both);
                for (int hand = 0; hand < (two ? 2 : 1); hand++)
                {
                    bool right = two ? hand == 1 : r;
                    var place = two ? new Rect(area.x + hand * (area.width + 16) / 2, area.y, (area.width - 16) / 2, area.height) : area;
                    int now = scope.Digits(right ? PoseScope.Part.RightFingers : PoseScope.Part.LeftFingers);
                    int next = PartPicker.Fingers(place, hand + (sync ? 2 : 0), right || !two ? 22 : 0, now, two ? right ? T("Right: ", "右の") : T("Left: ", "左の") : "");
                    if (next == now) continue;
                    Edit(root, c => {
                        // Without a finger, the hand is off.
                        if (next == 0) SetPair(c, sync, PoseScope.Part.LeftFingers, two && right, two && !right, false);
                        else SetDigits(c, sync, both || !right ? next : -1, both || right ? next : -1);
                    });
                }
            }
            Single(PoseScope.Part.Head, T("Head", "頭"), T("Head and neck", "頭と首"));
            Single(PoseScope.Part.Body, T("Body", "胴体"), T("Body and position", "胴体と位置"));
            PartPicker.Line();
            Pair(PoseScope.Part.LeftArm, T("Arm", "腕"), T("arm and wrist", "腕と手首"));
            Pair(PoseScope.Part.LeftFingers, T("Hand", "手"), T("fingers", "指"));
            Digits();
            PartPicker.Line();
            Pair(PoseScope.Part.LeftLeg, T("Leg", "脚"), T("leg and foot", "脚と足首"));
            Pair(PoseScope.Part.LeftToes, T("Toes", "つま先"), T("toes", "つま先"));
        }

        private void Sharing(VRCAvatarDescriptor root, PoseScope scope, PoseScope shown, PoseSync current, bool auto, int least)
        {
            using var off = new EditorGUI.DisabledScope(!scope.Any);
            EditorGUILayout.Space(4);
            // Only what fits, and the current one so that it does not vanish.
            // Automatic shape keys make way for a larger pose.
            int room = VRCExpressionParameters.MAX_PARAMETER_COST - least;
            var sizes = PoseSync.Sizes(shown).Select(n => new PoseSync(shown, n)).Where(n => n.width == current.width || n.Bits <= room).ToArray();
            if (VRCQWindow.Size(auto, Array.FindIndex(sizes, n => n.width == current.width), sizes.Select(n => (n.Bits, n.Cycle)).ToArray()) is int next)
                Edit(root, c => c.size = next < 0 ? PoseSync.Auto : sizes[next].width);
        }

        // Which cells of a pair are on. Both is a choice of its own, not two sides that happen to be on.
        private static (bool left, bool right, bool both) Chosen(VRCAvatarDescriptor root, PoseScope scope, bool sync, PoseScope.Part left)
        {
            bool l = scope.Has(left), r = scope.Has(left + 1);
            var c = root.GetComponent<VRCQPose>();
            bool each = c && Side(c, sync && c.separate, left) == VRCQPose.Side.Each;
            return l && r && !each ? (false, false, true) : (l, r, false);
        }

        // -1 leaves a hand as it is.
        private static void SetDigits(VRCQPose c, bool sync, int left, int right)
        {
            var all = c.everyone;
            var fingers = sync ? all.fingers : c.fingers;
            ref int a = ref sync ? ref all.leftDigits : ref c.leftDigits, b = ref sync ? ref all.rightDigits : ref c.rightDigits;
            a = left >= 0 ? left : PoseScope.Digits(a, fingers);
            b = right >= 0 ? right : PoseScope.Digits(b, fingers);
        }

        private static ref VRCQPose.Side Side(VRCQPose c, bool sync, PoseScope.Part left)
        {
            var all = c.everyone;
            if (left == PoseScope.Part.LeftArm) return ref sync ? ref all.armSide : ref c.armSide;
            if (left == PoseScope.Part.LeftFingers) return ref sync ? ref all.fingerSide : ref c.fingerSide;
            if (left == PoseScope.Part.LeftLeg) return ref sync ? ref all.legSide : ref c.legSide;
            return ref sync ? ref all.toeSide : ref c.toeSide;
        }

        private static void Set(VRCQPose c, bool sync, PoseScope.Part part, bool on)
        {
            if (part == PoseScope.Part.Head) (sync ? ref c.everyone.head : ref c.head) = on;
            else (sync ? ref c.everyone.body : ref c.body) = on;
        }

        private static void SetPair(VRCQPose c, bool sync, PoseScope.Part part, bool left, bool right, bool both)
        {
            var all = c.everyone;
            ref var side = ref Side(c, sync, part);
            var before = side;
            bool any = left || right;
            side = both || !any ? VRCQPose.Side.Both : left && right ? VRCQPose.Side.Each : left ? VRCQPose.Side.Left : VRCQPose.Side.Right;
            if (part == PoseScope.Part.LeftArm) (sync ? ref all.arms : ref c.arms) = any;
            else if (part == PoseScope.Part.LeftLeg) (sync ? ref all.legs : ref c.legs) = any;
            else if (part == PoseScope.Part.LeftToes) (sync ? ref all.toes : ref c.toes) = any;
            else
            {
                // A hand keeps its fingers. One that was off starts with one bend per finger.
                ref var fingers = ref sync ? ref all.fingers : ref c.fingers;
                bool l = fingers != VRCQPose.Fingers.Off && before != VRCQPose.Side.Right, r = fingers != VRCQPose.Fingers.Off && before != VRCQPose.Side.Left;
                int a = l ? PoseScope.Digits(sync ? all.leftDigits : c.leftDigits, fingers) : PoseScope.AsOne;
                int b = r ? PoseScope.Digits(sync ? all.rightDigits : c.rightDigits, fingers) : PoseScope.AsOne;
                if (both) a = b = l ? a : b;
                SetDigits(c, sync, a, b);
                fingers = any ? VRCQPose.Fingers.Curl : VRCQPose.Fingers.Off;
            }
        }

        private static void Edit(VRCAvatarDescriptor root, Action<VRCQPose> change)
        {
            var config = root.GetComponent<VRCQPose>();
            if (!config) config = Undo.AddComponent<VRCQPose>(root.gameObject);
            Undo.RecordObject(config, "VRCQ Runtime Pose");
            if (!config.separate)
            {
                config.everyone = new VRCQPose.Parts {
                    body = config.body, head = config.head, arms = config.arms, legs = config.legs, toes = config.toes, fingers = config.fingers,
                    leftDigits = config.leftDigits, rightDigits = config.rightDigits,
                    armSide = config.armSide, legSide = config.legSide, toeSide = config.toeSide, fingerSide = config.fingerSide
                };
                config.separate = true;
            }
            change(config);
            PrefabUtility.RecordPrefabInstancePropertyModifications(config);
            EditorUtility.SetDirty(config);
        }
    }
}
#endif
