shader_type canvas_item;

// Full-screen 5-Stage Cosmic Atmosphere & Ink-Mist Veil Overlay (L1 0-19 -> L5 80-100).
// Placed behind HUD/cards so combat cards remain 100% crisp while the outer viewport descends into
// misty atmospheric dread, creeping abyssal ink tendrils, and subtle film grain.

uniform float insight_ratio : hint_range(0.0, 1.0) = 0.0;
uniform float time_scale : hint_range(0.0, 3.0) = 0.85;

float hash21(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453123);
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

float fbm(vec2 p) {
	float v = 0.0;
	float amp = 0.5;
	for (int i = 0; i < 4; i++) {
		v += amp * noise2d(p);
		p *= 2.02;
		amp *= 0.5;
	}
	return v;
}

void fragment() {
	float t = TIME * time_scale;
	float m = clamp(insight_ratio, 0.0, 1.0);
	vec2 uv = UV;
	vec2 centered = (uv - vec2(0.5)) * vec2(1.25, 1.0);
	float dist = length(centered);

	// L1-L5 subtle drifting ground fog
	float mist_n = fbm(vec2(uv.x * 3.8 + t * 0.06, uv.y * 2.4 - t * 0.03));
	float ground_band = smoothstep(0.32, 0.82, uv.y) * (1.0 - smoothstep(0.84, 1.0, uv.y));
	float mist_alpha = ground_band * mist_n * (0.12 + m * 0.14);
	vec3 mist_col = mix(vec3(0.68, 0.72, 0.70), vec3(0.16, 0.11, 0.14), smoothstep(0.35, 0.85, m));

	// L2-L5 creeping abyssal ink vignette + writhing peripheral tendrils (pure dark ink, never cheap pink)
	float edge_ring = smoothstep(0.42 - m * 0.12, 0.96, dist);
	float tendril_n = fbm(vec2(atan(centered.y, centered.x) * 3.5 + t * 0.12, dist * 5.0 - t * 0.18));
	float tendril_mask = smoothstep(0.46, 0.76, tendril_n + edge_ring * 0.45) * edge_ring;
	float vignette_alpha = edge_ring * (0.16 + smoothstep(0.18, 1.0, m) * 0.52) + tendril_mask * smoothstep(0.55, 1.0, m) * 0.42;

	// L4-L5 subtle bruised gold-crimson atmospheric breath at upper-center sky arch
	float sky_arch = (1.0 - smoothstep(0.0, 0.52, length(uv - vec2(0.5, 0.18)))) * smoothstep(0.56, 0.95, m);
	float sky_pulse = 0.75 + 0.25 * sin(t * 1.4);
	vec3 abyss_col = mix(vec3(0.03, 0.025, 0.03), vec3(0.14, 0.04, 0.06), sky_arch * 0.65 * sky_pulse);

	vec3 final_rgb = mix(mist_col, abyss_col, clamp(vignette_alpha * 1.4, 0.0, 1.0));
	float final_alpha = clamp(mist_alpha + vignette_alpha, 0.0, 0.78);

	COLOR = vec4(final_rgb, final_alpha);
}
