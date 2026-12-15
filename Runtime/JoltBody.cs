using System;
using UnityEngine;

namespace Jolt
{
    /// <summary>
    /// Simulates this GameObject with Jolt. The shape comes from the Box, Sphere, Capsule or Mesh collider
    /// on the same GameObject. Don't add a Unity Rigidbody as well.
    /// </summary>
    [DisallowMultipleComponent]
    public class JoltBody : MonoBehaviour
    {
        [Tooltip("Static never moves. Kinematic follows this Transform and pushes dynamic bodies. Dynamic is simulated.")]
        public JoltNative.Motion motion = JoltNative.Motion.Dynamic;

        [Tooltip("Mass in kg. 0 = from the shape's volume at 1000 kg/m³.")]
        [Min(0f)] public float mass = 0f;

        [Range(0f, 1f)] public float friction = 0.5f;
        [Range(0f, 1f)] public float restitution = 0f;

        [Tooltip("Continuous collision detection, so small fast bodies don't pass through thin walls. Costs more.")]
        public bool continuousCollision = false;

        /// <summary>Jolt's ID for this body, or JoltNative.InvalidBody when it isn't in the world.</summary>
        public uint BodyId { get; private set; } = JoltNative.InvalidBody;

        JoltWorld world;
        Collider unityCollider;

        bool Alive => BodyId != JoltNative.InvalidBody && world != null && world.Handle != IntPtr.Zero;

        void OnEnable()
        {
            unityCollider = GetComponent<Collider>();
            if (unityCollider == null)
            {
                Debug.LogError("JoltBody needs a Box, Sphere, Capsule or Mesh collider on the same GameObject for its shape.", this);
                return;
            }
            if (GetComponent<Rigidbody>() != null)
                Debug.LogWarning("Remove the Rigidbody: Unity's physics and Jolt would both move this object.", this);

            world = JoltWorld.Get();
            IntPtr shape = BuildShape(unityCollider, out JoltNative.Motion actualMotion);
            if (shape == IntPtr.Zero)
            {
                Debug.LogError($"Jolt could not build a shape from {unityCollider.GetType().Name}.", this);
                return;
            }

            Vector3 p = transform.position;
            Quaternion r = transform.rotation;
            BodyId = JoltNative.ju_body_create(world.Handle, shape, ref p, ref r, actualMotion, mass, friction, restitution, continuousCollision ? 1 : 0);
            JoltNative.ju_shape_release(shape); // the body keeps its own reference
            if (BodyId == JoltNative.InvalidBody)
            {
                Debug.LogError("Jolt refused the body: the world is full (raise JoltWorld.maxBodies).", this);
                return;
            }
            motion = actualMotion;
            world.Register(this);

            // Unity colliders that move every frame without a Rigidbody are costly for PhysX; Jolt owns these now.
            if (motion != JoltNative.Motion.Static)
                unityCollider.enabled = false;
        }

        void OnDisable()
        {
            if (Alive)
            {
                world.Unregister(this);
                JoltNative.ju_body_destroy(world.Handle, BodyId);
            }
            BodyId = JoltNative.InvalidBody;
            if (unityCollider != null)
                unityCollider.enabled = true;
        }

        internal void PushToJolt(float dt)
        {
            if (motion != JoltNative.Motion.Kinematic) return;
            Vector3 p = transform.position;
            Quaternion r = transform.rotation;
            JoltNative.ju_body_move_kinematic(world.Handle, BodyId, ref p, ref r, dt);
        }

        internal void PullFromJolt()
        {
            if (motion != JoltNative.Motion.Dynamic) return;
            JoltNative.ju_body_get_transform(world.Handle, BodyId, out Vector3 p, out Quaternion r);
            transform.SetPositionAndRotation(p, r);
        }

        public Vector3 Velocity
        {
            get { if (!Alive) return Vector3.zero; JoltNative.ju_body_get_velocity(world.Handle, BodyId, out Vector3 l, out _); return l; }
            set { if (!Alive) return; JoltNative.ju_body_get_velocity(world.Handle, BodyId, out _, out Vector3 a); JoltNative.ju_body_set_velocity(world.Handle, BodyId, ref value, ref a); }
        }

        public Vector3 AngularVelocity
        {
            get { if (!Alive) return Vector3.zero; JoltNative.ju_body_get_velocity(world.Handle, BodyId, out _, out Vector3 a); return a; }
            set { if (!Alive) return; JoltNative.ju_body_get_velocity(world.Handle, BodyId, out Vector3 l, out _); JoltNative.ju_body_set_velocity(world.Handle, BodyId, ref l, ref value); }
        }

        /// <summary>Force in newtons at the centre of mass, applied over the next step. Wakes the body.</summary>
        public void AddForce(Vector3 force) { if (Alive) JoltNative.ju_body_add_force(world.Handle, BodyId, ref force); }

        /// <summary>Instant change of momentum in N·s at the centre of mass. Wakes the body.</summary>
        public void AddImpulse(Vector3 impulse) { if (Alive) JoltNative.ju_body_add_impulse(world.Handle, BodyId, ref impulse); }

        /// <summary>Moves the body instantly, ignoring anything in the way.</summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
            if (Alive) JoltNative.ju_body_set_transform(world.Handle, BodyId, ref position, ref rotation);
        }

        IntPtr BuildShape(Collider c, out JoltNative.Motion actualMotion)
        {
            actualMotion = motion;
            Vector3 s = transform.lossyScale;
            s = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
            Vector3 center = Vector3.zero;
            Quaternion local = Quaternion.identity;
            IntPtr shape;

            switch (c)
            {
                case BoxCollider box:
                {
                    Vector3 half = Vector3.Scale(box.size, s) * 0.5f;
                    shape = JoltNative.ju_shape_box(Mathf.Abs(half.x), Mathf.Abs(half.y), Mathf.Abs(half.z));
                    center = Vector3.Scale(box.center, s);
                    break;
                }
                case SphereCollider sphere:
                    shape = JoltNative.ju_shape_sphere(sphere.radius * Mathf.Max(s.x, Mathf.Max(s.y, s.z)));
                    center = Vector3.Scale(sphere.center, s);
                    break;
                case CapsuleCollider capsule:
                {
                    int axis = capsule.direction; // 0 = X, 1 = Y, 2 = Z; Jolt capsules run along Y
                    float radius = capsule.radius * Mathf.Max(s[(axis + 1) % 3], s[(axis + 2) % 3]);
                    float halfHeight = Mathf.Max(0.001f, capsule.height * s[axis] * 0.5f - radius);
                    shape = JoltNative.ju_shape_capsule(halfHeight, radius);
                    center = Vector3.Scale(capsule.center, s);
                    if (axis == 0) local = Quaternion.FromToRotation(Vector3.up, Vector3.right);
                    if (axis == 2) local = Quaternion.FromToRotation(Vector3.up, Vector3.forward);
                    break;
                }
                case MeshCollider meshCollider when meshCollider.sharedMesh != null:
                {
                    Mesh mesh = meshCollider.sharedMesh;
                    if (!mesh.isReadable)
                    {
                        Debug.LogError($"Turn on Read/Write in the import settings of mesh '{mesh.name}' so Jolt can read it.", this);
                        return IntPtr.Zero;
                    }
                    Vector3[] v = mesh.vertices;
                    for (int i = 0; i < v.Length; i++) v[i] = Vector3.Scale(v[i], s);
                    if (meshCollider.convex)
                        shape = JoltNative.ju_shape_convex_hull(v, v.Length);
                    else
                    {
                        int[] t = mesh.triangles;
                        shape = JoltNative.ju_shape_mesh(v, v.Length, t, t.Length);
                        if (actualMotion == JoltNative.Motion.Dynamic)
                        {
                            Debug.LogWarning("Non-convex mesh colliders can't be dynamic in Jolt; using Static. Tick Convex to simulate it.", this);
                            actualMotion = JoltNative.Motion.Static;
                        }
                    }
                    break;
                }
                default:
                    return IntPtr.Zero;
            }

            if (shape == IntPtr.Zero || (center == Vector3.zero && local == Quaternion.identity))
                return shape;
            IntPtr offset = JoltNative.ju_shape_offset(shape, ref center, ref local);
            JoltNative.ju_shape_release(shape);
            return offset;
        }
    }
}
