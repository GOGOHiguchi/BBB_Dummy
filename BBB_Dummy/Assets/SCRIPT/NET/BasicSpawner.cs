using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Fusion;
using Fusion.Sockets;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

public class BasicSpawner : MonoBehaviour, INetworkRunnerCallbacks
{
    private bool _isReturningToTitle = false;
    [Header("プレイヤーのプレハブをここに設定")]
    [SerializeField] private NetworkPrefabRef _playerPrefab;

    [Header("複数のスポーンポイント（Transform）を設定")]
    [SerializeField] private List<Transform> _spawnPoints = new List<Transform>();

    private NetworkRunner _currentRunner;
    // 同じPlayerRefへのSpawn要求が重なった場合の再入防止。
    private readonly HashSet<PlayerRef> _playersSpawning = new HashSet<PlayerRef>();
    private int _spawnCount = 0;
    [SerializeField] private float _minimumSpawnDistance = 2.5f;

    public static Vector3 LocalAimDirection { get; private set; }
    = Vector3.forward;
    private void OnEnable()
    {
        CheckAndRegisterRunner();
    }
    private void Update()
    {
        CheckAndRegisterRunner();
    }

    private void CheckAndRegisterRunner()
    {
        NetworkRunner activeRunner = null;

        foreach (var instance in NetworkRunner.Instances)
        {
            if (instance != null && instance.IsRunning)
            {
                activeRunner = instance;
                break;
            }
        }

        if (activeRunner == _currentRunner)
            return;

        if (_currentRunner != null)
        {
            _currentRunner.RemoveCallbacks(this);
        }

        _currentRunner = activeRunner;

        if (_currentRunner == null)
            return;

        // Runnerへの登録箇所をここに一本化し、二重登録を防ぐ。
        _currentRunner.AddCallbacks(this);

        Debug.Log(
            $"BasicSpawner: Runner ({_currentRunner.gameObject.name}) にコールバックを登録しました。 " +
            $"(IsServer={_currentRunner.IsServer})"
        );

        // BasicSpawnerの有効化がOnPlayerJoinedより後になった場合も、
        // 既に参加しているプレイヤーを取りこぼさない。
        if (_currentRunner.IsServer)
        {
            foreach (var player in _currentRunner.ActivePlayers)
            {
                SpawnPlayer(_currentRunner, player);
            }
        }
    }

    private void OnDisable()
    {
        if (_currentRunner != null)
        {
            _currentRunner.RemoveCallbacks(this);
            _currentRunner = null;
        }
    }

    public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
    {
        Debug.Log(
            $"BasicSpawner: OnPlayerJoined " +
            $"Player={player}, " +
            $"IsRunning={runner.IsRunning}, " +
            $"IsServer={runner.IsServer}"
        );

        if (runner.IsServer)
        {
            if (GameManager.Instance != null)
                GameManager.Instance.RegisterSpawnExpected(player);
            SpawnPlayer(runner, player);
        }
    }

    public void OnSceneLoadDone(NetworkRunner runner)
    {
        LoadingUI.Instance?.NotifyFusionSceneLoadDone();
        Debug.Log($"BasicSpawner: OnSceneLoadDone IsRunning={runner.IsRunning}, IsServer={runner.IsServer}");

        if (runner.IsServer)
        {
            if (GameManager.Instance != null)
                GameManager.Instance.BeginSpawnTracking();

            foreach (var player in runner.ActivePlayers)
            {
                Debug.Log($"BasicSpawner: Spawn対象 = {player}");
                SpawnPlayer(runner, player);
            }

            if (GameManager.Instance != null)
                GameManager.Instance.InitializeHole();
        }
    }

    private void SpawnPlayer(NetworkRunner runner, PlayerRef player)
    {
        if (runner == null || !runner.IsRunning || !runner.IsServer)
            return;

        if (!_playerPrefab.IsValid)
        {
            Debug.LogError("BasicSpawner: Player Prefabが未設定または無効です。");
            return;
        }

        if (!player.IsValid)
        {
            Debug.LogWarning($"BasicSpawner: 無効なPlayerRefのSpawn要求を拒否しました。Player={player}");
            return;
        }

        if (runner.GetPlayerObject(player) != null)
        {
            Debug.Log($"BasicSpawner: Player {player} は既にPlayerObject登録済みです。Spawnをスキップします。");
            if (GameManager.Instance != null)
                GameManager.Instance.ReportPlayerSpawned(player);
            return;
        }

        if (!_playersSpawning.Add(player))
        {
            Debug.LogWarning($"BasicSpawner: Player {player} はSpawn処理中です。重複要求を拒否しました。");
            return;
        }

        try
        {
            Debug.Log($"BasicSpawner: Player {player} のSpawn処理を開始します。");

            Vector3 spawnPosition;
            Quaternion spawnRotation;

            if (_spawnPoints != null && _spawnPoints.Count > 0)
            {
                if (!TrySelectSpawnPoint(
                        runner,
                        player,
                        out Transform selectedPoint,
                        out int pointIndex,
                        out float nearestPlayerDistance))
                {
                    Debug.LogError("BasicSpawner: 有効なスポーンポイントがありません。各要素のTransform設定を確認してください。");
                    return;
                }

                spawnPosition = selectedPoint.position;
                spawnRotation = selectedPoint.rotation;

                if (nearestPlayerDistance < _minimumSpawnDistance)
                {
                    Debug.LogWarning(
                        $"BasicSpawner: 全スポーンポイントが使用中です。最も距離を確保できる " +
                        $"[{pointIndex}] ({selectedPoint.name}) を使用します。 " +
                        $"最寄りプレイヤーとの距離={nearestPlayerDistance:F2}"
                    );
                }
                else
                {
                    Debug.Log($"Player {player} はスポーンポイント[{pointIndex}] ({selectedPoint.name}) に配置されます。");
                }
            }
            else
            {
                Debug.LogWarning("BasicSpawner: スポーンポイントが設定されていません。");
                spawnPosition = new Vector3(0, 5, 0);
                spawnRotation = Quaternion.identity;
            }

            NetworkObject networkPlayerObject = runner.Spawn(
                _playerPrefab,
                spawnPosition,
                spawnRotation,
                player
            );

            if (networkPlayerObject == null)
            {
                Debug.LogError($"BasicSpawner: Player {player} のSpawnに失敗しました。");
                return;
            }

            runner.SetPlayerObject(player, networkPlayerObject);

            if (runner.GetPlayerObject(player) != networkPlayerObject)
            {
                Debug.LogError($"BasicSpawner: Player {player} のPlayerObject登録確認に失敗しました。");
                return;
            }

            _spawnCount++;
            if (GameManager.Instance != null)
                GameManager.Instance.ReportPlayerSpawned(player);
            Debug.Log($"BasicSpawner: Player {player} のSpawn・PlayerObject登録が完了しました。");
        }
        catch (Exception e)
        {
            Debug.LogError($"BasicSpawner: Player {player} のSpawn処理中に例外が発生しました。\n{e}");
        }
        finally
        {
            _playersSpawning.Remove(player);
        }
    }

    /// <summary>
    /// リスト上位から順に空いているスポーンポイントを選ぶ。
    /// 既存プレイヤーの現在位置も確認し、同じ地点への重複スポーンを避ける。
    /// </summary>
    private bool TrySelectSpawnPoint(
        NetworkRunner runner,
        PlayerRef joiningPlayer,
        out Transform selectedPoint,
        out int selectedIndex,
        out float nearestPlayerDistance)
    {
        selectedPoint = null;
        selectedIndex = -1;
        nearestPlayerDistance = -1f;

        if (_spawnPoints == null || _spawnPoints.Count == 0)
            return false;

        int startIndex = _spawnCount % _spawnPoints.Count;
        float bestDistance = float.NegativeInfinity;
        Transform bestPoint = null;
        int bestIndex = -1;

        for (int offset = 0; offset < _spawnPoints.Count; offset++)
        {
            int index = (startIndex + offset) % _spawnPoints.Count;
            Transform candidate = _spawnPoints[index];

            if (candidate == null)
                continue;

            float nearestDistance = float.PositiveInfinity;

            foreach (PlayerRef existingPlayer in runner.ActivePlayers)
            {
                if (existingPlayer == joiningPlayer)
                    continue;

                NetworkObject existingObject = runner.GetPlayerObject(existingPlayer);
                if (existingObject == null)
                    continue;

                float distance = Vector3.Distance(
                    candidate.position,
                    existingObject.transform.position
                );

                if (distance < nearestDistance)
                    nearestDistance = distance;
            }

            // 十分に離れた地点が見つかったら、リスト順を優先して採用する。
            if (nearestDistance >= _minimumSpawnDistance)
            {
                selectedPoint = candidate;
                selectedIndex = index;
                nearestPlayerDistance = nearestDistance;
                return true;
            }

            // 全地点が近い場合は、最も距離を確保できる地点を記録する。
            if (nearestDistance > bestDistance)
            {
                bestDistance = nearestDistance;
                bestPoint = candidate;
                bestIndex = index;
            }
        }

        if (bestPoint == null)
            return false;

        selectedPoint = bestPoint;
        selectedIndex = bestIndex;
        nearestPlayerDistance = bestDistance;
        return true;
    }

    public void OnPlayerLeft(NetworkRunner runner, PlayerRef player) 
    { 
        Debug.Log($"BasicSpawner: Player {player} が退出しました。");
        
        // ホスト（サーバー）側で退出したプレイヤーのオブジェクトを破棄する
        if (runner.IsServer)
        {
            if (GameManager.Instance != null)
                GameManager.Instance.RemovePlayerFromSpawnTracking(player);

            var playerObj = runner.GetPlayerObject(player);
            if (playerObj != null)
            {
                runner.Despawn(playerObj);
                // 参照もクリアしておく
                runner.SetPlayerObject(player, null);
            }
        }
    }
    
    public void OnInput(NetworkRunner runner, NetworkInput input)
    {
        var data = new NetworkInputData();
        Vector2 moveInput = Vector2.zero;

        if (TextChatUI.IsChatInputFocused)
        {
            input.Set(data);
            return;
        }

        bool blockGameplayInput = CharacterSelectUI.IsAnyOpen ||
                                MapIntroController.IsIntroPlaying ||
                                KeyConfigManager.IsRebinding||
                                LobbyMenuUI.IsAnyLobbyMenuOpen;

        if (!blockGameplayInput)
        {
            // キーボード(WASD等) と コントローラー(左スティック) の両方を統合取得
            moveInput = KeyConfigManager.GetMoveVector();
            bool forward = KeyConfigManager.IsPressed(GameAction.MoveForward);
            bool backward = KeyConfigManager.IsPressed(GameAction.MoveBackward);
            bool left = KeyConfigManager.IsPressed(GameAction.MoveLeft);
            bool right = KeyConfigManager.IsPressed(GameAction.MoveRight);

            if (left) moveInput.x -= 1f;
            if (right) moveInput.x += 1f;
            if (backward) moveInput.y -= 1f;
            if (forward) moveInput.y += 1f;

            data.isWPressed = forward;
            data.isAPressed = left;
            data.isDPressed = right;
            data.isJumpPressed = KeyConfigManager.IsPressed(GameAction.Jump);
            data.cancelThrow = KeyConfigManager.IsPressed(GameAction.CancelThrow);
            data.interact = !CharacterSelectInteractable.IsLocalPlayerInRange &&
                            KeyConfigManager.IsPressed(GameAction.Interact);
            data.isCharging = KeyConfigManager.IsPressed(GameAction.ChargeAndFire);
            data.isAiming = KeyConfigManager.IsPressed(GameAction.AimLine);
            data.useItem = KeyConfigManager.IsPressed(GameAction.ChargeAndFire);
            data.isFirePressed = KeyConfigManager.IsPressed(GameAction.ChargeAndFire);
        }

        if (PlayerMovement.Local != null)
            data.selectedSlot = PlayerMovement.Local.LocalSelectedSlot;

        Vector3 rawDirection = new Vector3(moveInput.x, 0f, moveInput.y).normalized;
        // スティックの傾き具合（歩き・走り）を活かす場合は ClampMagnitude、常に全速力なら .normalized のままでOK
        // Vector3 rawDirection = Vector3.ClampMagnitude(new Vector3(moveInput.x, 0f, moveInput.y), 1f);
        if (Camera.main != null)
        {
            Transform cam = Camera.main.transform;
            Vector3 forward = cam.forward;
            Vector3 right = cam.right;
            data.aimDirection = forward;
            forward.y = 0f;
            right.y = 0f;
            forward.Normalize();
            right.Normalize();

            if (rawDirection.sqrMagnitude > 0f)
                data.movementInput = (forward * rawDirection.z + right * rawDirection.x).normalized;
        }
        else
        {
            data.movementInput = rawDirection;
            data.aimDirection = Vector3.forward;
        }

        LocalAimDirection = data.aimDirection.normalized;
        input.Set(data);
    }
    
    // --- 残りの INetworkRunnerCallbacks 実装 ---
    public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
    public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason)
    {
        Debug.Log($"BasicSpawner: Runner終了。Reason={shutdownReason}");

        // ホスト自身はLobbyMenuUI側でタイトルへ戻す
        // クライアントはここでタイトルへ戻す
        if (runner == null || runner.IsServer)
            return;

        if (_isReturningToTitle)
            return;

        _isReturningToTitle = true;

        Debug.Log("BasicSpawner: サーバーとの接続終了を検知。タイトルへ戻ります。");

        Destroy(runner.gameObject);
        if (LoadingUI.Instance != null)
            LoadingUI.Instance.LoadSceneWithTransition("1_Title", "タイトルへ戻っています...");
        else
        SceneManager.LoadScene("1_Title");
    }
    public void OnConnectedToServer(NetworkRunner runner) { }
    public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason)
    {
        Debug.Log($"BasicSpawner: サーバーとの接続が切断されました。Reason={reason}");

        if (_isReturningToTitle)
            return;

        _isReturningToTitle = true;

        ReturnToTitleAfterDisconnectAsync(runner);
    }

    private async void ReturnToTitleAfterDisconnectAsync(NetworkRunner runner)
    {
        // Fusionの切断処理が進むのを1フレーム待つ
        await Task.Yield();

        try
        {
            if (runner != null)
            {
                if (!runner.IsShutdown)
                {
                    await runner.Shutdown(destroyGameObject: true);
                }
                else
                {
                    Destroy(runner.gameObject);
                }
            }
        }
        catch (Exception e)
        {
            Debug.LogError($"切断後のRunner終了処理でエラー: {e}");
        }

        Debug.Log("BasicSpawner: タイトル画面へ戻ります。");
        if (LoadingUI.Instance != null)
            LoadingUI.Instance.LoadSceneWithTransition("1_Title", "タイトルへ戻っています...");
        else
        SceneManager.LoadScene("1_Title");
    }

    public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
    public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason) { }
    public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList) { }
    public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
    public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }
    public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data) { }
    public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
    public void OnSceneLoadStart(NetworkRunner runner)
    {
        LoadingUI.Instance?.NotifyFusionSceneLoadStart();
    }
    public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
    public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
}