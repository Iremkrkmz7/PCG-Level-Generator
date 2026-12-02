using UnityEngine;

/// <summary>Boss odasındaki çıkış. Collider'da "Is Trigger" açık olmalı.</summary>
public class Exit : MonoBehaviour
{
    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
            LevelManager.Instance.ExitReached();
    }
}
