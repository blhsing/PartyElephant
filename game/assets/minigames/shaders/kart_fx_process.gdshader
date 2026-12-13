// Kart fire and smoke (KartFireSmoke.cs): particles are only emitted from code (GPUParticles3D.EmitParticle with position, scale,
// velocity, colour and CUSTOM = (rotation, age 0, -, life speed)). Here: gravity / buoyancy, drag, spin, age; the draw shader does the rest.
shader_type particles;
render_mode disable_force, disable_velocity;

uniform vec3 gravity = vec3(0.0);
uniform float drag = 0.0;
uniform float spin = 0.0;

void start() {
	if (RESTART_CUSTOM) CUSTOM = vec4(0.0, 0.0, 0.0, 1.0);
	if (RESTART_COLOR) COLOR = vec4(1.0);
	if (RESTART_VELOCITY) VELOCITY = vec3(0.0);
}

void process() {
	CUSTOM.y += DELTA / LIFETIME * max(CUSTOM.w, 0.05);
	if (CUSTOM.y >= 1.0) {
		ACTIVE = false;
	}
	VELOCITY += gravity * DELTA;
	VELOCITY *= max(0.0, 1.0 - drag * DELTA);
	TRANSFORM[3].xyz += VELOCITY * DELTA;
	float h = fract(sin(float(INDEX) * 12.9898) * 43758.5453) * 2.0 - 1.0;
	CUSTOM.x += spin * h * DELTA;
}
