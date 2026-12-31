#if UNITY_EDITOR_WIN
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace VRCQ.Editor
{
    // The icons of the pages in VRCQ, on the same 24 x 24 grid with lines 2 wide.
    // Painted once for each size on screen, so they are smooth and take any color.
    internal static class Icons
    {
        internal enum Name { Overview, Shape, Pose, Object, Expression }

        private static readonly Dictionary<(Name, int), Texture2D> painted = new Dictionary<(Name, int), Texture2D>();

        internal static void Draw(Name name, Rect rect, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            int size = Mathf.Max(1, Mathf.RoundToInt(rect.width * EditorGUIUtility.pixelsPerPoint));
            if (!painted.TryGetValue((name, size), out var texture) || !texture) painted[(name, size)] = texture = Paint(name, size);
            if (!GUI.enabled) color.a *= .45f;
            GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill, true, 0, color, 0, 0);
        }

        private static Texture2D Paint(Name name, int size)
        {
            var lines = Lines(name);
            var pixels = new Color32[size * size];
            float scale = size / 24f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2(x + .5f, size - y - .5f) / scale;
                    float distance = float.MaxValue;
                    foreach (var line in lines)
                        for (int i = 1; i < line.Length; i++)
                        {
                            Vector2 a = line[i - 1], along = line[i] - a;
                            float t = Mathf.Clamp01(Vector2.Dot(p - a, along) / along.sqrMagnitude);
                            distance = Mathf.Min(distance, (p - a - along * t).magnitude);
                        }
                    // The edge of a line covers a part of its pixel.
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01((1 - distance) * scale + .5f)));
                }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        private static List<Vector2[]> Lines(Name name)
        {
            var lines = new List<Vector2[]>();
            void Line(params float[] p)
            {
                var points = new Vector2[p.Length / 2];
                for (int i = 0; i < points.Length; i++) points[i] = new Vector2(p[2 * i], p[2 * i + 1]);
                lines.Add(points);
            }
            // Degrees go clockwise from the right.
            void Arc(float x, float y, float r, float from = 0, float to = 360)
            {
                var points = new Vector2[25];
                for (int i = 0; i < points.Length; i++)
                {
                    float angle = Mathf.Lerp(from, to, i / 24f) * Mathf.Deg2Rad;
                    points[i] = new Vector2(x + r * Mathf.Cos(angle), y + r * Mathf.Sin(angle));
                }
                lines.Add(points);
            }
            void Box(float x, float y, float w, float h) => Line(x, y, x + w, y, x + w, y + h, x, y + h, x, y);
            switch (name)
            {
                case Name.Overview:
                    Box(3, 3, 7, 9); Box(14, 3, 7, 5); Box(14, 12, 7, 9); Box(3, 16, 7, 5);
                    break;
                case Name.Shape:
                    // A square with a point on each corner. A shape key pulls in its right side.
                    Arc(4, 4, 2); Arc(20, 4, 2); Arc(20, 20, 2); Arc(4, 20, 2);
                    Line(6, 4, 18, 4); Line(4, 6, 4, 18); Line(6, 20, 18, 20);
                    var bend = new Vector2[13];
                    for (int i = 0; i < bend.Length; i++)
                    {
                        float t = i / 12f;
                        bend[i] = new Vector2(19.2f - 14 * t * (1 - t), 5.9f + 12.2f * t);
                    }
                    lines.Add(bend);
                    break;
                case Name.Pose:
                    Arc(12, 4.5f, 2.5f);
                    Line(3, 8, 12, 10, 21, 8); Line(12, 10, 12, 15, 7, 22); Line(12, 15, 17, 22);
                    break;
                case Name.Object:
                    Line(12, 3, 2, 8, 12, 13, 22, 8, 12, 3); Line(2, 12, 12, 17, 22, 12); Line(2, 16, 12, 21, 22, 16);
                    break;
                case Name.Expression:
                    Arc(12, 12, 10); Line(9, 9, 9, 10); Line(15, 9, 15, 10); Arc(12, 11, 6, 41.8f, 138.2f);
                    break;
            }
            return lines;
        }
    }
}
#endif
