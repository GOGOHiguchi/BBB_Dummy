using TMPro;
using UnityEngine;

public class PlayerOverheadNameUI : MonoBehaviour
{
    [Header("参照")]
    [SerializeField] private PlayerMovement playerMovement;
    [SerializeField] private GameObject namePlateRoot; // 頭上の World Space Canvas
    [SerializeField] private TMP_Text nameText;

    [Header("表示設定")]
    [SerializeField] private bool billboardToCamera = true;
    [SerializeField] private bool hideWhileNameEmpty = true;

    private Canvas _namePlateCanvas;
    private string _lastDisplayedName;
    private bool _isInitialized;
    private bool _isLocalPlayer;

    private void Awake()
    {
        if (playerMovement == null)
        {
            playerMovement = GetComponentInParent<PlayerMovement>();
        }

        if (namePlateRoot == null && nameText != null)
        {
            Canvas canvas = nameText.GetComponentInParent<Canvas>();
            namePlateRoot = canvas != null ? canvas.gameObject : nameText.gameObject;
        }

        if (namePlateRoot != null)
        {
            _namePlateCanvas = namePlateRoot.GetComponent<Canvas>();
        }

        // スポーン確定前に一瞬でも表示されないよう隠しておく
        SetVisible(false);
    }

    private void LateUpdate()
    {
        if (playerMovement == null || !playerMovement.IsPlayerSpawned || playerMovement.Object == null)
            return;

        if (!_isInitialized)
        {
            _isInitialized = true;

            // ホスト/クライアント問わず、自分視点で操作対象か（InputAuthority）で判定する
            _isLocalPlayer = playerMovement.Object.HasInputAuthority;

            if (_isLocalPlayer)
            {
                SetVisible(false);
                if (namePlateRoot != null && namePlateRoot != gameObject)
                {
                    namePlateRoot.SetActive(false);
                }
                enabled = false;
                return;
            }
        }

        if (_isLocalPlayer)
            return;

        string syncedName = playerMovement.PlayerData.PlayerName.ToString();
        bool hasName = !string.IsNullOrWhiteSpace(syncedName);

        if (hideWhileNameEmpty && !hasName)
        {
            SetVisible(false);
            return;
        }

        SetVisible(true);

        if (_lastDisplayedName != syncedName)
        {
            _lastDisplayedName = syncedName;
            if (nameText != null)
            {
                nameText.text = syncedName;
            }
        }

        if (billboardToCamera && namePlateRoot != null)
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                namePlateRoot.transform.rotation = cam.transform.rotation;
            }
        }
    }

    private void SetVisible(bool visible)
    {
        if (namePlateRoot == null)
            return;

        // このスクリプト自体が Canvas に付いている場合は Canvas.enabled で切り替え、LateUpdate 停止を防ぐ
        if (namePlateRoot == gameObject && _namePlateCanvas != null)
        {
            if (_namePlateCanvas.enabled != visible)
            {
                _namePlateCanvas.enabled = visible;
            }
            return;
        }

        if (namePlateRoot.activeSelf != visible)
        {
            namePlateRoot.SetActive(visible);
        }
    }
}