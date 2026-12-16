using System;
using System.Collections.Generic;
using UnityEngine;
using HC.GameComponents.Base;

namespace PathGPU
{
    [DefaultExecutionOrder(1)]
    public class MasterControllerGPU1 : MonoBehaviour
    {
        [HCFunction(nameof(CollectPathControllers))]
        public HCFunction SetStageSubscriber = new HCFunction();

        public List<PathControllerGPU1> pathControllers = new List<PathControllerGPU1>();

        
        void Awake()
        {
            if(pathControllers.Count == 0)
                CollectPathControllers(null);
            
            foreach (var p in pathControllers)
            {
                p.Init();
            }
        }
        
        
        void Update()
        {
            foreach (var p in pathControllers)
            {
                p.ForceUpdate();
            }
        }
        

        // private void OnDisable()
        // {
        //     foreach (var p in pathControllers)
        //     {
        //         p.ReleaseBuffers();
        //     }
        // }
        
        
        // private void OnDestroy()
        // {
        //     foreach (var p in pathControllers)
        //     {
        //         p.ReleaseBuffers();
        //     }
        // }
        

        [ActionFunction]
        public void CollectPathControllers(EventParams param)
        {
            pathControllers.Clear();
            pathControllers.AddRange(GetComponentsInChildren<PathControllerGPU1>(true));
        }
    }
}