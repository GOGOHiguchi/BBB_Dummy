using UnityEngine;
using UnityEngine.UI;
using TMPro; // TextMeshProを使うために必要

public class OptionsManager : MonoBehaviour
{
    [Header("Sliders")]
    public Slider masterSlider; // 追加
    public Slider bgmSlider;
    public Slider seSlider;

    [Header("Value Texts")]
    public TextMeshProUGUI masterValueLabel; // 追加
    public TextMeshProUGUI bgmValueLabel;
    public TextMeshProUGUI seValueLabel;

    void OnEnable()
    {
        // 保存されている値をスライダーに反映
        float savedMaster = PlayerPrefs.GetFloat("MASTER_VAL", 0.5f);
        float savedBGM = PlayerPrefs.GetFloat("BGM_VAL", 0.5f);
        float savedSE = PlayerPrefs.GetFloat("SE_VAL", 0.5f);

        if (masterSlider != null) masterSlider.value = savedMaster;
        bgmSlider.value = savedBGM;
        seSlider.value = savedSE;

        // 初期表示の更新
        UpdateMasterText(savedMaster);
        UpdateBGMText(savedBGM);
        UpdateSEText(savedSE);

        // スライダー変更時のイベント登録
        if (masterSlider != null) masterSlider.onValueChanged.AddListener(OnMasterChanged);
        bgmSlider.onValueChanged.AddListener(OnBGMChanged);
        seSlider.onValueChanged.AddListener(OnSEChanged);
    }

    // マスタースライダーが動いたとき
    void OnMasterChanged(float value)
    {
        AudioManager.instance.SetMasterVolume(value);
        UpdateMasterText(value);
    }

    // BGMスライダーが動いたとき
    void OnBGMChanged(float value)
    {
        AudioManager.instance.SetBGMVolume(value);
        UpdateBGMText(value);
    }

    // SEスライダーが動いたとき
    void OnSEChanged(float value)
    {
        AudioManager.instance.SetSEVolume(value);
        UpdateSEText(value);
    }

    // テキストを 0-100 に変換して表示
    void UpdateMasterText(float value)
    {
        if (masterValueLabel == null) return;
        int percentage = Mathf.RoundToInt(value * 100f);
        masterValueLabel.text = percentage.ToString();
    }

    void UpdateBGMText(float value)
    {
        // 0.0〜1.0 を 0〜100 にして四捨五入（intにキャスト）
        int percentage = Mathf.RoundToInt(value * 100f);
        bgmValueLabel.text = percentage.ToString();
    }

    void UpdateSEText(float value)
    {
        int percentage = Mathf.RoundToInt(value * 100f);
        seValueLabel.text = percentage.ToString();
    }

    void OnDisable()
    {
        if (masterSlider != null) masterSlider.onValueChanged.RemoveAllListeners();
        bgmSlider.onValueChanged.RemoveAllListeners();
        seSlider.onValueChanged.RemoveAllListeners();
        PlayerPrefs.Save();
    }

    public void ResetAudioSettings()
    {
        // スライダーの値を0.50(50%)に戻す。
        if (masterSlider != null) masterSlider.value = 0.50f;
        bgmSlider.value = 0.50f;
        seSlider.value = 0.50f;
        
        Debug.Log("【オプション】音量をデフォルトにリセットしました");
    }
}