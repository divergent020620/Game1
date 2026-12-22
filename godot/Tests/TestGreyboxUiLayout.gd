# res://Tests/TestGreyboxUiLayout.gd
# Headless multi-resolution layout containment & Variant-safe Sprint 2 greybox demo verifier.
extends SceneTree

const SIZES: Array[Vector2i] = [
	Vector2i(1280, 720),
	Vector2i(1536, 648),
]

func _initialize() -> void:
	call_deferred("_run_checks")

func _run_checks() -> void:
	var failed := 0
	var packed: PackedScene = load("res://Scenes/CombatGreybox.tscn")
	if packed == null:
		push_error("Failed to load res://Scenes/CombatGreybox.tscn")
		quit(1)
		return

	var expected_hash := ""
	var expected_s3_hash := ""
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

		var result: Dictionary = ui.call("RunSprint2DemoAndAssertState")
		await process_frame
		await process_frame

		if not result.get("ok", false):
			failed += 1
			push_error("Sprint 2 greybox demo assertion failed at %s: %s" % [size, result.get("error", "unknown")])
		else:
			var run_hash: String = str(result.get("stateHash", ""))
			if run_hash.is_empty():
				failed += 1
				push_error("Sprint 2 greybox demo returned empty stateHash at %s" % [size])
			elif expected_hash.is_empty():
				expected_hash = run_hash
			elif expected_hash != run_hash:
				failed += 1
				push_error("Non-deterministic greybox demo hash across viewports: %s vs %s" % [expected_hash, run_hash])

			print("[WenJianLu] GreyboxDemo viewport=%s ok=true openedHighlight=%s chainedHighlight=%s parryStaggered=%s insightCorrupted=%s ledgerBurned=%s hash=%s" % [
				size,
				result.get("comboOpenedHighlighted", false),
				result.get("comboChainedHighlighted", false),
				result.get("parryStaggered", false),
				result.get("insightCorrupted", false),
				result.get("ledgerBurnedCount", 0),
				run_hash,
			])

		failed += _check_bounds(ui, size, "post-sprint2-demo")

		var s3_result: Dictionary = ui.call("RunSprint3DemoAndAssertState")
		await process_frame
		await process_frame

		if not s3_result.get("ok", false):
			failed += 1
			push_error("Sprint 3 greybox demo assertion failed at %s: %s" % [size, s3_result.get("error", "unknown")])
		else:
			var s3_hash: String = str(s3_result.get("stateHash", ""))
			if s3_hash.is_empty():
				failed += 1
				push_error("Sprint 3 greybox demo returned empty stateHash at %s" % [size])
			elif expected_s3_hash.is_empty():
				expected_s3_hash = s3_hash
			elif expected_s3_hash != s3_hash:
				failed += 1
				push_error("Non-deterministic Sprint 3 greybox demo hash across viewports: %s vs %s" % [expected_s3_hash, s3_hash])

			print("[WenJianLu] Sprint3GreyboxDemo viewport=%s ok=true kungFu=%s ultimateCast=%s commonerDebt=%s hash=%s" % [
				size,
				s3_result.get("kungFuDisplayed", false),
				s3_result.get("ultimateCast", false),
				s3_result.get("commonerDebtApplied", false),
				s3_hash,
			])

		failed += _check_bounds(ui, size, "post-sprint3-demo")

		vp.queue_free()
		await process_frame

	if failed > 0:
		push_error("[WenJianLu] GreyboxUiLayoutTest failed with %d error(s)." % failed)
		quit(1)
		return

	print("[WenJianLu] GreyboxUiLayoutTestPassed viewports=%d sprint2Hash=%s sprint3Hash=%s" % [SIZES.size(), expected_hash, expected_s3_hash])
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
