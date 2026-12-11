# Search & Token Efficiency Rules
- Always use `grep` / `glob` to locate exact line numbers before reading files.
- Never read entire large files when a targeted line range (`offset`/`limit`) is enough.
- Ignore `bin/`, `obj/`, `.godot/`, `node_modules/`, `system-backup/`, and binary assets.
- Output concise, file-by-file technical plans ready to paste into Kilo Code.
