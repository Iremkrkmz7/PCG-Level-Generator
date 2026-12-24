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
    private GameObject model;      // DungeonDresser'ın taktığı kapı modeli

    void Awake()
    {
        obstacle = GetComponent<NavMeshObstacle>();
        if (visual == null && transform.childCount > 0) visual = transform.GetChild(0).gameObject;
        Apply(false);
    }

    /// <summary>Kapalıyken görünen ek gövde (tema modeli); kapı açılınca o da kaybolur.</summary>
    public void AddClosedVisual(GameObject closedModel)
    {
        model = closedModel;
        model.SetActive(!open);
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
        if (model != null) model.SetActive(!isOpen);

        // carving kapalıyken açık: NavMesh'i oyar, yol kesilir
        if (obstacle != null) obstacle.enabled = !isOpen;
    }
}
