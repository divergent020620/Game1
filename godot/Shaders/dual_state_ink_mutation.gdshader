shader_type canvas_item;

// 5-Stage Progressive Insight / Cosmic Horror Ink-Erosion Shader (L1 0-19 -> L5 80-100).
// - L1 (0.00-0.19): Clean misty Song-dynasty sumi-e base_col, zero tint.
// - L2 (0.20-0.39): Subtle dark-ink vignette shadow & micro chromatic silhouette fringe.
// - L3 (0.40-0.59): Ghostly offset double-exposure eldritch afterimage flickering behind normal silhouette.
// - L4 (0.60-0.79): Multi-octave fBM ink-erosion dissolve peeling away base_col along smoldering
//                   dark-gold/crimson ink fracture seams to reveal pixel-aligned eldritch_tex!
// - L5 (0.80-1.00): Full eldritch_tex unveiled + creeping abyssal ink-void pulse & eerie spatial warp.
// - purify_mode > 0.5: Commoner "凡心定锚" vermilion-ivory radiance rejecting corruption.

uniform float mutation_amount : hint_range(0.0, 1.0) = 0.0;
uniform float purify_mode : hint_range(0.0, 1.0) = 0.0;
uniform float pulse_speed : hint_range(0.0, 4.0) = 1.1;
uniform vec4 corrupt_tint : source_color = vec4(0.72, 0.12, 0.22, 1.0);
uniform vec4 purify_tint : source_color = vec4(0.98, 0.86, 0.58, 1.0);
uniform sampler2D eldritch_tex : source_color;
uniform float has_eldritch_tex : hint_range(0.0, 1.0) = 0.0;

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
		p *= 2.05;
		amp *= 0.5;
	}
	return v;
}

void fragment() {
	float t = TIME * pulse_speed;
	float m = clamp(mutation_amount, 0.0, 1.0);
	float p = clamp(purify_mode, 0.0, 1.0);

	// L3-L5 subtle organic spatial breath distortion (never jarring)
	vec2 uv = UV;
	float warp_str = smoothstep(0.35, 1.0, m) * 0.0045 * (1.0 - p * 0.8);
	if (warp_str > 0.0001) {
		float w = sin(uv.y * 13.0 + t * 1.6) * warp_str;
		uv.x = clamp(uv.x + w, 0.0, 1.0);
	}

	vec4 base_col = texture(TEXTURE, uv);
	vec3 out_rgb = base_col.rgb;
	float out_alpha = base_col.a;

	if (p > 0.5) {
		// Commoner "凡心定锚" Purify Awakening: crisp warm ivory-vermilion anti-eldritch radiance
		float edge_glow = smoothstep(0.28, 0.72, distance(uv, vec2(0.5)));
		float pulse = 0.82 + 0.18 * sin(t * 2.2);
		out_rgb = mix(out_rgb, out_rgb * vec3(1.08, 1.02, 0.94) + purify_tint.rgb * 0.14, 0.45 * pulse);
		out_rgb = mix(out_rgb, purify_tint.rgb, edge_glow * 0.22 * pulse);
	} else if (m >= 0.18) {
		float n_mask = fbm(uv * 5.2 + vec2(t * 0.06, -t * 0.08));

		// L2 (0.20-0.39): Subtle dark-ink contrast drop & faint silhouette chill (no pink paint!)
		float l2 = smoothstep(0.18, 0.38, m);
		float luma = dot(out_rgb, vec3(0.299, 0.587, 0.114));
		out_rgb = mix(out_rgb, vec3(luma) * vec3(0.86, 0.88, 0.92), l2 * 0.28);

		if (has_eldritch_tex > 0.5) {
			// L3 (0.40-0.59): Ghostly offset double-exposure eldritch afterimage flickering in fog
			float l3 = smoothstep(0.34, 0.56, m) * (1.0 - smoothstep(0.60, 0.72, m));
			if (l3 > 0.01) {
				vec2 ghost_offset = vec2(sin(t * 1.1) * 0.016 + 0.010, cos(t * 0.8) * 0.008);
				vec4 ghost_col = texture(eldritch_tex, clamp(uv + ghost_offset, 0.0, 1.0));
				float ghost_blend = l3 * 0.46 * ghost_col.a;
				out_rgb = mix(out_rgb, ghost_col.rgb * vec3(0.68, 0.70, 0.78), ghost_blend);
				out_alpha = max(out_alpha, ghost_col.a * l3 * 0.42);
			}

			// L4-L5 (0.60-1.00): Soft wet-ink Xuan-paper bleed peeling away base_col -> eldritch_tex
			float peel_progress = smoothstep(0.56, 0.86, m);
			if (peel_progress > 0.005) {
				vec4 eld_col = texture(eldritch_tex, uv);
				float fine_n = fbm(uv * 4.5 + vec2(t * 0.03, -t * 0.04));
				float dissolve = smoothstep(fine_n - 0.28, fine_n + 0.24, peel_progress * 1.15);
				// Whisper-soft wet charcoal-ink halo along the bleeding edge (zero hard blocky artifacts)
				float seam = sin(dissolve * 3.1415926) * (1.0 - smoothstep(0.84, 0.96, m));
				vec3 seam_col = vec3(0.05, 0.04, 0.05);

				float blended_a = mix(base_col.a, eld_col.a, dissolve);
				vec3 blended_rgb = mix(out_rgb, eld_col.rgb, dissolve);
				blended_rgb = mix(blended_rgb, seam_col, seam * 0.26 * blended_a);

				// L5 (0.80-1.00): Abyssal chiaroscuro + eerie dark-ink atmosphere
				float l5 = smoothstep(0.78, 1.0, m);
				float pulse5 = 0.78 + 0.22 * sin(t * 1.8 + fine_n * 4.0);
				float vein = smoothstep(0.74, 0.90, fbm(uv * 13.0 - vec2(0.0, t * 0.14)));
				blended_rgb *= mix(1.0, 0.88, l5 * (1.0 - vein));
				blended_rgb = mix(blended_rgb, vec3(0.52, 0.18, 0.16), vein * l5 * 0.16 * pulse5);

				out_rgb = blended_rgb;
				out_alpha = blended_a;
			}
		} else {
			// Fallback for sprites without a dedicated eldritch_tex: dark abyssal ink desaturation + fine gold-crimson cracks (zero pink blobs!)
			float l4 = smoothstep(0.56, 0.92, m);
			float vein = smoothstep(0.72, 0.86, fbm(uv * 12.0 + vec2(t * 0.08, -t * 0.12)));
			out_rgb = mix(out_rgb, vec3(luma * 0.68) * vec3(0.95, 0.84, 0.88), l4 * 0.55);
			out_rgb = mix(out_rgb, mix(corrupt_tint.rgb, vec3(0.82, 0.62, 0.28), 0.35), vein * l4 * 0.38);
		}
	}

	COLOR = vec4(out_rgb, out_alpha * COLOR.a);
}
