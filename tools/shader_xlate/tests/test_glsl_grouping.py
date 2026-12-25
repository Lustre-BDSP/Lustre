"""The GLSL Negate grouping edit in patches/netstandard21.json; no SDK needed."""
import importlib.util,json,shutil,tempfile,unittest
from pathlib import Path
TOOL=Path(__file__).resolve().parents[1]
spec=importlib.util.spec_from_file_location('glsl_grouping_prepare',TOOL/'prepare.py');prepare=importlib.util.module_from_spec(spec);spec.loader.exec_module(prepare)
class GlslGroupingProfileTests(unittest.TestCase):
 def test_ninth_exact_edit_prepares_grouped_source_without_shipping_fixtures(self):
  profile=json.loads((TOOL/'patches/netstandard21.json').read_text());self.assertEqual(len(profile['Edits']),9);edit=profile['Edits'][-1];self.assertEqual(edit['Path'],'Ryujinx.Graphics.Shader/CodeGen/Glsl/Instructions/InstGen.cs');self.assertEqual(len(edit['Operations']),1)
  with tempfile.TemporaryDirectory()as tmp:
   work=Path(tmp)/'shipping';record=prepare.prepare(work,TOOL);self.assertEqual(prepare.verify_work(work,TOOL),record);self.assertEqual(prepare.sha256((work/'source'/edit['Path']).read_bytes()),edit['AfterSha256']);self.assertFalse(any('glsl_grouping' in k or 'Grouping.cs' in k for k in record['InputHashes']))
 def test_wrong_preimage_or_postimage_refuses_before_any_output(self):
  with tempfile.TemporaryDirectory()as tmp:
   package=Path(tmp)/'package';shutil.copytree(TOOL,package,ignore=shutil.ignore_patterns('__pycache__','*.pyc'));path=package/'patches/netstandard21.json';original=json.loads(path.read_text())
   for field,message in [('BeforeSha256','compatibility baseline mismatch'),('AfterSha256','compatibility output mismatch')]:
    d=json.loads(json.dumps(original));d['Edits'][-1][field]='0'*64;path.write_text(json.dumps(d));work=Path(tmp)/field
    with self.assertRaisesRegex(ValueError,message):prepare.prepare(work,package)
    self.assertFalse(work.exists())
if __name__=='__main__':unittest.main()
