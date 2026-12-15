// Checks the C interface behaves as the C# side expects. Exit code 0 = all passed.
#include <stdio.h>
#include <stdint.h>
#include <math.h>
extern "C" {
void *ju_world_create(uint32_t, float, float, float); void ju_world_destroy(void *); void ju_world_optimize(void *);
int ju_world_step(void *, float, int);
void *ju_shape_box(float, float, float); void *ju_shape_sphere(float); void *ju_shape_capsule(float, float);
void *ju_shape_mesh(const float *, int, const int *, int); void *ju_shape_offset(void *, const float *, const float *); void ju_shape_release(void *);
uint32_t ju_body_create(void *, void *, const float *, const float *, int, float, float, float, int);
int ju_body_get_transform(void *, uint32_t, float *, float *); void ju_body_add_impulse(void *, uint32_t, const float *);
void ju_body_get_velocity(void *, uint32_t, float *, float *); void ju_body_destroy(void *, uint32_t);
}
static int fails = 0;
#define CHECK(c, ...) do { if (c) printf("PASS "); else { printf("FAIL "); fails++; } printf(__VA_ARGS__); printf("\n"); } while (0)
static const float I[4] = {0, 0, 0, 1};

static float drop_on(void *w, void *floor_shape, void *ball, const float *start) {
	float origin[3] = {0, 0, 0};
	uint32_t f = ju_body_create(w, floor_shape, origin, I, 0, 0, 0.5f, 0, 0);
	uint32_t b = ju_body_create(w, ball, start, I, 2, 0, 0.5f, 0, 0);
	ju_world_optimize(w);
	for (int i = 0; i < 240; i++) ju_world_step(w, 1.0f / 60.0f, 1);
	float p[3], q[4]; ju_body_get_transform(w, b, p, q);
	ju_body_destroy(w, b); ju_body_destroy(w, f);
	return p[1];
}

int main() {
	float start[3] = {0.3f, 5, 0.2f};
	void *w = ju_world_create(1024, 0, -9.81f, 0);
	void *ball = ju_shape_sphere(0.5f);

	float half_floor[3] = {0, -0.5f, 0};
	void *box = ju_shape_box(10, 0.5f, 10); void *floor = ju_shape_offset(box, half_floor, I);
	float y = drop_on(w, floor, ball, start);
	CHECK(fabsf(y - 0.5f) < 0.05f, "sphere rests on box floor (y=%.3f, want 0.5)", y);

	// Unity winding: (0,0,0),(0,0,1),(1,0,0) is clockwise seen from above, so its front faces up
	float v[12] = {-10, 0, -10, -10, 0, 10, 10, 0, 10, 10, 0, -10};
	int up[6] = {0, 1, 2, 0, 2, 3}, down[6] = {0, 2, 1, 0, 3, 2};
	void *mesh_up = ju_shape_mesh(v, 4, up, 6), *mesh_down = ju_shape_mesh(v, 4, down, 6);
	y = drop_on(w, mesh_up, ball, start);
	CHECK(fabsf(y - 0.5f) < 0.05f, "sphere rests on Unity-wound mesh (y=%.3f, want 0.5)", y);
	y = drop_on(w, mesh_down, ball, start);
	CHECK(y < -1.0f, "reversed winding is a back face, sphere falls through (y=%.2f)", y);

	CHECK(ju_body_create(w, mesh_up, start, I, 2, 1, 0.5f, 0, 0) == 0xFFFFFFFFu, "dynamic mesh body is refused");

	// Capsule laid along X (Unity CapsuleCollider direction 0): rests at its radius
	float zero[3] = {0, 0, 0}, toX[4] = {0, 0, -0.70710678f, 0.70710678f};
	void *cap = ju_shape_capsule(1.0f, 0.3f); void *capX = ju_shape_offset(cap, zero, toX);
	y = drop_on(w, floor, capX, start);
	CHECK(fabsf(y - 0.3f) < 0.05f, "sideways capsule rests at radius (y=%.3f, want 0.3)", y);
	ju_world_destroy(w);

	// Mass override: 5 kg box, impulse 10 N s -> 2 m/s, no gravity
	w = ju_world_create(16, 0, 0, 0);
	void *cube = ju_shape_box(0.5f, 0.5f, 0.5f);
	uint32_t c = ju_body_create(w, cube, zero, I, 2, 5, 0.5f, 0, 1);
	float imp[3] = {10, 0, 0}, lin[3], ang[3];
	ju_body_add_impulse(w, c, imp); ju_world_step(w, 1.0f / 60.0f, 1); ju_body_get_velocity(w, c, lin, ang);
	CHECK(fabsf(lin[0] - 2.0f * (1.0f - 0.05f / 60.0f)) < 1e-4f, "5 kg box gets 2 m/s from a 10 N s impulse, minus default damping (v=%.4f)", lin[0]);

	void *shapes[] = {ball, box, floor, mesh_up, mesh_down, cap, capX, cube};
	for (int i = 0; i < 8; i++) ju_shape_release(shapes[i]);
	ju_world_destroy(w);

	// Second world after full shutdown re-registers Jolt's types
	w = ju_world_create(16, 0, -9.81f, 0); ju_world_step(w, 1.0f / 60.0f, 1); ju_world_destroy(w);
	CHECK(1, "world can be recreated after shutdown");
	printf(fails ? "%d FAILED\n" : "ALL PASSED\n", fails);
	return fails != 0;
}
