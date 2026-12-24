using UnityEngine;

public class Coin : MonoBehaviour
{
    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            LevelManager.Instance.CoinCollected();   // used to be LevelGenerator.Instance
            Destroy(gameObject);
        }
    }
}
