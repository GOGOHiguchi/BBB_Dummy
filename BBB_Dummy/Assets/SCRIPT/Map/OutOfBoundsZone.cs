using UnityEngine;

[RequireComponent(typeof(Collider))]
public class OutOfBoundsZone : MonoBehaviour
{
    private void Reset()
    {
        GetComponent<Collider>().isTrigger = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        // 1. プレイヤー本人か、ボールの持ち主を取得する
        var targetPlayer = other.GetComponentInParent<PlayerMovement>();
        if (targetPlayer == null)
        {
            var ball = other.GetComponentInParent<BowlingBall>();
            if (ball != null)
            {
                targetPlayer = ball.OwnerPlayer;
            }
        }

        if (targetPlayer == null || !targetPlayer.HasStateAuthority) return;

        // 2. トーナメント進行中かつPlaying以外の状態なら無視
        var gm = GameManager.Instance;
        if (gm != null && gm.IsTournamentRunning &&
            gm.CurrentState != GameManager.GameState.Playing)
        {
            return;
        }

        // 3. コースアウト実行（プレイヤーとボール両方を復帰）
        targetPlayer.TriggerCourseOut();
    }

    private void OnDrawGizmos()
    {
        var col = GetComponent<BoxCollider>();
        if (col == null) return;

        Gizmos.color = new Color(1f, 0f, 0f, 0.25f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawCube(col.center, col.size);
    }
}