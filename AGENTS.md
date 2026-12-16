## Large World Editing Rules

The world contains a large number of persistent environmental GameObjects.

- Never retrieve the entire scene hierarchy unless explicitly requested.
- Scope hierarchy searches to relevant objects, regions or categories.
- Avoid reading the raw serialized world scene file in its entirety.
- Modify source prefabs rather than individual instances when making global changes.
- Use C# editor scripts for bulk operations instead of individual Unity MCP calls.
- Exclude environmental scatter objects from unrelated gameplay investigations.
- Limit tool output to relevant results and summaries.