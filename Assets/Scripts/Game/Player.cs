using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Player : MonoBehaviour
{
    public UnityEngine.AI.NavMeshAgent agent;

    void Start()
    {
        agent = GetComponent<UnityEngine.AI.NavMeshAgent>();
    }
    void Update()
    {
      // Panele tıklamak karakteri yürütmesin: kaydırıcı çekilirken arkadaki zemine gidiyordu
      var ui = UnityEngine.EventSystems.EventSystem.current;
      bool onPanel = ui != null && ui.IsPointerOverGameObject();

      if(Input.GetMouseButtonDown(0) && !onPanel)
      {
        Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
        RaycastHit hit;

        if(Physics.Raycast(ray, out hit))
        {
            agent.SetDestination(hit.point);
        }
      }   
    }
}
