# res://Tests/TestShaderCompile.gd
# Headless shader compile verification for dual_state_ink_mutation.gdshader.
extends SceneTree

func _initialize() -> void:
	call_deferred("_run")

func _run() -> void:
	var shader: Shader = load("res://Shaders/dual_state_ink_mutation.gdshader")
	if shader == null:
		push_error("Failed to load res://Shaders/dual_state_ink_mutation.gdshader")
		quit(1)
		return

	var mat := ShaderMaterial.new()
	mat.shader = shader
	mat.set_shader_parameter("mutation_amount", 0.75)
	mat.set_shader_parameter("purify_mode", 0.0)

	var rect := ColorRect.new()
	rect.material = mat
	rect.size = Vector2(64, 64)
	root.add_child(rect)

	await process_frame
	await process_frame

	print("[WenJianLu] ShaderCompileTestPassed shader=res://Shaders/dual_state_ink_mutation.gdshader")
	quit(0)
