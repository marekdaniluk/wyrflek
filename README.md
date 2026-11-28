# Wyrflek

Unity editor tool (Tools > Wyrflek) that voxelizes a textured mesh, colors the voxels from its textures (optionally mapped to a palette texture) and exports a mesh, palette texture, material and prefab.

## Install

Add to `Packages/manifest.json` of a Unity project:

```json
"io.github.marekdaniluk.wyrflek": "file:<path to this folder>"
```

## Contents

- `Runtime/` – voxelization algorithms (`IVoxelizationAlgorithm`, scanline, triangle–AABB), coloring (`VoxelColorizer`), test MonoBehaviours.
- `Editor/` – `VoxelizerWindow` and `VoxelMeshExporter`.
