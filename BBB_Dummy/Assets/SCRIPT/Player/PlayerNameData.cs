using UnityEngine;

public static class PlayerNameData
{
    public const int MaxNameLength = 16; // 頭上UIで崩れにくい上限（最大32まで変更可）

    public static string CurrentName { get; private set; }

    static PlayerNameData()
    {
        SetName(PlayerPrefs.GetString("SavedPlayerName", "Player"));
    }

    public static void SetName(string name)
    {
        CurrentName = Sanitize(name);

        // 次回起動用に保存
        PlayerPrefs.SetString("SavedPlayerName", CurrentName);
        PlayerPrefs.Save();
    }

    public static string Sanitize(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "Player";
        }

        string trimmed = name.Trim();
        if (trimmed.Length > MaxNameLength)
        {
            trimmed = trimmed.Substring(0, MaxNameLength);
        }

        return trimmed;
    }
}