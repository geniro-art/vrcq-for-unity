using System;
using UnityEngine;
using VRC.SDKBase;

namespace VRCQ
{
    // The SDK removes the marker and its TextAsset references from the uploaded copy.
    [DisallowMultipleComponent, AddComponentMenu("Geniro/VRCQ Manifest")]
    public sealed class VRCQManifest : MonoBehaviour, IEditorOnly
    {
        public enum Kind { Toggle, Hold, Float, Int }
        public enum Key
        {
            None, MouseLeft, MouseRight, MouseMiddle, Mouse4, Mouse5, Space,
            F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12,
            Q, E, Digit1, Digit2, Digit3, Alt,
            H, J, T,
            // Keep the original serialized numbers above. New entries use
            // 0x100 + the Windows virtual-key code, independent of list order.
            Cancel = 0x103, Backspace = 0x108, Tab = 0x109, Clear = 0x10C, Enter = 0x10D, Shift = 0x110,
            Ctrl = 0x111, Pause = 0x113, CapsLock = 0x114, Kana = 0x115, ImeOn = 0x116, Junja = 0x117,
            Final = 0x118, Kanji = 0x119, ImeOff = 0x11A, Escape = 0x11B, Convert = 0x11C,
            NonConvert = 0x11D, Accept = 0x11E, ModeChange = 0x11F, PageUp = 0x121, PageDown = 0x122,
            End = 0x123, Home = 0x124, ArrowLeft = 0x125, ArrowUp = 0x126, ArrowRight = 0x127,
            ArrowDown = 0x128, Select = 0x129, Print = 0x12A, Execute = 0x12B, PrintScreen = 0x12C,
            Insert = 0x12D, Delete = 0x12E, Help = 0x12F, Digit0 = 0x130, Digit4 = 0x134, Digit5 = 0x135,
            Digit6 = 0x136, Digit7 = 0x137, Digit8 = 0x138, Digit9 = 0x139, A = 0x141, B = 0x142, C = 0x143,
            D = 0x144, F = 0x146, G = 0x147, I = 0x149, K = 0x14B, L = 0x14C, M = 0x14D, N = 0x14E,
            O = 0x14F, P = 0x150, R = 0x152, S = 0x153, U = 0x155, V = 0x156, W = 0x157, X = 0x158,
            Y = 0x159, Z = 0x15A, MetaLeft = 0x15B, MetaRight = 0x15C, ContextMenu = 0x15D, Sleep = 0x15F,
            Numpad0 = 0x160, Numpad1 = 0x161, Numpad2 = 0x162, Numpad3 = 0x163, Numpad4 = 0x164,
            Numpad5 = 0x165, Numpad6 = 0x166, Numpad7 = 0x167, Numpad8 = 0x168, Numpad9 = 0x169,
            NumpadMultiply = 0x16A, NumpadAdd = 0x16B, NumpadSeparator = 0x16C, NumpadSubtract = 0x16D,
            NumpadDecimal = 0x16E, NumpadDivide = 0x16F, F13 = 0x17C, F14 = 0x17D, F15 = 0x17E, F16 = 0x17F,
            F17 = 0x180, F18 = 0x181, F19 = 0x182, F20 = 0x183, F21 = 0x184, F22 = 0x185, F23 = 0x186,
            F24 = 0x187, NumLock = 0x190, ScrollLock = 0x191, ShiftLeft = 0x1A0, ShiftRight = 0x1A1,
            ControlLeft = 0x1A2, ControlRight = 0x1A3, AltLeft = 0x1A4, AltRight = 0x1A5,
            BrowserBack = 0x1A6, BrowserForward = 0x1A7, BrowserRefresh = 0x1A8, BrowserStop = 0x1A9,
            BrowserSearch = 0x1AA, BrowserFavorites = 0x1AB, BrowserHome = 0x1AC, VolumeMute = 0x1AD,
            VolumeDown = 0x1AE, VolumeUp = 0x1AF, MediaTrackNext = 0x1B0, MediaTrackPrevious = 0x1B1,
            MediaStop = 0x1B2, MediaPlayPause = 0x1B3, LaunchMail = 0x1B4, LaunchMediaPlayer = 0x1B5,
            LaunchApp1 = 0x1B6, LaunchApp2 = 0x1B7, Semicolon = 0x1BA, Equal = 0x1BB, Comma = 0x1BC,
            Minus = 0x1BD, Period = 0x1BE, Slash = 0x1BF, Backquote = 0x1C0, BracketLeft = 0x1DB,
            Backslash = 0x1DC, BracketRight = 0x1DD, Quote = 0x1DE, Oem8 = 0x1DF, IntlBackslash = 0x1E2,
            Process = 0x1E5, Packet = 0x1E7, Attn = 0x1F6, CrSel = 0x1F7, ExSel = 0x1F8, EraseEof = 0x1F9,
            Play = 0x1FA, Zoom = 0x1FB, NoName = 0x1FC, Pa1 = 0x1FD, OemClear = 0x1FE
        }

        [Serializable]
        public sealed class Control
        {
            [Tooltip("Expression parameter name. VRCQ adds /avatar/parameters/ automatically.")]
            public string parameter;
            [Tooltip("Leave empty to use the parameter name.")]
            public string label;
            public Kind kind;
            [Tooltip("Optional shortcut for Hold or Toggle, subject to VRCQ input permission.")]
            public Key key;
            public float min;
            public float max = 1;
        }

        [Tooltip("Leave empty to use the GameObject name.")]
        public string displayName;
        public Control[] controls = Array.Empty<Control>();
        [Tooltip("Optional VRCQ manifest JSON files. All active markers on the avatar are combined.")]
        public TextAsset[] manifests = Array.Empty<TextAsset>();
    }
}
