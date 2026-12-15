using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Jolt
{
    /// <summary>Raw calls into JoltUnity.dll. Most code should use <see cref="JoltWorld"/> and <see cref="JoltBody"/>.</summary>
    /// <remarks>Vector3 and Quaternion are passed as raw floats: Jolt's quaternion order (x, y, z, w) matches Unity's.</remarks>
    public static class JoltNative
    {
        const string Dll = "JoltUnity";
        const CallingConvention Cdecl = CallingConvention.Cdecl;

        public const uint InvalidBody = 0xFFFFFFFF;

        public enum Motion { Static = 0, Kinematic = 1, Dynamic = 2 }

        [DllImport(Dll, CallingConvention = Cdecl)] public static extern IntPtr ju_world_create(uint maxBodies, float gx, float gy, float gz);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern void ju_world_destroy(IntPtr world);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern void ju_world_set_gravity(IntPtr world, float gx, float gy, float gz);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern void ju_world_optimize(IntPtr world);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern int ju_world_step(IntPtr world, float dt, int collisionSteps);

        [DllImport(Dll, CallingConvention = Cdecl)] public static extern IntPtr ju_shape_box(float hx, float hy, float hz);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern IntPtr ju_shape_sphere(float radius);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern IntPtr ju_shape_capsule(float halfHeight, float radius);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern IntPtr ju_shape_convex_hull(Vector3[] vertices, int vertexCount);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern IntPtr ju_shape_mesh(Vector3[] vertices, int vertexCount, int[] indices, int indexCount);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern IntPtr ju_shape_offset(IntPtr shape, ref Vector3 position, ref Quaternion rotation);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern void ju_shape_release(IntPtr shape);

        [DllImport(Dll, CallingConvention = Cdecl)] public static extern uint ju_body_create(IntPtr world, IntPtr shape, ref Vector3 position, ref Quaternion rotation, Motion motion, float mass, float friction, float restitution, int continuousCollision);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern void ju_body_destroy(IntPtr world, uint body);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern int ju_body_get_transform(IntPtr world, uint body, out Vector3 position, out Quaternion rotation);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern void ju_body_set_transform(IntPtr world, uint body, ref Vector3 position, ref Quaternion rotation);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern void ju_body_move_kinematic(IntPtr world, uint body, ref Vector3 position, ref Quaternion rotation, float dt);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern void ju_body_get_velocity(IntPtr world, uint body, out Vector3 linear, out Vector3 angular);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern void ju_body_set_velocity(IntPtr world, uint body, ref Vector3 linear, ref Vector3 angular);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern void ju_body_add_force(IntPtr world, uint body, ref Vector3 force);
        [DllImport(Dll, CallingConvention = Cdecl)] public static extern void ju_body_add_impulse(IntPtr world, uint body, ref Vector3 impulse);
    }
}
