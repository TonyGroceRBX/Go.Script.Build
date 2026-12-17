# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. https://mozilla.org/MPL/2.0/
"""Guard the committed EOS placeholders and scan the stripped public tree."""

import configparser
import json
from pathlib import Path
import re
import subprocess
import sys

PLACEHOLDER = 'GoScriptBuild/scripts/goscriptbuild/EOSConfig.cs'
CONFIG = 'GoScriptBuild/eos_config.cfg'
FIELDS = ('product_id', 'sandbox_id', 'deployment_id', 'client_id', 'client_secret')


def check_source(paths, source):
    if any(path.split(b'/')[-1].lower() == b'eos_config.cfg' for path in paths):
        raise SystemExit('LEAK: EOS config must not be tracked.')
    expected = {field.title().replace('_', '') for field in FIELDS}
    empty = re.findall(r'public\s+static\s+string\s+(\w+)\s*=>\s*""\s*;', source)
    if set(empty) != expected or source.count('"') != 2 * len(expected):
        raise SystemExit('LEAK CHECK FAILED: expected five empty EOS placeholders.')


def check_output(config, output):
    if not config.exists() and not config.is_symlink():
        print('No local EOS config; committed placeholders checked. Gitleaks still required.')
        return
    parser = configparser.ConfigParser(interpolation=None)
    try:
        with config.open(encoding='utf-8-sig') as stream:
            parser.read_file(stream)
        section = parser['EOS']
        values = [json.loads(section[field]) for field in FIELDS]
        key = json.loads(section.get('encryption_key', '""'))
        if key != '':
            values.append(key)
        if not all(isinstance(v, str) and v and v.isprintable() for v in values):
            raise ValueError
        patterns = ('\n'.join(values) + '\n').encode()
    except (OSError, configparser.Error, KeyError, ValueError):
        # Parser errors can include the original line, including its secret.
        raise SystemExit('LEAK CHECK FAILED: invalid local EOS config.') from None
    result = subprocess.run(['grep', '-rF', '-f', '-', '--', output], input=patterns,
                            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    if result.returncode != 1:  # Only a clean no-match result is safe.
        raise SystemExit('LEAK CHECK FAILED: EOS match or unreadable export.')
    print('Leak check: no local EOS credential values in the export.')


if __name__ == '__main__':
    root, revision = sys.argv[1:3]
    if len(sys.argv) == 4:
        check_output(Path(root) / CONFIG, sys.argv[3])
    else:
        paths = subprocess.check_output(['git', 'ls-tree', '-rz', '--name-only', revision], cwd=root)
        source = subprocess.check_output(['git', 'show', f'{revision}:{PLACEHOLDER}'], cwd=root, text=True)
        check_source(paths.split(b'\0'), source)
