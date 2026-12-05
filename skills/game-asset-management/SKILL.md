---
name: game-asset-management
description: manage game assets with a focus on licensing, quality, and performance. Use for importing, validating, and documenting 3D models, textures, and other resources.
---


# Game Asset Management

## Rules
- Search the local asset library before searching online.
- Prefer existing assets over generating placeholders.
- Prefer CC0 assets.
- Allow CC BY only when attribution is recorded.
- Reject unknown, non-commercial and editorial-only licenses.
- Respect provider API terms and download restrictions.
- Prefer GLB or glTF for 3D models.
- Prefer PNG or SVG for 2D assets.
- Prefer low-poly models for Android games.
- Prefer 512px or 1024px textures where visually acceptable.
- Inspect geometry, materials and animations before importing.
- Maintain a consistent artistic style.
- Record source URL, author and license in ASSET_MANIFEST.json.
- Never execute downloaded scripts or binaries.
- Validate imported assets in Godot.
- Verify rendering and performance on Android.