# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. https://mozilla.org/MPL/2.0/

from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from check_eos_export import check_output, check_source


class ExportTests(unittest.TestCase):
    def setUp(self):
        self.source = ''.join(f'public static string {field} => "";\n' for field in
                              ('ProductId', 'SandboxId', 'DeploymentId', 'ClientId', 'ClientSecret'))
        stage = Path(__file__).resolve().parents[2] / '.gsb_stage'
        stage.mkdir(exist_ok=True)
        temp = TemporaryDirectory(dir=stage)
        self.addCleanup(temp.cleanup)
        self.config = Path(temp.name) / 'eos_config.cfg'
        self.output = Path(temp.name) / 'export'
        self.output.mkdir()

    def test_clean_ci(self):
        check_source([], self.source)
        check_output(self.config, self.output)

    def test_tracked_config(self):
        with self.assertRaises(SystemExit):
            check_source([b'nested/eos_config.cfg'], self.source)

    def test_embedded_value(self):
        with self.assertRaises(SystemExit):
            check_source([], self.source.replace('""', '"fixture"', 1))

    def test_bad_config(self):
        self.config.write_text('broken fixture')
        with self.assertRaisesRegex(SystemExit, 'invalid local EOS config'):
            check_output(self.config, self.output)

    def test_copied_value(self):
        fields = ('product_id', 'sandbox_id', 'deployment_id', 'client_id', 'client_secret', 'encryption_key')
        self.config.write_text('[EOS]\n' + ''.join(f'{k}="fixture.{k}"\n' for k in fields))
        check_output(self.config, self.output)
        for field in fields:
            with self.subTest(field=field), self.assertRaises(SystemExit):
                (self.output / 'copy').write_bytes(b'\0fixture.' + field.encode())
                check_output(self.config, self.output)


if __name__ == '__main__':
    unittest.main()
