using UnityEngine;
using UnityEngine.AI;

public enum NPCState { Idle, Chase, Attack, Returning }

/// <summary>Mevcut FSM; yalnızca hata düzeltmeleri yapıldı (bkz. DEĞİŞTİ yorumları).</summary>
public class NPC : MonoBehaviour
{
    public NPCState currentState = NPCState.Idle;

    public NavMeshAgent agent;
    public Transform player;
    public GameObject gameOverText;

    public float detectionRange = 6f;

    [Header("Guarding")]
    [Tooltip("Where the enemy spawned; it returns here when the player leaves the room")]
    public Vector3 home;
    [Tooltip("Does not chase while the player is outside this rectangle (world XZ)")]
    public Vector2 guardMin, guardMax;
    [Tooltip("If off, the old behaviour: chases the player everywhere")]
    public bool guardsRoom;
    // DEĞİŞTİ: 0.5 iki NavMeshAgent yarıçapı (0.5+0.5) yüzünden pratikte hiç tetiklenmiyordu
    public float attackRange = 1.2f;

    [Tooltip("Kills after this many seconds within touch range, not instantly")]
    public float attackDelay = 0.9f;

    private float inRangeFor;

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        // DEĞİŞTİ: prefab yanlış kurulduysa her frame NullReference yerine tek net hata
        if (agent == null)
        {
            Debug.LogError("[PCG] The NPC prefab has no NavMeshAgent component.", this);
            enabled = false;
            return;
        }
        var p = GameObject.FindGameObjectWithTag("Player");
        if (p != null) player = p.transform;
        // DEĞİŞTİ: null kontrolü
        if (gameOverText != null) gameOverText.SetActive(false);
        agent.isStopped = true;
        if (home == Vector3.zero) home = transform.position;
    }

    /// <summary>
    /// Düşmanı kendi odasının bekçisi yapar. Yerleştirme zaten oda bazlı
    /// (her odanın derinliğine göre bütçesi var) ama FSM bunu bilmiyordu:
    /// menzile giren oyuncuyu haritanın öbür ucuna kadar kovalayıp orada
    /// kalıyordu, düşmanlar zamanla oyuncunun üstünde birikiyordu.
    /// </summary>
    public void SetGuardArea(Vector3 spawn, Vector2 min, Vector2 max, float margin)
    {
        home = spawn;
        guardMin = new Vector2(min.x - margin, min.y - margin);
        guardMax = new Vector2(max.x + margin, max.y + margin);
        guardsRoom = true;
    }

    void Update()
    {
        if (player == null) return;
        float distance = Vector3.Distance(transform.position, player.position);

        // Temas aninda oldurmek yerine sayac: oyuncunun kacacak penceresi olsun.
        // Menzilden cikinca sayac sifirlanir, yani kacmak gercekten ise yarar.
        if (distance <= attackRange) inRangeFor += Time.deltaTime;
        else inRangeFor = 0f;
        NPCState next = EvaluateState(distance);
        if (next != currentState) TransitionTo(next);
        ExecuteState();
    }

    NPCState EvaluateState(float distance)
    {
        // Temas her durumda yakalar: eve dönerken üstüne gelirsen de ölürsün
        if (distance <= attackRange && inRangeFor >= attackDelay) return NPCState.Attack;

        if (distance <= detectionRange && PlayerInGuardArea()) return NPCState.Chase;

        // Kovalamıyorsa yerinde kalmasın, nöbet yerine dönsün
        if (Vector3.SqrMagnitude(transform.position - home) > 0.09f) return NPCState.Returning;

        return NPCState.Idle;
    }

    /// <summary>Oyuncu bu düşmanın sorumlu olduğu alanda mı (oda + pay).</summary>
    bool PlayerInGuardArea()
    {
        if (!guardsRoom) return true;          // alan tanımlı değilse eski davranış
        Vector3 p = player.position;
        return p.x >= guardMin.x && p.x <= guardMax.x
            && p.z >= guardMin.y && p.z <= guardMax.y;
    }

    void TransitionTo(NPCState newState)
    {
        currentState = newState;
        switch (newState)
        {
            case NPCState.Idle:
                agent.isStopped = true;
                agent.ResetPath();            // eski hedef kalmasın
                break;
            case NPCState.Chase:
                agent.isStopped = false;
                break;
            case NPCState.Returning:
                agent.isStopped = false;
                break;
            case NPCState.Attack:
                agent.isStopped = true;
                if (gameOverText != null) gameOverText.SetActive(true);
                Time.timeScale = 0f;
                break;
        }
    }

    void ExecuteState()
    {
        if (currentState == NPCState.Chase) agent.SetDestination(player.position);
        else if (currentState == NPCState.Returning) agent.SetDestination(home);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectionRange);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, attackRange);

        if (!guardsRoom) return;
        Gizmos.color = Color.cyan;
        Vector3 c = new Vector3((guardMin.x + guardMax.x) * 0.5f, home.y, (guardMin.y + guardMax.y) * 0.5f);
        Gizmos.DrawWireCube(c, new Vector3(guardMax.x - guardMin.x, 0.1f, guardMax.y - guardMin.y));
    }
}
