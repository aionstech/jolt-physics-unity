// Plain C interface over Jolt Physics so Unity's C# can call it through [DllImport].
// Positions and quaternions pass through unchanged: Unity is left-handed, but a mirrored
// world simulates as the mirror image, so transforms map back exactly.
#include <Jolt/Jolt.h>
#include <Jolt/RegisterTypes.h>
#include <Jolt/Core/Factory.h>
#include <Jolt/Core/TempAllocator.h>
#include <Jolt/Core/JobSystemThreadPool.h>
#include <Jolt/Physics/PhysicsSettings.h>
#include <Jolt/Physics/PhysicsSystem.h>
#include <Jolt/Physics/Body/BodyCreationSettings.h>
#include <Jolt/Physics/Collision/Shape/BoxShape.h>
#include <Jolt/Physics/Collision/Shape/SphereShape.h>
#include <Jolt/Physics/Collision/Shape/CapsuleShape.h>
#include <Jolt/Physics/Collision/Shape/ConvexHullShape.h>
#include <Jolt/Physics/Collision/Shape/MeshShape.h>
#include <Jolt/Physics/Collision/Shape/RotatedTranslatedShape.h>
#include <thread>

#ifdef _WIN32
	#define JU_API extern "C" __declspec(dllexport)
#else
	#define JU_API extern "C" __attribute__((visibility("default")))
#endif

using namespace JPH;

namespace
{
	namespace Layers
	{
		constexpr ObjectLayer STATIC = 0;
		constexpr ObjectLayer MOVING = 1;
		constexpr ObjectLayer COUNT = 2;
	}

	namespace BPLayers
	{
		constexpr BroadPhaseLayer STATIC(0);
		constexpr BroadPhaseLayer MOVING(1);
		constexpr uint COUNT = 2;
	}

	class BPLayerInterface final : public BroadPhaseLayerInterface
	{
	public:
		uint GetNumBroadPhaseLayers() const override { return BPLayers::COUNT; }
		BroadPhaseLayer GetBroadPhaseLayer(ObjectLayer inLayer) const override { return inLayer == Layers::STATIC ? BPLayers::STATIC : BPLayers::MOVING; }
#if defined(JPH_EXTERNAL_PROFILE) || defined(JPH_PROFILE_ENABLED)
		const char *GetBroadPhaseLayerName(BroadPhaseLayer inLayer) const override { return inLayer == BPLayers::STATIC ? "STATIC" : "MOVING"; }
#endif
	};

	class ObjectVsBPFilter final : public ObjectVsBroadPhaseLayerFilter
	{
	public:
		bool ShouldCollide(ObjectLayer inLayer, BroadPhaseLayer inBP) const override { return inLayer == Layers::MOVING || inBP == BPLayers::MOVING; }
	};

	class ObjectPairFilter final : public ObjectLayerPairFilter
	{
	public:
		bool ShouldCollide(ObjectLayer a, ObjectLayer b) const override { return a == Layers::MOVING || b == Layers::MOVING; }
	};

	struct World
	{
		BPLayerInterface bpLayers;
		ObjectVsBPFilter objVsBp;
		ObjectPairFilter pairs;
		TempAllocatorImpl temp { 16 * 1024 * 1024 };
		JobSystemThreadPool jobs { cMaxPhysicsJobs, cMaxPhysicsBarriers, int(std::max(1u, std::thread::hardware_concurrency()) - 1) };
		PhysicsSystem system;
	};

	int sWorlds = 0; // Jolt's type registry is global; keep it alive while any world exists

	Shape *Keep(const ShapeSettings::ShapeResult &r)
	{
		if (r.HasError())
			return nullptr;
		Shape *s = const_cast<Shape *>(r.Get().GetPtr());
		s->AddRef(); // released by ju_shape_release
		return s;
	}

	inline Vec3 V(const float *p) { return Vec3(p[0], p[1], p[2]); }
	inline Quat Q(const float *q) { return Quat(q[0], q[1], q[2], q[3]).Normalized(); }
}

// ---- World ----

JU_API void *ju_world_create(uint32_t maxBodies, float gx, float gy, float gz)
{
	if (sWorlds++ == 0)
	{
		RegisterDefaultAllocator();
		Factory::sInstance = new Factory();
		RegisterTypes();
	}
	World *w = new World();
	w->system.Init(maxBodies, 0, maxBodies, maxBodies, w->bpLayers, w->objVsBp, w->pairs);
	w->system.SetGravity(Vec3(gx, gy, gz));
	return w;
}

JU_API void ju_world_destroy(void *world)
{
	if (world == nullptr)
		return;
	World *w = static_cast<World *>(world);
	BodyInterface &bi = w->system.GetBodyInterface();
	BodyIDVector ids;
	w->system.GetBodies(ids);
	if (!ids.empty())
	{
		bi.RemoveBodies(ids.data(), int(ids.size()));
		bi.DestroyBodies(ids.data(), int(ids.size()));
	}
	delete w;
	if (--sWorlds == 0)
	{
		UnregisterTypes();
		delete Factory::sInstance;
		Factory::sInstance = nullptr;
	}
}

JU_API void ju_world_set_gravity(void *world, float gx, float gy, float gz) { static_cast<World *>(world)->system.SetGravity(Vec3(gx, gy, gz)); }

// Call once after adding many bodies at once (for example after loading a scene).
JU_API void ju_world_optimize(void *world) { static_cast<World *>(world)->system.OptimizeBroadPhase(); }

// Returns 0 on success, otherwise Jolt's EPhysicsUpdateError bits.
JU_API int ju_world_step(void *world, float dt, int collisionSteps)
{
	World *w = static_cast<World *>(world);
	return int(w->system.Update(dt, std::max(1, collisionSteps), &w->temp, &w->jobs));
}

// ---- Shapes (reference counted; release your handle once bodies are created from it) ----

JU_API void *ju_shape_box(float hx, float hy, float hz)
{
	// Jolt's default convex radius must fit inside the box
	float r = std::min(cDefaultConvexRadius, 0.5f * std::min(hx, std::min(hy, hz)));
	return Keep(BoxShapeSettings(Vec3(hx, hy, hz), r).Create());
}

JU_API void *ju_shape_sphere(float radius) { return Keep(SphereShapeSettings(radius).Create()); }

// Capsule along the local Y axis; halfHeight excludes the rounded caps.
JU_API void *ju_shape_capsule(float halfHeight, float radius) { return Keep(CapsuleShapeSettings(halfHeight, radius).Create()); }

JU_API void *ju_shape_convex_hull(const float *xyz, int vertexCount)
{
	Array<Vec3> pts;
	pts.reserve(vertexCount);
	for (int i = 0; i < vertexCount; ++i)
		pts.push_back(V(xyz + 3 * i));
	return Keep(ConvexHullShapeSettings(pts).Create());
}

// Triangle mesh for static or kinematic bodies only. Indices use Unity's winding as-is.
JU_API void *ju_shape_mesh(const float *xyz, int vertexCount, const int *indices, int indexCount)
{
	VertexList verts;
	verts.reserve(vertexCount);
	for (int i = 0; i < vertexCount; ++i)
		verts.push_back(Float3(xyz[3 * i], xyz[3 * i + 1], xyz[3 * i + 2]));
	IndexedTriangleList tris;
	tris.reserve(indexCount / 3);
	for (int i = 0; i + 2 < indexCount; i += 3)
		tris.push_back(IndexedTriangle(uint32(indices[i]), uint32(indices[i + 1]), uint32(indices[i + 2])));
	return Keep(MeshShapeSettings(verts, tris).Create());
}

// Wraps a shape with a local offset and rotation (collider center, capsule direction).
JU_API void *ju_shape_offset(void *shape, const float *pos3, const float *rot4)
{
	return Keep(RotatedTranslatedShapeSettings(V(pos3), Q(rot4), static_cast<Shape *>(shape)).Create());
}

JU_API void ju_shape_release(void *shape)
{
	if (shape != nullptr)
		static_cast<Shape *>(shape)->Release();
}

// ---- Bodies ----

// motion: 0 static, 1 kinematic, 2 dynamic. mass <= 0 uses a density of 1000 kg/m^3.
// Returns the body ID, or 0xFFFFFFFF on failure (out of bodies, or a mesh on a dynamic body).
JU_API uint32_t ju_body_create(void *world, void *shape, const float *pos3, const float *rot4, int motion, float mass, float friction, float restitution, int ccd)
{
	World *w = static_cast<World *>(world);
	if (shape == nullptr || motion < 0 || motion > 2)
		return BodyID::cInvalidBodyID;
	EMotionType type = motion == 0 ? EMotionType::Static : (motion == 1 ? EMotionType::Kinematic : EMotionType::Dynamic);
	if (type == EMotionType::Dynamic && static_cast<Shape *>(shape)->MustBeStatic())
		return BodyID::cInvalidBodyID;
	BodyCreationSettings s(static_cast<Shape *>(shape), RVec3(V(pos3)), Q(rot4), type, type == EMotionType::Static ? Layers::STATIC : Layers::MOVING);
	s.mFriction = friction;
	s.mRestitution = restitution;
	s.mMotionQuality = ccd != 0 ? EMotionQuality::LinearCast : EMotionQuality::Discrete;
	if (type == EMotionType::Dynamic && mass > 0.0f)
	{
		s.mOverrideMassProperties = EOverrideMassProperties::CalculateInertia;
		s.mMassPropertiesOverride.mMass = mass;
	}
	return w->system.GetBodyInterface().CreateAndAddBody(s, type == EMotionType::Static ? EActivation::DontActivate : EActivation::Activate).GetIndexAndSequenceNumber();
}

JU_API void ju_body_destroy(void *world, uint32_t id)
{
	BodyInterface &bi = static_cast<World *>(world)->system.GetBodyInterface();
	BodyID b(id);
	if (!bi.IsAdded(b))
		return;
	bi.RemoveBody(b);
	bi.DestroyBody(b);
}

JU_API int ju_body_get_transform(void *world, uint32_t id, float *pos3, float *rot4)
{
	BodyInterface &bi = static_cast<World *>(world)->system.GetBodyInterface();
	RVec3 p;
	Quat q;
	bi.GetPositionAndRotation(BodyID(id), p, q);
	pos3[0] = float(p.GetX()); pos3[1] = float(p.GetY()); pos3[2] = float(p.GetZ());
	rot4[0] = q.GetX(); rot4[1] = q.GetY(); rot4[2] = q.GetZ(); rot4[3] = q.GetW();
	return bi.IsActive(BodyID(id)) ? 1 : 0;
}

// Teleports a body (and wakes it).
JU_API void ju_body_set_transform(void *world, uint32_t id, const float *pos3, const float *rot4)
{
	static_cast<World *>(world)->system.GetBodyInterface().SetPositionAndRotation(BodyID(id), RVec3(V(pos3)), Q(rot4), EActivation::Activate);
}

// Kinematic bodies: reach this pose by the end of the next step, pushing dynamic bodies on the way.
JU_API void ju_body_move_kinematic(void *world, uint32_t id, const float *pos3, const float *rot4, float dt)
{
	static_cast<World *>(world)->system.GetBodyInterface().MoveKinematic(BodyID(id), RVec3(V(pos3)), Q(rot4), dt);
}

JU_API void ju_body_get_velocity(void *world, uint32_t id, float *linear3, float *angular3)
{
	Vec3 l, a;
	static_cast<World *>(world)->system.GetBodyInterface().GetLinearAndAngularVelocity(BodyID(id), l, a);
	l.StoreFloat3(reinterpret_cast<Float3 *>(linear3));
	a.StoreFloat3(reinterpret_cast<Float3 *>(angular3));
}

JU_API void ju_body_set_velocity(void *world, uint32_t id, const float *linear3, const float *angular3)
{
	static_cast<World *>(world)->system.GetBodyInterface().SetLinearAndAngularVelocity(BodyID(id), V(linear3), V(angular3));
}

JU_API void ju_body_add_force(void *world, uint32_t id, const float *force3)
{
	static_cast<World *>(world)->system.GetBodyInterface().AddForce(BodyID(id), V(force3), EActivation::Activate);
}

JU_API void ju_body_add_impulse(void *world, uint32_t id, const float *impulse3)
{
	static_cast<World *>(world)->system.GetBodyInterface().AddImpulse(BodyID(id), V(impulse3));
}
