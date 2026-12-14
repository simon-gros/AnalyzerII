"""Run with python -m unittest discover -s game-data -p test_database.py."""
import json
import sqlite3
import tempfile
import unittest
from pathlib import Path
from build_database import build, query, query_entities, ROOT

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

    def test_skyborne_pack_and_relationships(self):
        pack_id = "skyborne-alliance-zephras-2026-12-14-v1"
        with tempfile.TemporaryDirectory() as td:
            dbfile = Path(td)/"test.sqlite"
            build(dbfile,[PACK, ROOT/"packs"/(pack_id+".json")])
            with sqlite3.connect(dbfile) as db:
                self.assertEqual(db.execute("PRAGMA integrity_check").fetchone()[0],"ok")
                self.assertEqual(db.execute("PRAGMA foreign_key_check").fetchall(),[])
                self.assertEqual(db.execute("SELECT count(*) FROM entity_definition WHERE pack_id=?", (pack_id,)).fetchone()[0],220)
                self.assertEqual(db.execute("SELECT count(*) FROM entity_relation WHERE pack_id=?", (pack_id,)).fetchone()[0],269)
                self.assertEqual(db.execute("SELECT count(*) FROM ability_rank").fetchone()[0],277)
            taming = query_entities(dbfile,pack_id,"quest","Taming the Beast",10)
            self.assertEqual({row["provider_id"] for row in taming},{94007,94978,94979,94013})
            self.assertFalse(query_entities(dbfile,pack_id,"quest","Taming the Beast",9))
            trainers = query_entities(dbfile,pack_id,"npc","Quickgale")
            self.assertEqual(len(trainers),2)
            self.assertEqual(len(query_entities(dbfile,pack_id,"racial_ability")),4)
            self.assertFalse(query_entities(dbfile,pack_id,"quest","Skysight"))
            self.assertEqual(len(query_entities(dbfile,pack_id,"quest","Exploring the Alliance")),1)
            self.assertFalse(query_entities(dbfile,pack_id,"quest","Exploring the Alliance",15))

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
