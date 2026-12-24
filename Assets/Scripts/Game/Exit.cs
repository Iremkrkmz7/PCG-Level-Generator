using UnityEngine;

/// <summary>Exit in the boss room. "Is Trigger" must be on in its Collider.</summary>
public class Exit : MonoBehaviour
{
    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
            LevelManager.Instance.ExitReached();
    }
}
