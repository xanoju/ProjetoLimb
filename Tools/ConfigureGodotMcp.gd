extends SceneTree

# Project-scoped configuration; preserves auth, remote access and existing secrets.
func _initialize() -> void:
	var manager_script = load("res://addons/godot_mcp/native_mcp/settings_manager.gd")
	var manager = manager_script.new()
	var settings: Dictionary = manager.load_settings()
	settings["auto_start"] = true
	settings["transport_mode"] = "http"
	settings["http_port"] = 9080
	if not manager.save_settings(settings):
		push_error("Could not save the project-scoped MCP settings.")
		quit(1)
		return
	var tools_manager = load("res://addons/godot_mcp/native_mcp/tool_state_manager.gd").new()
	var states: Dictionary = tools_manager.load_state()
	# Expose only the supplemental tools required for development verification.
	# Core tools and every other existing preference remain unchanged.
	for tool in ["get_editor_screenshot", "get_runtime_info", "await_scene_ready",
		"get_runtime_scene_tree", "inspect_runtime_node", "get_runtime_screenshot",
		"simulate_runtime_input_event", "get_debugger_sessions"]:
		states[tool] = true
	if not tools_manager.save_state(states):
		push_error("Could not save the project-scoped MCP tool selection.")
		quit(1)
		return
	print("MCP project settings saved: HTTP localhost:9080; auto_start=true. Auth configuration preserved.")
	quit()
