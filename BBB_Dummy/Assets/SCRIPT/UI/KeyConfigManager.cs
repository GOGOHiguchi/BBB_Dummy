using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

public enum GameAction
{
    MoveForward,   // 前進 (W)
    MoveBackward,  // 後退 (S)
    MoveLeft,      // 左移動 (A)
    MoveRight,     // 右移動 (D)
    Jump,          // ジャンプ (Space)
    ChargeAndFire, // 投球溜め / 発射 / アイテム使用 (左クリック)
    AimLine,       // 軌道予測線 (右クリック)
    Interact,      // 拾う / インタラクト (E)
    CancelThrow    // 投球キャンセル (F)
}

public static class KeyConfigManager
{
    public struct Binding
    {
        public bool isMouse;
        public Key key;
        public int mouseButton; // 0:左, 1:右, 2:中, 3:戻る, 4:進む

        public static Binding FromKey(Key k) => new Binding { isMouse = false, key = k };
        public static Binding FromMouse(int btn) => new Binding { isMouse = true, mouseButton = btn };

        public string Serialize() => isMouse ? $"M:{mouseButton}" : $"K:{key}";

        public static bool TryDeserialize(string raw, out Binding result)
        {
            result = default;
            if (string.IsNullOrEmpty(raw) || raw.Length < 3) return false;
            if (raw.StartsWith("M:") && int.TryParse(raw.Substring(2), out int m))
            {
                result = FromMouse(m);
                return true;
            }
            if (raw.StartsWith("K:") && Enum.TryParse(raw.Substring(2), out Key k))
            {
                result = FromKey(k);
                return true;
            }
            return false;
        }

        public bool EqualsBinding(Binding other) =>
            isMouse == other.isMouse && (isMouse ? mouseButton == other.mouseButton : key == other.key);

        public string ToDisplayString()
        {
            if (isMouse)
            {
                return mouseButton switch
                {
                    0 => "左クリック",
                    1 => "右クリック",
                    2 => "中クリック",
                    3 => "マウス戻る",
                    4 => "マウス進む",
                    _ => $"Mouse {mouseButton}"
                };
            }
            return key switch
            {
                Key.Space => "Space",
                Key.LeftShift => "L-Shift",
                Key.RightShift => "R-Shift",
                Key.LeftCtrl => "L-Ctrl",
                _ => key.ToString()
            };
        }
    }

    public static bool IsRebinding { get; set; }
    public static event Action OnCancelRebindRequested;
    public static event Action OnBindingsChanged;

    public static float MouseSensitivity { get; private set; } = 1.0f;
    public static bool InvertCameraY { get; private set; } = false;

    private static readonly Dictionary<GameAction, Binding> Defaults = new Dictionary<GameAction, Binding>
    {
        { GameAction.MoveForward,   Binding.FromKey(Key.W) },
        { GameAction.MoveBackward,  Binding.FromKey(Key.S) },
        { GameAction.MoveLeft,      Binding.FromKey(Key.A) },
        { GameAction.MoveRight,     Binding.FromKey(Key.D) },
        { GameAction.Jump,          Binding.FromKey(Key.Space) },
        { GameAction.ChargeAndFire, Binding.FromMouse(0) },
        { GameAction.AimLine,       Binding.FromMouse(1) },
        { GameAction.Interact,      Binding.FromKey(Key.E) },
        { GameAction.CancelThrow,   Binding.FromKey(Key.F) },
    };

    private static readonly Dictionary<GameAction, Binding> Current = new Dictionary<GameAction, Binding>();
    private static bool _initialized;

    public static string GetActionLabel(GameAction action) => action switch
    {
        GameAction.MoveForward   => "前進",
        GameAction.MoveBackward  => "後退",
        GameAction.MoveLeft      => "左移動",
        GameAction.MoveRight     => "右移動",
        GameAction.Jump          => "ジャンプ",
        GameAction.ChargeAndFire => "投球溜め / アイテム使用",
        GameAction.AimLine       => "軌道予測線 (エイム)",
        GameAction.Interact      => "拾う / インタラクト",
        GameAction.CancelThrow   => "投球キャンセル",
        _ => action.ToString()
    };

    private static void EnsureInit()
    {
        if (_initialized) return;
        _initialized = true;
        LoadAll();
    }

    public static void LoadAll()
    {
        Current.Clear();
        foreach (var pair in Defaults)
        {
            string saved = PlayerPrefs.GetString($"KEYBIND_{pair.Key}", "");
            if (Binding.TryDeserialize(saved, out Binding b))
                Current[pair.Key] = b;
            else
                Current[pair.Key] = pair.Value;
        }
        MouseSensitivity = PlayerPrefs.GetFloat("KEYBIND_SENSITIVITY", 1.0f);
        InvertCameraY = PlayerPrefs.GetInt("KEYBIND_INVERT_Y", 0) == 1;
    }

    public static Binding GetBinding(GameAction action)
    {
        EnsureInit();
        return Current[action];
    }

    public static void SetBinding(GameAction action, Binding newBinding)
    {
        EnsureInit();
        Binding oldBinding = Current[action];

        // 同じキーが別の操作に割り当てられていたら自動で入れ替え（スワップ）
        foreach (var pair in new List<KeyValuePair<GameAction, Binding>>(Current))
        {
            if (pair.Key != action && pair.Value.EqualsBinding(newBinding))
            {
                Current[pair.Key] = oldBinding;
                PlayerPrefs.SetString($"KEYBIND_{pair.Key}", oldBinding.Serialize());
                break;
            }
        }

        Current[action] = newBinding;
        PlayerPrefs.SetString($"KEYBIND_{action}", newBinding.Serialize());
        PlayerPrefs.Save();
        OnBindingsChanged?.Invoke();
    }

    public static void SetMouseSensitivity(float value)
    {
        EnsureInit();
        MouseSensitivity = Mathf.Clamp(value, 0.2f, 3.0f);
        PlayerPrefs.SetFloat("KEYBIND_SENSITIVITY", MouseSensitivity);
        PlayerPrefs.Save();
    }

    public static void SetInvertCameraY(bool invert)
    {
        EnsureInit();
        InvertCameraY = invert;
        PlayerPrefs.SetInt("KEYBIND_INVERT_Y", invert ? 1 : 0);
        PlayerPrefs.Save();
    }

    public static void ResetToDefaults()
    {
        EnsureInit();
        foreach (var pair in Defaults)
        {
            Current[pair.Key] = pair.Value;
            PlayerPrefs.SetString($"KEYBIND_{pair.Key}", pair.Value.Serialize());
        }
        SetMouseSensitivity(1.0f);
        SetInvertCameraY(false);
        PlayerPrefs.Save();
        OnBindingsChanged?.Invoke();
    }

    public static void CancelRebindRequest() => OnCancelRebindRequested?.Invoke();

    /// <summary>
    /// BasicSpawner.OnInput() から毎フレーム呼ぶ入力判定
    /// </summary>
    public static bool IsPressed(GameAction action)
    {
        EnsureInit();
        Binding b = Current[action];
        if (b.isMouse)
        {
            var mouse = Mouse.current;
            if (mouse == null) return false;
            return b.mouseButton switch
            {
                0 => mouse.leftButton.isPressed,
                1 => mouse.rightButton.isPressed,
                2 => mouse.middleButton.isPressed,
                3 => mouse.backButton.isPressed,
                4 => mouse.forwardButton.isPressed,
                _ => false
            };
        }
        else
        {
            var kb = Keyboard.current;
            if (kb == null || b.key == Key.None) return false;
            KeyControl ctrl = kb[b.key];
            return ctrl != null && ctrl.isPressed;
        }
    }
}