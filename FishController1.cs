using System.Collections;
using System.Collections.Generic;
using A;
using UnityEngine;
using PathGPU;

namespace MissionUnderwater
{
    public class FishController1 : MonoBehaviour
    {
        public PathControllerGPU1 pathControllerGPU1;

        public IEnumerator Start()
        {
            yield return new WaitForSeconds(Helpers.ExtractNumber(name) * .25f);
            //yield return null;
            AssignMagnete();
        }
        
        public void Update()
        {
            if(Input.GetKeyDown(KeyCode.U))
                AssignMagnete();
        }
        
        [ContextMenu("ASSIGN MAGNETE")]
        public void AssignMagnete()
        {
            pathControllerGPU1.SetFreeMagnet(transform);
        }
    }
}
