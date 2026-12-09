using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

public enum GameAction
{
    MoveForward, MoveBackward, MoveLeft, MoveRight, Jump,
    ChargeAndFire, AimLine, Interact, CancelThrow,
    ChatToggle, MiniMapToggle, MiniMapZoomIn, MiniMapZoomOut,
    Slot1, Slot2, Slot3, PreviousSlot, NextSlot, CameraZoomModifier,
    EmoteWheel
}

public enum ControllerLabelType
{
    Auto = 0,
    Xbox = 1,
    PlayStation = 2,
    Nintendo = 3
}

public enum PadButton
{
    None = 0,
    South,          // Xbox: A / PS: × / Nintendo: B
    East,           // Xbox: B / PS: ○ / Nintendo: A
    West,           // Xbox: X / PS: □ / Nintendo: Y
    North,          // Xbox: Y / PS: △ / Nintendo: X
    LeftShoulder,   // LB / L1 / L
    RightShoulder,  // RB / R1 / R
    LeftTrigger,    // LT / L2 / ZL
    RightTrigger,   // RT / R2 / ZR
    LeftStickPress, // L3 / LS押し込み
    RightStickPress,// R3 / RS押し込み
    DpadUp,
    DpadDown,
    DpadLeft,
    DpadRight,
    Start,          // Menu / Options / +
    Select          // View / Share / -
}

public static class KeyConfigManager
{
    #region キーボード・マウス バインディング
    public struct Binding
    {
        public bool isMouse;
        public bool isScroll;
        public Key key;
        public int mouseButton;
        public int scrollDirection;

        public bool IsNone => !isMouse && !isScroll && key == Key.None;

        public static Binding None => new Binding { key = Key.None };
        public static Binding FromKey(Key value) => new Binding { key = value };
        public static Binding FromMouse(int button) => new Binding { isMouse = true, mouseButton = button };
        public static Binding FromScroll(int direction) => new Binding { isScroll = true, scrollDirection = direction >= 0 ? 1 : -1 };

        public string Serialize()
        {
            if (IsNone) return "N";
            if (isScroll) return $"S:{scrollDirection}";
            if (isMouse) return $"M:{mouseButton}";
            return $"K:{key}";
        }

        public static bool TryDeserialize(string raw, out Binding result)
        {
            result = default;
            if (string.IsNullOrEmpty(raw)) return false;
            if (raw == "N") { result = None; return true; }
            if (raw.Length < 3) return false;
            if (raw.StartsWith("M:") && int.TryParse(raw.Substring(2), out int m) && m >= 0 && m <= 4)
            { result = FromMouse(m); return true; }
            if (raw.StartsWith("S:") && int.TryParse(raw.Substring(2), out int s) && (s == 1 || s == -1))
            { result = FromScroll(s); return true; }
            if (raw.StartsWith("K:") && Enum.TryParse(raw.Substring(2), out Key k) && k != Key.None)
            { result = FromKey(k); return true; }
            return false;
        }

        public bool EqualsBinding(Binding other)
        {
            if (IsNone || other.IsNone) return false;
            if (isScroll || other.isScroll)
                return isScroll && other.isScroll && scrollDirection == other.scrollDirection;
            if (isMouse || other.isMouse)
                return isMouse && other.isMouse && mouseButton == other.mouseButton;
            return !isMouse && !other.isMouse && key == other.key;
        }

        public string ToDisplayString()
        {
            if (IsNone) return "未設定";
            if (isScroll) return scrollDirection > 0 ? "ホイール上" : "ホイール下";
            if (isMouse) return mouseButton switch
            {
                0 => "左クリック",
                1 => "右クリック",
                2 => "中クリック",
                3 => "マウス戻る",
                4 => "マウス進む",
                _ => $"Mouse {mouseButton}"
            };
            return key switch
            {
                Key.Space => "Space",
                Key.Enter => "Enter",
                Key.Tab => "Tab",
                Key.Backspace => "Backspace",
                Key.LeftShift => "L-Shift",
                Key.RightShift => "R-Shift",
                Key.LeftCtrl => "L-Ctrl",
                Key.RightCtrl => "R-Ctrl",
                Key.LeftAlt => "L-Alt",
                Key.RightAlt => "R-Alt",
                Key.UpArrow => "↑",
                Key.DownArrow => "↓",
                Key.LeftArrow => "←",
                Key.RightArrow => "→",
                Key.Digit0 => "0", Key.Digit1 => "1", Key.Digit2 => "2", Key.Digit3 => "3", Key.Digit4 => "4",
                Key.Digit5 => "5", Key.Digit6 => "6", Key.Digit7 => "7", Key.Digit8 => "8", Key.Digit9 => "9",
                Key.Numpad0 => "Num 0", Key.Numpad1 => "Num 1", Key.Numpad2 => "Num 2", Key.Numpad3 => "Num 3",
                Key.Numpad4 => "Num 4", Key.Numpad5 => "Num 5", Key.Numpad6 => "Num 6", Key.Numpad7 => "Num 7",
                Key.Numpad8 => "Num 8", Key.Numpad9 => "Num 9",
                Key.NumpadPlus => "Num +", Key.NumpadMinus => "Num -",
                Key.NumpadMultiply => "Num *", Key.NumpadDivide => "Num /",
                Key.NumpadEnter => "Num Enter", Key.NumpadPeriod => "Num .",
                _ => key.ToString()
            };
        }
    }
    #endregion

    #region コントローラー バインディング
    public struct PadBinding
    {
        public PadButton button;
        public bool IsNone => button == PadButton.None;

        public static PadBinding None => new PadBinding { button = PadButton.None };
        public static PadBinding FromButton(PadButton btn) => new PadBinding { button = btn };

        public string Serialize() => IsNone ? "N" : $"P:{button}";

        public static bool TryDeserialize(string raw, out PadBinding result)
        {
            result = default;
            if (string.IsNullOrEmpty(raw)) return false;
            if (raw == "N") { result = None; return true; }
            if (raw.StartsWith("P:") && Enum.TryParse(raw.Substring(2), out PadButton btn))
            {
                result = FromButton(btn);
                return true;
            }
            return false;
        }

        public bool EqualsBinding(PadBinding other) => !IsNone && !other.IsNone && button == other.button;

        public string ToDisplayString()
        {
            if (IsNone) return "未設定";
            return GetPadButtonLabel(button, GetEffectiveControllerType());
        }
    }
    #endregion

    public static bool IsRebinding { get; set; }
    public static int LastRebindEndFrame { get; private set; } = -1;
    public static bool IsRebindingOrJustEnded => IsRebinding || Time.frameCount == LastRebindEndFrame;

    public static event Action OnCancelRebindRequested;
    public static event Action OnBindingsChanged;

    // マウス・カメラ設定
    private static float _mouseSensitivity = 1f;
    private static bool _invertCameraY;

    // コントローラー設定
    private static float _padSensitivity = 1.2f;
    private static bool _padInvertCameraY;
    private static float _stickDeadzone = 0.18f;
    private static ControllerLabelType _labelType = ControllerLabelType.Auto;

    private static bool _hasPendingSave;
    private const float EmoteHoldThreshold = 1.0f; // エモート表示までの長押し秒数
    private static int _lastPadSmartUpdateFrame = -1;
    private static bool _l1Holding;
    private static float _l1HoldTimer;
    private static bool _l1ConsumedByZoom;
    private static bool _l1EmoteWheelOpened;

    public static bool PadPreviousSlotTriggeredThisFrame { get; private set; }
    public static bool PadEmoteConfirmRequestedThisFrame { get; private set; }
    public static bool IsPadZooming => _l1ConsumedByZoom;

    public static float MouseSensitivity { get { EnsureInit(); return _mouseSensitivity; } }
    public static bool InvertCameraY { get { EnsureInit(); return _invertCameraY; } }
    public static float PadSensitivity { get { EnsureInit(); return _padSensitivity; } }
    public static bool PadInvertCameraY { get { EnsureInit(); return _padInvertCameraY; } }
    public static float StickDeadzone { get { EnsureInit(); return _stickDeadzone; } }
    public static ControllerLabelType LabelType { get { EnsureInit(); return _labelType; } }

    // 移動4方向は左スティックで制御するため、ボタン割り当て対象外にする場合に利用
    public static bool IsStickMoveAction(GameAction action) =>
        action == GameAction.MoveForward ||
        action == GameAction.MoveBackward ||
        action == GameAction.MoveLeft ||
        action == GameAction.MoveRight;

    private static readonly HashSet<GameAction> HoldActions = new()
    {
        GameAction.MoveForward, GameAction.MoveBackward, GameAction.MoveLeft, GameAction.MoveRight,
        GameAction.ChargeAndFire, GameAction.AimLine, GameAction.CameraZoomModifier, GameAction.EmoteWheel
    };

    private static readonly HashSet<Key> ExcludedKeys = new()
    {
        Key.None, Key.Escape, Key.LeftMeta, Key.RightMeta, Key.IMESelected,
        Key.CapsLock, Key.NumLock, Key.ScrollLock, Key.PrintScreen, Key.Pause, Key.ContextMenu
    };

    private static readonly Dictionary<GameAction, Binding> Defaults = new()
    {
        { GameAction.MoveForward, Binding.FromKey(Key.W) },
        { GameAction.MoveBackward, Binding.FromKey(Key.S) },
        { GameAction.MoveLeft, Binding.FromKey(Key.A) },
        { GameAction.MoveRight, Binding.FromKey(Key.D) },
        { GameAction.Jump, Binding.FromKey(Key.Space) },
        { GameAction.ChargeAndFire, Binding.FromMouse(0) },
        { GameAction.AimLine, Binding.FromMouse(1) },
        { GameAction.Interact, Binding.FromKey(Key.E) },
        { GameAction.CancelThrow, Binding.FromKey(Key.F) },
        { GameAction.ChatToggle, Binding.FromKey(Key.T) },
        { GameAction.MiniMapToggle, Binding.FromKey(Key.M) },
        { GameAction.MiniMapZoomIn, Binding.FromKey(Key.NumpadPlus) },
        { GameAction.MiniMapZoomOut, Binding.FromKey(Key.NumpadMinus) },
        { GameAction.Slot1, Binding.FromKey(Key.Digit1) },
        { GameAction.Slot2, Binding.FromKey(Key.Digit2) },
        { GameAction.Slot3, Binding.FromKey(Key.Digit3) },
        { GameAction.PreviousSlot, Binding.FromScroll(1) },
        { GameAction.NextSlot, Binding.FromScroll(-1) },
        { GameAction.CameraZoomModifier, Binding.FromKey(Key.LeftCtrl) },
        { GameAction.EmoteWheel, Binding.FromKey(Key.R) }
    };

    // コントローラーの初期割り当て（アクションゲーム標準配置）
    private static readonly Dictionary<GameAction, PadBinding> PadDefaults = new()
    {
        { GameAction.MoveForward, PadBinding.None },  // 左スティック操作
        { GameAction.MoveBackward, PadBinding.None }, // 左スティック操作
        { GameAction.MoveLeft, PadBinding.None },     // 左スティック操作
        { GameAction.MoveRight, PadBinding.None },    // 左スティック操作
        { GameAction.Jump, PadBinding.FromButton(PadButton.South) },            // A / × / B
        { GameAction.ChargeAndFire, PadBinding.FromButton(PadButton.RightTrigger) }, // RT / R2 / ZR
        { GameAction.AimLine, PadBinding.FromButton(PadButton.LeftTrigger) },   // LT / L2 / ZL
        { GameAction.Interact, PadBinding.FromButton(PadButton.West) },         // X / □ / Y
        { GameAction.CancelThrow, PadBinding.FromButton(PadButton.East) },      // B / ○ / A
        { GameAction.ChatToggle, PadBinding.FromButton(PadButton.Select) },     // View / Share / -
        { GameAction.MiniMapToggle, PadBinding.FromButton(PadButton.DpadDown) },
        { GameAction.MiniMapZoomIn, PadBinding.FromButton(PadButton.DpadUp) },
        { GameAction.MiniMapZoomOut, PadBinding.None },
        { GameAction.Slot1, PadBinding.None },
        { GameAction.Slot2, PadBinding.None },
        { GameAction.Slot3, PadBinding.None },
        { GameAction.PreviousSlot, PadBinding.FromButton(PadButton.LeftShoulder) },  // LB / L1 / L
        { GameAction.NextSlot, PadBinding.FromButton(PadButton.RightShoulder) },     // RB / R1 / R
        { GameAction.CameraZoomModifier, PadBinding.FromButton(PadButton.RightStickPress) }, // R3
        { GameAction.EmoteWheel, PadBinding.FromButton(PadButton.North) }       // Y / △ / X
    };

    private static readonly Dictionary<GameAction, Binding> Current = new();
    private static readonly Dictionary<GameAction, PadBinding> CurrentPad = new();
    private static bool _initialized;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void InitOnLoad()
    {
        IsRebinding = false;
        LastRebindEndFrame = -1;
        _hasPendingSave = false;
        LoadAll();
    }

    public static bool AllowsScroll(GameAction action) => !HoldActions.Contains(action);

    public static string GetActionLabel(GameAction action) => action switch
    {
        GameAction.MoveForward => "前進",
        GameAction.MoveBackward => "後退",
        GameAction.MoveLeft => "左移動",
        GameAction.MoveRight => "右移動",
        GameAction.Jump => "ジャンプ",
        GameAction.ChargeAndFire => "投球溜め / アイテム使用",
        GameAction.AimLine => "軌道予測線 (エイム)",
        GameAction.Interact => "拾う / インタラクト",
        GameAction.CancelThrow => "投球キャンセル",
        GameAction.ChatToggle => "チャットを開く",
        GameAction.MiniMapToggle => "ミニマップ切替",
        GameAction.MiniMapZoomIn => "ミニマップ拡大",
        GameAction.MiniMapZoomOut => "ミニマップ縮小",
        GameAction.Slot1 => "アイテムスロット 1",
        GameAction.Slot2 => "アイテムスロット 2",
        GameAction.Slot3 => "アイテムスロット 3",
        GameAction.PreviousSlot => "前のスロット",
        GameAction.NextSlot => "次のスロット",
        GameAction.CameraZoomModifier => "カメラズーム修飾キー",
        GameAction.EmoteWheel => "エモートホイール",
        _ => action.ToString()
    };

    private static void EnsureInit()
    {
        if (!_initialized) LoadAll();
    }

    public static void LoadAll()
    {
        _initialized = true;
        Current.Clear();
        CurrentPad.Clear();

        foreach (var pair in Defaults)
        {
            string saved = PlayerPrefs.GetString($"KEYBIND_{pair.Key}", "");
            if (Binding.TryDeserialize(saved, out Binding b) && (!b.isScroll || AllowsScroll(pair.Key)))
                Current[pair.Key] = b;
            else
                Current[pair.Key] = pair.Value;
        }

        foreach (var pair in PadDefaults)
        {
            string savedPad = PlayerPrefs.GetString($"PADBIND_{pair.Key}", "");
            if (PadBinding.TryDeserialize(savedPad, out PadBinding pb))
                CurrentPad[pair.Key] = pb;
            else
                CurrentPad[pair.Key] = pair.Value;
        }

        _mouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat("KEYBIND_SENSITIVITY", 1f), 0.2f, 3f);
        _invertCameraY = PlayerPrefs.GetInt("KEYBIND_INVERT_Y", 0) == 1;

        _padSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat("PAD_SENSITIVITY", 1.2f), 0.2f, 4f);
        _padInvertCameraY = PlayerPrefs.GetInt("PAD_INVERT_Y", 0) == 1;
        _stickDeadzone = Mathf.Clamp(PlayerPrefs.GetFloat("PAD_DEADZONE", 0.18f), 0.05f, 0.5f);
        _labelType = (ControllerLabelType)Mathf.Clamp(PlayerPrefs.GetInt("PAD_LABEL_TYPE", 0), 0, 3);
    }

    #region 機種自動判別 & ボタン表記
    public static ControllerLabelType GetEffectiveControllerType()
    {
        EnsureInit();
        if (_labelType != ControllerLabelType.Auto)
            return _labelType;

        Gamepad pad = Gamepad.current;
        if (pad == null) return ControllerLabelType.Xbox;

        string info = $"{pad.layout} {pad.description.manufacturer} {pad.description.product}".ToLowerInvariant();

        if (info.Contains("dualshock") || info.Contains("dualsense") || info.Contains("sony") || info.Contains("playstation") || info.Contains("ps4") || info.Contains("ps5"))
            return ControllerLabelType.PlayStation;

        if (info.Contains("switch") || info.Contains("nintendo") || info.Contains("joy-con") || info.Contains("pro controller"))
            return ControllerLabelType.Nintendo;

        return ControllerLabelType.Xbox;
    }

    public static string GetPadButtonLabel(PadButton button, ControllerLabelType type)
    {
        return button switch
        {
            PadButton.South => type switch
            {
                ControllerLabelType.PlayStation => "× ボタン",
                ControllerLabelType.Nintendo => "B ボタン",
                _ => "A ボタン"
            },
            PadButton.East => type switch
            {
                ControllerLabelType.PlayStation => "○ ボタン",
                ControllerLabelType.Nintendo => "A ボタン",
                _ => "B ボタン"
            },
            PadButton.West => type switch
            {
                ControllerLabelType.PlayStation => "□ ボタン",
                ControllerLabelType.Nintendo => "Y ボタン",
                _ => "X ボタン"
            },
            PadButton.North => type switch
            {
                ControllerLabelType.PlayStation => "△ ボタン",
                ControllerLabelType.Nintendo => "X ボタン",
                _ => "Y ボタン"
            },
            PadButton.LeftShoulder => type switch
            {
                ControllerLabelType.PlayStation => "L1",
                ControllerLabelType.Nintendo => "L",
                _ => "LB"
            },
            PadButton.RightShoulder => type switch
            {
                ControllerLabelType.PlayStation => "R1",
                ControllerLabelType.Nintendo => "R",
                _ => "RB"
            },
            PadButton.LeftTrigger => type switch
            {
                ControllerLabelType.PlayStation => "L2",
                ControllerLabelType.Nintendo => "ZL",
                _ => "LT"
            },
            PadButton.RightTrigger => type switch
            {
                ControllerLabelType.PlayStation => "R2",
                ControllerLabelType.Nintendo => "ZR",
                _ => "RT"
            },
            PadButton.LeftStickPress => type == ControllerLabelType.PlayStation ? "L3" : "Lスティック押込",
            PadButton.RightStickPress => type == ControllerLabelType.PlayStation ? "R3" : "Rスティック押込",
            PadButton.DpadUp => "十字キー ↑",
            PadButton.DpadDown => "十字キー ↓",
            PadButton.DpadLeft => "十字キー ←",
            PadButton.DpadRight => "十字キー →",
            PadButton.Start => type switch
            {
                ControllerLabelType.PlayStation => "OPTIONS",
                ControllerLabelType.Nintendo => "+ ボタン",
                _ => "Menu"
            },
            PadButton.Select => type switch
            {
                ControllerLabelType.PlayStation => "SHARE / タッチパッド",
                ControllerLabelType.Nintendo => "- ボタン",
                _ => "View"
            },
            _ => "未設定"
        };
    }
    #endregion

    #region バインド取得・変更
    public static Binding GetBinding(GameAction action)
    {
        EnsureInit();
        return Current.TryGetValue(action, out Binding b) ? b : Defaults[action];
    }

    public static PadBinding GetPadBinding(GameAction action)
    {
        EnsureInit();
        return CurrentPad.TryGetValue(action, out PadBinding b) ? b : PadDefaults[action];
    }

    public static bool SetBinding(GameAction action, Binding value)
    {
        EnsureInit();
        if (!Defaults.ContainsKey(action)) return false;
        if (value.isScroll && !AllowsScroll(action)) return false;

        Binding old = Current[action];
        foreach (var pair in new List<KeyValuePair<GameAction, Binding>>(Current))
        {
            if (pair.Key == action || !pair.Value.EqualsBinding(value)) continue;
            Binding swapped = (old.isScroll && !AllowsScroll(pair.Key)) ? Binding.None : old;
            Current[pair.Key] = swapped;
            PlayerPrefs.SetString($"KEYBIND_{pair.Key}", swapped.Serialize());
            break;
        }

        Current[action] = value;
        PlayerPrefs.SetString($"KEYBIND_{action}", value.Serialize());
        PlayerPrefs.Save();
        _hasPendingSave = false;
        OnBindingsChanged?.Invoke();
        return true;
    }

    public static bool SetPadBinding(GameAction action, PadBinding value)
    {
        EnsureInit();
        if (!PadDefaults.ContainsKey(action) || IsStickMoveAction(action)) return false;

        PadBinding old = CurrentPad[action];
        foreach (var pair in new List<KeyValuePair<GameAction, PadBinding>>(CurrentPad))
        {
            if (pair.Key == action || !pair.Value.EqualsBinding(value)) continue;
            CurrentPad[pair.Key] = old;
            PlayerPrefs.SetString($"PADBIND_{pair.Key}", old.Serialize());
            break;
        }

        CurrentPad[action] = value;
        PlayerPrefs.SetString($"PADBIND_{action}", value.Serialize());
        PlayerPrefs.Save();
        _hasPendingSave = false;
        OnBindingsChanged?.Invoke();
        return true;
    }
    #endregion

    #region 入力判定（KB/マウス ＋ コントローラー統合）
    public static bool IsPressed(GameAction action)
    {
        EnsureInit();
        if (IsKeyboardOrMousePressed(action)) return true;
        return IsPadPressed(action);
    }

    public static bool WasPressedThisFrame(GameAction action)
    {
        EnsureInit();
        if (WasKeyboardOrMousePressedThisFrame(action)) return true;
        if (action == GameAction.PreviousSlot)
            return PadPreviousSlotTriggeredThisFrame;
        return WasPadPressedThisFrame(action);
    }

    public static bool WasReleasedThisFrame(GameAction action)
    {
        EnsureInit();
        if (WasKeyboardOrMouseReleasedThisFrame(action)) return true;
        return WasPadReleasedThisFrame(action);
    }

    /// <summary>
    /// キーボード4方向とコントローラー左スティックを統合した移動入力 (-1〜1) を返します。
    /// </summary>
    public static Vector2 GetMoveVector()
    {
        EnsureInit();
        Vector2 move = Vector2.zero;

        if (IsKeyboardOrMousePressed(GameAction.MoveLeft)) move.x -= 1f;
        if (IsKeyboardOrMousePressed(GameAction.MoveRight)) move.x += 1f;
        if (IsKeyboardOrMousePressed(GameAction.MoveBackward)) move.y -= 1f;
        if (IsKeyboardOrMousePressed(GameAction.MoveForward)) move.y += 1f;

        Gamepad pad = Gamepad.current;
        if (pad != null)
        {
            Vector2 stick = ApplyDeadzone(pad.leftStick.ReadValue(), _stickDeadzone);
            if (stick.sqrMagnitude > move.sqrMagnitude)
                move = stick;
        }

        return Vector2.ClampMagnitude(move, 1f);
    }

    /// <summary>
    /// コントローラー右スティックのカメラ操作入力（感度・デッドゾーン・Y軸反転適用済み）を返します。
    /// </summary>
    public static Vector2 GetPadCameraLookInput()
    {
        EnsureInit();
        Gamepad pad = Gamepad.current;
        if (pad == null) return Vector2.zero;

        Vector2 stick = ApplyDeadzone(pad.rightStick.ReadValue(), _stickDeadzone);
        stick *= _padSensitivity;
        if (_padInvertCameraY) stick.y = -stick.y;
        return stick;
    }

    private static Vector2 ApplyDeadzone(Vector2 raw, float deadzone)
    {
        float mag = raw.magnitude;
        if (mag <= deadzone) return Vector2.zero;
        float scaled = Mathf.Clamp01((mag - deadzone) / (1f - deadzone));
        return raw.normalized * scaled;
    }

    private static bool IsKeyboardOrMousePressed(GameAction action)
    {
        Binding b = GetBinding(action);
        if (b.IsNone || b.isScroll) return false;
        if (b.isMouse)
        {
            Mouse m = Mouse.current;
            return m != null && MouseButton(m, b.mouseButton)?.isPressed == true;
        }
        Keyboard k = Keyboard.current;
        return k != null && k[b.key] != null && k[b.key].isPressed;
    }

    private static bool WasKeyboardOrMousePressedThisFrame(GameAction action)
    {
        Binding b = GetBinding(action);
        if (b.IsNone) return false;
        if (b.isScroll)
        {
            Mouse m = Mouse.current;
            if (m == null) return false;
            float y = m.scroll.ReadValue().y;
            return b.scrollDirection > 0 ? y > 0.1f : y < -0.1f;
        }
        if (b.isMouse)
        {
            Mouse m = Mouse.current;
            return m != null && MouseButton(m, b.mouseButton)?.wasPressedThisFrame == true;
        }
        Keyboard k = Keyboard.current;
        return k != null && k[b.key] != null && k[b.key].wasPressedThisFrame;
    }

    private static bool WasKeyboardOrMouseReleasedThisFrame(GameAction action)
    {
        Binding b = GetBinding(action);
        if (b.IsNone || b.isScroll) return false;
        if (b.isMouse)
        {
            Mouse m = Mouse.current;
            return m != null && MouseButton(m, b.mouseButton)?.wasReleasedThisFrame == true;
        }
        Keyboard k = Keyboard.current;
        return k != null && k[b.key] != null && k[b.key].wasReleasedThisFrame;
    }

    private static bool IsPadPressed(GameAction action)
    {
        PadBinding pb = GetPadBinding(action);
        if (pb.IsNone || Gamepad.current == null) return false;
        ButtonControl ctrl = GetPadControl(Gamepad.current, pb.button);
        return ctrl != null && ctrl.isPressed;
    }

    private static bool WasPadPressedThisFrame(GameAction action)
    {
        PadBinding pb = GetPadBinding(action);
        if (pb.IsNone || Gamepad.current == null) return false;
        ButtonControl ctrl = GetPadControl(Gamepad.current, pb.button);
        return ctrl != null && ctrl.wasPressedThisFrame;
    }

    private static bool WasPadReleasedThisFrame(GameAction action)
    {
        PadBinding pb = GetPadBinding(action);
        if (pb.IsNone || Gamepad.current == null) return false;
        ButtonControl ctrl = GetPadControl(Gamepad.current, pb.button);
        return ctrl != null && ctrl.wasReleasedThisFrame;
    }

    private static ButtonControl GetPadControl(Gamepad pad, PadButton button) => button switch
    {
        PadButton.South => pad.buttonSouth,
        PadButton.East => pad.buttonEast,
        PadButton.West => pad.buttonWest,
        PadButton.North => pad.buttonNorth,
        PadButton.LeftShoulder => pad.leftShoulder,
        PadButton.RightShoulder => pad.rightShoulder,
        PadButton.LeftTrigger => pad.leftTrigger,
        PadButton.RightTrigger => pad.rightTrigger,
        PadButton.LeftStickPress => pad.leftStickButton,
        PadButton.RightStickPress => pad.rightStickButton,
        PadButton.DpadUp => pad.dpad.up,
        PadButton.DpadDown => pad.dpad.down,
        PadButton.DpadLeft => pad.dpad.left,
        PadButton.DpadRight => pad.dpad.right,
        PadButton.Start => pad.startButton,
        PadButton.Select => pad.selectButton,
        _ => null
    };

    private static ButtonControl MouseButton(Mouse m, int button) => button switch
    {
        0 => m.leftButton,
        1 => m.rightButton,
        2 => m.middleButton,
        3 => m.backButton,
        4 => m.forwardButton,
        _ => null
    };
    #endregion

    #region リバインド用入力キャプチャ
    public static bool TryGetPressedBindingThisFrame(out Binding binding, bool allowScroll = true)
    {
        EnsureInit();
        binding = default;

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            foreach (KeyControl control in keyboard.allKeys)
            {
                if (control == null || !control.wasPressedThisFrame) continue;
                Key key = control.keyCode;
                if (ExcludedKeys.Contains(key)) continue;
                binding = Binding.FromKey(key);
                return true;
            }
        }

        Mouse mouse = Mouse.current;
        if (mouse == null) return false;

        if (mouse.leftButton.wasPressedThisFrame) binding = Binding.FromMouse(0);
        else if (mouse.rightButton.wasPressedThisFrame) binding = Binding.FromMouse(1);
        else if (mouse.middleButton.wasPressedThisFrame) binding = Binding.FromMouse(2);
        else if (mouse.backButton.wasPressedThisFrame) binding = Binding.FromMouse(3);
        else if (mouse.forwardButton.wasPressedThisFrame) binding = Binding.FromMouse(4);
        else if (allowScroll)
        {
            float y = mouse.scroll.ReadValue().y;
            if (y > 0.1f) binding = Binding.FromScroll(1);
            else if (y < -0.1f) binding = Binding.FromScroll(-1);
            else return false;
        }
        else return false;

        return true;
    }

    /// <summary>
    /// 毎フレーム1回だけ呼ばれ、L1の「単押し・1秒長押し・L2/L3同時押し」を振り分けます。
    /// </summary>
    public static void UpdatePadSmartInputs()
    {
        if (_lastPadSmartUpdateFrame == Time.frameCount) return;
        _lastPadSmartUpdateFrame = Time.frameCount;

        PadPreviousSlotTriggeredThisFrame = false;
        PadEmoteConfirmRequestedThisFrame = false;

        Gamepad pad = Gamepad.current;
        if (pad == null)
        {
            _l1Holding = false;
            _l1HoldTimer = 0f;
            _l1ConsumedByZoom = false;
            _l1EmoteWheelOpened = false;
            return;
        }

        // 「前のスロット」に割り当てられているコントローラーボタン（初期値: L1 / LB / L）
        PadButton prevSlotBtn = GetPadBinding(GameAction.PreviousSlot).button;
        ButtonControl l1Ctrl = prevSlotBtn != PadButton.None ? GetPadControl(pad, prevSlotBtn) : null;

        if (l1Ctrl == null) return;

        if (l1Ctrl.wasPressedThisFrame)
        {
            _l1Holding = true;
            _l1HoldTimer = 0f;
            _l1ConsumedByZoom = false;
            _l1EmoteWheelOpened = false;
        }

        if (_l1Holding && l1Ctrl.isPressed)
        {
            // エモートリングがまだ開いていなければ、L2 / L3 同時押しズームを優先判定
            if (!_l1EmoteWheelOpened)
            {
                bool zoomInPressed = pad.leftTrigger.isPressed;      // L2 (LT / ZL)
                bool zoomOutPressed = pad.leftStickButton.isPressed; // L3 (左スティック押し込み)

                if (zoomInPressed || zoomOutPressed)
                {
                    _l1ConsumedByZoom = true;
                }
            }

            // ズームに使われていなければ長押し時間をカウント
            if (!_l1ConsumedByZoom && !_l1EmoteWheelOpened)
            {
                _l1HoldTimer += Time.unscaledDeltaTime;
                if (_l1HoldTimer >= EmoteHoldThreshold)
                {
                    _l1EmoteWheelOpened = true;
                }
            }
        }

        if (_l1Holding && l1Ctrl.wasReleasedThisFrame)
        {
            if (_l1EmoteWheelOpened)
            {
                // 1秒以上長押ししてエモートリングを開いていた場合は決定して閉じる
                PadEmoteConfirmRequestedThisFrame = true;
            }
            else if (!_l1ConsumedByZoom)
            {
                // ズームにもエモートにも使われず1秒未満で離された場合は「前のスロット」を実行
                PadPreviousSlotTriggeredThisFrame = true;
            }

            _l1Holding = false;
            _l1HoldTimer = 0f;
            _l1ConsumedByZoom = false;
            _l1EmoteWheelOpened = false;
        }
    }

    /// <summary>
    /// コントローラーのズーム入力（+1: L1+L2でズームイン / -1: L1+L3でズームアウト / 0: なし）
    /// </summary>
    public static float GetPadZoomInput()
    {
        UpdatePadSmartInputs();
        Gamepad pad = Gamepad.current;
        if (!_l1Holding || _l1EmoteWheelOpened || pad == null) return 0f;

        float zoom = 0f;
        if (pad.leftTrigger.isPressed) zoom += 1f;      // L1 + L2 -> ズームイン
        if (pad.leftStickButton.isPressed) zoom -= 1f;  // L1 + L3 -> ズームアウト
        return zoom;
    }

    /// <summary>
    /// エモートホットリングを開いているか（キーボード長押し または コントローラーL1の1秒長押し）
    /// </summary>
    public static bool IsEmoteWheelOpen()
    {
        UpdatePadSmartInputs();
        return IsKeyboardOrMousePressed(GameAction.EmoteWheel) || _l1EmoteWheelOpened;
    }

    /// <summary>
    /// エモートホットリング選択中の右スティック方向（デッドゾーン適用済み）
    /// </summary>
    public static Vector2 GetEmoteWheelStickDirection()
    {
        EnsureInit();
        Gamepad pad = Gamepad.current;
        if (pad == null) return Vector2.zero;
        return ApplyDeadzone(pad.rightStick.ReadValue(), _stickDeadzone);
    }

    public static bool TryGetPressedPadButtonThisFrame(out PadBinding padBinding)
    {
        EnsureInit();
        padBinding = default;

        Gamepad pad = Gamepad.current;
        if (pad == null) return false;

        foreach (PadButton candidate in Enum.GetValues(typeof(PadButton)))
        {
            if (candidate == PadButton.None) continue;
            ButtonControl ctrl = GetPadControl(pad, candidate);
            if (ctrl != null && ctrl.wasPressedThisFrame)
            {
                padBinding = PadBinding.FromButton(candidate);
                return true;
            }
        }
        return false;
    }
    #endregion

    #region 感度・表記・リセット設定
    public static void SetMouseSensitivity(float value, bool saveImmediately = true)
    {
        EnsureInit();
        _mouseSensitivity = Mathf.Clamp(value, 0.2f, 3f);
        PlayerPrefs.SetFloat("KEYBIND_SENSITIVITY", _mouseSensitivity);
        SaveOrMarkDirty(saveImmediately);
    }

    public static void SetInvertCameraY(bool invert, bool saveImmediately = true)
    {
        EnsureInit();
        _invertCameraY = invert;
        PlayerPrefs.SetInt("KEYBIND_INVERT_Y", invert ? 1 : 0);
        SaveOrMarkDirty(saveImmediately);
    }

    public static void SetPadSensitivity(float value, bool saveImmediately = true)
    {
        EnsureInit();
        _padSensitivity = Mathf.Clamp(value, 0.2f, 4f);
        PlayerPrefs.SetFloat("PAD_SENSITIVITY", _padSensitivity);
        SaveOrMarkDirty(saveImmediately);
    }

    public static void SetPadInvertCameraY(bool invert, bool saveImmediately = true)
    {
        EnsureInit();
        _padInvertCameraY = invert;
        PlayerPrefs.SetInt("PAD_INVERT_Y", invert ? 1 : 0);
        SaveOrMarkDirty(saveImmediately);
    }

    public static void SetStickDeadzone(float value, bool saveImmediately = true)
    {
        EnsureInit();
        _stickDeadzone = Mathf.Clamp(value, 0.05f, 0.5f);
        PlayerPrefs.SetFloat("PAD_DEADZONE", _stickDeadzone);
        SaveOrMarkDirty(saveImmediately);
    }

    public static void SetControllerLabelType(ControllerLabelType type)
    {
        EnsureInit();
        _labelType = type;
        PlayerPrefs.SetInt("PAD_LABEL_TYPE", (int)type);
        PlayerPrefs.Save();
        _hasPendingSave = false;
        OnBindingsChanged?.Invoke();
    }

    private static void SaveOrMarkDirty(bool saveImmediately)
    {
        if (saveImmediately)
        {
            PlayerPrefs.Save();
            _hasPendingSave = false;
        }
        else
        {
            _hasPendingSave = true;
        }
    }

    public static void SaveIfDirty()
    {
        if (!_hasPendingSave) return;
        PlayerPrefs.Save();
        _hasPendingSave = false;
    }

    public static void ResetToDefaults()
    {
        EnsureInit();
        foreach (var pair in Defaults)
        {
            Current[pair.Key] = pair.Value;
            PlayerPrefs.SetString($"KEYBIND_{pair.Key}", pair.Value.Serialize());
        }
        foreach (var pair in PadDefaults)
        {
            CurrentPad[pair.Key] = pair.Value;
            PlayerPrefs.SetString($"PADBIND_{pair.Key}", pair.Value.Serialize());
        }

        _mouseSensitivity = 1f;
        _invertCameraY = false;
        _padSensitivity = 1.2f;
        _padInvertCameraY = false;
        _stickDeadzone = 0.18f;
        _labelType = ControllerLabelType.Auto;

        PlayerPrefs.SetFloat("KEYBIND_SENSITIVITY", 1f);
        PlayerPrefs.SetInt("KEYBIND_INVERT_Y", 0);
        PlayerPrefs.SetFloat("PAD_SENSITIVITY", 1.2f);
        PlayerPrefs.SetInt("PAD_INVERT_Y", 0);
        PlayerPrefs.SetFloat("PAD_DEADZONE", 0.18f);
        PlayerPrefs.SetInt("PAD_LABEL_TYPE", 0);
        PlayerPrefs.Save();

        _hasPendingSave = false;
        OnBindingsChanged?.Invoke();
    }

    public static void MarkRebindEnded()
    {
        IsRebinding = false;
        LastRebindEndFrame = Time.frameCount;
    }

    public static void CancelRebindRequest() => OnCancelRebindRequested?.Invoke();
    #endregion
}