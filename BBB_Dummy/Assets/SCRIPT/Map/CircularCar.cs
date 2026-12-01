using UnityEngine;
using System.Collections.Generic;
using Fusion;

public class CircularCar : NetworkBehaviour
{
    [Header("回転中心設定")]
    [SerializeField] private Transform centerPoint;
    [SerializeField] private Vector3 centerOffset = new Vector3(-207.8f, 23.9f, 204.54f);

    [Header("周回設定")]
    [SerializeField] private float speed = 13f;
    [SerializeField] private bool clockwise = true;
    [SerializeField] private float radius = 25f;

    [Header("ノックバック設定（プレイヤー）")]
    [SerializeField] private float knockbackUpSpeed = 10f;
    [SerializeField] private float knockbackBackSpeed = 25f;
    [SerializeField] private float stunDuration = 2f;

    [Header("ノックバック設定（ボール専用）")]
    [SerializeField] private float ballKnockbackMultiplier = 2.0f;

    [Header("エフェクト設定")]
    [SerializeField] private GameObject hitEffectPrefab;
    [Tooltip("エフェクトを発生させないタグ（例: Mine, Aura など）")]
    [SerializeField] private List<string> ignoreEffectTags = new List<string> { "Mine", "Aura", "Invincible" };

    private Vector3 _center;
    private float _currentAngle;
    private bool _initialized;

    public override void Spawned()
    {
        InitializeOrbit();
    }

    private void Start()
    {
        // シーン配置オブジェクトでSpawnedより先にStartが呼ばれた場合の保険
        InitializeOrbit();
    }

    private void InitializeOrbit()
    {
        if (_initialized) return;
        _initialized = true;

        _center = centerPoint != null ? centerPoint.position : centerOffset;

        Vector3 offset = transform.position - _center;
        offset.y = 0;
        _currentAngle = Mathf.Atan2(offset.z, offset.x);

        if (radius <= 0.1f)
        {
            radius = offset.magnitude;
        }
    }

    public override void FixedUpdateNetwork()
    {
        // ホスト（StateAuthority）だけが車の位置を計算し、NetworkTransformで全員へ同期する
        if (!HasStateAuthority) return;

        // MapGameManager と GameManager のどちらの開始フラグでも動作するようにする
        bool isPlaying = MapGameManager.IsGameStarted ||
                         (GameManager.Instance != null && GameManager.Instance.CurrentState == GameManager.GameState.Playing);

        if (!isPlaying) return;

        if (!_initialized) InitializeOrbit();

        float direction = clockwise ? -1f : 1f;
        _currentAngle += direction * (speed / radius) * Runner.DeltaTime;

        Vector3 nextPosition = new Vector3(
            _center.x + Mathf.Cos(_currentAngle) * radius,
            transform.position.y,
            _center.z + Mathf.Sin(_currentAngle) * radius
        );

        Vector3 moveDirection = (nextPosition - transform.position).normalized;
        if (moveDirection != Vector3.zero)
        {
            transform.forward = moveDirection;
        }

        transform.position = nextPosition;
    }

    private void OnCollisionEnter(Collision collision)
    {
        ProcessHit(collision.gameObject, collision.contacts.Length > 0 ? collision.contacts[0].point : transform.position);
    }

    private void OnTriggerEnter(Collider other)
    {
        Vector3 hitPoint = transform.position;
        try
        {
            hitPoint = other.ClosestPoint(transform.position);
        }
        catch
        {
            hitPoint = other.transform.position;
        }

        ProcessHit(other.gameObject, hitPoint);
    }

    private void ProcessHit(GameObject hitObject, Vector3 hitPoint)
    {
        // 当たり判定と吹き飛ばしも StateAuthority に一本化
        if (!HasStateAuthority) return;

        // 1. 除外タグ判定
        foreach (string ignoreTag in ignoreEffectTags)
        {
            if (!string.IsNullOrEmpty(ignoreTag) && hitObject.CompareTag(ignoreTag))
            {
                return;
            }
        }

        // 2. プレイヤー判定
        PlayerMovement pm = hitObject.GetComponentInParent<PlayerMovement>();
        if (pm == null) pm = hitObject.GetComponent<PlayerMovement>();
        if (pm == null) pm = hitObject.GetComponentInChildren<PlayerMovement>();

        if (pm != null)
        {
            Vector3 knockbackForce = (transform.forward * knockbackBackSpeed) + (Vector3.up * knockbackUpSpeed);
            if (pm.ApplyKnockback(knockbackForce, stunDuration))
            {
                Rpc_SpawnHitEffect(pm.transform.position + Vector3.up * 1.0f);
            }
            return;
        }

        // 3. ボール判定
        if (hitObject.CompareTag("Ball") || hitObject.name.Contains("Ball"))
        {
            Rigidbody ballRb = hitObject.GetComponentInParent<Rigidbody>();
            if (ballRb == null) ballRb = hitObject.GetComponent<Rigidbody>();

            if (ballRb != null && ballRb.GetComponent<NetworkObject>()?.HasStateAuthority == true)
            {
                ballRb.linearVelocity = Vector3.zero;
                Vector3 ballKnockback = ((transform.forward * knockbackBackSpeed) + (Vector3.up * knockbackUpSpeed)) * ballKnockbackMultiplier;
                ballRb.AddForce(ballKnockback, ForceMode.Impulse);
                Rpc_SpawnHitEffect(hitPoint);
            }
            return;
        }

        // 4. その他の衝突
        Rpc_SpawnHitEffect(hitPoint);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void Rpc_SpawnHitEffect(Vector3 position)
    {
        if (hitEffectPrefab != null)
        {
            GameObject effect = Instantiate(hitEffectPrefab, position, Quaternion.identity);
            Destroy(effect, 2.0f);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 c = centerPoint != null ? centerPoint.position : centerOffset;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(c, radius);
    }
}