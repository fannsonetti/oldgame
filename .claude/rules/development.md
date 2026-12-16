# Development Rules

## Unity MCP is required

All work on this Unity project must be done through the **UnityMCP** server (`mcp__UnityMCP__*` tools).

- Connection: stdio, port **6400**. When several Unity instances are connected, target this one with `unity_instance="6400"` or `set_active_instance`.

- Read and modify the Unity Editor state (scenes, GameObjects, components, assets, scripts, materials, prefabs, menu items, console) only with UnityMCP tools.
- Do not hand-edit Unity-generated files (`.meta`, `.unity`, `.prefab`, `.asset`, `ProjectSettings/`) as plain text when a UnityMCP tool can make the change.
- Before writing C# that uses a Unity API, verify it with `unity_reflect` / `unity_docs`, and check the project's assets with `manage_asset`.
- After creating or changing scripts, run `read_console` and confirm there are no compilation errors before using the new types.
- If UnityMCP is not connected or the Unity Editor is not running, stop and tell the user. Do not fall back to editing Unity files directly without asking first.
