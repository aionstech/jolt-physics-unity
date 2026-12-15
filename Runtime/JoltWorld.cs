using System;
using System.Collections.Generic;
using UnityEngine;

namespace Jolt
{
    /// <summary>
    /// Owns the Jolt physics world and steps it every FixedUpdate. One per scene; created automatically
    /// by the first <see cref="JoltBody"/> if you don't add it yourself.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public class JoltWorld : MonoBehaviour
    {
        public static JoltWorld Instance { get; private set; }

        [Tooltip("Most bodies this world can hold. Fixed when the world starts.")]
        public int maxBodies = 10240;

        [Tooltip("Collision passes per step. Use 1 for a 1/60 s fixed timestep, one more for each extra 1/60 s.")]
        [Min(1)] public int collisionSteps = 1;

        [Tooltip("Use Physics.gravity from Project Settings instead of the value below.")]
        public bool useUnityGravity = true;
        public Vector3 gravity = new Vector3(0f, -9.81f, 0f);

        internal IntPtr Handle { get; private set; }
        readonly List<JoltBody> bodies = new List<JoltBody>();
        bool optimized;

        /// <summary>The scene's world, created on demand.</summary>
        public static JoltWorld Get()
        {
            if (Instance == null)
                new GameObject("Jolt World").AddComponent<JoltWorld>(); // Awake runs inside AddComponent
            return Instance;
        }

        // Keeps Instance correct when Enter Play Mode Options skip the domain reload
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("Only one JoltWorld can run at a time; disabling this one.", this);
                enabled = false;
                return;
            }
            Instance = this;
            Vector3 g = useUnityGravity ? Physics.gravity : gravity;
            Handle = JoltNative.ju_world_create((uint)Mathf.Max(1, maxBodies), g.x, g.y, g.z);
        }

        /// <summary>Rebuilds the broad phase. Call after spawning many bodies at once; never every frame.</summary>
        public void Optimize() => JoltNative.ju_world_optimize(Handle);

        public void SetGravity(Vector3 g)
        {
            gravity = g;
            useUnityGravity = false;
            JoltNative.ju_world_set_gravity(Handle, g.x, g.y, g.z);
        }

        internal void Register(JoltBody body) => bodies.Add(body);

        internal void Unregister(JoltBody body)
        {
            int i = bodies.IndexOf(body);
            if (i < 0) return;
            bodies[i] = bodies[bodies.Count - 1];
            bodies.RemoveAt(bodies.Count - 1);
        }

        void FixedUpdate()
        {
            if (Handle == IntPtr.Zero) return;
            if (!optimized)
            {
                Optimize(); // the scene's initial bodies arrive in one batch
                optimized = true;
            }

            float dt = Time.fixedDeltaTime;
            for (int i = 0; i < bodies.Count; i++)
                bodies[i].PushToJolt(dt);

            int error = JoltNative.ju_world_step(Handle, dt, collisionSteps);
            if (error != 0)
                Debug.LogWarning($"Jolt step error {error}: raise maxBodies on the JoltWorld (too many bodies, pairs or contacts).", this);

            for (int i = 0; i < bodies.Count; i++)
                bodies[i].PullFromJolt();
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            JoltNative.ju_world_destroy(Handle); // also destroys every body still in it
            Handle = IntPtr.Zero;
            bodies.Clear();
            Instance = null;
        }
    }
}
