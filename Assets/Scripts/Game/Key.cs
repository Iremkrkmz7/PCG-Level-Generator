using UnityEngine;

/// <summary>
/// Yerde duran geçiş anahtarı. Oyuncu üstünden geçince alınır ve envantere girer;
/// aynı numaralı kapı o andan itibaren açılır.
///
/// Collider "Is Trigger" olmalı. Oyuncuda kinematic Rigidbody var, yoksa Unity
/// iki static collider arasında OnTriggerEnter göndermez (bkz. docs/SAHNE-KURULUMU.md).
/// </summary>
public class Key : MonoBehaviour
{
    [Tooltip("Which door it opens. Filled in by DungeonBuilder from the spawn data.")]
    public int keyId;

    void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player")) return;
        if (LevelManager.Instance != null) LevelManager.Instance.CollectKey(keyId);
        Destroy(gameObject);
    }
}
