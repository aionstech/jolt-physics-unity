using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Jolt.Tests
{
    // Play mode tests: run with Window > General > Test Runner > PlayMode, with this package listed under "testables".
    public class JoltBodyTests
    {
        readonly List<GameObject> created = new List<GameObject>();

        JoltBody Make(PrimitiveType type, Vector3 position, Vector3 scale, JoltNative.Motion motion, float mass = 0f)
        {
            var go = GameObject.CreatePrimitive(type);
            go.SetActive(false); // set fields before OnEnable creates the Jolt body
            go.transform.position = position;
            go.transform.localScale = scale;
            var body = go.AddComponent<JoltBody>();
            body.motion = motion;
            body.mass = mass;
            created.Add(go);
            return body;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var go in created) if (go != null) Object.Destroy(go);
            created.Clear();
            if (JoltWorld.Instance != null) Object.Destroy(JoltWorld.Instance.gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator DynamicBoxComesToRestOnStaticFloor()
        {
            Make(PrimitiveType.Cube, new Vector3(0, -0.5f, 0), new Vector3(20, 1, 20), JoltNative.Motion.Static).gameObject.SetActive(true);
            var box = Make(PrimitiveType.Cube, new Vector3(0.3f, 5, 0.2f), Vector3.one, JoltNative.Motion.Dynamic);
            box.gameObject.SetActive(true);
            Assert.AreNotEqual(JoltNative.InvalidBody, box.BodyId, "Jolt body was not created");

            yield return new WaitForSeconds(3f);

            Assert.AreEqual(0.5f, box.transform.position.y, 0.06f, "box should rest on the floor (half-size 0.5)");
        }

        [UnityTest]
        public IEnumerator ImpulseGivesExpectedVelocity()
        {
            var ball = Make(PrimitiveType.Sphere, new Vector3(0, 10, 0), Vector3.one, JoltNative.Motion.Dynamic, mass: 2f);
            ball.gameObject.SetActive(true);
            JoltWorld.Get().SetGravity(Vector3.zero);

            ball.AddImpulse(new Vector3(0, 0, 20)); // 20 N s on 2 kg
            Assert.AreEqual(10f, ball.Velocity.z, 1e-3f);

            float z0 = ball.transform.position.z;
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.Greater(ball.transform.position.z, z0, "the transform should follow the Jolt body");
        }

        [UnityTest]
        public IEnumerator SidewaysCapsuleRestsOnItsSide()
        {
            Make(PrimitiveType.Cube, new Vector3(0, -0.5f, 0), new Vector3(20, 1, 20), JoltNative.Motion.Static).gameObject.SetActive(true);
            var capsule = Make(PrimitiveType.Capsule, new Vector3(0, 3, 0), Vector3.one, JoltNative.Motion.Dynamic);
            capsule.GetComponent<CapsuleCollider>().direction = 0; // lying along X
            capsule.gameObject.SetActive(true);

            yield return new WaitForSeconds(3f);

            Assert.AreEqual(0.5f, capsule.transform.position.y, 0.06f, "a capsule lying on its side rests at its radius (0.5)");
        }

        [UnityTest]
        public IEnumerator NonConvexMeshFallsBackToStatic()
        {
            var plane = Make(PrimitiveType.Plane, Vector3.zero, Vector3.one, JoltNative.Motion.Dynamic);
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Non-convex mesh colliders can't be dynamic"));
            plane.gameObject.SetActive(true);
            yield return null;

            Assert.AreEqual(JoltNative.Motion.Static, plane.motion);
            Assert.AreNotEqual(JoltNative.InvalidBody, plane.BodyId);
        }
    }
}
