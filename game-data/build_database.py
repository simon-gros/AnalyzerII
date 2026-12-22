"""Offline reference-pack builder/query. Python 3.11+ standard library; no game/network dependency."""
import argparse
import json
import sqlite3
from contextlib import closing
from pathlib import Path

ROOT = Path(__file__).resolve().parent

def _exact_int(value, low, high, field):
    """Exact Python int (bool excluded) within [low, high]; JSON floats, text and booleans are rejected."""
    if type(value) is not int or not low <= value <= high:
        raise ValueError(f"{field} must be an integer in {low}..{high}, got {value!r}")
    return value

def _level_experience(x, sources):
    """Validated (level, xp_to_next, confidence, source, corroboration) for one level_experience row."""
    level = _exact_int(x.get("level"), 1, 59, "level_experience.level")
    xp = _exact_int(x.get("xp_to_next"), 1, 2**63 - 1, f"level {level} xp_to_next")
    confidence = x.get("confidence")
    if confidence not in ("candidate_reference", "corroborated_reference"):
        raise ValueError(f"level {level} confidence {confidence!r} is not supported")
    source = x.get("source")
    corroboration = x.get("corroboration", [])
    if source not in sources or not isinstance(corroboration, list) or any(s not in sources for s in corroboration):
        raise ValueError(f"level {level} references an unknown source")
    if len(set(corroboration)) != len(corroboration) or source in corroboration:
        raise ValueError(f"level {level} repeats a source in its corroboration")
    if confidence == "corroborated_reference" and not corroboration:
        raise ValueError(f"level {level} claims corroboration without a distinct supporting source")
    return level, xp, confidence, source, corroboration

def _ability_rank(v, ability, sources):
    """Validated (rank, required_level, confidence, provider_id, corroboration) for one ability rank.
    Unknown required levels stay None; rank 0 is allowed. Corroborated ranks need distinct supporting
    sources other than the ability's own source (audit 2026-12-22 #7)."""
    key = ability.get("key")
    rank = _exact_int(v.get("rank"), 0, 1000, f"{key} rank")
    required = v.get("required_level")
    if required is not None:
        required = _exact_int(required, 1, 60, f"{key} rank {rank} required_level")
    provider = v.get("provider_id")
    if provider is not None:
        provider = _exact_int(provider, 1, 2**63 - 1, f"{key} rank {rank} provider_id")
    confidence = v.get("confidence")
    if confidence not in ("candidate_reference", "corroborated_reference"):
        raise ValueError(f"{key} rank {rank} confidence {confidence!r} is not supported")
    corroboration = v.get("corroboration", [])
    if not isinstance(corroboration, list) or any(s not in sources for s in corroboration):
        raise ValueError(f"{key} rank {rank} references an unknown source")
    if len(set(corroboration)) != len(corroboration) or ability.get("source") in corroboration:
        raise ValueError(f"{key} rank {rank} repeats a source in its corroboration")
    if confidence == "corroborated_reference" and not corroboration:
        raise ValueError(f"{key} rank {rank} claims corroboration without a distinct supporting source")
    return rank, required, confidence, provider, corroboration

def build(output, packs):
    output = Path(output)
    if output.exists():
        raise FileExistsError(f"Refusing to overwrite {output}")
    output.parent.mkdir(parents=True, exist_ok=True)
    # Reserve the destination atomically; cleanup only a file created here.
    with output.open("xb"):
        pass
    try:
        with closing(sqlite3.connect(output)) as db, db:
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
                sources = {s["id"] for s in p["sources"]}
                for a in p["abilities"]:
                    db.execute("INSERT INTO ability VALUES(?,?,?,?,?,?,?)", (k,a["key"],a["class_key"],a["name"],a["tree"],a["scope"],a["source"]))
                    for v in a["ranks"]:
                        rank, required, confidence, provider, corroboration = _ability_rank(v, a, sources)
                        detail = v.get("detail")
                        db.execute("INSERT INTO ability_rank VALUES(?,?,?,?,?,?,?,?,?,?)", (k,a["key"],rank,required,v["level_scope"],v["acquisition"],confidence,provider,json.dumps(detail,ensure_ascii=False) if detail else None,detail["source"] if detail else None))
                        for s in corroboration:
                            db.execute("INSERT INTO rank_corroboration VALUES(?,?,?,?)", (k,a["key"],rank,s))
                for c in p.get("conflicts",[]):
                    db.execute("INSERT INTO conflict VALUES(?,?,?,?,?)", (k,c["ability"],c["rank"],c["source"],c["note"]))
                for e in p.get("entities",[]):
                    db.execute("INSERT INTO entity_definition VALUES(?,?,?,?,?,?,?,?)", (k,e["kind"],e["key"],e["name"],e.get("provider_id"),e.get("variant",""),e["source"],json.dumps(e.get("metadata",{}),ensure_ascii=False)))
                for x in p.get("level_experience",[]):
                    level, xp, confidence, source, corroboration = _level_experience(x, sources)
                    db.execute("INSERT INTO level_experience VALUES(?,?,?,?,?)", (k,level,xp,confidence,source))
                    for s in corroboration:
                        db.execute("INSERT INTO level_experience_corroboration VALUES(?,?,?)", (k,level,s))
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
    with closing(sqlite3.connect(Path(path).resolve().as_uri() + "?mode=ro", uri=True)) as db, db:
        db.row_factory = sqlite3.Row
        if not db.execute("SELECT 1 FROM pack WHERE id=?", (pack,)).fetchone():
            raise ValueError("Unknown pack")
        return [dict(row) for row in db.execute("SELECT * FROM training_candidates WHERE pack_id=? AND required_level<=? ORDER BY required_level,name,rank", (pack,level))]

def xp_to_next(path, pack, level):
    """Reference XP needed to advance from `level` to the next, with provenance; None when the
    pack has no row (including the level cap). A reference value, not the character's observed state.
    """
    if not 1 <= level <= 60:
        raise ValueError("Level out of range")
    with closing(sqlite3.connect(Path(path).resolve().as_uri() + "?mode=ro", uri=True)) as db, db:
        db.row_factory = sqlite3.Row
        if not db.execute("SELECT 1 FROM pack WHERE id=?", (pack,)).fetchone():
            raise ValueError("Unknown pack")
        if not db.execute("SELECT 1 FROM level_experience WHERE pack_id=?", (pack,)).fetchone():
            raise ValueError(f"Pack {pack} has no level experience data; select a progression pack with --pack-id")
        row = db.execute("SELECT x.level,x.xp_to_next,x.confidence,x.source_id,p.compatibility,(SELECT count(*) FROM level_experience_corroboration c WHERE c.pack_id=x.pack_id AND c.level=x.level) AS corroborations FROM level_experience x JOIN pack p ON p.id=x.pack_id WHERE x.pack_id=? AND x.level=?", (pack,level)).fetchone()
        return dict(row) if row else None

def query_entities(path, pack, kind=None, name=None, level=None):
    """Read curated entity definitions; level filters quests by known minimum or nominal level.
    Nominal level is not eligibility. Unknown levels remain available in unfiltered queries.
    """
    if level is not None and (kind != "quest" or not 1 <= level <= 60):
        raise ValueError("Quest level filter requires --kind quest and level 1–60")
    with closing(sqlite3.connect(Path(path).resolve().as_uri() + "?mode=ro", uri=True)) as db, db:
        db.row_factory = sqlite3.Row
        if not db.execute("SELECT 1 FROM pack WHERE id=?", (pack,)).fetchone():
            raise ValueError("Unknown pack")
        sql = "SELECT e.*, p.compatibility, s.url AS source_url FROM entity_definition e JOIN pack p ON p.id=e.pack_id JOIN source s ON s.pack_id=e.pack_id AND s.id=e.source_id WHERE e.pack_id=?"
        args = [pack]
        if kind is not None:
            sql += " AND e.kind=?"
            args.append(kind)
        if name is not None:
            sql += " AND instr(lower(e.name),lower(?))>0"
            args.append(name)
        if level is not None:
            sql += " AND COALESCE(json_extract(e.metadata,'$.minimum_level'),json_extract(e.metadata,'$.quest_level'))<=?"
            args.append(level)
        sql += " ORDER BY e.kind, e.name, e.key"
        rows = [dict(row) for row in db.execute(sql,args)]
        for row in rows:
            row["metadata"] = json.loads(row["metadata"])
        return rows

if __name__ == "__main__":
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--output", type=Path, default=ROOT / "reference.sqlite")
    ap.add_argument("--pack", type=Path, action="append", help="Repeat to add curated packs")
    ap.add_argument("--level", type=int, help="Query candidate trainer ranks instead of building")
    ap.add_argument("--pack-id", help="Pack to query (rank/entity queries default to hunter-2026-12-12-v1; --xp-level requires it)")
    ap.add_argument("--entities", action="store_true", help="Query curated reference entities")
    ap.add_argument("--xp-level", type=int, help="Query reference XP from this level to the next")
    ap.add_argument("--kind", help="Entity kind, e.g. quest, npc, area, racial_ability")
    ap.add_argument("--name", help="Case-insensitive entity name substring")
    args = ap.parse_args()
    if args.xp_level is None and args.pack_id is None:
        args.pack_id = "hunter-2026-12-12-v1"
    if args.xp_level is not None:
        if args.pack_id is None:
            ap.error("--xp-level requires --pack-id, e.g. forever-progression-2026-12-21-v1")
        print(json.dumps(xp_to_next(args.output,args.pack_id,args.xp_level),ensure_ascii=False,indent=2))
    elif args.entities:
        print(json.dumps(query_entities(args.output,args.pack_id,args.kind,args.name,args.level),ensure_ascii=False,indent=2))
    elif args.level is not None:
        print(json.dumps(query(args.output,args.pack_id,args.level),ensure_ascii=False,indent=2))
    else:
        build(args.output, args.pack or sorted((ROOT/"packs").glob("*.json")))
        print(f"Built {args.output}")
