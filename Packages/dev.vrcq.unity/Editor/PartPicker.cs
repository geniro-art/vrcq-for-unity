#if UNITY_EDITOR_WIN
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace VRCQ.Editor
{
    // The cells of the part list. Each shows a body with its part marked, like
    // the icons on the Pose page of VRCQ (ui/icons.ts).
    internal static class PartPicker
    {
        internal static Rect Row() => GUILayoutUtility.GetRect(1, 28, GUILayout.ExpandWidth(true));

        // Three joined cells, whose borders lie on each other.
        internal static Rect Cell(Rect row, int column)
        {
            float width = Mathf.Floor((row.width - 2) / 3);
            return new Rect(row.x + 2 + column * (width - 1), row.y + 1, width, row.height - 3);
        }

        private static Vector4 Ends(bool first, bool last) => new Vector4(first ? 4 : 0, last ? 4 : 0, last ? 4 : 0, first ? 4 : 0);

        private const int DigitRow = 21;
        // While the mouse is down: the hand, and whether it turns cells on.
        private static int painting = -1;
        private static bool paint;

        internal static Rect Digits()
        {
            var row = GUILayoutUtility.GetRect(1, 6 * DigitRow + 3, GUILayout.ExpandWidth(true));
            return new Rect(row.x + 2, row.y + 3, row.width - 4, row.height - 6);
        }

        // All of the hand, the names of the fingers, and for each of them all of it and
        // its joints 1 to 3. spare: room to leave at the upper right. Gives the fingers as in PoseScope, changed by a press or a drag.
        internal static int Fingers(Rect area, int hand, float spare, int digits, string side)
        {
            var e = Event.current;
            if (e.rawType == EventType.MouseUp) painting = -1;
            bool narrow = area.width < 170;
            string[] names = narrow
                ? VRCQWindow.T("T I M R L", "親 人 中 薬 小").Split(' ')
                : VRCQWindow.T("Thumb Index Middle Ring Little", "親指 人差し指 中指 薬指 小指").Split(' ');
            string[] full = VRCQWindow.T("Thumb Index Middle Ring Little", "親指 人差し指 中指 薬指 小指").Split(' ');
            var small = new GUIStyle(EditorStyles.centeredGreyMiniLabel) { padding = new RectOffset(), clipping = TextClipping.Overflow };
            if (!narrow) small.fontSize = 9;

            bool Cell(Rect rect, bool on, bool faint, string text, string tip, Vector4 round, bool drag)
            {
                GUI.Label(rect, new GUIContent("", tip));
                if (GUI.enabled) EditorGUIUtility.AddCursorRect(rect, MouseCursor.Link);
                bool over = rect.Contains(e.mousePosition);
                if (e.type == EventType.Repaint)
                {
                    VRCQWindow.Box(rect, on, over, round);
                    var style = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter, padding = new RectOffset() };
                    if (on) style.normal.textColor = Color.white;
                    else if (faint) style.normal.textColor *= new Color(1, 1, 1, .45f);
                    style.hover.textColor = style.normal.textColor;
                    GUI.Label(rect, text, style);
                }
                if (!GUI.enabled || !over || e.button != 0) return false;
                if (e.type == EventType.MouseDown)
                {
                    painting = drag ? hand : -1;
                    paint = !on;
                    e.Use();
                    return true;
                }
                if (e.type != EventType.MouseDrag || !drag || painting != hand || on == paint) return false;
                e.Use();
                return true;
            }

            bool whole = digits == PoseScope.AsOne;
            int result = digits;
            if (Cell(new Rect(area.x, area.y, area.width - spare, DigitRow - 1), whole, digits != 0 && !whole, side == "" ? "All" : side.TrimEnd(' ', ':', 'の') + " All",
                side + VRCQWindow.T("all fingers", "すべての指"), Vector4.one * 4, false)) result = whole ? 0 : PoseScope.AsOne;
            const float gap = 4;
            float width = Mathf.Floor((area.width + gap) / 5);
            for (int finger = 0; finger < 5; finger++)
            {
                float x = area.x + finger * width, w = finger == 4 ? area.xMax - x : width - gap;
                GUI.Label(new Rect(x, area.y + DigitRow, w, DigitRow - 2), names[finger], small);
                int own = digits >> finger * 4 & 15;
                for (int i = 0; i < 4; i++)
                {
                    bool on = (own >> i & 1) != 0;
                    var round = new Vector4(i == 0 ? 4 : 0, i == 0 ? 4 : 0, i == 3 ? 4 : 0, i == 3 ? 4 : 0);
                    if (!Cell(new Rect(x, area.y + 2 * DigitRow - 2 + i * (DigitRow - 1), w, DigitRow), on, own != 0 && !on && (i == 0 || (own & 1) != 0),
                        i == 0 ? "All" : i.ToString(), side + full[finger] + (i == 0 ? "" : VRCQWindow.T($", joint {i}", $"の関節 {i}")), round, true)) continue;
                    // All of a finger goes without its joints.
                    int next = !on ? i == 0 ? 1 : own & 14 | 1 << i : own & ~(1 << i);
                    result = digits & ~(15 << finger * 4) | next << finger * 4;
                }
            }
            return result;
        }

        internal static void Line()
        {
            var row = GUILayoutUtility.GetRect(1, 7, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(new Rect(row.x + 2, row.y + 3, row.width - 4, 1), VRCQWindow.Rim);
        }

        // left and right are the marked sides. faint: another cell of the row stands for this one. True when it was pressed.
        internal static bool Draw(Rect rect, PoseScope.Part part, bool left, bool right, bool on, string name, string tip,
            int column = -1, bool faint = false)
        {
            if (part <= PoseScope.Part.Head) rect = new Rect(rect.x + 2, rect.y + 1, rect.width - 4, rect.height - 3);
            bool pressed = GUI.Button(rect, new GUIContent("", tip), GUIStyle.none);
            if (GUI.enabled) EditorGUIUtility.AddCursorRect(rect, MouseCursor.Link);
            if (Event.current.type != EventType.Repaint) return pressed;
            VRCQWindow.Box(rect, on, rect.Contains(Event.current.mousePosition), column < 0 ? Vector4.one * 4 : Ends(column == 0, column == 2));
            var style = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset() };
            if (on) style.normal.textColor = Color.white;
            else if (faint) style.normal.textColor *= new Color(1, 1, 1, .45f);
            style.hover.textColor = style.normal.textColor;
            var text = new GUIContent(name);
            float size = 20, width = size + 4 + style.CalcSize(text).x;
            float x = rect.x + Mathf.Max(3, (rect.width - width) / 2);
            Icon(new Rect(x, rect.y + (rect.height - size) / 2, size, size), part, left, right, on ? Color.white : style.normal.textColor);
            GUI.Label(new Rect(x + size + 4, rect.y, rect.xMax - x - size - 4, rect.height), text, style);
            return pressed;
        }

        // Seen from behind, like one's own body, so the left is on the left. Points of a 24-unit square.
        private static readonly Vector2[] Spine = { new Vector2(12, 6.5f), new Vector2(12, 14.5f) };
        private static readonly Vector2[] Arm = { new Vector2(12, 8.5f), new Vector2(8, 8.5f), new Vector2(6.5f, 12), new Vector2(5.5f, 15.5f) };
        private static readonly Vector2[] Leg = { new Vector2(12, 14.5f), new Vector2(9.5f, 14.5f), new Vector2(9, 18), new Vector2(8.5f, 22) };

        private static void Icon(Rect rect, PoseScope.Part part, bool left, bool right, Color color)
        {
            float unit = rect.width / 24;
            if (!GUI.enabled) color.a *= .45f;
            Color dim = color, strong = color;
            dim.a *= .4f;
            Vector3 At(Vector2 p, bool mirror) => new Vector3(rect.x + (mirror ? 24 - p.x : p.x) * unit, rect.y + p.y * unit);
            void Path(Vector2[] points, bool mirror, bool marked)
            {
                Handles.color = marked ? strong : dim;
                Handles.DrawAAPolyLine(marked ? 4f : 1.6f, points.Select(p => At(p, mirror)).ToArray());
            }
            using var drawing = new Handles.DrawingScope(color);
            bool head = part == PoseScope.Part.Head;
            Path(Spine, false, part == PoseScope.Part.Body);
            foreach (bool mirror in new[] { false, true })
            {
                bool marked = mirror ? right : left;
                Path(Arm, mirror, marked && part == PoseScope.Part.LeftArm);
                Path(Leg, mirror, marked && part == PoseScope.Part.LeftLeg);
                if (!marked || part != PoseScope.Part.LeftFingers && part != PoseScope.Part.LeftToes) continue;
                Handles.color = strong;
                Handles.DrawSolidDisc(At((part == PoseScope.Part.LeftToes ? Leg : Arm)[3], mirror), Vector3.forward, 2.8f * unit);
            }
            Handles.color = head ? strong : dim;
            var middle = At(new Vector2(12, 4), false);
            if (head) Handles.DrawSolidDisc(middle, Vector3.forward, 3 * unit);
            else Handles.DrawWireDisc(middle, Vector3.forward, 2.5f * unit, 1.4f);
        }
    }
}
#endif
