# res://Tests/TestTempleGreyboxLayout.gd
# Headless multi-resolution layout containment & Variant-safe Sprint 5 TempleGreybox demo verifier.
extends SceneTree

const SIZES: Array[Vector2i] = [
	Vector2i(1280, 720),
	Vector2i(1536, 648),
]

func _initialize() -> void:
	call_deferred("_run_checks")

func _run_checks() -> void:
	var failed := 0
	var packed: PackedScene = load("res://Scenes/TempleGreybox.tscn")
	if packed == null:
		push_error("Failed to load res://Scenes/TempleGreybox.tscn")
		quit(1)
		return

	for size in SIZES:
		var vp := SubViewport.new()
		vp.size = size
		vp.render_target_update_mode = SubViewport.UPDATE_ALWAYS
		root.add_child(vp)

		var ui: Control = packed.instantiate()
		vp.add_child(ui)
		await process_frame
		await process_frame

		failed += _check_bounds(ui, size, "initial")

		var result: Dictionary = ui.call("RunSprint5TempleDemoAndAssertState")
		await process_frame
		await process_frame

		if not result.get("ok", false):
			failed += 1
			push_error("Sprint 5 TempleGreybox demo assertion failed at %s: %s" % [size, result.get("error", "unknown")])
		else:
			print("[WenJianLu] TempleGreyboxDemo viewport=%s ok=true ren=T%s chong=T%s points=%s deck=%s sigil=%s" % [
				size,
				result.get("renTier", 0),
				result.get("chongTier", 0),
				result.get("loadoutPoints", 0),
				result.get("deckSize", 0),
				result.get("sigilRevealed", false),
			])

		failed += _check_bounds(ui, size, "post-demo")

		vp.queue_free()
		await process_frame

	if failed > 0:
		push_error("[WenJianLu] TempleGreyboxLayoutTest failed with %d error(s)." % failed)
		quit(1)
		return

	print("[WenJianLu] TempleGreyboxLayoutTestPassed viewports=%d" % [SIZES.size()])
	quit(0)

func _check_bounds(ui: Control, size: Vector2i, phase: String) -> int:
	var errors := 0
	var screen := Rect2(Vector2(-1.0, -1.0), Vector2(size.x + 2.0, size.y + 2.0))
	for node in ui.find_children("*", "Control", true, false):
		var c := node as Control
		if not c.is_visible_in_tree():
			continue
		if _has_scroll_ancestor(c, ui):
			continue
		var rect := c.get_global_rect()
		if rect.size.x <= 0.0 or rect.size.y <= 0.0:
			continue
		if not screen.encloses(rect):
			errors += 1
			push_error("Control off-screen (%s @ %s): %s rect=%s" % [phase, size, ui.get_path_to(c), rect])
	return errors

func _has_scroll_ancestor(node: Node, stop_at: Node) -> bool:
	var cur := node.get_parent()
	while cur != null and cur != stop_at:
		if cur is ScrollContainer:
			return true
		cur = cur.get_parent()
	return false
