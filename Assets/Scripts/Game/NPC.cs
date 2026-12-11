using UnityEngine;
using UnityEngine.AI;

public enum NPCState { Idle, Chase, Attack }

/// <summary>Mevcut FSM; yalnızca hata düzeltmeleri yapıldı (bkz. DEĞİŞTİ yorumları).</summary>
public class NPC : MonoBehaviour
{
    public NPCState currentState = NPCState.Idle;

    public NavMeshAgent agent;
    public Transform player;
    public GameObject gameOverText;

    public float detectionRange = 6f;
    // DEĞİŞTİ: 0.5 iki NavMeshAgent yarıçapı (0.5+0.5) yüzünden pratikte hiç tetiklenmiyordu
    public float attackRange = 1.2f;

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        // DEĞİŞTİ: prefab yanlış kurulduysa her frame NullReference yerine tek net hata
        if (agent == null)
        {
            Debug.LogError("[PCG] NPC prefab'ında NavMeshAgent bileşeni yok.", this);
            enabled = false;
            return;
        }
        var p = GameObject.FindGameObjectWithTag("Player");
        if (p != null) player = p.transform;
        // DEĞİŞTİ: null kontrolü
        if (gameOverText != null) gameOverText.SetActive(false);
        agent.isStopped = true;
    }

    void Update()
    {
        if (player == null) return;
        float distance = Vector3.Distance(transform.position, player.position);
        NPCState next = EvaluateState(distance);
        if (next != currentState) TransitionTo(next);
        ExecuteState();
    }

    NPCState EvaluateState(float distance)
    {
        if (distance <= attackRange) return NPCState.Attack;
        if (distance <= detectionRange) return NPCState.Chase;
        return NPCState.Idle;
    }

    void TransitionTo(NPCState newState)
    {
        currentState = newState;
        switch (newState)
        {
            case NPCState.Idle:
                agent.isStopped = true;
                break;
            case NPCState.Chase:
                agent.isStopped = false;
                break;
            case NPCState.Attack:
                agent.isStopped = true;
                // GEÇİCİ teşhis: oyuncu neden hemen ölüyor (çözülünce silinecek)
                Debug.Log("[PCG] Game Over: " + name + " @ " + transform.position.ToString("F1") +
                          ", oyuncu @ " + player.position.ToString("F1") +
                          ", mesafe=" + Vector3.Distance(transform.position, player.position).ToString("F2") +
                          ", menzil=" + detectionRange.ToString("F1") +
                          ", Play'den beri " + Time.timeSinceLevelLoad.ToString("F1") + " sn", this);
                if (gameOverText != null) gameOverText.SetActive(true);
                Time.timeScale = 0f;
                break;
        }
    }

    void ExecuteState()
    {
        if (currentState == NPCState.Chase)
            agent.SetDestination(player.position);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectionRange);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, attackRange);
    }
}
