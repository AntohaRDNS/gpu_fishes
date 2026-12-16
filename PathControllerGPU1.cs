using System;
using System.Collections;
using System.Collections.Generic;
using Cysharp.Threading.Tasks.Triggers;
using PathCreation;
using TNRD.Utilities;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace PathGPU
{
    public class PathControllerGPU1 : MonoBehaviour
    {
        // -> FOLLOWER ------ move on spline
        // ---> OFFSET ------ wave on spline
        // ------> MAGNET --- grab fish


        enum States
        {
            Appeared,
            Initialized,
            Disabled
        }

        private States state = States.Appeared;  
        
        // SHADER ------------------------------------------------------------------------
        [Header("COMPUTE SHADER")] [Space] 
        public ComputeShader ComputeShader;
        
        private int kernelHandleReInitActivators;
        private int kernelHandleUpdateActivators;
        
        private int kernelHandleInitFollowers;
        private int kernelHandleReInitFollowers;
        private int kernelHandleUpdateFollowers;
        
        private int kernelHandleReInitMagnets;
        private int kernelHandleUpdateMagnets;

        private int groupSizeX;

        // PATH ------------------------------------------------------------------------
        private PathCreator pathCreator;
        private VertexPath path;

        private ComputeBuffer localPointsBuffer;
        private ComputeBuffer localNormalsBuffer;
        private ComputeBuffer localTangentsBuffer;
        private ComputeBuffer localTimesBuffer;

        private float pathLength;
        private int localPointsCount;
        private Vector3[] localPoints;
        private Vector3[] localNormals;
        private Vector3[] localTangents;
        private float[] localTimes;

        // FOLLOWER ------------------------------------------------------------------------
        [Header("FOLLOWER")] [Space] 
        public int followersCount = 50;
        public float followerSpeed = 1f;
        public float followerNoiseFrequency = 0.5f;
        public float followerNoiseAmplitude = 1f;

        struct ResultFollower
        {
            public Vector3 position;
            public Vector3 offsetPosition;
            public Vector4 rotation;
        }
                
        
        private ComputeBuffer followerTransformsBuffer;
        private ComputeBuffer followerInitDistancesBuffer;
        private ComputeBuffer followerCurrentDistancesBuffer;

        private ResultFollower[] resultFollowers;
        private Transform[] followerTransforms;// instances pos + rot

        // OFFSET -----------------------------------------------------------------------------
        private Transform[] offsetTransforms; // offset positions
        public float offsetNoiseFrequency = 0.5f;
        public float offsetNoiseAmplitude = 0.5f;

        // MAGNET -----------------------------------------------------------------------------
        private ComputeBuffer magnetInitPositionsBuffer;
        private ComputeBuffer magnetCurrentPositionsBuffer;
        private Transform[] magnetTransforms; // magnet pos + rot 
        private PathFollowerGPU1[] pathFollowersGPU1;
        private Vector3[] magnetPositions;
        private int updatedMagnetPositionProperty = Shader.PropertyToID("updatedMagnetPosition");
        
        // ACTIVATORS  ---------------------------------------------------------------------------
        [Header("COMMON")] [Space] //  
        public float activationSpeed = 0.0025f; // magnet move speed   &    followers start move speed  
        private ComputeBuffer activatorsBuffer;
        private double[] activators;
        
        private int updatedIndex = -1;
        private int updatedIndexProperty = Shader.PropertyToID("updatedIndex");
            
        // INSTANCES ------------------------------------------------------------------------
        [Header("INSTANCES")] [Space] 
        public GameObject[] instances;

        // CONST -----------------------------------------------------------------------------
        private const int sizeFloat = sizeof(float);
        private const int sizeDouble = sizeof(double);
        private const int sizeVector3 = sizeof(float) * 3;
        private const int sizeVector4 = sizeof(float) * 4;
        private const int sizeTransform = sizeVector3 + sizeVector3 + sizeVector4;

        private Queue<Transform> waitersQueue = new Queue<Transform>();


        public void Init()
        {
            // if (state != States.Appeared)
            //     return; 
            
            InitPath();

            InitFollowers();
            InitShader();

            DispatchShader(kernelHandleInitFollowers);
            GetDataFromShader();
            
            if (instances.Length > 0)
            {
                activationSpeed = 1f;
                GetDataFromShader();
                InitInistances();
            }

            state = States.Initialized;
        }


        public void ReInit()
        {
            InitPath();
            InitPathBuffers();
        }


        private void InitPathBuffers()
        {
            localPointsBuffer?.Release();
            localNormalsBuffer?.Release();
            localTangentsBuffer?.Release();
            localTimesBuffer?.Release();
        
            ComputeShader.SetFloat("pathLength", pathLength);
            ComputeShader.SetInt("localPointsCount", localPointsCount);
        
            localPointsBuffer = new ComputeBuffer(localPointsCount, sizeVector3);
            localPointsBuffer.SetData(localPoints);
            localNormalsBuffer = new ComputeBuffer(localPointsCount, sizeVector3);
            localNormalsBuffer.SetData(localNormals);
            localTangentsBuffer = new ComputeBuffer(localPointsCount, sizeVector3);
            localTangentsBuffer.SetData(localTangents);
            localTimesBuffer = new ComputeBuffer(localPointsCount, sizeFloat);
            localTimesBuffer.SetData(localTimes);
        
            foreach (var k in new[] { kernelHandleInitFollowers, kernelHandleUpdateFollowers })
            {
                ComputeShader.SetBuffer(k, "localPointsBuffer", localPointsBuffer);
                ComputeShader.SetBuffer(k, "localNormalsBuffer", localNormalsBuffer);
                ComputeShader.SetBuffer(k, "localTangentsBuffer", localTangentsBuffer);
                ComputeShader.SetBuffer(k, "localTimesBuffer", localTimesBuffer);
            }
        }


        bool isPathInited = false;
        

        private void InitPath()
        {
            pathCreator = GetComponentInChildren<PathCreator>();
            
            if(!isPathInited)
                pathCreator.pathUpdated += ReInit;

            path = pathCreator.path;
            pathLength = path.length;

            localPoints = path.localPoints;
            localPointsCount = path.localPoints.Length;
            localTimes = path.times;
            localTangents = path.localTangents;
            localNormals = path.localNormals;

            isPathInited = true;
        }


        private void InitFollowers()
        {
            //init arrays
            resultFollowers = new ResultFollower[followersCount];
            followerTransforms = new Transform[followersCount];
            pathFollowersGPU1 = new PathFollowerGPU1[followersCount];
            magnetTransforms = new Transform[followersCount];
            magnetPositions = new Vector3[followersCount];
            offsetTransforms = new Transform[followersCount];
            activators = new double[followersCount];
            
            //create follower
            for (int i = 0; i < followersCount; i++)
            {
                PathFollowerGPU1 follower = PathFollowerGPU1.ConstructFollower(i);
                follower.transform.parent = transform;
                pathFollowersGPU1[i] = follower;
                followerTransforms[i] = follower.transform;
                offsetTransforms[i] = follower.Offset;
                magnetTransforms[i] = follower.Magnet;
            }
        }


        private void InitShader()
        {
            ComputeShader = Instantiate(ComputeShader); // instance of CS for different GO

            kernelHandleReInitActivators = ComputeShader.FindKernel("ReInitActivators");
            kernelHandleUpdateActivators = ComputeShader.FindKernel("UpdateActivators");
            kernelHandleInitFollowers = ComputeShader.FindKernel("InitFollowers");
            kernelHandleReInitFollowers = ComputeShader.FindKernel("ReInitFollowers");
            kernelHandleUpdateFollowers = ComputeShader.FindKernel("UpdateFollowers");
            kernelHandleReInitMagnets = ComputeShader.FindKernel("ReInitMagnets");
            kernelHandleUpdateMagnets = ComputeShader.FindKernel("UpdateMagnets");

            ComputeShader.GetKernelThreadGroupSizes(kernelHandleInitFollowers, out uint threadGroupSizeX, out _, out _);
            groupSizeX = (int)((followersCount + threadGroupSizeX - 1) / threadGroupSizeX);

            ComputeShader.SetInt("followersCount", followersCount);
            ComputeShader.SetInt("activatorIndex", -1);
            
            ComputeShader.SetFloat("pathLength", pathLength);
            ComputeShader.SetInt("localPointsCount", localPointsCount);
            ComputeShader.SetFloat("followerSpeed", followerSpeed);
            ComputeShader.SetFloat("activationSpeed", activationSpeed);

            ComputeShader.SetFloat("followerNoiseFrequency", followerNoiseFrequency);
            ComputeShader.SetFloat("followerNoiseAmplitude", followerNoiseAmplitude);
            ComputeShader.SetFloat("offsetNoiseFrequency", offsetNoiseFrequency);
            ComputeShader.SetFloat("offsetNoiseAmplitude", offsetNoiseAmplitude);

            // PATH BUFFERS
            localPointsBuffer = new ComputeBuffer(localPointsCount, sizeVector3);
            localPointsBuffer.SetData(localPoints);
            ComputeShader.SetBuffer(kernelHandleInitFollowers, "localPointsBuffer", localPointsBuffer);
            ComputeShader.SetBuffer(kernelHandleUpdateFollowers, "localPointsBuffer", localPointsBuffer);

            localNormalsBuffer = new ComputeBuffer(localPointsCount, sizeVector3);
            localNormalsBuffer.SetData(localNormals);
            ComputeShader.SetBuffer(kernelHandleInitFollowers, "localNormalsBuffer", localNormalsBuffer);
            ComputeShader.SetBuffer(kernelHandleUpdateFollowers, "localNormalsBuffer", localNormalsBuffer);

            localTangentsBuffer = new ComputeBuffer(localPointsCount, sizeVector3);
            localTangentsBuffer.SetData(localTangents);
            ComputeShader.SetBuffer(kernelHandleInitFollowers, "localTangentsBuffer", localTangentsBuffer);
            ComputeShader.SetBuffer(kernelHandleUpdateFollowers, "localTangentsBuffer", localTangentsBuffer);

            localTimesBuffer = new ComputeBuffer(localPointsCount, sizeFloat);
            localTimesBuffer.SetData(localTimes);
            ComputeShader.SetBuffer(kernelHandleInitFollowers, "localTimesBuffer", localTimesBuffer);
            ComputeShader.SetBuffer(kernelHandleUpdateFollowers, "localTimesBuffer", localTimesBuffer);

            // FOLLOWER BUFFERS
            followerInitDistancesBuffer = new ComputeBuffer(followersCount, sizeFloat);
            ComputeShader.SetBuffer(kernelHandleInitFollowers, "followerInitDistancesBuffer", followerInitDistancesBuffer);
            ComputeShader.SetBuffer(kernelHandleReInitFollowers, "followerInitDistancesBuffer", followerInitDistancesBuffer);
            ComputeShader.SetBuffer(kernelHandleUpdateFollowers, "followerInitDistancesBuffer", followerInitDistancesBuffer);

            followerCurrentDistancesBuffer = new ComputeBuffer(followersCount, sizeFloat);
            ComputeShader.SetBuffer(kernelHandleInitFollowers, "followerCurrentDistancesBuffer", followerCurrentDistancesBuffer);
            ComputeShader.SetBuffer(kernelHandleReInitFollowers, "followerCurrentDistancesBuffer", followerCurrentDistancesBuffer);
            ComputeShader.SetBuffer(kernelHandleUpdateFollowers, "followerCurrentDistancesBuffer", followerCurrentDistancesBuffer);
            
            followerTransformsBuffer = new ComputeBuffer(followersCount, sizeTransform);
            ComputeShader.SetBuffer(kernelHandleInitFollowers, "followerTransformsBuffer", followerTransformsBuffer);
            ComputeShader.SetBuffer(kernelHandleUpdateFollowers, "followerTransformsBuffer", followerTransformsBuffer);

            // MAGNETS & ACTIVATORS BUFFERS - update every time when InitShader() is called
            magnetInitPositionsBuffer = new ComputeBuffer(followersCount, sizeVector3);
            magnetInitPositionsBuffer.SetData(magnetPositions);
            ComputeShader.SetBuffer(kernelHandleUpdateMagnets, "magnetInitPositionsBuffer", magnetInitPositionsBuffer);
            ComputeShader.SetBuffer(kernelHandleReInitMagnets, "magnetInitPositionsBuffer", magnetInitPositionsBuffer);
            
            magnetCurrentPositionsBuffer = new ComputeBuffer(followersCount, sizeVector3);
            magnetCurrentPositionsBuffer.SetData(magnetPositions);
            ComputeShader.SetBuffer(kernelHandleReInitMagnets, "magnetCurrentPositionsBuffer", magnetCurrentPositionsBuffer);
            ComputeShader.SetBuffer(kernelHandleUpdateMagnets, "magnetCurrentPositionsBuffer", magnetCurrentPositionsBuffer);
            
            activatorsBuffer = new ComputeBuffer(followersCount, sizeDouble);
            activatorsBuffer.SetData(activators);
            ComputeShader.SetBuffer(kernelHandleReInitActivators, "activatorsBuffer", activatorsBuffer);
            ComputeShader.SetBuffer(kernelHandleUpdateActivators, "activatorsBuffer", activatorsBuffer);
            ComputeShader.SetBuffer(kernelHandleUpdateFollowers, "activatorsBuffer", activatorsBuffer);
            ComputeShader.SetBuffer(kernelHandleUpdateMagnets, "activatorsBuffer", activatorsBuffer);
            
            ComputeShader.SetInt(updatedIndexProperty, updatedIndex);
            
            ComputeShader.SetBuffer(kernelHandleUpdateFollowers, "activatorsBuffer", activatorsBuffer);
            
            ComputeShader.SetBuffer(kernelHandleUpdateMagnets, "activatorsBuffer", activatorsBuffer);
        }

        
        private void InitInistances()
        {
            // create instances
            for (int i = 0; i < followersCount; i++)
            {
                Random.InitState(i);
                GameObject random_prefab = instances[Random.Range(0, instances.Length)].gameObject;
                GameObject instance = Instantiate(random_prefab, Vector3.zero, Quaternion.identity, transform);
                instance.transform.position = magnetTransforms[i].position;
                instance.transform.localRotation = Quaternion.identity;
                SetFreeMagnet(instance.transform);
            }
        }

        
        public void ForceUpdate()
        {

            if (state != States.Initialized)
                return;

            DoConveerStep();
            DispatchShader(kernelHandleUpdateActivators);
            DispatchShader(kernelHandleUpdateFollowers);
            DispatchShader(kernelHandleUpdateMagnets);
            GetDataFromShader();
        }


        private void DispatchShader(int kernelHandle = 0)
        {
            ComputeShader.Dispatch(kernelHandle, groupSizeX, 1, 1);
        }


        private void GetDataFromShader()
        {
            followerTransformsBuffer.GetData(resultFollowers);
            magnetCurrentPositionsBuffer.GetData(magnetPositions);
            
            for (int i = 0; i < followersCount; i++)
            {
                if (followerTransforms[i] != null)
                {
                    var d = resultFollowers[i];
                    followerTransforms[i].localPosition = d.position;
                    Quaternion rot = Quaternion.identity;
                    rot.x = d.rotation.x;
                    rot.y = d.rotation.y;
                    rot.z = d.rotation.z;
                    rot.w = d.rotation.w;
                    followerTransforms[i].localRotation = rot;
                    offsetTransforms[i].localPosition = d.offsetPosition; 
                }
                
                if (magnetTransforms[i] != null)
                {
                    magnetTransforms[i].localPosition = magnetPositions[i];
                }
            }
        }
        
   
        // SET FREE MAGNET ---------------------------------------------------------------------------------------------
        public void SetFreeMagnet(Transform _transform)
        {
            waitersQueue.Enqueue(_transform);
        }


        private void DoConveerStep()
        {
            if (waitersQueue.Count <= 0)
                return;
                
            if (!waitersQueue.TryDequeue(out Transform t))
                return;

            if (t == null)
                return;
                
            updatedIndex++;
            if (updatedIndex >= followersCount)
            {
                updatedIndex = 0;
            }

            ComputeShader.SetInt(updatedIndexProperty, updatedIndex);
            DispatchShader(kernelHandleReInitActivators);
            DispatchShader(kernelHandleReInitFollowers);

            pathFollowersGPU1[updatedIndex].CleanOldChild();
            magnetTransforms[updatedIndex].position = t.position;
            ComputeShader.SetVector(updatedMagnetPositionProperty, magnetTransforms[updatedIndex].localPosition);
            DispatchShader(kernelHandleReInitMagnets);
            
            pathFollowersGPU1[updatedIndex].AssignNewChild(t); // parenting after initialization
        }


        public void ReleaseBuffers()
        {
            state = States.Disabled;

            localPointsBuffer?.Release();
            localNormalsBuffer?.Release();
            localTangentsBuffer.Release();
            localTimesBuffer?.Release();
            followerTransformsBuffer?.Release();
            followerCurrentDistancesBuffer?.Release();
            followerInitDistancesBuffer?.Release();
            magnetInitPositionsBuffer?.Release();
            magnetCurrentPositionsBuffer?.Release();
            activatorsBuffer?.Release();
        }
    }
}