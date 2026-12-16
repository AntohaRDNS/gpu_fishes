using System.Security.Cryptography;
using GameAnalyticsSDK.Setup;
using TNRD.Utilities;
using UnityEngine;
using System.Collections;
using System.Collections.Generic;


namespace PathGPU
{
    public class PathFollowerGPU1 : MonoBehaviour
    {
        public Transform Offset;
        public Transform Magnet;
        

        public static PathFollowerGPU1 ConstructFollower(int index = 0)
        {
            PathFollowerGPU1 follower = new GameObject($"follower_{index}").AddComponent<PathFollowerGPU1>();

            GameObject offset = new GameObject($"offset_{index}");
            offset.transform.parent = follower.transform;
            offset.transform.localPosition = Vector3.zero;
            offset.transform.localRotation = Quaternion.identity;
            offset.transform.localScale = Vector3.one;

            GameObject magnet = new GameObject($"magnet_{index}");
            magnet.transform.parent = offset.transform;
            magnet.transform.localPosition = Vector3.zero;
            magnet.transform.localRotation = Quaternion.identity;
            magnet.transform.localScale = Vector3.one;

            follower.Offset = offset.transform;
            follower.Magnet = magnet.transform;
            
            return follower;
        }

        
        public void Start()
        {
            #if UNITY_EDITOR
                gameObject.SetIcon(LabelIcon.Green);
                Magnet.gameObject.SetIcon(LabelIcon.Purple);
            #endif
        }


        public void CleanOldChild()
        {
            // old child
            if (Magnet.childCount > 0)
            {
                GameObject oldChild = Magnet.GetChild(0).gameObject;
                Destroy(oldChild);
            }
        }
        
        
        public void AssignNewChild(Transform newChild)
        {
            if(newChild == null || Magnet == null)
                return;
            
            // new child 
            #if UNITY_EDITOR
                newChild.gameObject.SetIcon(LabelIcon.Yellow);
            #endif

            Vector3 oldLossyScale = newChild.lossyScale; // bubble random scale + fish scale 
            
            newChild.parent = Magnet;
            newChild.localPosition = Vector3.zero;
            // newChild.localRotation = Quaternion.identity;
            newChild.localScale = oldLossyScale;

            if(gameObject.activeInHierarchy)
                StartCoroutine(RotateChild(newChild));
        }


        public IEnumerator RotateChild(Transform _newChild)
        {
            Quaternion initRotation = _newChild.localRotation;
            float initPositionMagnitude = Magnet.localPosition.magnitude;

            while(Magnet.localPosition.magnitude/initPositionMagnitude >= 0.0001f)
            {
                float factor = Magnet.localPosition.magnitude/initPositionMagnitude;
                print(factor);

                if(_newChild)
                {
                    _newChild.localRotation = Quaternion.Lerp(Quaternion.identity, initRotation, factor); // factor decrease 1-:-0 !!
                }
                else
                {
                    yield break;
                }
                yield return new WaitForSeconds(0.02f);
            }
        }
    }
}