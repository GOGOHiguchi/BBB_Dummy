using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Cinemachine;

public class CameraZoomController : MonoBehaviour
{
    [Header("Zoom Settings")]
    [SerializeField] private float minRadius = 4f;
    [SerializeField] private float maxRadius = 12f;
    [SerializeField] private float padZoomSpeed = 6f;
    [SerializeField] private float zoomSensitivity = 0.01f;
    [SerializeField] private float zoomSmoothTime = 0.12f;

    private CinemachineOrbitalFollow orbitalFollow;
    private float targetRadius;
    private float zoomVelocity;

    private void Awake()
    {
        orbitalFollow = GetComponent<CinemachineOrbitalFollow>();
        if (orbitalFollow == null)
        {
            Debug.LogError("CinemachineOrbitalFollow が見つかりません。");
            enabled = false;
            return;
        }
        targetRadius = Mathf.Clamp(orbitalFollow.Radius, minRadius, maxRadius);
        orbitalFollow.Radius = targetRadius;
    }

    private void Update()
    {
        // 1. マウスホイールによるズーム
        if (Mouse.current != null && KeyConfigManager.IsPressed(GameAction.CameraZoomModifier))
        {
            float scroll = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                targetRadius -= scroll * zoomSensitivity;
            }
        }

        // 2. コントローラー同時押しによるズーム（L1+L2でイン / L1+L3でアウト）
        float padZoom = KeyConfigManager.GetPadZoomInput();
        if (Mathf.Abs(padZoom) > 0.01f)
        {
            targetRadius -= padZoom * padZoomSpeed * Time.deltaTime;
        }

        targetRadius = Mathf.Clamp(targetRadius, minRadius, maxRadius);
        orbitalFollow.Radius = Mathf.SmoothDamp(
            orbitalFollow.Radius, targetRadius, ref zoomVelocity, zoomSmoothTime);
    }
}
