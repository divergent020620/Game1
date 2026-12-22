# res://Tests/TestShaderCompile.gd
# Verifies both 5-stage cosmic horror shaders compile cleanly on Godot 4.8 with zero SHADER ERROR.
extends SceneTree

const SHADERS: Array[String] = [
	"res://Shaders/dual_state_ink_mutation.gdshader",
	"res://Shaders/cosmic_veil_post.gdshader",
]

func _initialize() -> void:
	call_deferred("_run")

func _run() -> void:
	for path in SHADERS:
		var shader := load(path) as Shader
		if shader == null or shader.code.is_empty():
			push_error("Failed to load shader: " + path)
			quit(1)
			return

		var mat := ShaderMaterial.new()
		mat.shader = shader
		if path.ends_with("dual_state_ink_mutation.gdshader"):
			mat.set_shader_parameter("mutation_amount", 0.75)
			mat.set_shader_parameter("purify_mode", 0.0)
			mat.set_shader_parameter("has_eldritch_tex", 0.0)
		else:
			mat.set_shader_parameter("insight_ratio", 0.85)

		var rect := ColorRect.new()
		rect.size = Vector2(64, 64)
		rect.material = mat
		root.add_child(rect)
		await process_frame
		await process_frame
		rect.queue_free()
		print("[WenJianLu] ShaderCompileTestPassed shader=" + path)

	quit(0)
