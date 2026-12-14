"""Run with python -m unittest discover -s game-data -p test_database.py."""
import json
import sqlite3
import tempfile
import unittest
from pathlib import Path
from build_database import build, query, ROOT

PACK = ROOT / "packs" / "hunter-2026-12-12-v1.json"
PID = "hunter-2026-12-12-v1"

class DatabaseTest(unittest.TestCase):
    def test_seed_and_candidate_boundary(self):
        with tempfile.TemporaryDirectory() as td:
            dbfile = Path(td)/"test.sqlite"
            build(dbfile,[PACK])
            with sqlite3.connect(dbfile) as db:
                self.assertEqual(db.execute("PRAGMA integrity_check").fetchone()[0],"ok")
                self.assertEqual(db.execute("SELECT count(*) FROM ability").fetchone()[0],71)
                self.assertEqual(db.execute("SELECT count(*) FROM ability_rank").fetchone()[0],277)
                self.assertEqual(db.execute("SELECT count(*) FROM conflict").fetchone()[0],7)
                self.assertEqual(db.execute("SELECT count(*) FROM ability_rank WHERE detail IS NOT NULL").fetchone()[0],3)
                self.assertFalse(db.execute("SELECT 1 FROM training_candidates WHERE name='Tame Beast'").fetchone())
                self.assertFalse(db.execute("SELECT 1 FROM training_candidates WHERE name='Growl'").fetchone())
                self.assertFalse(db.execute("SELECT 1 FROM training_candidates WHERE name='Trueshot Aura'").fetchone())
            names = {row["name"] for row in query(dbfile,PID,20)}
            self.assertIn("Aimed Shot",names)
            self.assertIn("Arcane Shot",names)
            self.assertNotIn("Volley",names)
            self.assertTrue(all(row["compatibility"]=="reference_only_until_build_review" for row in query(dbfile,PID,60)))
            with self.assertRaises(FileExistsError): build(dbfile,[PACK])

    def test_wrong_edition_rejected(self):
        with tempfile.TemporaryDirectory() as td:
            p = json.loads(PACK.read_text(encoding="utf-8"))
            p["edition"]="other"
            bad=Path(td)/"bad.json"
            bad.write_text(json.dumps(p),encoding="utf-8")
            output=Path(td)/"bad.sqlite"
            with self.assertRaises(ValueError): build(output,[bad])
            self.assertFalse(output.exists())

if __name__=="__main__":
    unittest.main()
