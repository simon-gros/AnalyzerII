"""Offline reference-pack builder/query. Python 3.11+ standard library; no game/network dependency."""
import argparse
import json
import sqlite3
from pathlib import Path

ROOT = Path(__file__).resolve().parent

def build(output, packs):
    output = Path(output)
    if output.exists():
        raise FileExistsError(f"Refusing to overwrite {output}")
    output.parent.mkdir(parents=True, exist_ok=True)
    # Reserve the destination atomically; cleanup only a file created here.
    with output.open("xb"):
        pass
    try:
        with sqlite3.connect(output) as db:
            db.executescript((ROOT / "schema.sql").read_text(encoding="utf-8"))
            for path in packs:
                p = json.loads(Path(path).read_text(encoding="utf-8"))
                if p["schema_version"] != 1 or p["edition"] != "forever":
                    raise ValueError("Unsupported schema or edition")
                k = p["pack_id"]
                db.execute("INSERT INTO pack VALUES(?,?,?,?,?,?,?,?)", (k,p["edition"],p["locale"],p["as_of"],p["source_build"],p["retrieved"],p["compatibility"],p["coverage"]))
                for s in p["sources"]:
                    db.execute("INSERT INTO source VALUES(?,?,?,?,?,?,?,?,?)", (k,s["id"],s["url"],s["title"],s["retrieved"],s["as_of"],s["build"],s["license"],s["note"]))
                for c in p["classes"]:
                    db.execute("INSERT INTO class_definition VALUES(?,?,?,?,?,?)", (k,c["key"],c["name"],c["provider_id"],c["source"],json.dumps(c,ensure_ascii=False)))
                for a in p["abilities"]:
                    db.execute("INSERT INTO ability VALUES(?,?,?,?,?,?,?)", (k,a["key"],a["class_key"],a["name"],a["tree"],a["scope"],a["source"]))
                    for v in a["ranks"]:
                        detail = v.get("detail")
                        db.execute("INSERT INTO ability_rank VALUES(?,?,?,?,?,?,?,?,?,?)", (k,a["key"],v["rank"],v["required_level"],v["level_scope"],v["acquisition"],v["confidence"],v["provider_id"],json.dumps(detail,ensure_ascii=False) if detail else None,detail["source"] if detail else None))
                        for s in v.get("corroboration",[]):
                            db.execute("INSERT INTO rank_corroboration VALUES(?,?,?,?)", (k,a["key"],v["rank"],s))
                for c in p.get("conflicts",[]):
                    db.execute("INSERT INTO conflict VALUES(?,?,?,?,?)", (k,c["ability"],c["rank"],c["source"],c["note"]))
                for e in p.get("entities",[]):
                    db.execute("INSERT INTO entity_definition VALUES(?,?,?,?,?,?,?,?)", (k,e["kind"],e["key"],e["name"],e.get("provider_id"),e.get("variant",""),e["source"],json.dumps(e.get("metadata",{}),ensure_ascii=False)))
                for e in p.get("relations",[]):
                    db.execute("INSERT INTO entity_relation VALUES(?,?,?,?,?,?,?,?)", (k,e["from_kind"],e["from_key"],e["predicate"],e["to_kind"],e["to_key"],e["source"],json.dumps(e.get("metadata",{}),ensure_ascii=False)))
            if db.execute("PRAGMA foreign_key_check").fetchall() or db.execute("PRAGMA integrity_check").fetchone()[0] != "ok":
                raise ValueError("Database integrity check failed")
    except BaseException:
        output.unlink(missing_ok=True)
        raise

def query(path, pack, level):
    if not 1 <= level <= 60:
        raise ValueError("Level out of range")
    with sqlite3.connect(Path(path).resolve().as_uri() + "?mode=ro", uri=True) as db:
        db.row_factory = sqlite3.Row
        if not db.execute("SELECT 1 FROM pack WHERE id=?", (pack,)).fetchone():
            raise ValueError("Unknown pack")
        return [dict(row) for row in db.execute("SELECT * FROM training_candidates WHERE pack_id=? AND required_level<=? ORDER BY required_level,name,rank", (pack,level))]

if __name__ == "__main__":
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--output", type=Path, default=ROOT / "reference.sqlite")
    ap.add_argument("--pack", type=Path, action="append", help="Repeat to add curated packs")
    ap.add_argument("--level", type=int, help="Query candidate trainer ranks instead of building")
    ap.add_argument("--pack-id", default="hunter-2026-12-12-v1")
    args = ap.parse_args()
    if args.level is not None:
        print(json.dumps(query(args.output,args.pack_id,args.level),ensure_ascii=False,indent=2))
    else:
        build(args.output, args.pack or sorted((ROOT/"packs").glob("*.json")))
        print(f"Built {args.output}")
