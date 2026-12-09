using Fusion;
using UnityEngine;
using Unity.Cinemachine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using Lovatto.MiniMap;
using System.Collections.Generic;
using UnityEngine.Rendering;

public class PlayerMovement : NetworkBehaviour
{
    public static PlayerMovement Local { get; private set; }
    private NetworkCharacterController _ncc;
    private CharacterController _cc;
    public static PlayerMovement LocalPlayer { get; private set; }
    
    [Header("カメラターゲット")]
    [SerializeField] private Transform cameraTarget;
    [SerializeField] private Transform fpsCameraTarget; // 目の高さに置いた空オブジェクト
    [SerializeField] private int tpsCameraPriority = 10;
    [SerializeField] private int fpsCameraPriority = 20;
    private CinemachineCamera _tpsCamera;
    private CinemachineOrbitalFollow _tpsOrbital;
    private CinemachineInputAxisController _tpsInputController;
        private CinemachineInputAxisController _fpsInputController;
    private CinemachineCamera _fpsCamera;
    private CinemachinePanTilt _fpsPanTilt;
    private bool _isFpsCameraActive;
    private readonly Dictionary<Renderer, ShadowCastingMode> _cachedShadowModes = new();
    [Header("コントローラーカメラ速度")]
    [SerializeField] private float padCameraSpeedX = 160f;
    [SerializeField] private float padCameraSpeedY = 110f;
    [Header("FOV設定")]
    [Tooltip("ロケラン構え時のFOV倍率（1.0でTPSと完全共通、0.85前後で軽いズーム）")]
    [SerializeField] private float fpsFovMultiplier = 0.85f;
    [SerializeField] private float minFpsFov = 40f;
    [SerializeField] private float maxFpsFov = 100f;
    [Header("ミニマップ設定")]
    [SerializeField] private GameObject opponentMiniMapIcon;

    [Header("アニメーション設定")]
    [SerializeField] private Animator animator;
    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");
    private static readonly int IsStunnedHash = Animator.StringToHash("IsStunned");

    [Header("移動スピード")]
    [SerializeField] private float speed = 5f;

    [Header("慣性の調整（加速度）")]
    [SerializeField] private float acceleration = 10f; 
    [Networked] private Vector3 CurrentVelocity { get; set; }

    [Networked] public NetworkBool IsMovingInput { get; set; }

    [Header("ダッシュ設定")]
    [Networked] public TickTimer DashTimer { get; set; }
    [Networked] public float CurrentDashMultiplier { get; set; } = 1.0f;

    [Header("ジャンプ設定")]
    [SerializeField] private float jumpForce = 7f;
    [Networked] private NetworkBool CanJump { get; set; }
    [Networked] public NetworkBool PrevJumpPressed { get; set; }

    [Header("ジャンピングブーツ設定")]
    [SerializeField] private float bootForwardForce = 20f;
    [SerializeField] private float bootJumpForce = 12f;

    [Header("電磁石（シールド）設定")]
    public float shieldDuration = 10f; 
    [SerializeField] private GameObject shieldVisual;
    [Networked] 
    public TickTimer ShieldTimer { get; set; }

    [Header("アイテムエフェクト設定")]
    [SerializeField] private GameObject speedBoostVisual;     // プレイヤーの子に置くスピード用エフェクト
    [SerializeField] private GameObject jumpBootEffectPrefab; // 足元に生成するジャンプ用エフェクト
    [SerializeField] private float jumpBootEffectOffsetY = 0.5f; // ジャンプエフェクトの高さ調整

    [Header("アイテムSE設定")]
    [SerializeField] private AudioSource itemAudioSource;

    [InspectorName("ダッシュ")]
    [SerializeField] private AudioClip jumpBootSE;
    [InspectorName("ダッシュ音量")]
    [Range(0f, 10f)] [SerializeField] private float jumpBootVolume = 1.0f;

    [InspectorName("スピード")]
    [SerializeField] private AudioClip speedBoostSE;
    [InspectorName("スピード音量")]
    [Range(0f, 10f)] [SerializeField] private float speedBoostVolume = 1.0f;

    [InspectorName("オーラ")]
    [SerializeField] private AudioClip shieldSE;
    [InspectorName("オーラ音量")]
    [Range(0f, 10f)] [SerializeField] private float shieldVolume = 1.0f;

    [InspectorName("地雷")]
    [SerializeField] private AudioClip landminePlaceSE;
    [InspectorName("地雷音量")]
    [Range(0f, 10f)] [SerializeField] private float landminePlaceVolume = 1.0f;

    [InspectorName("サテライト")]
    [SerializeField] private AudioClip satelliteReadySE;
    [InspectorName("サテライト音量")]
    [Range(0f, 10f)] [SerializeField] private float satelliteReadyVolume = 1.0f;

    [InspectorName("ロケラン")]
    [SerializeField] private AudioClip rocketLauncherSE;
    [InspectorName("ロケラン音量")]
    [Range(0f, 10f)] [SerializeField] private float rocketLauncherVolume = 1.0f;

    private AudioSource _shieldLoopAudioSource; // オーラSE専用3Dスピーカー（エフェクト消滅と同時に停止するため）

    [Header("被弾・スタン設定")]
    [SerializeField] private float carStunDuration = 2f;

    [Networked] private Vector3 KnockbackVelocity { get; set; }
    private bool _wasLocalStunned = false; // 自分専用のスタンSE切り替え判定用

    [Header("ボウリングボール設定")]
    [SerializeField] private NetworkPrefabRef ballPrefab;
    [SerializeField] private Transform holdPoint;
    [SerializeField] private float maxThrowForce = 90f;
    [SerializeField] private float chargeRate = 40.5f;
    // UI側でローカル予測ゲージを描画するための読み取り専用値。
    public float ChargeRate => chargeRate;
    [Tooltip("短いチャージでもボウリングらしい初速を確保する")]
    [SerializeField] private float minThrowSpeed = 8.5f;
    [Tooltip("最大チャージ時の投球速度（Unity単位/秒）")]
    [SerializeField] private float maxThrowSpeed = 15f;
    [SerializeField] private float pickupDistance = 2.5f;
    [Tooltip("ボールの水没・OB判定に使う球の半径")]
    [SerializeField] private float ballHazardCheckRadius = 0.2f;
    [Tooltip("コースアウト（OB）専用レイヤーを使う場合は指定（未設定でも可）")]
    [SerializeField] private LayerMask outOfBoundsLayer;
    [Header("ロケットランチャー設定")]
    [SerializeField] private RocketLauncherController rocketLauncherController;
    [SerializeField] private GameObject rocketLauncherObject;
    private bool _isAimingRocket = false;
    private int _aimingSlotIndex = -1;
    [Networked] public NetworkBool IsAimingRocket { get; set; }
    [Networked] public int AimingSlotIndex { get; set; } = -1;

    [Header("サテライトレーザー設定")]
    [SerializeField] private NetworkPrefabRef satelliteLaserPrefab;
    [Networked] public NetworkBool IsReadyingSatelliteLaser { get; set; }
    [Networked] public NetworkBool IsInvincible { get; set; }

    [Header("アイテム設定")]
    [Networked, Capacity(3)] 
    public NetworkArray<int> ItemRests { get; }
    [SerializeField] private NetworkPrefabRef landminePrefab;
    [SerializeField] private Transform landmineSpawnPoint;

    [Networked] 
    public NetworkBool PrevUseItem { get; set; }
    public int LocalSelectedSlot { get; private set; } = 0;
    [Networked] 
    public NetworkBool PrevFirePressed { get; set; }

    [Networked]
    public TickTimer PickupCooldown { get; set; }

    [Networked]
    public TickTimer StunTimer { get; set; }

    [Header("UI補助")]
    [SerializeField] private GameObject interactUI;
    [SerializeField] private GameObject crosshairUI;

    [Networked]
    public NetworkBool IsReady { get; set; }

    // ピン撃破後、次のホール/試合シーンへ移るまで操作を禁止する。
    [Networked]
    public NetworkBool IsPinFinished { get; set; }

    // リザルト画面表示中の操作ロック（未ゴールプレイヤー用）
    [Networked]
    public NetworkBool IsResultLocked { get; set; }

    private bool _wasInResultState;

    [Networked] public NetworkPlayerData PlayerData { get; set; }

    // --- ボール関連の同期変数 ---
    [Networked]
    public NetworkObject MyBall { get; set; }

    [Networked]
    public NetworkBool IsHoldingBall { get; set; }

    [Networked]
    public float CurrentCharge { get; set; }
    [Networked]
    private TickTimer ThrowBufferTimer { get; set; }

    private bool _isSpawned;
    public bool IsPlayerSpawned => _isSpawned;

    // クライアントの取得操作を先行表示するための見た目専用予測。
    private bool _predictingPickupVisual;
    private float _pickupPredictionEndTime;
    private LineRenderer _trajectoryLine;

    [Header("アイテム効果")]
    [Networked] public TickTimer SpeedBoostTimer { get; set; }
    public float speedBoostDuration = 5.0f;
    
    [Networked, Capacity(3)]
    public NetworkArray<int> ItemTypes { get; }
    [Networked, Capacity(3)]
    public NetworkArray<int> ItemMaxUses { get; }

    [Header("コースアウト・水没判定設定")]
    [SerializeField] private LayerMask waterLayer;
    [Tooltip("プレイヤー足元から首までの高さ（CharacterControllerのheight=1.8なら1.45前後）")]
    [SerializeField] private float neckHeightOffset = 1.45f;
    [SerializeField] private float neckCheckRadius = 0.15f;
    [SerializeField] private float courseOutStunDuration = 2.0f;
    [Tooltip("復帰時にボールを配置するチェックポイントからの相対位置")]
    [SerializeField] private Vector3 ballRespawnOffset = new Vector3(0f, 0.5f, 1.5f);

    [Networked] private Vector3 LastCheckpointPos { get; set; }
    [Networked] private Quaternion LastCheckpointRot { get; set; }
    [Networked] private TickTimer CourseOutCooldown { get; set; }
    [Header("落下保険設定")]
    [SerializeField] private bool useFallYThreshold = true;
    [SerializeField] private float fallYThreshold = -20f;

    [Networked] public int CurrentCheckpointIndex { get; private set; }

    private void SetCurrentVelocityY(float y)
    {
        Vector3 velocity = CurrentVelocity;
        velocity.y = y;
        CurrentVelocity = velocity;
    }

    private void SetCurrentVelocityXZ(float x, float z)
    {
        Vector3 velocity = CurrentVelocity;
        velocity.x = x;
        velocity.z = z;
        CurrentVelocity = velocity;
    }

    private void SetKnockbackVelocityY(float y)
    {
        Vector3 velocity = KnockbackVelocity;
        velocity.y = y;
        KnockbackVelocity = velocity;
    }

    private void SetKnockbackVelocityXZ(float x, float z)
    {
        Vector3 velocity = KnockbackVelocity;
        velocity.x = x;
        velocity.z = z;
        KnockbackVelocity = velocity;
    }

    private void Awake()
    {
        _cc = GetComponent<CharacterController>();

        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (itemAudioSource == null) itemAudioSource = GetComponent<AudioSource>();

        if (rocketLauncherController == null && rocketLauncherObject != null)
        {
            rocketLauncherController = rocketLauncherObject.GetComponent<RocketLauncherController>();
        }
        if (rocketLauncherObject == null && rocketLauncherController != null)
        {
            rocketLauncherObject = rocketLauncherController.gameObject;
        }
    }

    // エモート（バク宙など）用のジャンプ実行メソッド
    public void TriggerEmoteJump(float jumpPower)
    {
        if (IsPinFinished || IsInResultState()) return;

        var cc = GetComponent<CharacterController>();
        if (cc != null && cc.isGrounded)
        {
            SetCurrentVelocityY(jumpPower);
            CanJump = false;
        }
    }

    public bool ApplyKnockback(Vector3 forceDirection, float stunTime)
    {
        // ピン撃破後は追加の攻撃・ノックバックを受け付けない
        if (!HasStateAuthority || IsPinFinished || IsInResultState()) return false;

        // 無敵状態・シールド状態なら攻撃を無効化
        if (IsInvincible) return false;

        if (!ShieldTimer.ExpiredOrNotRunning(Runner))
        {
            Debug.Log("電磁石シールドで攻撃を無効化しました！");
            return false;
        }

        StunTimer = TickTimer.CreateFromSeconds(Runner, stunTime);
        KnockbackVelocity = forceDirection;
        CurrentVelocity = Vector3.zero;
        IsMovingInput = false;
        IsAimingRocket = false;
        AimingSlotIndex = -1;
        // 吹き飛ばされた時にボールを持っていたら落としてボールも飛ばす
        if (IsHoldingBall && MyBall != null)
        {
            IsHoldingBall = false;
            CurrentCharge = 0f;
            PickupCooldown = TickTimer.CreateFromSeconds(Runner, 1.0f);

            var ballRb = MyBall.GetComponent<Rigidbody>();
            if (ballRb != null && MyBall.HasStateAuthority)
            {
                ballRb.isKinematic = false;
                ballRb.AddForce(forceDirection, ForceMode.VelocityChange);
            }
        }

        return true;
    }

    /// <summary>
    /// ボールがピンに命中したプレイヤーを、試合終了まで操作不能にする。
    /// ノックバックの確定とエモート開始はState Authorityだけで行う。
    /// </summary>
    public void BeginPinFinish(Vector3 knockbackVelocity, float knockbackDuration)
    {
        if (!HasStateAuthority || IsPinFinished)
            return;

        IsPinFinished = true;
        StunTimer = TickTimer.CreateFromSeconds(Runner, Mathf.Max(0.1f, knockbackDuration));
        KnockbackVelocity = knockbackVelocity;
        CurrentVelocity = Vector3.zero;
        CurrentCharge = 0f;
        IsMovingInput = false;

        // 使用中だった照準・アイテム操作も解除する。
        IsAimingRocket = false;
        AimingSlotIndex = -1;
        IsReadyingSatelliteLaser = false;
        IsInvincible = false;

        // 万一ボール保持中に呼ばれても、手元に固定されたままにならないよう解放する。
        if (IsHoldingBall && MyBall != null)
        {
            IsHoldingBall = false;
            Rigidbody ballRb = MyBall.GetComponent<Rigidbody>();
            if (ballRb != null && MyBall.HasStateAuthority)
            {
                ballRb.isKinematic = false;
                ballRb.linearVelocity = Vector3.zero;
                ballRb.angularVelocity = Vector3.zero;
                ballRb.AddForce(knockbackVelocity, ForceMode.VelocityChange);
            }
            PickupCooldown = TickTimer.CreateFromSeconds(Runner, 999f);
        }

        EmoteWheelController emoteController = GetComponent<EmoteWheelController>();
        if (emoteController != null)
        {
            emoteController.BeginCelebration();
        }
        else
        {
            Debug.LogWarning("[PlayerMovement] EmoteWheelControllerが見つからないため、撃破後エモートを開始できません。", this);
        }

        Debug.Log($"[PlayerMovement] ピン撃破により操作ロック開始: {Object.InputAuthority}");
    }

    public void ApplyDash(float speedMultiplier, float duration)
    {
        if (!HasStateAuthority || IsPinFinished || IsInResultState()) return;

        CurrentDashMultiplier = speedMultiplier;
        DashTimer = TickTimer.CreateFromSeconds(Runner, duration);
    }

    public void RequestSatelliteLaser(Vector3 targetPosition)
    {
        if (!HasInputAuthority || IsPinFinished || IsInResultState()) return;
        if (!IsReadyingSatelliteLaser) return;

        if (bl_MiniMap.ActiveMiniMap != null)
        {
            bl_MiniMap.ActiveMiniMap.SetToMiniMapSize();
        }

        RpcRequestSatelliteLaser(targetPosition);
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    private void RpcRequestSatelliteLaser(Vector3 targetPosition)
    {
        if (IsPinFinished || IsInResultState() || !IsReadyingSatelliteLaser) return;
        if (AimingSlotIndex < 0 || AimingSlotIndex >= 3) return;
        if (ItemRests[AimingSlotIndex] <= 0) return;

        // 攻撃地点にサテライトレーザーを生成する
        Runner.Spawn(
            satelliteLaserPrefab,
            targetPosition,
            Quaternion.identity,
            Object.InputAuthority
        );

        // 攻撃確定後、照準状態と無敵状態を解除
        IsReadyingSatelliteLaser = false;
        IsInvincible = false;

        // アイテムを消費
        ConsumeItem(AimingSlotIndex);
        AimingSlotIndex = -1;

        Debug.Log($"サテライトレーザー攻撃確定！ 座標: {targetPosition}");
    }

    public void ApplyFov(float baseFov)
    {
        if (_tpsCamera != null)
        {
            var tpsLens = _tpsCamera.Lens;
            tpsLens.FieldOfView = baseFov;
            _tpsCamera.Lens = tpsLens;
        }

        if (_fpsCamera != null)
        {
            var fpsLens = _fpsCamera.Lens;
            fpsLens.FieldOfView = Mathf.Clamp(baseFov * fpsFovMultiplier, minFpsFov, maxFpsFov);
            _fpsCamera.Lens = fpsLens;
        }
    }

    public override void Spawned()
    {
        _isSpawned = true;
        _ncc = GetComponent<NetworkCharacterController>();

        if (HasStateAuthority)
        {
            ItemRests.Set(0, 0);
            ItemRests.Set(1, 0);
            ItemRests.Set(2, 0);

            ItemTypes.Set(0, 0);
            ItemTypes.Set(1, 0);
            ItemTypes.Set(2, 0);

            ItemMaxUses.Set(0, 0);
            ItemMaxUses.Set(1, 0);
            ItemMaxUses.Set(2, 0);

            MyBall = Runner.Spawn(
                ballPrefab,
                holdPoint.position,
                holdPoint.rotation,
                Object.InputAuthority
            );
            if (MyBall != null && MyBall.TryGetComponent(out BowlingBall spawnedBall))
            {
                spawnedBall.SetOwner(this);
            }
            LastCheckpointPos = transform.position;
            LastCheckpointRot = transform.rotation;
            CurrentCheckpointIndex = -1;
            IsHoldingBall = true;
        }

        if (HasInputAuthority)
        {
            LocalPlayer = this;
            Local = this;
            if (opponentMiniMapIcon != null)
            {
                opponentMiniMapIcon.SetActive(false);
            }
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            bl_MiniMap map = bl_MiniMapUtils.GetMiniMap();
            bl_MiniMapTarget miniMapTarget = GetComponent<bl_MiniMapTarget>();

            if (map != null && miniMapTarget != null)
            {
                map.SetTarget(miniMapTarget);
                Debug.Log("ミニマップのターゲットを自分のプレイヤーに設定しました。");
            }
            else
            {
                Debug.LogWarning($"ミニマップ設定失敗 Map={map != null}, Target={miniMapTarget != null}");
            }

            var cameras = FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None);
            foreach (var cam in cameras)
            {
                if (cam.TryGetComponent(out CinemachineOrbitalFollow orbital))
                {
                    _tpsCamera = cam;
                    _tpsOrbital = orbital;
                    _tpsInputController = cam.GetComponent<CinemachineInputAxisController>();
                }
                else if (cam.TryGetComponent(out CinemachinePanTilt panTilt))
                {
                    _fpsCamera = cam;
                    _fpsPanTilt = panTilt;
                }
            }

            if (_tpsCamera != null && cameraTarget != null)
            {
                _tpsCamera.Target.TrackingTarget = cameraTarget;
                _tpsCamera.Target.LookAtTarget = cameraTarget;
                _tpsCamera.Priority = tpsCameraPriority;
            }

            if (_fpsCamera != null && fpsCameraTarget != null)
            {
                _fpsCamera.Target.TrackingTarget = fpsCameraTarget;
                _fpsCamera.Target.LookAtTarget = null;
                _fpsCamera.Priority = 0;
            }
            else
            {
                Debug.LogWarning($"[PlayerMovement] FPSカメラ設定不足: Camera={_fpsCamera != null}, Target={fpsCameraTarget != null}", this);
            }

            if (_fpsCamera != null)
            {
                _fpsInputController = _fpsCamera.GetComponent<CinemachineInputAxisController>();
                if (_fpsInputController != null)
                {
                    _fpsInputController.enabled = false;
                }
            }
            ApplyFov(GraphicsSettingsUI.CurrentFov);
            GraphicsSettingsUI.OnFovChanged -= ApplyFov;
            GraphicsSettingsUI.OnFovChanged += ApplyFov;

            _trajectoryLine = gameObject.AddComponent<LineRenderer>();

            _trajectoryLine.positionCount = 2;

            // ガイドを太くする
            _trajectoryLine.startWidth = 0.4f;
            _trajectoryLine.endWidth = 0.4f;

            _trajectoryLine.alignment = LineAlignment.View;
            _trajectoryLine.useWorldSpace = true;

            // シェーダー設定
            Shader dottedShader =
                Shader.Find("Custom/TrajectoryDottedAlwaysOnTop");

            if (dottedShader != null)
            {
                Material dottedMaterial = new Material(dottedShader);

                dottedMaterial.SetColor(
                    "_BaseColor",
                    new Color(0.1f, 0.9f, 1f, 1f)
                );

                dottedMaterial.SetFloat("_DashCount", 10f);
                dottedMaterial.SetFloat("_DotWidth", 0.42f);
                dottedMaterial.SetFloat("_DotHeight", 0.85f);
                dottedMaterial.SetFloat("_EdgeSoftness", 0.04f);

                _trajectoryLine.material = dottedMaterial;
            }

            _trajectoryLine.textureMode = LineTextureMode.Stretch;
            _trajectoryLine.numCapVertices = 8;
            _trajectoryLine.numCornerVertices = 8;

            _trajectoryLine.enabled = false;

            RpcUpdatePlayerName(PlayerNameData.CurrentName);

            var data = PlayerData;
            data.PlayerRef = Object.InputAuthority;
            data.PlayerName = PlayerNameData.CurrentName;
            PlayerData = data; 
        }
        else
        {
            // 相手プレイヤーのときだけマップアイコンを有効化する
            if (opponentMiniMapIcon != null)
            {
                opponentMiniMapIcon.SetActive(true);
            }
        }
    }

    private void ConsumeItem(int slot)
    {
        if (!HasStateAuthority) return;
        if (slot < 0 || slot >= 3) return;
        if (ItemRests[slot] <= 0) return;

        int usedItemType = ItemTypes[slot]; 

        int remaining = ItemRests[slot] - 1;
        ItemRests.Set(slot, remaining);

        if (remaining <= 0)
        {
            ItemRests.Set(slot, 0);
            ItemTypes.Set(slot, 0);
            ItemMaxUses.Set(slot, 0);
        }

        if ((usedItemType == 2 || usedItemType == 3) && GameManager.Instance != null)
        {
            GameManager.Instance.RecordItemUse(Object.InputAuthority);
        }

        Debug.Log($"スロット {slot + 1} のアイテムを消費。残り回数: {ItemRests[slot]}");
    }

    public override void FixedUpdateNetwork()
    {
        // State Authority と Input Authority 以外のプロキシでは
        // CharacterController を動かさない。ネットワーク補間とローカル移動の競合を防ぐ。
        if (!HasStateAuthority && !HasInputAuthority)
            return;

        // ピン撃破後は、ノックバック中も終了後も入力処理へ進ませない。
        // 水平方向の吹き飛びは減衰させ、空中にいる間は重力だけを適用する。
        if (IsPinFinished)
        {
            IsMovingInput = false;
            CurrentVelocity = Vector3.zero;
            CurrentCharge = 0f;

            var finishController = GetComponent<CharacterController>();
            if (finishController != null)
            {
                bool knockbackActive = !StunTimer.ExpiredOrNotRunning(Runner);

                if (finishController.isGrounded && KnockbackVelocity.y <= 0f)
                {
                    SetKnockbackVelocityY(-2f);
                }
                else
                {
                    SetKnockbackVelocityY(
                        Mathf.Max(
                            KnockbackVelocity.y + Physics.gravity.y * 2f * Runner.DeltaTime,
                            -30f
                        )
                    );
                }

                if (knockbackActive)
                {
                    Vector3 horizontal = new Vector3(KnockbackVelocity.x, 0f, KnockbackVelocity.z);
                    horizontal = Vector3.MoveTowards(horizontal, Vector3.zero, 15f * Runner.DeltaTime);
                    SetKnockbackVelocityXZ(horizontal.x, horizontal.z);
                }
                else
                {
                    SetKnockbackVelocityXZ(0f, 0f);
                }

                finishController.Move(KnockbackVelocity * Runner.DeltaTime);
            }

            return;
        }

        var gm = GameManager.Instance;
        bool hasValidGm = gm != null && gm.Object != null && gm.Object.IsValid && gm.Runner != null && gm.Runner.IsRunning;
        bool isTournament = hasValidGm && gm.IsTournamentRunning;
        var currentGameState = isTournament ? gm.CurrentState : GameManager.GameState.Playing;

        bool isIntroWaiting = MapIntroController.IsIntroPlaying
            || (isTournament && currentGameState == GameManager.GameState.Waiting);
        bool isResultState = IsInResultState();
        bool isCountdown = isTournament && currentGameState == GameManager.GameState.Countdown;
        if (HasStateAuthority && !isIntroWaiting && !isResultState && !IsPinFinished)
        {
            CheckWaterSubmersion();
            CheckBallCourseOut();
            // OBコライダーすり抜け時の安全装置
            if (useFallYThreshold && transform.position.y < fallYThreshold)
            {
                TriggerCourseOut();
            }
        }
        bool isStunned = !StunTimer.ExpiredOrNotRunning(Runner);

        if (isIntroWaiting || isResultState || isStunned)
        {
            IsMovingInput = false;
            if (CurrentCharge > 0f) CurrentCharge = 0f;
            ThrowBufferTimer = TickTimer.None;

            if (isResultState && HasStateAuthority)
            {
                IsAimingRocket = false;
                AimingSlotIndex = -1;
                IsReadyingSatelliteLaser = false;
                IsInvincible = false;
            }

            if (_cc != null)
            {
                if (isStunned && !isResultState)
                {
                    if (!_cc.isGrounded)
                    {
                        SetKnockbackVelocityY(KnockbackVelocity.y + Physics.gravity.y * 2f * Runner.DeltaTime);
                    }

                    _cc.Move(KnockbackVelocity * Runner.DeltaTime);

                    Vector3 horizontalVelocity = new Vector3(KnockbackVelocity.x, 0, KnockbackVelocity.z);
                    horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, Vector3.zero, 15f * Runner.DeltaTime);
                    SetKnockbackVelocityXZ(horizontalVelocity.x, horizontalVelocity.z);
                }
                else
                {
                    // イントロ中・リザルト中はその場で接地のみ維持
                    SetCurrentVelocityXZ(0f, 0f);
                    if (_cc.isGrounded && CurrentVelocity.y <= 0f)
                        SetCurrentVelocityY(-2f);
                    else
                        SetCurrentVelocityY(Mathf.Max(CurrentVelocity.y + Physics.gravity.y * 2f * Runner.DeltaTime, -30f));

                    _cc.Move(CurrentVelocity * Runner.DeltaTime);
                }
            }
            // ボール保持中にリザルトへ入った場合も、空中に置き去りにせず手元へ追従させる
            if (HasStateAuthority && IsHoldingBall && MyBall != null && holdPoint != null)
            {
                var ballRb = MyBall.GetComponent<Rigidbody>();
                if (ballRb != null) ballRb.isKinematic = true;
                MyBall.transform.SetPositionAndRotation(holdPoint.position, holdPoint.rotation);
            }
            return;
        }

        if (GetInput(out NetworkInputData data))
        {
            if (!isCountdown)
            {
                if (IsAimingRocket && data.selectedSlot != AimingSlotIndex)
            {
                IsAimingRocket = false;
                AimingSlotIndex = -1;
                Debug.Log("ロケットランチャーの構えを解除しました。");
            }
            if (!IsReadyingSatelliteLaser)
            {
                if (IsAimingRocket && ((data.isFirePressed && !PrevFirePressed) || (data.useItem && !PrevUseItem)))
                {
                    if (rocketLauncherController != null)
                    {
                        rocketLauncherController.FireWeapon(Runner, Object.InputAuthority, HasStateAuthority, data.aimDirection);
                    }

                    Rpc_PlayItemSE(2);

                    if (AimingSlotIndex >= 0 && AimingSlotIndex < 3)
                    {
                        ConsumeItem(AimingSlotIndex);
                    }

                    IsAimingRocket = false;
                    AimingSlotIndex = -1;
                    PrevUseItem = data.useItem;
                    PrevFirePressed = data.isFirePressed;
                    return;
                }

                if (data.useItem && !PrevUseItem)
                {
                    if (!IsHoldingBall)
                    {
                        int slot = data.selectedSlot;
                        if (ItemRests[slot] > 0)
                        {
                            int currentItem = ItemTypes[slot];

                            switch (currentItem)
                            {
                                case 0:
                                    Debug.Log("アイテムが設定されていません。");
                                    break;

                                case 1:
                                    ConsumeItem(slot);
                                    SpeedBoostTimer = TickTimer.CreateFromSeconds(Runner, speedBoostDuration);
                                    Rpc_PlayItemSE(1);
                                    Debug.Log("スピードポーション使用！");
                                    break;

                                case 2:
                                    IsAimingRocket = true;
                                    AimingSlotIndex = slot;
                                    break;

                                case 3:
                                    var cc = GetComponent<CharacterController>();
                                    if (cc != null && !cc.isGrounded)
                                    {
                                        Debug.Log("空中では地雷を設置できません。");
                                        break; 
                                    }
                                    
                                    if (HasStateAuthority)
                                    {
                                        Vector3 spawnPosition;
                                        if (landmineSpawnPoint != null)
                                        {
                                            spawnPosition = landmineSpawnPoint.position;
                                        }
                                        else
                                        {
                                            spawnPosition = transform.position;
                                            Debug.LogWarning("LandmineSpawnPointが未設定です。プレイヤーの原点に地雷を設置します。");
                                        }

                                        Runner.Spawn(landminePrefab, spawnPosition, Quaternion.identity, Object.InputAuthority);
                                        ConsumeItem(slot);
                                        Rpc_PlayItemSE(3);
                                        Debug.Log($"地雷を設置しました！位置: {spawnPosition}");
                                    }
                                    break;

                                case 4:
                                    ConsumeItem(slot);
                                    CurrentVelocity = transform.forward * bootForwardForce + Vector3.up * bootJumpForce;
                                    CanJump = false;
                                    Rpc_PlayJumpBootEffect(transform.position);
                                    Rpc_PlayItemSE(4);
                                    Debug.Log("ジャンピングブーツ使用！");
                                    break;

                                case 5:
                                    ConsumeItem(slot);
                                    ShieldTimer = TickTimer.CreateFromSeconds(Runner, shieldDuration);
                                    // ※オーラSEの再生・停止はUpdateInteractVisualsでエフェクトと完全連動させます
                                    Debug.Log("電磁石シールド展開！");
                                    break;

                                case 6:
                                    IsReadyingSatelliteLaser = true;
                                    IsInvincible = true;
                                    AimingSlotIndex = slot;
                                    Rpc_PlayItemSE(6);
                                    if (HasInputAuthority && bl_MiniMap.ActiveMiniMap != null)
                                    {
                                        bl_MiniMap.ActiveMiniMap.SetToFullscreenSize();
                                    }
                                    break;

                                default:
                                    Debug.LogWarning($"未定義のアイテムタイプ: {currentItem}");
                                    break;
                                }
                            }
                        }
                    }
                }
            }
            PrevUseItem = data.useItem;
            PrevFirePressed = data.isFirePressed;

            if (!IsHoldingBall && !isCountdown)
            {
                var cc = GetComponent<CharacterController>();
                Vector3 targetVelocity = Vector3.zero;
                bool hasMoveInput = data.movementInput.sqrMagnitude > 0.001f;
                IsMovingInput = hasMoveInput;
                
                if (hasMoveInput)
                {
                    float currentSpeed = speed;
                    if (!DashTimer.ExpiredOrNotRunning(Runner))
                    {
                        currentSpeed *= CurrentDashMultiplier;
                    }
                    else
                    {
                        CurrentDashMultiplier = 1.0f;
                    }

                    if (!SpeedBoostTimer.ExpiredOrNotRunning(Runner))
                    {
                        currentSpeed *= 2.0f;
                    }
                    targetVelocity = data.movementInput * currentSpeed;
                }

                targetVelocity.y = 0f;
                float currentY = CurrentVelocity.y;

                // 地上で移動キーを離した瞬間は慣性を残さずピタッと止める
                if (!hasMoveInput && cc != null && cc.isGrounded)
                {
                    SetCurrentVelocityXZ(0f, 0f);
                }
                else
                {
                    CurrentVelocity = Vector3.MoveTowards(
                        CurrentVelocity, 
                        targetVelocity, 
                        acceleration * Runner.DeltaTime
                    );
                }
                
                SetCurrentVelocityY(currentY);

                if (cc != null)
                {
                    if (cc.isGrounded && CurrentVelocity.y <= 0f)
                    {
                        CanJump = true;
                        SetCurrentVelocityY(-2f);
                    }
                    else
                    {
                        SetCurrentVelocityY(Mathf.Max(CurrentVelocity.y + Physics.gravity.y * 2f * Runner.DeltaTime, -30f));
                    }

                    if (data.isJumpPressed && !PrevJumpPressed && CanJump)
                    {
                        SetCurrentVelocityY(jumpForce);
                        CanJump = false;
                    }
                    cc.Move(CurrentVelocity * Runner.DeltaTime);
                    PrevJumpPressed = data.isJumpPressed;
                }

                if (IsAimingRocket && data.aimDirection.sqrMagnitude > 0)
                {
                    Vector3 lookDir = new Vector3(data.aimDirection.x, 0, data.aimDirection.z).normalized;
                    if (lookDir != Vector3.zero)
                    {
                        transform.forward = Vector3.Lerp(
                            transform.forward,
                            lookDir,
                            Runner.DeltaTime * 15f
                        );
                    }
                }
                else if (hasMoveInput)
                {
                    transform.forward = Vector3.Lerp(
                        transform.forward,
                        data.movementInput,
                        Runner.DeltaTime * 15f
                    );
                }
            }
            else
            {
                // ボールを持っているとき水平移動はゼロにするが重力は適用する
                IsMovingInput = false;
                SetCurrentVelocityXZ(0f, 0f);

                var cc = GetComponent<CharacterController>();
                if (cc != null)
                {
                    if (cc.isGrounded && CurrentVelocity.y <= 0f)
                    {
                        SetCurrentVelocityY(-2f);
                    }
                    else
                    {
                        SetCurrentVelocityY(Mathf.Max(CurrentVelocity.y + Physics.gravity.y * 2f * Runner.DeltaTime, -30f));
                    }
                    
                    cc.Move(CurrentVelocity * Runner.DeltaTime);
                }

                if (data.aimDirection.sqrMagnitude > 0)
                {
                    Vector3 lookDir = new Vector3(data.aimDirection.x, 0, data.aimDirection.z).normalized;
                    if (lookDir != Vector3.zero)
                    {
                        transform.forward = Vector3.Lerp(
                            transform.forward,
                            lookDir,
                            Runner.DeltaTime * 15f
                        );
                    }
                }
            }

            if (HasStateAuthority && MyBall != null)
            {
                var ballRb = MyBall.GetComponent<Rigidbody>();

                if (IsHoldingBall)
                {
                    if (ballRb != null) ballRb.isKinematic = true;

                    if (holdPoint != null)
                    {
                        MyBall.transform.position = holdPoint.position;
                        MyBall.transform.rotation = holdPoint.rotation;
                    }

                    if (data.cancelThrow)
                    {
                        CurrentCharge = 0f;
                        IsHoldingBall = false;
                        if (ballRb != null) ballRb.isKinematic = false;
                        PickupCooldown = TickTimer.CreateFromSeconds(Runner, 0.5f);
                    }
                    else if (data.isCharging)
                    {
                        ThrowBufferTimer = TickTimer.None;
                        float maxOvercharge = maxThrowForce * 1.15f;
                        CurrentCharge = Mathf.Clamp(
                            CurrentCharge + (chargeRate * Runner.DeltaTime),
                            0,
                            maxOvercharge
                        );
                    }
                    else if (!data.isCharging && CurrentCharge > 0)
                    {
                        if (isCountdown)
                        {
                            // GO!直前のフライング離しを0.25秒だけ保持し、早すぎる場合はリセット
                            if (!ThrowBufferTimer.IsRunning)
                            {
                                ThrowBufferTimer = TickTimer.CreateFromSeconds(Runner, 0.25f);
                            }
                            else if (ThrowBufferTimer.Expired(Runner))
                            {
                                CurrentCharge = 0f;
                                ThrowBufferTimer = TickTimer.None;
                            }
                        }
                        else
                        {
                            // Playing状態なら即発射（押しっぱなし→GO!離し、またはバッファ有効中の自動発射）
                            ThrowBufferTimer = TickTimer.None;
                            IsHoldingBall = false;
                            if (ballRb != null)
                            {
                                ballRb.isKinematic = false;

                                Vector3 throwDir = data.aimDirection;

                                if (CurrentCharge > maxThrowForce)
                                {
                                    float overpowerRatio = (CurrentCharge - maxThrowForce) / (maxThrowForce * 0.15f);
                                    float deviationSign = (Runner.Tick % 2 == 0) ? 1f : -1f;
                                    throwDir += transform.right * (deviationSign * overpowerRatio * 0.5f);
                                }

                                float chargeRatio = Mathf.Clamp(CurrentCharge / maxThrowForce, 0f, 1.15f);
                                float launchSpeed = Mathf.LerpUnclamped(minThrowSpeed, maxThrowSpeed, chargeRatio);
                                BowlingBall ballSettings = MyBall.GetComponent<BowlingBall>();
                                if (ballSettings != null)
                                {
                                    if (ballSettings.Type == BallType.Speed) launchSpeed *= 1.08f;
                                    else if (ballSettings.Type == BallType.Curve) launchSpeed *= 1.02f;
                                }
                                ballRb.linearVelocity = Vector3.zero;
                                ballRb.AddForce(throwDir.normalized * (launchSpeed * ballRb.mass), ForceMode.Impulse);

                                Vector3 spin = transform.right * 15f;
                                float curveSpin = 30f;

                                if (data.isAPressed) spin += Vector3.up * -curveSpin;
                                if (data.isDPressed) spin += Vector3.up * curveSpin;

                                ballRb.maxAngularVelocity = 50f;
                                ballRb.angularVelocity = spin;
                            }

                            var impact = MyBall.GetComponent<BowlingBallImpact>();
                            if (impact != null)
                            {
                                impact.SetThrowPosition(transform.position);
                            }

                            CurrentCharge = 0f;
                            PickupCooldown = TickTimer.CreateFromSeconds(Runner, 0.5f);

                            if (GameManager.Instance != null)
                            {
                                GameManager.Instance.RegisterShot(Object.InputAuthority);
                            }
                        }
                    }
                }
                else
                {
                    if (data.interact && PickupCooldown.ExpiredOrNotRunning(Runner))
                    {
                        float distance = Vector3.Distance(transform.position, MyBall.transform.position);

                        if (distance <= pickupDistance)
                        {
                            if (ballRb != null)
                            {
                                ballRb.linearVelocity = Vector3.zero;
                                ballRb.angularVelocity = Vector3.zero;
                                ballRb.isKinematic = true;
                            }

                            if (holdPoint != null)
                            {
                                MyBall.transform.position = holdPoint.position;
                                MyBall.transform.rotation = holdPoint.rotation;
                            }

                            IsHoldingBall = true;
                            PickupCooldown = TickTimer.None;
                        }
                    }
                }
            }
        }
    }

    public bool TryPickupItem(int itemType, int maxUses)
    {
        if (IsPinFinished || IsInResultState()) return false;

        bool pickedUp = false;
        
        for (int i = 0; i < 3; i++)
        {
            if (ItemRests[i] > 0 && ItemTypes[i] == itemType)
            {
                ItemMaxUses.Set(i, maxUses);
                ItemRests.Set(i, maxUses);
                pickedUp = true;
                break;
            }
        }

        if (!pickedUp)
        {
            for (int i = 0; i < 3; i++)
            {
                if (ItemRests[i] == 0)
                {
                    ItemTypes.Set(i, itemType);
                    ItemMaxUses.Set(i, maxUses);
                    ItemRests.Set(i, maxUses);
                    pickedUp = true;
                    break;
                }
            }
        }

        if (pickedUp && HasStateAuthority && GameManager.Instance != null)
        {
            Debug.Log($"[PlayerMovement] アイテム取得処理開始: 取得プレイヤー = {Object.InputAuthority}");
            GameManager.Instance.RecordItemPickup(Object.InputAuthority);
        }

        return pickedUp;
    }

    public bool TrySetCheckpoint(int checkpointIndex, Vector3 position, Quaternion rotation)
    {
        if (!HasStateAuthority) return false;

        // 逆走で手前のチェックポイントに上書きされるのを防止
        if (checkpointIndex <= CurrentCheckpointIndex) return false;

        CurrentCheckpointIndex = checkpointIndex;
        LastCheckpointPos = position;
        LastCheckpointRot = rotation;

        RpcNotifyCheckpoint(checkpointIndex);
        return true;
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
    private void RpcNotifyCheckpoint(int checkpointIndex)
    {
        Debug.Log($"チェックポイント {checkpointIndex + 1} を通過！");
        // チェックポイント通過時のUI表示やSE再生をここに記述
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
    private void RpcNotifyOutOfBounds()
    {
        Debug.Log("コースアウト！チェックポイントへ復帰します。");
        // コースアウト時のUI表示・画面フェード・SE再生をここに記述
    }

    /// <summary>
    /// 首の高さがWaterレイヤーのTriggerに入ったかチェック
    /// </summary>
    private readonly Collider[] _waterHitBuffer = new Collider[1];
    private void CheckWaterSubmersion()
    {
        if (!CourseOutCooldown.ExpiredOrNotRunning(Runner)) return;

        Vector3 neckPos = transform.position + Vector3.up * neckHeightOffset;
        int hitCount = Runner.GetPhysicsScene().OverlapSphere(
            neckPos,
            neckCheckRadius,
            _waterHitBuffer,
            waterLayer,
            QueryTriggerInteraction.Collide
        );

        Debug.Log($"[WaterCheck] neckY={neckPos.y:F2}, hit={hitCount > 0}, mask={waterLayer.value}");

        if (hitCount > 0)
        {
            TriggerCourseOut();
        }
    }

    /// <summary>
    /// 手放している自分のボールが水没・OB・落下したかチェックし、該当時はプレイヤーごと復帰させる
    /// </summary>
    private void CheckBallCourseOut()
    {
        if (!CourseOutCooldown.ExpiredOrNotRunning(Runner)) return;
        if (IsHoldingBall || MyBall == null || !MyBall.IsValid) return;

        Vector3 ballPos = MyBall.transform.position;

        // 1. 崖下・すり抜けバグによる落下判定
        if (useFallYThreshold && ballPos.y < fallYThreshold)
        {
            TriggerCourseOut();
            return;
        }

        // 2. 水没・OBレイヤーへの侵入判定
        int hazardMask = waterLayer.value | outOfBoundsLayer.value;
        if (hazardMask != 0)
        {
            int hitCount = Runner.GetPhysicsScene().OverlapSphere(
                ballPos,
                ballHazardCheckRadius,
                _waterHitBuffer,
                hazardMask,
                QueryTriggerInteraction.Collide
            );

            if (hitCount > 0)
            {
                TriggerCourseOut();
            }
        }
    }

    /// <summary>
    /// コースアウト（池落下・場外落下共通）時の復帰＆ボール再配置＆2秒スタン処理
    /// </summary>
    public void TriggerCourseOut()
    {
        if (!HasStateAuthority || IsPinFinished || IsInResultState()) return;
        if (!CourseOutCooldown.ExpiredOrNotRunning(Runner)) return;

        // 連続発火防止の短いクールダウン
        CourseOutCooldown = TickTimer.CreateFromSeconds(Runner, 1.0f);

        // 1. 進行中の操作・照準・チャージ・速度をすべてリセット
        CurrentVelocity = Vector3.zero;
        KnockbackVelocity = Vector3.zero;
        CurrentCharge = 0f;
        ThrowBufferTimer = TickTimer.None;
        IsMovingInput = false;
        IsAimingRocket = false;
        AimingSlotIndex = -1;
        IsReadyingSatelliteLaser = false;
        IsInvincible = false;

        // 2. プレイヤーをチェックポイントへテレポート
        Vector3 respawnPos = LastCheckpointPos + Vector3.up * 0.1f;
        if (_ncc != null)
        {
            _ncc.Teleport(respawnPos, LastCheckpointRot);
        }
        else if (_cc != null)
        {
            _cc.enabled = false;
            transform.SetPositionAndRotation(respawnPos, LastCheckpointRot);
            _cc.enabled = true;
        }
        else
        {
            transform.SetPositionAndRotation(respawnPos, LastCheckpointRot);
        }

        // 3. ボウリングボールをチェックポイント付近へ再配置
        RespawnBallNearCheckpoint();

        // 4. ペナルティとして2秒間スタン（シールド中でも強制適用）
        StunTimer = TickTimer.CreateFromSeconds(Runner, courseOutStunDuration);
    }

    private void RespawnBallNearCheckpoint()
    {
        IsHoldingBall = false;
        PickupCooldown = TickTimer.None;

        Vector3 ballPos = LastCheckpointPos + (LastCheckpointRot * ballRespawnOffset);
        Quaternion ballRot = LastCheckpointRot;

        // 万一ボールが消滅していた場合のみ再生成
        if (MyBall == null || !MyBall.IsValid)
        {
            MyBall = Runner.Spawn(ballPrefab, ballPos, ballRot, Object.InputAuthority);
            if (MyBall != null && MyBall.TryGetComponent(out BowlingBall newBall))
            {
                newBall.SetOwner(this);
            }
            return;
        }

        if (MyBall.TryGetComponent(out BowlingBall ball))
        {
            ball.ResetThrowState();
        }
        else if (MyBall.TryGetComponent(out Rigidbody ballRb))
        {
            ballRb.isKinematic = false;
            ballRb.linearVelocity = Vector3.zero;
            ballRb.angularVelocity = Vector3.zero;
        }

        // NetworkTransformとRigidbodyの両方を即時更新してワープズレを防ぐ
        if (MyBall.TryGetComponent(out NetworkTransform ballNetTransform))
        {
            ballNetTransform.Teleport(ballPos, ballRot);
        }
        else
        {
            MyBall.transform.SetPositionAndRotation(ballPos, ballRot);
        }

        if (MyBall.TryGetComponent(out Rigidbody rb))
        {
            rb.position = ballPos;
            rb.rotation = ballRot;
        }
    }

    // Sceneビューで首の判定球を目視確認できるようにする
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Vector3 neckPos = transform.position + Vector3.up * neckHeightOffset;
        Gizmos.DrawWireSphere(neckPos, neckCheckRadius);
    }

    private bool IsInResultState()
    {
        if (_isSpawned && Object != null && Object.IsValid && IsResultLocked)
            return true;

        var gm = GameManager.Instance;
        if (gm != null && gm.Object != null && gm.Object.IsValid && gm.Runner != null && gm.Runner.IsRunning)
        {
            if (gm.CurrentState == GameManager.GameState.HoleResult ||
                gm.CurrentState == GameManager.GameState.GameResult)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// リザルト画面表示時に操作を完全にロックする（ゴール済みプレイヤーの演出は維持）。
    /// </summary>
    public void BeginResultLock()
    {
        if (!HasStateAuthority) return;

        IsResultLocked = true;
        if (IsPinFinished) return;

        CurrentVelocity = Vector3.zero;
        KnockbackVelocity = Vector3.zero;
        StunTimer = TickTimer.None;
        CurrentCharge = 0f;
        ThrowBufferTimer = TickTimer.None;
        IsMovingInput = false;

        // 照準・アイテム準備・無敵状態をすべて解除
        IsAimingRocket = false;
        AimingSlotIndex = -1;
        IsReadyingSatelliteLaser = false;
        IsInvincible = false;
    }

    public void ClearResultLock()
    {
        if (!HasStateAuthority) return;
        IsResultLocked = false;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (HasStateAuthority && other.CompareTag("Car"))
        {
            ApplyKnockback((Vector3.forward * 12f) + (Vector3.up * 8f), carStunDuration);
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (HasStateAuthority && collision.gameObject.CompareTag("Car"))
        {
            ApplyKnockback((Vector3.forward * 12f) + (Vector3.up * 8f), carStunDuration);
        }
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RpcSetReady(bool ready)
    {
        IsReady = ready;
    }

    private void Update()
    {
        if (!_isSpawned || !HasInputAuthority)
            return;

        KeyConfigManager.UpdatePadSmartInputs();

        bool isResultState = IsInResultState();

        // リザルトに入った瞬間、クライアント側の取得予測表示と全画面ミニマップを解除
        if (isResultState && !_wasInResultState)
        {
            _predictingPickupVisual = false;
            if (bl_MiniMap.ActiveMiniMap != null)
            {
                bl_MiniMap.ActiveMiniMap.SetToMiniMapSize();
            }
        }
        _wasInResultState = isResultState;

        bool isEmoteRingOpen = KeyConfigManager.IsEmoteWheelOpen();
        bool isUiBlocking = LobbyMenuUI.IsAnyLobbyMenuOpen
            || CharacterSelectUI.IsAnyOpen
            || TextChatUI.IsChatInputFocused
            || KeyConfigManager.IsRebinding;
        bool canLook = MapGameManager.CanLook && !isResultState && !isUiBlocking && !isEmoteRingOpen;

        if (_tpsInputController != null)
        {
            _tpsInputController.enabled = canLook;
        }

        // ピン撃破後・リザルト中はローカル入力によるスロット変更や取得予測などを受け付けない
        if (IsPinFinished || isResultState)
        {
            UpdateTrajectory();
            return;
        }

        UpdateRocketAimCamera(isResultState);

        if (_tpsInputController != null)
        {
            _tpsInputController.enabled = canLook && !_isFpsCameraActive;
        }
        if (_fpsInputController != null)
        {
            _fpsInputController.enabled = canLook && _isFpsCameraActive;
        }

        if (canLook)
        {
            ApplyPadCameraLook();
        }

        if (isUiBlocking)
        {
            return;
        }

        UpdateLocalPickupPrediction();

        bool canChangeSlot = !KeyConfigManager.IsPressed(GameAction.CameraZoomModifier)
                            && !KeyConfigManager.IsPadZooming
                            && !isEmoteRingOpen;
        if (IsReadyingSatelliteLaser) canChangeSlot = false;

        if (canChangeSlot)
        {
            if (KeyConfigManager.WasPressedThisFrame(GameAction.Slot1)) LocalSelectedSlot = 0;
            else if (KeyConfigManager.WasPressedThisFrame(GameAction.Slot2)) LocalSelectedSlot = 1;
            else if (KeyConfigManager.WasPressedThisFrame(GameAction.Slot3)) LocalSelectedSlot = 2;
            else if (KeyConfigManager.WasPressedThisFrame(GameAction.PreviousSlot))
            {
                LocalSelectedSlot--;
                if (LocalSelectedSlot < 0) LocalSelectedSlot = 2;
            }
            else if (KeyConfigManager.WasPressedThisFrame(GameAction.NextSlot))
            {
                LocalSelectedSlot++;
                if (LocalSelectedSlot > 2) LocalSelectedSlot = 0;
            }
        }

        // Escapeでカーソルを表示し、UIではないゲーム画面をクリックしたときに再びロックする。
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            ShowCursor();
            return;
        }

        if (KeyConfigManager.WasPressedThisFrame(GameAction.ChargeAndFire) &&
            Cursor.visible && Cursor.lockState != CursorLockMode.Locked)
        {
            bool clickedUI = EventSystem.current != null &&
                             EventSystem.current.IsPointerOverGameObject();

            if (!clickedUI)
            {
                LockCursor();
            }
        }
        UpdateTrajectory();
    }

    /// <summary>
    /// Eキーを押した瞬間に、ボール取得の見た目だけを先行させる。
    /// Rigidbodyやネットワーク状態は変更せず、State Authorityの判定結果に従う。
    /// </summary>
    private void UpdateLocalPickupPrediction()
    {
        if (!HasInputAuthority || HasStateAuthority)
            return;

        if (IsHoldingBall)
        {
            _predictingPickupVisual = false;
            return;
        }

        if (_predictingPickupVisual && Time.unscaledTime >= _pickupPredictionEndTime)
        {
            _predictingPickupVisual = false;
        }

        if (CharacterSelectInteractable.IsLocalPlayerInRange || CharacterSelectUI.IsAnyOpen)
            return;

        if (!KeyConfigManager.WasPressedThisFrame(GameAction.Interact)) 
            return;

        bool isCountdown = GameManager.Instance != null &&
                           GameManager.Instance.CurrentState == GameManager.GameState.Countdown;
        bool isStunned = !StunTimer.ExpiredOrNotRunning(Runner);

        if (isCountdown || isStunned || MyBall == null ||
            !PickupCooldown.ExpiredOrNotRunning(Runner))
            return;

        if (Vector3.Distance(transform.position, MyBall.transform.position) <= pickupDistance)
        {
            _predictingPickupVisual = true;
            // サーバー応答が届かなかった場合は予測表示を解除する。
            _pickupPredictionEndTime = Time.unscaledTime + 1.0f;
        }
    }

    /// <summary>差し替え後のモデルAnimatorを操作・アニメーション処理へ反映する。</summary>
    public void SetCharacterAnimator(Animator value)
    {
        animator = value;
    }

    // CharacterModelSwitcherがモデル差し替え時に外付け武器を退避・再装着するための参照。
    public GameObject RocketLauncherObject => rocketLauncherObject;
    public RocketLauncherController RocketLauncherController => rocketLauncherController;


    private void ShowCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void LockCursor()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void LateUpdate()
    {
        if (!_isSpawned || MyBall == null)
            return;

        // State Authority以外ではローカル物理演算を行わない。
        // NetworkTransformによる位置更新とRigidbodyの物理演算が競合するのを防ぐ。
        if (!HasStateAuthority)
        {
            Rigidbody ballRb = MyBall.GetComponent<Rigidbody>();
            if (ballRb != null && !ballRb.isKinematic)
            {
                ballRb.linearVelocity = Vector3.zero;
                ballRb.angularVelocity = Vector3.zero;
                ballRb.isKinematic = true;
            }
        }

        // 操作中クライアントでは、予測移動中のプレイヤーにボールの見た目を追従させる。
        // ネットワーク上のボール位置や物理状態を書き換える処理ではない。
        if (HasInputAuthority && !HasStateAuthority &&
            (IsHoldingBall || _predictingPickupVisual) && holdPoint != null)
        {
            MyBall.transform.SetPositionAndRotation(holdPoint.position, holdPoint.rotation);
        }
    }

    public override void Render()
    {
        UpdateInteractVisuals();

        bool isStunned = !StunTimer.ExpiredOrNotRunning(Runner);

        // 自分の操作キャラ（HasInputAuthority）だけスタン開始・解除SEを鳴らす
        // ※ピン撃破後の演出（IsPinFinished）中は通常のスタンSEを鳴らさない
        if (HasInputAuthority)
        {
            bool shouldPlayStunSE = isStunned && !IsPinFinished;

            if (shouldPlayStunSE && !_wasLocalStunned)
            {
                if (AudioManager.instance != null)
                {
                    AudioManager.instance.PlaySE(SEType.Damage);       // スタンを食らった瞬間の音
                    AudioManager.instance.PlayLoopSE(SEType.StunLoop); // スタン中のループ音開始
                }
            }
            else if (!shouldPlayStunSE && _wasLocalStunned)
            {
                if (AudioManager.instance != null)
                {
                    AudioManager.instance.StopLoopSE(); // スタン解除でループ音停止
                }
            }
            _wasLocalStunned = shouldPlayStunSE;
        }

        if (animator == null) animator = GetComponentInChildren<Animator>();

        if (animator != null)
        {
            float animSpeed = 0f;

            // 自分の操作クライアントで現在移動キーが押されていない場合は即座に 0 にする
            bool isLocalMoving = true;
            if (HasInputAuthority)
            {
                isLocalMoving = KeyConfigManager.GetMoveVector().sqrMagnitude > 0.01f;
            }

            // ボールを持っていない時かつ移動入力中のみ速度を反映
            if (!IsHoldingBall && IsMovingInput && isLocalMoving)
            {
                Vector3 horizontalVel = new Vector3(CurrentVelocity.x, 0f, CurrentVelocity.z);
                animSpeed = horizontalVel.magnitude;

                if (animSpeed < 0.2f)
                {
                    animSpeed = 0f;
                }
            }

            animator.SetFloat(SpeedHash, animSpeed);

            var cc = GetComponent<CharacterController>();
            if (cc != null)
            {
                animator.SetBool(IsGroundedHash, cc.isGrounded);
            }

            animator.SetBool(IsStunnedHash, isStunned);
        }
    }

    private void UpdateTrajectory()
    {
        if (_trajectoryLine == null) return;

        if (MapGameManager.CanCharge &&
            IsHoldingBall &&
            KeyConfigManager.IsPressed(GameAction.AimLine))
        {
            _trajectoryLine.enabled = true;

            Vector3 startPos = holdPoint.position;

            // BasicSpawnerから実際の投擲方向を取得
            Vector3 throwDir = BasicSpawner.LocalAimDirection;

            if (throwDir.sqrMagnitude < 0.001f)
            {
                throwDir = transform.forward;
            }

            // 予測線用にY方向の角度を取り除く
            throwDir.y = 0f;

            // 水平方向に正規化
            if (throwDir.sqrMagnitude > 0.001f)
            {
                throwDir.Normalize();
            }
            else
            {
                throwDir = transform.forward;
            }

            // チャージ量に関係なく一定の長さ
            float predictionDistance = 12f;

            Vector3 endPos = startPos + throwDir * predictionDistance;

            _trajectoryLine.positionCount = 2;
            _trajectoryLine.SetPosition(0, startPos);
            _trajectoryLine.SetPosition(1, endPos);
        }
        else
        {
            _trajectoryLine.enabled = false;
        }
    }

    private void UpdateRocketAimCamera(bool isResultState)
    {
        if (_tpsCamera == null || _fpsCamera == null || fpsCameraTarget == null)
            return;

        bool isStunned = !StunTimer.ExpiredOrNotRunning(Runner);
        bool shouldUseFps = IsAimingRocket && !IsPinFinished && !isStunned && !CharacterSelectUI.IsAnyOpen && !isResultState;
        if (shouldUseFps == _isFpsCameraActive) return;
        _isFpsCameraActive = shouldUseFps;

        if (shouldUseFps)
        {
            if (_fpsPanTilt != null && Camera.main != null)
            {
                Vector3 euler = Camera.main.transform.eulerAngles;
                float yaw = euler.y > 180f ? euler.y - 360f : euler.y;
                float pitch = euler.x > 180f ? euler.x - 360f : euler.x;
                _fpsPanTilt.PanAxis.Value = yaw;
                _fpsPanTilt.TiltAxis.Value = Mathf.Clamp(
                    pitch,
                    _fpsPanTilt.TiltAxis.Range.x,
                    _fpsPanTilt.TiltAxis.Range.y
                );
            }

            _fpsCamera.Priority = fpsCameraPriority;
            SetLocalBodyVisible(false);
        }
        else
        {
            if (_tpsOrbital != null && _fpsPanTilt != null)
            {
                _tpsOrbital.HorizontalAxis.Value = _fpsPanTilt.PanAxis.Value;
                _tpsOrbital.VerticalAxis.Value = Mathf.Clamp(
                    _fpsPanTilt.TiltAxis.Value,
                    _tpsOrbital.VerticalAxis.Range.x,
                    _tpsOrbital.VerticalAxis.Range.y
                );
            }

            _fpsCamera.Priority = 0;
            SetLocalBodyVisible(true);
        }
    }

    private void ApplyPadCameraLook()
    {
        Vector2 padLook = KeyConfigManager.GetPadCameraLookInput();
        if (padLook.sqrMagnitude < 0.0001f) return;

        float deltaX = padLook.x * padCameraSpeedX * Time.deltaTime;
        float deltaY = padLook.y * padCameraSpeedY * Time.deltaTime;

        if (_isFpsCameraActive && _fpsPanTilt != null)
        {
            _fpsPanTilt.PanAxis.Value += deltaX;
            _fpsPanTilt.TiltAxis.Value = Mathf.Clamp(
                _fpsPanTilt.TiltAxis.Value - deltaY,
                _fpsPanTilt.TiltAxis.Range.x,
                _fpsPanTilt.TiltAxis.Range.y
            );
        }
        else if (_tpsOrbital != null)
        {
            _tpsOrbital.HorizontalAxis.Value += deltaX;
            _tpsOrbital.VerticalAxis.Value = Mathf.Clamp(
                _tpsOrbital.VerticalAxis.Value - deltaY,
                _tpsOrbital.VerticalAxis.Range.x,
                _tpsOrbital.VerticalAxis.Range.y
            );
        }
    }

    private void SetLocalBodyVisible(bool visible)
    {
        if (!visible)
        {
            _cachedShadowModes.Clear();
            var renderers = GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers)
            {
                if (r is not MeshRenderer && r is not SkinnedMeshRenderer)
                    continue;
                if (rocketLauncherObject != null && r.transform.IsChildOf(rocketLauncherObject.transform))
                    continue;
                if (shieldVisual != null && r.transform.IsChildOf(shieldVisual.transform))
                    continue;
                if (speedBoostVisual != null && r.transform.IsChildOf(speedBoostVisual.transform))
                    continue;

                _cachedShadowModes[r] = r.shadowCastingMode;
                r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            }
        }
        else
        {
            foreach (var kvp in _cachedShadowModes)
            {
                if (kvp.Key != null)
                {
                    kvp.Key.shadowCastingMode = kvp.Value;
                }
            }
            _cachedShadowModes.Clear();
        }
    }

    private void UpdateInteractVisuals()
    {
        bool canPickup = false;

        bool isCountdown = GameManager.Instance != null && GameManager.Instance.CurrentState == GameManager.GameState.Countdown;
        bool isStunned = !StunTimer.ExpiredOrNotRunning(Runner);

        if (!isCountdown && !isStunned && !IsPinFinished &&
            !IsHoldingBall &&
            MyBall != null &&
            PickupCooldown.ExpiredOrNotRunning(Runner))
        {
            if (Vector3.Distance(transform.position, MyBall.transform.position) <= pickupDistance)
            {
                canPickup = true;
            }
        }

        if (interactUI != null)
        {
            if (interactUI.activeSelf != canPickup)
            {
                interactUI.SetActive(canPickup);
            }
        }

        if (MyBall != null)
        {
            var ballVisual = MyBall.GetComponent<BowlingBallVisual>();

            if (ballVisual != null)
            {
                ballVisual.SetOutline(canPickup);
            }
        }

        // オーラ（シールド）エフェクトと3D音響SEの完全同期
        bool isShieldActive = !ShieldTimer.ExpiredOrNotRunning(Runner) && !IsPinFinished;
        if (shieldVisual != null)
        {
            if (shieldVisual.activeSelf != isShieldActive)
            {
                shieldVisual.SetActive(isShieldActive);
            }
        }
        UpdateShieldLoopSE(isShieldActive);

        if (speedBoostVisual != null)
        {
            bool isSpeedActive = !SpeedBoostTimer.ExpiredOrNotRunning(Runner);
            if (speedBoostVisual.activeSelf != isSpeedActive)
            {
                speedBoostVisual.SetActive(isSpeedActive);
            }
        }

        if (rocketLauncherObject != null)
        {
            if (rocketLauncherObject.activeSelf != IsAimingRocket)
            {
                rocketLauncherObject.SetActive(IsAimingRocket);
                if (IsAimingRocket)
                {
                    var renderers = rocketLauncherObject.GetComponentsInChildren<Renderer>(true);
                    foreach (var r in renderers) r.enabled = true;
                }
            }
        }

        if (crosshairUI != null)
        {
            bool shouldShowCrosshair = IsAimingRocket && HasInputAuthority && !IsPinFinished;
            if (crosshairUI.activeSelf != shouldShowCrosshair)
            {
                crosshairUI.SetActive(shouldShowCrosshair);
            }
        }
    }

    // オーラ表示中だけ3D音響でSEを鳴らし、エフェクトが消えた瞬間に即停止する
    private void UpdateShieldLoopSE(bool isActive)
    {
        if (isActive && shieldSE != null)
        {
            if (_shieldLoopAudioSource == null)
            {
                _shieldLoopAudioSource = gameObject.AddComponent<AudioSource>();
                _shieldLoopAudioSource.loop = true;
                _shieldLoopAudioSource.playOnAwake = false;
                _shieldLoopAudioSource.spatialBlend = 1.0f; // 3D空間音響
                _shieldLoopAudioSource.rolloffMode = AudioRolloffMode.Linear;
                _shieldLoopAudioSource.minDistance = 12f;
                _shieldLoopAudioSource.maxDistance = 60f;

                if (AudioManager.instance != null && AudioManager.instance.seAudioSource != null)
                {
                    _shieldLoopAudioSource.outputAudioMixerGroup = AudioManager.instance.seAudioSource.outputAudioMixerGroup;
                }
            }

            _shieldLoopAudioSource.spatialBlend = 1.0f;
            _shieldLoopAudioSource.rolloffMode = AudioRolloffMode.Linear;
            // 1倍を超える音量倍率を設定した際に減衰距離を広げて3Dでも遠くまで聞こえるようにする
            float boost = Mathf.Max(1f, shieldVolume);
            _shieldLoopAudioSource.minDistance = 12f * boost;
            _shieldLoopAudioSource.maxDistance = 60f * boost;
            _shieldLoopAudioSource.volume = Mathf.Clamp01(shieldVolume);

            if (!_shieldLoopAudioSource.isPlaying)
            {
                _shieldLoopAudioSource.clip = shieldSE;
                _shieldLoopAudioSource.Play();
            }
        }
        else
        {
            if (_shieldLoopAudioSource != null && _shieldLoopAudioSource.isPlaying)
            {
                _shieldLoopAudioSource.Stop();
            }
        }
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RpcUpdatePlayerName(string newName)
    {
        var data = PlayerData;
        data.PlayerRef = Object.InputAuthority;
        data.PlayerName = PlayerNameData.Sanitize(newName);
        PlayerData = data;
    }

    [Rpc(RpcSources.InputAuthority | RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_PlayJumpBootEffect(Vector3 footPosition)
    {
        if (jumpBootEffectPrefab != null)
        {
            Vector3 spawnPos = footPosition + Vector3.up * jumpBootEffectOffsetY;
            GameObject effect = Instantiate(jumpBootEffectPrefab, spawnPos, Quaternion.identity);
            Destroy(effect, 2.0f);
        }
    }

    [Rpc(RpcSources.InputAuthority | RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_PlayItemSE(int itemType)
    {
        // 地雷（itemType == 3）だけはプレイヤーの3D空間AudioSourceから鳴らす
        if (itemType == 3)
        {
            if (landminePlaceSE == null) return;

            if (itemAudioSource == null) itemAudioSource = GetComponent<AudioSource>();
            if (itemAudioSource != null && itemAudioSource.enabled)
            {
                itemAudioSource.spatialBlend = 1.0f; // 3D音響
                itemAudioSource.rolloffMode = AudioRolloffMode.Linear;
                itemAudioSource.minDistance = 10f;
                itemAudioSource.maxDistance = 50f;
                if (AudioManager.instance != null && AudioManager.instance.seAudioSource != null)
                {
                    itemAudioSource.outputAudioMixerGroup = AudioManager.instance.seAudioSource.outputAudioMixerGroup;
                }
                itemAudioSource.PlayOneShot(landminePlaceSE, landminePlaceVolume);
            }
            return;
        }

        AudioClip clipToPlay = null;
        float volumeScale = 1.0f;

        switch (itemType)
        {
            case 1:
                clipToPlay = speedBoostSE;
                volumeScale = speedBoostVolume;
                break;
            case 2:
                clipToPlay = rocketLauncherSE;
                volumeScale = rocketLauncherVolume;
                break;
            case 4:
                clipToPlay = jumpBootSE;
                volumeScale = jumpBootVolume;
                break;
            case 5:
                // オーラ（シールド）はUpdateShieldLoopSEで3Dループ再生するため単発再生しない
                return;
            case 6:
                clipToPlay = satelliteReadySE;
                volumeScale = satelliteReadyVolume;
                break;
        }

        if (clipToPlay == null) return;

        // 地雷・オーラ以外は2D音響（AudioManager）で再生
        if (AudioManager.instance != null && AudioManager.instance.seAudioSource != null)
        {
            AudioManager.instance.seAudioSource.PlayOneShot(clipToPlay, volumeScale);
            return;
        }

        // マップ単体起動時の予備
        if (itemAudioSource == null) itemAudioSource = GetComponent<AudioSource>();
        if (itemAudioSource != null && itemAudioSource.enabled)
        {
            itemAudioSource.PlayOneShot(clipToPlay, volumeScale);
        }
    }

    public void SendChatMessage(string message)
    {
        if (!Object.HasInputAuthority) return;
        if (string.IsNullOrWhiteSpace(message)) return;

        string trimmed = message.Trim();
        if (trimmed.Length > 100)
        {
            trimmed = trimmed.Substring(0, 100);
        }

        RpcSendChatToHost(trimmed);
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    private void RpcSendChatToHost(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;

        string senderName = PlayerData.PlayerName.ToString();
        if (string.IsNullOrWhiteSpace(senderName))
        {
            senderName = "Player";
        }

        string trimmed = message.Trim();
        if (trimmed.Length > 100)
        {
            trimmed = trimmed.Substring(0, 100);
        }

        RpcBroadcastChat(senderName, trimmed);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RpcBroadcastChat(string senderName, string message)
    {
        if (TextChatUI.Instance != null)
        {
            TextChatUI.Instance.AddMessage(senderName, message);
        }
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        if (HasInputAuthority)
        {
            GraphicsSettingsUI.OnFovChanged -= ApplyFov;

            if (_fpsInputController != null)
            {
                _fpsInputController.enabled = false;
            }
        }
        if (LocalPlayer == this) LocalPlayer = null;
        if (Local == this) Local = null;
        // スタン中に試合終了・退出してもループ音が残らないよう停止
        if (HasInputAuthority && _wasLocalStunned && AudioManager.instance != null)
        {
            AudioManager.instance.StopLoopSE();
            _wasLocalStunned = false;
        }

        // オーラSEも確実に停止
        if (_shieldLoopAudioSource != null && _shieldLoopAudioSource.isPlaying)
        {
            _shieldLoopAudioSource.Stop();
        }

        if (HasInputAuthority && _isFpsCameraActive)
        {
            if (_fpsCamera != null)
            {
                _fpsCamera.Priority = 0;
            }
            SetLocalBodyVisible(true);
            _isFpsCameraActive = false;
        }

        base.Despawned(runner, hasState);
        
        if (hasState && MyBall != null)
        {
            runner.Despawn(MyBall);
        }
    }
}