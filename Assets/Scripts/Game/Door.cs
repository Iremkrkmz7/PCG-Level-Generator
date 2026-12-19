using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Koridoru kesen kilitli kapı. Doğru anahtar toplanana kadar kapalı: görseli
/// durur ve <see cref="NavMeshObstacle"/> carve ile NavMesh'i oyar, yani oyuncu
/// gerçekten geçemez — sadece görsel bir engel değil.
///
/// Anahtar alınınca açılır: görsel kapanır, oyma kalkar, NavMesh yolu geri gelir.
/// </summary>
public class Door : MonoBehaviour
{
    [Tooltip("Bu kapıyı açan anahtarın numarası. DungeonBuilder dolduruyor.")]
    public int keyId;

    [Tooltip("Kapalıyken görünen gövde; boşsa ilk çocuk kullanılır")]
    public GameObject visual;

    private NavMeshObstacle obstacle;
    private bool open;

    void Awake()
    {
        obstacle = GetComponent<NavMeshObstacle>();
        if (visual == null && transform.childCount > 0) visual = transform.GetChild(0).gameObject;
        Apply(false);
    }

    void Update()
    {
        bool shouldOpen = LevelManager.Instance != null && LevelManager.Instance.HasKey(keyId);
        if (shouldOpen != open) Apply(shouldOpen);
    }

    void Apply(bool isOpen)
    {
        open = isOpen;
        if (visual != null) visual.SetActive(!isOpen);

        // carving kapalıyken açık: NavMesh'i oyar, yol kesilir
        if (obstacle != null) obstacle.enabled = !isOpen;
    }
}
