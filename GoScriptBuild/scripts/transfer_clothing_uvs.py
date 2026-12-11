#!/usr/bin/env python3
"""
transfer_clothing_uvs.py

Transfers TEXCOORD_0 UVs from the UV-reference GLB into the runtime rigged avatar GLB,
preserving skins, animations, nodes, material names, and surface names. Does NOT replace
the runtime GLB with the UV-only GLB — only the TEXCOORD_0 attribute is overwritten.

Usage:
    ~/.venvs/gltf/bin/python transfer_clothing_uvs.py

Reads:
    assets/goscriptbuild/avatar/gsb_rigged_avatar.glb        (runtime, modified in place)
    /home/tony/Dev/gsbPlayerModelWork/gsb_rigged_avatar_uv.glb  (UV reference)

Writes:
    assets/goscriptbuild/avatar/gsb_rigged_avatar.glb        (with transferred UVs)
    assets/goscriptbuild/avatar/gsb_rigged_avatar.glb.bak    (backup of original, created before overwrite)
"""

import shutil
import pygltflib
import numpy as np

RUNTIME_GLB = "/home/tony/Dev/Go.Script.Build/GoScriptBuild/assets/goscriptbuild/avatar/gsb_rigged_avatar.glb"
UV_GLB = "/home/tony/Dev/gsbPlayerModelWork/gsb_rigged_avatar_uv.glb"
BACKUP = RUNTIME_GLB + ".bak"

_CT_DTYPE = {5126: np.float32, 5125: np.uint32, 5123: np.uint16,
             5122: np.int16, 5121: np.uint8, 5120: np.int8}
_TYPE_COUNT = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}


def read_accessor_data(gltf, ai):
    """Read accessor data as a numpy array of shape (count, num_components)."""
    acc = gltf.accessors[ai]
    bv = gltf.bufferViews[acc.bufferView]
    blob = gltf.binary_blob()
    dtype = _CT_DTYPE[acc.componentType]
    dtype_itemsize = np.dtype(dtype).itemsize
    ncomp = _TYPE_COUNT[acc.type]
    offset = bv.byteOffset + (acc.byteOffset or 0)
    stride = bv.byteStride or dtype_itemsize * ncomp
    data = np.frombuffer(blob, dtype=dtype,
                         count=acc.count * ncomp, offset=offset)
    if stride == dtype_itemsize * ncomp:
        return data.reshape(acc.count, ncomp)
    return data.reshape(acc.count, stride // dtype_itemsize)[:, :ncomp].copy()


def write_accessor_data(gltf, ai, data):
    """Overwrite an accessor's buffer bytes with `data` (numpy array). Same size required."""
    acc = gltf.accessors[ai]
    bv = gltf.bufferViews[acc.bufferView]
    dtype = _CT_DTYPE[acc.componentType]
    dtype_itemsize = np.dtype(dtype).itemsize
    ncomp = _TYPE_COUNT[acc.type]
    offset = bv.byteOffset + (acc.byteOffset or 0)
    flat = np.asarray(data, dtype=dtype).ravel()
    expected = acc.count * ncomp * dtype_itemsize
    if flat.nbytes != expected:
        raise ValueError(
            f"Accessor {ai}: new data size {flat.nbytes} != expected {expected}")
    blob = bytearray(gltf.binary_blob())
    blob[offset:offset + flat.nbytes] = flat.tobytes()
    gltf.set_binary_blob(bytes(blob))
    acc.min = [float(x) for x in data.min(axis=0)]
    acc.max = [float(x) for x in data.max(axis=0)]


def main():
    shutil.copy2(RUNTIME_GLB, BACKUP)
    print(f"Backup created: {BACKUP}")

    uv_gltf = pygltflib.GLTF2().load(UV_GLB)
    rt_gltf = pygltflib.GLTF2().load(RUNTIME_GLB)

    if len(rt_gltf.meshes) != len(uv_gltf.meshes):
        raise ValueError(
            f"Mesh count mismatch: runtime={len(rt_gltf.meshes)}, uv={len(uv_gltf.meshes)}")

    transferred = 0
    skipped = 0
    for mesh_idx in range(len(rt_gltf.meshes)):
        rt_mesh = rt_gltf.meshes[mesh_idx]
        uv_mesh = uv_gltf.meshes[mesh_idx]
        if len(rt_mesh.primitives) != len(uv_mesh.primitives):
            raise ValueError(
                f"Primitive count mismatch on mesh {mesh_idx}: "
                f"runtime={len(rt_mesh.primitives)}, uv={len(uv_mesh.primitives)}")
        for prim_idx, (rt_prim, uv_prim) in enumerate(
                zip(rt_mesh.primitives, uv_mesh.primitives)):
            rt_has_uv = hasattr(rt_prim.attributes, "TEXCOORD_0")
            uv_has_uv = hasattr(uv_prim.attributes, "TEXCOORD_0")
            if not rt_has_uv:
                skipped += 1
                continue
            if not uv_has_uv:
                raise ValueError(
                    f"UV GLB mesh {mesh_idx} prim {prim_idx} missing TEXCOORD_0")
            uv_ai = getattr(uv_prim.attributes, "TEXCOORD_0")
            uv_data = read_accessor_data(uv_gltf, uv_ai)
            rt_ai = getattr(rt_prim.attributes, "TEXCOORD_0")
            rt_data = read_accessor_data(rt_gltf, rt_ai)
            if rt_data.shape != uv_data.shape:
                raise ValueError(
                    f"TEXCOORD_0 shape mismatch on mesh {mesh_idx} prim {prim_idx}: "
                    f"runtime={rt_data.shape}, uv={uv_data.shape}")
            write_accessor_data(rt_gltf, rt_ai, uv_data)
            transferred += 1

    rt_gltf.save(RUNTIME_GLB)
    print(f"Transferred TEXCOORD_0 for {transferred} primitives ({skipped} skipped, no TEXCOORD_0).")
    print(f"Saved: {RUNTIME_GLB}")


if __name__ == "__main__":
    main()
