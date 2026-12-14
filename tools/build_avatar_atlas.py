"""Bake the site's historical 1024px UV islands, keyed by rest triangle, not index order."""
import json
import struct
from pathlib import Path

root = Path(__file__).resolve().parents[1]
web = root.parent / 'gsb-web/src'
sources = json.loads((web / 'gsbAvatar.json').read_text())['meshes']
atlas = json.loads((web / 'gsbAvatarUv.json').read_text())
output = root / 'GoScriptBuild/assets/goscriptbuild/avatar/legacy.uvmap'
with output.open('wb') as out:
    for entry in atlas:
        if not entry['clothing']:
            continue
        part = entry['part']
        pos = sources[part]['p']
        indices = entry['i']
        out.write(struct.pack('<B', len(part)) + part.encode())
        out.write(struct.pack('<i', len(indices)))
        for i in indices:
            k = entry['v'][i] * 3
            xyz = [round(v * 1000) for v in pos[k:k+3]]
            uv = [round(v * 65535) for v in entry['u'][2*i:2*i+2]]
            out.write(struct.pack('<hhhHH', *xyz, *uv))
