using System.Collections.Generic;
using Fusion;
using UnityEngine;

public class LobbyPinResetManager : MonoBehaviour
{
    [Header("リセット時間設定")]
    [Tooltip("ピンが倒れてから再生成（リセット）されるまでの待機時間（秒）")]
    [SerializeField] private float resetDelay = 20.0f;

    [Header("倒れたと判定する基準")]
    [Tooltip("初期姿勢からこの角度（度）以上傾いたら「倒れた」と判定する")]
    [SerializeField] private float fallAngleThreshold = 35f;

    [Tooltip("初期位置からこの距離（m）以上吹き飛んだら「倒れた」と判定する")]
    [SerializeField] private float fallDistanceThreshold = 0.25f;

    [Header("対象ピンの設定")]
    [Tooltip("このオブジェクトの子要素にあるピンだけを対象にする場合はチェック（外すとシーン内の全ピンを対象にする）")]
    [SerializeField] private bool onlyChildrenPins = false;

    [Tooltip("特定のTagのピンだけ対象にする場合は入力（空欄ならTag指定なし）")]
    [SerializeField] private string pinTag = "";

    [Tooltip("Tagを使わずオブジェクト名でピンを自動検索する場合のキーワード（空欄なら無効）")]
    [SerializeField] private string pinNameContains = "Pin";

    [Header("ピンセッター機械（カバー）演出設定")]
    [Tooltip("上から降りてきてピンを隠すオブジェクト（キューブ等）。未設定なら演出なしでリセットのみ行う")]
    [SerializeField] private Transform pinSetterObject;

    [Tooltip("上から降りてくるのにかかる時間（秒）")]
    [SerializeField] private float setterDownDuration = 1.0f;

    [Tooltip("下でピンを隠して停止している時間（秒）。この時間経過後にピンがリセットされる")]
    [SerializeField] private float setterHoldDuration = 1.0f;

    [Tooltip("上に戻って消えるのにかかる時間（秒）")]
    [SerializeField] private float setterUpDuration = 1.0f;

    [Tooltip("降りてくる前の高さオフセット（m）。下がった位置からどれだけ上から降りてくるか")]
    [SerializeField] private float setterDropHeight = 3.0f;

    [Tooltip("演出中以外はカバーを非表示（SetActive(false)）にして消しておく")]
    [SerializeField] private bool hideSetterWhenIdle = true;

    private class PinInitialState
    {
        public Transform transform;
        public Rigidbody rb;
        public NetworkObject netObj;
        public Vector3 initialPos;
        public Quaternion initialRot;
    }

    private readonly List<PinInitialState> _pins = new List<PinInitialState>();
    private bool _isCountdownActive = false;
    private float _elapsedSinceFall = 0f;
    private bool _hasResetPinsInCycle = false;
    private float _nextScanTime = 0f;

    // ピンセッターの位置記録用
    private Vector3 _setterBottomPos;
    private Vector3 _setterTopPos;
    private bool _setterInitialized = false;

    private void Start()
    {
        RegisterPins();
        InitializePinSetter();
    }

    private void InitializePinSetter()
    {
        if (pinSetterObject == null) return;

        // シーンに配置した「ピンを隠す下側の位置」を基準に、上の開始位置を計算する
        _setterBottomPos = pinSetterObject.position;
        _setterTopPos = _setterBottomPos + Vector3.up * setterDropHeight;
        _setterInitialized = true;

        pinSetterObject.position = _setterTopPos;
        if (hideSetterWhenIdle)
        {
            pinSetterObject.gameObject.SetActive(false);
        }
    }

    public void RegisterPins()
    {
        _pins.Clear();

        Transform[] candidates = onlyChildrenPins
            ? GetComponentsInChildren<Transform>(true)
            : FindObjectsByType<Transform>(FindObjectsSortMode.None);

        foreach (Transform t in candidates)
        {
            if (t == null || t == this.transform) continue;
            if (pinSetterObject != null && (t == pinSetterObject || t.IsChildOf(pinSetterObject))) continue;

            Rigidbody rb = t.GetComponent<Rigidbody>();
            if (rb == null) continue;

            if (t.GetComponent<BowlingBall>() != null) continue;

            bool matched = false;

            if (!string.IsNullOrEmpty(pinTag) && t.CompareTag(pinTag))
            {
                matched = true;
            }
            else if (string.IsNullOrEmpty(pinTag) && !string.IsNullOrEmpty(pinNameContains) &&
                     t.name.IndexOf(pinNameContains, System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                matched = true;
            }

            if (matched)
            {
                _pins.Add(new PinInitialState
                {
                    transform = t,
                    rb = rb,
                    netObj = t.GetComponent<NetworkObject>(),
                    initialPos = t.position,
                    initialRot = t.rotation
                });
            }
        }
    }

    private void FixedUpdate()
    {
        if (_pins.Count == 0 && Time.time >= _nextScanTime)
        {
            RegisterPins();
            _nextScanTime = Time.time + 1.0f;
            if (_pins.Count == 0) return;
        }

        if (!_isCountdownActive)
        {
            if (HasAnyPinFallen())
            {
                _isCountdownActive = true;
                _elapsedSinceFall = 0f;
                _hasResetPinsInCycle = false;
            }
        }
        else
        {
            _elapsedSinceFall += Time.fixedDeltaTime;

            // リセット時刻（resetDelay）から逆算した演出開始時刻
            // 例: resetDelay=20, down=1, hold=1 の場合 → 18秒後に下降開始、19秒後に到着＆1秒隠す、20秒後にリセット＆上昇開始
            float preResetTotal = setterDownDuration + setterHoldDuration;
            float setterStartTime = Mathf.Max(0f, resetDelay - preResetTotal);
            float cycleEndTime = resetDelay + setterUpDuration;

            // ピンセッターのアニメーション更新（全クライアントで見た目同期可能）
            UpdatePinSetterAnimation(_elapsedSinceFall, setterStartTime, cycleEndTime);

            // resetDelay 秒到達で1回だけピンをリセット
            if (!_hasResetPinsInCycle && _elapsedSinceFall >= resetDelay)
            {
                ResetAllPins();
                _hasResetPinsInCycle = true;
            }

            // 上に戻りきったらサイクル終了
            if (_elapsedSinceFall >= cycleEndTime)
            {
                _isCountdownActive = false;
                _elapsedSinceFall = 0f;
                _hasResetPinsInCycle = false;
            }
        }
    }

    private void UpdatePinSetterAnimation(float elapsed, float startTime, float endTime)
    {
        if (!_setterInitialized || pinSetterObject == null) return;

        // まだ開始時刻前
        if (elapsed < startTime)
        {
            if (hideSetterWhenIdle && pinSetterObject.gameObject.activeSelf)
                pinSetterObject.gameObject.SetActive(false);
            return;
        }

        // 演出中は表示オン
        if (!pinSetterObject.gameObject.activeSelf)
        {
            pinSetterObject.gameObject.SetActive(true);
        }

        float holdStartTime = startTime + setterDownDuration; // 下降完了＝隠蔽開始（例: 19秒）
        float upStartTime = resetDelay;                       // リセット実行＝上昇開始（例: 20秒）

        if (elapsed < holdStartTime)
        {
            // 1. 下降フェーズ（1秒かけて上から降りる）
            float t = Mathf.Clamp01((elapsed - startTime) / Mathf.Max(0.001f, setterDownDuration));
            float smoothT = Mathf.SmoothStep(0f, 1f, t);
            pinSetterObject.position = Vector3.Lerp(_setterTopPos, _setterBottomPos, smoothT);
        }
        else if (elapsed < upStartTime)
        {
            // 2. 隠蔽ホールドフェーズ（1秒間ピンを隠して停止）
            pinSetterObject.position = _setterBottomPos;
        }
        else if (elapsed < endTime)
        {
            // 3. 上昇フェーズ（1秒かけて上に戻る）
            float t = Mathf.Clamp01((elapsed - upStartTime) / Mathf.Max(0.001f, setterUpDuration));
            float smoothT = Mathf.SmoothStep(0f, 1f, t);
            pinSetterObject.position = Vector3.Lerp(_setterBottomPos, _setterTopPos, smoothT);
        }
        else
        {
            // 4. 完了（上に戻って消える）
            pinSetterObject.position = _setterTopPos;
            if (hideSetterWhenIdle)
            {
                pinSetterObject.gameObject.SetActive(false);
            }
        }
    }

    private bool HasAnyPinFallen()
    {
        for (int i = 0; i < _pins.Count; i++)
        {
            PinInitialState pin = _pins[i];
            if (pin.transform == null) continue;

            if (pin.netObj != null && pin.netObj.IsValid && !pin.netObj.HasStateAuthority)
                continue;

            float angleDiff = Quaternion.Angle(pin.initialRot, pin.transform.rotation);
            float distDiff = Vector3.Distance(pin.initialPos, pin.transform.position);

            if (angleDiff >= fallAngleThreshold || distDiff >= fallDistanceThreshold)
            {
                return true;
            }
        }
        return false;
    }

    [ContextMenu("今すぐピンをリセット")]
    public void ResetAllPins()
    {
        for (int i = 0; i < _pins.Count; i++)
        {
            PinInitialState pin = _pins[i];
            if (pin.transform == null) continue;

            if (pin.netObj != null && pin.netObj.IsValid && !pin.netObj.HasStateAuthority)
                continue;

            if (pin.rb != null)
            {
                pin.rb.linearVelocity = Vector3.zero;
                pin.rb.angularVelocity = Vector3.zero;
                pin.rb.position = pin.initialPos;
                pin.rb.rotation = pin.initialRot;
                pin.rb.Sleep();
            }

            pin.transform.SetPositionAndRotation(pin.initialPos, pin.initialRot);
        }
    }
}