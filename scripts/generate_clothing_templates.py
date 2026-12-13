#!/usr/bin/env python3
"""Validate preserved clothing guides, or generate atlas guides into an explicit output directory."""
import argparse
from pathlib import Path

import numpy as np
import trimesh
from PIL import Image, ImageChops, ImageDraw, ImageFilter


SIZE = 1024
PARTS = {'Surface_1': 'pants', 'Surface_2': 'pants', 'Surface_3': 'shirt',
         'Surface_5': 'shirt', 'Surface_8': 'shirt'}


def atlas_masks(model):
    scene = trimesh.load(model, force='scene', process=False)
    masks = {kind: Image.new('L', (SIZE, SIZE)) for kind in ('shirt', 'pants')}
    for node, kind in PARTS.items():
        _, geometry = scene.graph[node]
        mesh = scene.geometry[geometry]
        uv = np.column_stack((mesh.visual.uv[:, 0], 1 - mesh.visual.uv[:, 1]))
        if not np.isfinite(uv).all() or uv.min() < 0 or uv.max() > 1:
            raise ValueError(f'{node}: invalid UV coordinates')
        draw = ImageDraw.Draw(masks[kind])
        for face in mesh.faces:
            draw.polygon([tuple(p) for p in uv[face] * SIZE], fill=255)
    return masks, scene


def verify(directory, scene):
    for kind in ('shirt', 'pants'):
        path = directory / f'gsb_{kind}_template.png'
        with Image.open(path) as image:
            if image.size != (SIZE, SIZE) or 'A' not in image.getbands():
                raise ValueError(f'{path}: expected 1024x1024 with transparency')
            alpha = np.array(image.getchannel('A'))
            for node, expected in PARTS.items():
                _, geometry = scene.graph[node]
                mesh = scene.geometry[geometry]
                centers = mesh.visual.uv[mesh.faces].mean(axis=1)
                x = np.clip((centers[:, 0] * SIZE).astype(int), 0, SIZE - 1)
                y = np.clip(((1 - centers[:, 1]) * SIZE).astype(int), 0, SIZE - 1)
                coverage = float((alpha[y, x] > 0).mean())
                if (expected == kind and coverage < 0.99) or (expected != kind and coverage > 0.01):
                    raise ValueError(f'{path}: {node} atlas coverage {coverage:.2%} does not match {kind}')
            print(f'Verified {path}: 1024x1024 RGBA atlas coverage')


def main(default_output=None):
    root = Path(__file__).resolve().parents[1]
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--model', type=Path, default=root.parent / 'gsbPlayerModelWork/gsb_rigged_avatar_uv.glb')
    parser.add_argument('--check-dir', type=Path, default=default_output or root / 'new-branding/templates')
    parser.add_argument('--output-dir', type=Path, help='Generate new UV guides here; without this option only validate existing artwork')
    parser.add_argument('--overwrite', action='store_true', help='Explicitly permit replacing generated guide files')
    args = parser.parse_args()
    masks, scene = atlas_masks(args.model)
    if args.output_dir is None:
        verify(args.check_dir, scene)
        return
    targets = [args.output_dir / f'gsb_{kind}_{suffix}.png' for kind in masks for suffix in ('template', 'outline_only')]
    if not args.overwrite and any(path.exists() for path in targets):
        parser.error('Output already exists; preserved artwork was not changed. Use a fresh directory or --overwrite.')
    args.output_dir.mkdir(parents=True, exist_ok=True)
    for kind, mask in masks.items():
        outline = ImageChops.subtract(mask, mask.filter(ImageFilter.MinFilter(3)))
        guide = Image.new('RGBA', (SIZE, SIZE), (79, 140, 255) if kind == 'shirt' else (79, 255, 140))
        guide.putalpha(mask)
        guide.save(args.output_dir / f'gsb_{kind}_template.png')
        image = Image.new('RGBA', (SIZE, SIZE), (255, 255, 255))
        image.putalpha(outline)
        image.save(args.output_dir / f'gsb_{kind}_outline_only.png')
    verify(args.output_dir, scene)
    print('Generated UV guides only; existing guest branding/artwork is not regenerated.')


if __name__ == '__main__':
    main()
