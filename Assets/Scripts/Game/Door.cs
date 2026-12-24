using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Locked door across a corridor. Closed until the right key is picked up: its visual
/// stays and <see cref="NavMeshObstacle"/> carves the NavMesh, so the player really
/// cannot get through. It is not just a visual barrier.
///
/// Opens when the key is taken: the visual goes, carving stops, the NavMesh path returns.
/// </summary>
public class Door : MonoBehaviour
{
    [Tooltip("Number of the key that opens this door. Filled in by DungeonBuilder.")]
    public int keyId;

    [Tooltip("Body shown while closed; the first child is used if empty")]
    public GameObject visual;

    private NavMeshObstacle obstacle;
    private bool open;
    private GameObject model;      // door model attached by DungeonDresser

    void Awake()
    {
        obstacle = GetComponent<NavMeshObstacle>();
        if (visual == null && transform.childCount > 0) visual = transform.GetChild(0).gameObject;
        Apply(false);
    }

    /// <summary>Extra body shown while closed (theme model); it disappears too when the door opens.</summary>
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

        // carving is on while closed: it cuts the NavMesh and blocks the way
        if (obstacle != null) obstacle.enabled = !isOpen;
    }
}
