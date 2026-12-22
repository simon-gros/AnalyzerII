"""Run with python -m unittest discover -s game-data -p test_database.py."""
import json
import sqlite3
import sys
import subprocess
from contextlib import closing
import tempfile
import unittest
from pathlib import Path
from build_database import build, query, query_entities, xp_to_next, ROOT
from grinding_profiles import inspect_profile

PACK = ROOT / "packs" / "hunter-2026-12-12-v1.json"
PID = "hunter-2026-12-12-v1"

class DatabaseTest(unittest.TestCase):
    def test_level_experience_table(self):
        pid = "forever-progression-2026-12-21-v1"
        with tempfile.TemporaryDirectory() as td:
            dbfile = Path(td)/"test.sqlite"
            build(dbfile,[ROOT/"packs"/(pid+".json")])
            with closing(sqlite3.connect(dbfile)) as db, db:
                self.assertEqual(db.execute("PRAGMA foreign_key_check").fetchall(),[])
                rows = db.execute("SELECT level,xp_to_next FROM level_experience WHERE pack_id=? ORDER BY level",(pid,)).fetchall()
                self.assertEqual([r[0] for r in rows], list(range(1,60)))
                xp = [r[1] for r in rows]
                self.assertTrue(all(a < b for a, b in zip(xp, xp[1:])))
                # Published cumulative checkpoints: total XP to reach 10, 20, 30, 40, 50 and 60.
                self.assertEqual([sum(xp[:n-1]) for n in (10,20,30,40,50,60)], [27600,167200,499000,1154400,2306100,4084700])
                self.assertEqual(db.execute("SELECT count(*) FROM level_experience_corroboration WHERE pack_id=?",(pid,)).fetchone()[0],118)
            self.assertEqual(xp_to_next(dbfile,pid,3), {"level":3,"xp_to_next":1400,"confidence":"corroborated_reference","source_id":"wfl-xp-table","compatibility":"reference_only_until_build_review","corroborations":2})
            self.assertEqual(xp_to_next(dbfile,pid,59)["xp_to_next"],209800)
            self.assertIsNone(xp_to_next(dbfile,pid,60))
            for bad in (0,61):
                with self.assertRaises(ValueError): xp_to_next(dbfile,pid,bad)
            with self.assertRaises(ValueError): xp_to_next(dbfile,"missing-pack",3)


    def test_level_experience_rejects_malformed_rows(self):
        # Review probes: each mutates only the level 3 row of a temporary copy of the pack.
        pid = "forever-progression-2026-12-21-v1"
        shipped = json.loads((ROOT/"packs"/(pid+".json")).read_text(encoding="utf-8"))
        cases = {
            "text amount": {"xp_to_next": "unknown"},
            "fractional amount": {"xp_to_next": 9.5},
            "boolean amount": {"xp_to_next": True},
            "zero amount": {"xp_to_next": 0},
            "oversized amount": {"xp_to_next": 2**63},
            "fractional level": {"level": 3.5},
            "boolean level": {"level": True},
            "level 60": {"level": 60},
            "unsupported confidence": {"confidence": "observed"},
            "corroborated without support": {"corroboration": []},
            "self corroboration": {"corroboration": ["wfl-xp-table"]},
            "repeated corroboration": {"corroboration": ["gfl-experience", "gfl-experience"]},
            "unknown source": {"source": "nowhere"},
        }
        for name, change in cases.items():
            with self.subTest(name), tempfile.TemporaryDirectory() as td:
                pack = json.loads(json.dumps(shipped))
                row = next(x for x in pack["level_experience"] if x["level"] == 3)
                row.update(change)
                path = Path(td)/"pack.json"
                path.write_text(json.dumps(pack), encoding="utf-8")
                dbfile = Path(td)/"test.sqlite"
                with self.assertRaises(ValueError): build(dbfile,[path])
                self.assertFalse(dbfile.exists(), "invalid pack leaves no database")
        # Candidate rows need no corroboration.
        with tempfile.TemporaryDirectory() as td:
            pack = json.loads(json.dumps(shipped))
            row = next(x for x in pack["level_experience"] if x["level"] == 3)
            row.update(confidence="candidate_reference", corroboration=[])
            path = Path(td)/"pack.json"
            path.write_text(json.dumps(pack), encoding="utf-8")
            build(Path(td)/"ok.sqlite",[path])
            self.assertEqual(xp_to_next(Path(td)/"ok.sqlite",pid,3)["corroborations"],0)

    def test_ability_ranks_reject_malformed_rows(self):
        # Audit 2026-12-22 #7: each probe mutates only Scare Beast rank 1 (level 14) in a temporary copy.
        shipped = json.loads(PACK.read_text(encoding="utf-8"))
        ability = next(a for a in shipped["abilities"] if a["name"] == "Scare Beast")
        self.assertEqual(ability["ranks"][0]["required_level"], 14)
        other = next(s["id"] for s in shipped["sources"] if s["id"] != ability["source"])
        cases = {
            "boolean required level": {"required_level": True},
            "fractional required level": {"required_level": 2.5},
            "required level 61": {"required_level": 61},
            "text rank": {"rank": "unknown"},
            "boolean rank": {"rank": True},
            "negative rank": {"rank": -1},
            "corroborated without support": {"confidence": "corroborated_reference", "corroboration": []},
            "self corroboration": {"confidence": "corroborated_reference", "corroboration": [ability["source"]]},
            "repeated corroboration": {"confidence": "corroborated_reference", "corroboration": [other, other]},
            "unknown corroboration": {"corroboration": ["nowhere"]},
            "unsupported confidence": {"confidence": "observed"},
            "text provider id": {"provider_id": "1"},
        }
        def write(td, change):
            pack = json.loads(json.dumps(shipped))
            next(a for a in pack["abilities"] if a["key"] == ability["key"])["ranks"][0].update(change)
            path = Path(td)/"pack.json"
            path.write_text(json.dumps(pack), encoding="utf-8")
            return path
        for name, change in cases.items():
            with self.subTest(name), tempfile.TemporaryDirectory() as td:
                dbfile = Path(td)/"test.sqlite"
                with self.assertRaises(ValueError): build(dbfile,[write(td, change)])
                self.assertFalse(dbfile.exists(), "invalid pack leaves no database")
        # Legitimate unknown level and rank zero still build; an unknown level is never a training candidate.
        with tempfile.TemporaryDirectory() as td:
            dbfile = Path(td)/"ok.sqlite"
            build(dbfile,[write(td, {"required_level": None, "rank": 0})])
            self.assertFalse(any(r["name"] == "Scare Beast" for r in query(dbfile, PID, 60) if r["rank"] == 0))
            with closing(sqlite3.connect(dbfile)) as db, db:
                self.assertEqual(db.execute("SELECT typeof(rank), typeof(required_level) FROM ability_rank WHERE pack_id=? AND ability_key=? AND rank=0",
                    (PID, ability["key"])).fetchone(), ("integer", "null"))
        with tempfile.TemporaryDirectory() as td:
            dbfile = Path(td)/"ok.sqlite"
            build(dbfile,[write(td, {"confidence": "corroborated_reference", "corroboration": [other]})])
            self.assertFalse(any(r["name"] == "Scare Beast" for r in query(dbfile, PID, 3)), "level 14 rank stays out of a level 3 query")

    def test_schema_enforces_integer_storage(self):
        with tempfile.TemporaryDirectory() as td, closing(sqlite3.connect(Path(td)/"s.sqlite")) as db, db:
            db.executescript((ROOT/"schema.sql").read_text(encoding="utf-8"))
            db.execute("INSERT INTO pack VALUES('p','forever','en-US','x',NULL,'x','c','c')")
            db.execute("INSERT INTO source VALUES('p','s','u','t','x',NULL,NULL,'l','n')")
            for level, xp in ((3, "unknown"), (3, 9.5), (3.5, 100)):
                with self.assertRaises(sqlite3.IntegrityError):
                    db.execute("INSERT INTO level_experience VALUES('p',?,?,'candidate_reference','s')", (level, xp))
            db.execute("INSERT INTO class_definition VALUES('p','hunter','Hunter',NULL,'s','{}')")
            db.execute("INSERT INTO ability VALUES('p','a','hunter','A','t','class','s')")
            for rank, level in ((2.5, 10), ("unknown", 10), (1, 2.5), (1, "unknown"), (1, 61)):
                with self.assertRaises(sqlite3.IntegrityError):
                    db.execute("INSERT INTO ability_rank VALUES('p','a',?,?,'character','trainer_candidate','candidate_reference',NULL,NULL,NULL)", (rank, level))
            db.execute("INSERT INTO ability_rank VALUES('p','a',0,NULL,'character','unknown','candidate_reference',NULL,NULL,NULL)")

    def test_xp_query_requires_progression_pack(self):
        with tempfile.TemporaryDirectory() as td:
            dbfile = Path(td)/"all.sqlite"
            build(dbfile, sorted((ROOT/"packs").glob("*.json")))
            with self.assertRaisesRegex(ValueError, "no level experience"):
                xp_to_next(dbfile,PID,3)
            run = subprocess.run([sys.executable,"-I",str(ROOT/"build_database.py"),"--output",str(dbfile),"--xp-level","3"],
                                 capture_output=True,text=True)
            self.assertEqual(run.returncode,2)
            self.assertIn("--xp-level requires --pack-id",run.stderr)

    def test_seed_and_candidate_boundary(self):
        with tempfile.TemporaryDirectory() as td:
            dbfile = Path(td)/"test.sqlite"
            build(dbfile,[PACK])
            with closing(sqlite3.connect(dbfile)) as db, db:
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
            with closing(sqlite3.connect(dbfile)) as db, db:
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

    def test_grinding_profile_reference_resolution(self):
        profile = ROOT/"grinding-profiles"/"thendal-grove-juvenile-vuldren-xp-3-to-4.json"
        with tempfile.TemporaryDirectory() as td:
            dbfile = Path(td)/"test.sqlite"
            build(dbfile, sorted((ROOT/"packs").glob("*.json")))
            result = inspect_profile(dbfile, profile)
            self.assertEqual(result["target"]["provider_id"], 250873)
            self.assertEqual(result["target"]["metadata"]["level_min"], 1)
            self.assertEqual(result["area"]["name"], "Thendal Grove")
            self.assertEqual(result["profile"]["goal"]["target_level"], 4)
            self.assertIsNone(result["live_state"])
            self.assertFalse(result["eligibility_verified"])
            self.assertFalse(result["build_compatibility_verified"])
            bad = json.loads(profile.read_text(encoding="utf-8"))
            bad["target"]["key"] = "vuldren"
            invalid = Path(td)/"invalid.json"
            invalid.write_text(json.dumps(bad), encoding="utf-8")
            with self.assertRaises(ValueError):
                inspect_profile(dbfile, invalid)
            bad = json.loads(profile.read_text(encoding="utf-8"))
            bad["goal"]["target_level"] = 3
            invalid.write_text(json.dumps(bad), encoding="utf-8")
            with self.assertRaises(ValueError):
                inspect_profile(dbfile, invalid)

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
