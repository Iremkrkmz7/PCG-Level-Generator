using UnityEngine;

/// <summary>
/// A key lying on the floor. Walking over it adds it to the inventory, and the door
/// with the same number opens from then on.
///
/// The collider must be "Is Trigger". The player has a kinematic Rigidbody; without it Unity
/// sends no OnTriggerEnter between two static colliders (see docs/SCENE-SETUP.tr.md).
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
