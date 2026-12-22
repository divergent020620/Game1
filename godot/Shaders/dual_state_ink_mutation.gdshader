shader_type canvas_item;

// Single-ink base art + dual-state eldritch mutation / purify awakening shader (Engineering Red Line #1).
// At mutation_amount = 0.0, renders clean ink-wash art.
// As mutation_amount -> 1.0, adds organic ink distortion + crimson/violet eldritch veins.
// When purify_mode > 0.5, shifts accent to warm vermilion-gold radiance (凡心定锚觉醒).

uniform float mutation_amount : hint_range(0.0, 1.0) = 0.0;
uniform float purify_mode : hint_range(0.0, 1.0) = 0.0;
uniform float pulse_speed : hint_range(0.0, 4.0) = 1.2;
uniform vec4 corrupt_tint : source_color = vec4(0.86, 0.14, 0.28, 1.0);
uniform vec4 purify_tint : source_color = vec4(0.96, 0.74, 0.28, 1.0);

float hash21(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float noise2d(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = hash21(i);
	float b = hash21(i + vec2(1.0, 0.0));
	float c = hash21(i + vec2(0.0, 1.0));
	float d = hash21(i + vec2(1.0, 1.0));
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

void fragment() {
	float t = TIME * pulse_speed;
	float m = clamp(mutation_amount, 0.0, 1.0);
	float p = clamp(purify_mode, 0.0, 1.0);

	// Subtle breathing ink ripple when mutated
	vec2 uv = UV;
	if (m > 0.01) {
		float wave = sin(uv.y * 16.0 + t * 2.0) * 0.004 * m * (1.0 - p * 0.6);
		uv.x = clamp(uv.x + wave, 0.0, 1.0);
	}

	vec4 base_col = texture(TEXTURE, uv);
	vec3 rgb = base_col.rgb;

	if (m > 0.01) {
		float n = noise2d(uv * 10.0 + vec2(t * 0.25, -t * 0.18));
		float vein = smoothstep(0.62, 0.85, n);
		float edge = smoothstep(0.32, 0.72, distance(uv, vec2(0.5)));
		float pulse = 0.78 + 0.22 * sin(t * 2.4);

		vec3 accent = mix(corrupt_tint.rgb, purify_tint.rgb, p);
		// Darken paper slightly under eldritch corruption, keep warm under purify
		rgb = mix(rgb, rgb * vec3(0.82, 0.74, 0.80), m * (1.0 - p) * 0.45);
		rgb = mix(rgb, accent, clamp((vein * 0.32 + edge * 0.26) * m * pulse, 0.0, 0.55));
	}

	COLOR = vec4(rgb, base_col.a * COLOR.a);
}
