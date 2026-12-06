using Fusion;
using UnityEngine;

public enum BallType
{
    Speed, // スピードボール
    Power, // パワーボール
    Curve  // カーブボール
}

public class BowlingBall : NetworkBehaviour
{
    [Header("ネットワーク同期するボールタイプ")]
    [Networked, OnChangedRender(nameof(OnTypeChanged))]
    public BallType Type { get; set; } = BallType.Speed;

    [Header("物理設定パラメータ")]
    [SerializeField] private float speedMass = 1.0f;
    [SerializeField] private float powerMass = 3.0f;
    [SerializeField] private float curveMass = 1.8f;

    [Header("最高速度制限（飛びすぎ防止）")]
    [SerializeField] private float speedMaxVelocity = 18f;
    [SerializeField] private float powerMaxVelocity = 16f;
    [SerializeField] private float curveMaxVelocity = 17f;

    [Header("カーブボール専用パラメータ")]
    [Tooltip("曲がる強さ（おすすめ: 5〜8）")]
    [SerializeField] private float curveForce = 6f;

    [Tooltip("投げた直後はまっすぐ進み、何秒後から曲がり始めるか（おすすめ: 0.2〜0.4）")]
    [SerializeField] private float hookStartDelay = 2f;

    [Header("物理マテリアル設定")]
    [SerializeField] private PhysicsMaterial speedPhysicMaterial;
    [SerializeField] private PhysicsMaterial powerPhysicMaterial;
    [SerializeField] private PhysicsMaterial curvePhysicMaterial;

    [Header("見た目（マテリアル）設定")]
    [SerializeField] private MeshRenderer ballMeshRenderer;
    [SerializeField] private Material speedMaterial;
    [SerializeField] private Material powerMaterial;
    [SerializeField] private Material curveMaterial;

    private Rigidbody rb;
    private Collider ballCollider;

    // 投球開始時の基準方向・曲がり向き（渦巻き・再加速防止用）
    private bool _wasKinematic = true;
    private Vector3 _initialForwardDir;
    private Vector3 _initialRightDir;
    private float _curveSign = -1f; // -1: 左曲がり, +1: 右曲がり
    private float _throwElapsedTime = 0f;
    // 持ち主のプレイヤー参照（OBトリガー等からコースアウトを呼ぶ用）
    public PlayerMovement OwnerPlayer { get; private set; }

    public void SetOwner(PlayerMovement owner)
    {
        OwnerPlayer = owner;
    }

    public void ResetThrowState()
    {
        _wasKinematic = true;
        _throwElapsedTime = 0f;

        if (rb != null)
        {
            rb.isKinematic = false;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
    }

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        ballCollider = GetComponent<Collider>();
    }

    public override void Spawned()
    {
        if (HasInputAuthority)
        {
            RpcChangeBallType(PlayerBallData.SelectedType);
        }

        bl_MiniMapEntity miniMapEntity = GetComponent<bl_MiniMapEntity>();

        if (miniMapEntity != null)
        {
            miniMapEntity.enabled = HasInputAuthority;
        }

        ApplyBallProperties();
    }

    [Rpc(RpcSources.InputAuthority | RpcSources.StateAuthority, RpcTargets.StateAuthority)]
    public void RpcChangeBallType(BallType newType)
    {
        Type = newType;
        ApplyBallProperties();
    }

    public void SetBallType(BallType newType)
    {
        if (Object != null && Object.IsValid)
        {
            RpcChangeBallType(newType);
        }
    }

    private void OnTypeChanged()
    {
        ApplyBallProperties();
    }

    private void ApplyBallProperties()
    {
        if (rb == null) rb = GetComponent<Rigidbody>();
        if (ballCollider == null) ballCollider = GetComponent<Collider>();

        switch (Type)
        {
            case BallType.Speed:
                rb.mass = speedMass;
                rb.linearDamping = 0.3f;
                if (ballCollider != null && speedPhysicMaterial != null) ballCollider.material = speedPhysicMaterial;
                if (ballMeshRenderer != null && speedMaterial != null) ballMeshRenderer.material = speedMaterial;
                break;

            case BallType.Power:
                rb.mass = powerMass;
                rb.linearDamping = 0.5f;
                if (ballCollider != null && powerPhysicMaterial != null) ballCollider.material = powerPhysicMaterial;
                if (ballMeshRenderer != null && powerMaterial != null) ballMeshRenderer.material = powerMaterial;
                break;

            case BallType.Curve:
                rb.mass = curveMass;
                rb.linearDamping = 0.45f;
                if (ballCollider != null && curvePhysicMaterial != null) ballCollider.material = curvePhysicMaterial;
                if (ballMeshRenderer != null && curveMaterial != null) ballMeshRenderer.material = curveMaterial;
                break;
        }
    }

    public override void FixedUpdateNetwork()
    {
        if (!HasStateAuthority || rb == null) return;

        // 手に持っている間はリセット
        if (rb.isKinematic)
        {
            _wasKinematic = true;
            _throwElapsedTime = 0f;
            return;
        }

        // 投げられた直後の1フレーム目で「基準の前方向・横方向」と「曲がる向き」を確定する
        if (_wasKinematic)
        {
            _wasKinematic = false;
            _throwElapsedTime = 0f;

            Vector3 flatForward = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z).normalized;
            if (flatForward.sqrMagnitude < 0.001f) flatForward = transform.forward;

            _initialForwardDir = flatForward;
            _initialRightDir = Vector3.Cross(Vector3.up, flatForward).normalized;

            // 投球時にA/Dキーで横スピンが掛かっていればその向きへ、なければ左(-1)へ曲げる
            if (Mathf.Abs(rb.angularVelocity.y) > 1.0f)
            {
                _curveSign = Mathf.Sign(rb.angularVelocity.y);
            }
            else
            {
                _curveSign = -1f;
            }
        }

        _throwElapsedTime += Runner.DeltaTime;

        // 1. 各ボールの最高速度を制限
        float maxVel = speedMaxVelocity;
        if (Type == BallType.Power) maxVel = powerMaxVelocity;
        else if (Type == BallType.Curve) maxVel = curveMaxVelocity;

        if (rb.linearVelocity.magnitude > maxVel)
        {
            rb.linearVelocity = rb.linearVelocity.normalized * maxVel;
        }

        // 2. 現実のボウリングに近いカーブ軌道処理（最後加速しないように減衰付き）
        if (Type == BallType.Curve)
        {
            // 「最初に投げた前方向」への前進スピードを計算
            float forwardSpeed = Vector3.Dot(rb.linearVelocity, _initialForwardDir);

            // 前進スピードが十分にある間だけカーブさせる（減速したら横力も消える）
            if (forwardSpeed > 3.0f)
            {
                // 投げた直後はまっすぐ進み、中盤にかけてフックが効く
                float hookRatio = Mathf.Clamp01((_throwElapsedTime - hookStartDelay) / 0.6f);

                // スピードが落ちるにつれてカーブ力も弱める（再加速防止の要）
                float speedFactor = Mathf.Clamp01((forwardSpeed - 3.0f) / 10.0f);

                float currentCurveStrength = curveForce * Mathf.Lerp(0.15f, 1.0f, hookRatio) * speedFactor;
                rb.AddForce(_initialRightDir * (_curveSign * currentCurveStrength), ForceMode.Acceleration);
            }
        }

        // 3. 低速時の自然な減速（余韻を残しながらゆっくり止まるようにする）
        Vector3 horizVel = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        if (horizVel.magnitude < 1.9f && horizVel.magnitude > 0.01f)
        {
            rb.AddForce(-horizVel.normalized * 1.5f, ForceMode.Acceleration);
            rb.angularVelocity *= 0.95f;
        }
    }
}