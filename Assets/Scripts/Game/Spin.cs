using UnityEngine;

/// <summary>Spins a collectible in place so it is noticed from a distance.</summary>
public class Spin : MonoBehaviour
{
    public float degreesPerSecond = 90f;

    void Update() { transform.Rotate(0f, degreesPerSecond * Time.deltaTime, 0f, Space.World); }
}
