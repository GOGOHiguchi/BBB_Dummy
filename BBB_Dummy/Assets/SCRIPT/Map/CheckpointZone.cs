using UnityEngine;

[RequireComponent(typeof(Collider))]
public class CheckpointZone : MonoBehaviour
{
    [Tooltip("コース順に 0, 1, 2... と連番を設定")]
    [SerializeField] private int checkpointIndex = 0;

    [Tooltip("未設定の場合はこのオブジェクト自身の位置・向きを使用")]
    [SerializeField] private Transform respawnPoint;

    private void Reset()
    {
        GetComponent<Collider>().isTrigger = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        var player = other.GetComponentInParent<PlayerMovement>();
        if (player == null || !player.HasStateAuthority) return;

        Transform target = respawnPoint != null ? respawnPoint : transform;
        player.TrySetCheckpoint(checkpointIndex, target.position, target.rotation);
    }

    private void OnDrawGizmos()
    {
        Transform target = respawnPoint != null ? respawnPoint : transform;
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(target.position, 0.5f);
        Gizmos.DrawRay(target.position, target.forward * 2f);
    }
}