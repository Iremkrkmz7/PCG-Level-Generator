using UnityEngine;

/// <summary>Toplanabilir nesneyi yerinde döndürür ki uzaktan fark edilsin.</summary>
public class Spin : MonoBehaviour
{
    public float degreesPerSecond = 90f;

    void Update() { transform.Rotate(0f, degreesPerSecond * Time.deltaTime, 0f, Space.World); }
}
