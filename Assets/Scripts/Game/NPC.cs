using UnityEngine;
using UnityEngine.AI;

public enum NPCState { Idle, Chase, Attack, Returning }

/// <summary>Enemy state machine: idle, chase, attack. It guards its own room.</summary>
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
    // 0.5 almost never triggered, because of the radii of the two NavMeshAgents (0.5+0.5)
    public float attackRange = 1.2f;

    [Tooltip("Kills after this many seconds within touch range, not instantly")]
    public float attackDelay = 0.9f;

    private float inRangeFor;

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        // If the prefab is set up wrong: one clear error instead of a NullReference every frame
        if (agent == null)
        {
            Debug.LogError("[PCG] The NPC prefab has no NavMeshAgent component.", this);
            enabled = false;
            return;
        }
        var p = GameObject.FindGameObjectWithTag("Player");
        if (p != null) player = p.transform;
        // null check
        if (gameOverText != null) gameOverText.SetActive(false);
        agent.isStopped = true;
        if (home == Vector3.zero) home = transform.position;
    }

    /// <summary>
    /// Makes the enemy guard its own room. Placement was already per room (each has a
    /// budget based on its depth), but the FSM did not know that: it chased a player who
    /// came into range to the far end of the map and stayed there, so enemies
    /// piled up on the player over time.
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

        // A timer instead of killing on contact, to give the player a moment to escape.
        // It resets when the player leaves the range, so running away really helps.
        if (distance <= attackRange) inRangeFor += Time.deltaTime;
        else inRangeFor = 0f;
        NPCState next = EvaluateState(distance);
        if (next != currentState) TransitionTo(next);
        ExecuteState();
    }

    NPCState EvaluateState(float distance)
    {
        // Contact always catches: you also die if you walk into it on its way home
        if (distance <= attackRange && inRangeFor >= attackDelay) return NPCState.Attack;

        if (distance <= detectionRange && PlayerInGuardArea()) return NPCState.Chase;

        // When not chasing, go back to the guard post instead of standing still
        if (Vector3.SqrMagnitude(transform.position - home) > 0.09f) return NPCState.Returning;

        return NPCState.Idle;
    }

    /// <summary>Is the player in the area this enemy is responsible for (room + padding)?</summary>
    bool PlayerInGuardArea()
    {
        if (!guardsRoom) return true;          // with no area set, behave as before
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
                agent.ResetPath();            // drop the old target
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
