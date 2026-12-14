"""Inspect a manual grinding profile against the existing offline SQLite reference database."""
import argparse
import json
import sqlite3
from contextlib import closing
from pathlib import Path

METRICS = {"confirmed_kills", "xp_gained", "gross_currency_received", "named_item_units",
           "elapsed_seconds", "active_seconds", "coverage"}

def inspect_profile(database, profile):
    """Resolve exact pack-scoped references; never infer character state or game eligibility."""
    p = json.loads(Path(profile).read_text(encoding="utf-8"))
    if p.get("schema_version") != 1 or p.get("edition") != "forever" or p.get("activity") != "manual_grinding":
        raise ValueError("Unsupported profile")
    if not isinstance(p.get("id"), str) or not p["id"] or type(p.get("revision")) is not int or p["revision"] < 1:
        raise ValueError("Invalid profile identity")
    ctx, goal = p["character_context"], p["goal"]
    low, high = ctx["suggested_min_level"], ctx["suggested_max_level"]
    if type(low) is not int or type(high) is not int or not 1 <= low <= high <= 60:
        raise ValueError("Invalid recommended level range")
    if goal["kind"] == "character_level":
        n = goal["target_level"]
        if type(n) is not int or not high < n <= 60:
            raise ValueError("Invalid level goal")
    elif goal["kind"] in {"xp_gained", "gross_currency_received", "confirmed_kills", "named_item_units"}:
        n = goal["amount"]
        if type(n) is not int or n <= 0:
            raise ValueError("Invalid quantity goal")
    else:
        raise ValueError("Unsupported goal")
    metrics = p["metrics"]
    if not isinstance(metrics, list) or not metrics or any(m not in METRICS for m in metrics) or len(set(metrics)) != len(metrics):
        raise ValueError("Invalid metric selection")
    with closing(sqlite3.connect(Path(database).resolve().as_uri() + "?mode=ro", uri=True)) as db:
        db.row_factory = sqlite3.Row
        if db.execute("PRAGMA user_version").fetchone()[0] != 1:
            raise ValueError("Unsupported database schema")
        def resolve(ref, kind):
            if ref["kind"] != kind:
                raise ValueError("Wrong reference kind")
            row = db.execute(
                "SELECT e.*, p.compatibility, p.source_build, s.url AS source_url "
                "FROM entity_definition e JOIN pack p ON p.id=e.pack_id "
                "JOIN source s ON s.pack_id=e.pack_id AND s.id=e.source_id "
                "WHERE e.pack_id=? AND e.kind=? AND e.key=? AND p.edition=? AND p.locale=?",
                (ref["pack_id"], kind, ref["key"], p["edition"], p["locale"])).fetchone()
            if row is None:
                raise ValueError("Unresolved profile reference")
            result = dict(row)
            result["metadata"] = json.loads(result["metadata"])
            return result
        target, zone, area = (resolve(p[key], kind) for key, kind in
                              (("target", "npc"), ("zone", "zone"), ("area", "area")))
        if target["metadata"].get("zone") != zone["key"] or area["metadata"].get("zone") != zone["key"] or target["metadata"].get("area") != area["key"]:
            raise ValueError("Inconsistent spot references")
        quests = [resolve(q, "quest") for q in p.get("related_quests", [])]
        for q in quests:
            if q["metadata"].get("zone") != zone["key"]:
                raise ValueError("Inconsistent related quest zone")
        if goal["kind"] == "named_item_units":
            resolve(goal["item"], "item")
        return {"profile": p, "target": target, "zone": zone, "area": area, "related_quests": quests,
                "live_state": None, "eligibility_verified": False, "build_compatibility_verified": False}

if __name__ == "__main__":
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--database", type=Path, required=True)
    ap.add_argument("--profile", type=Path, required=True)
    args = ap.parse_args()
    print(json.dumps(inspect_profile(args.database, args.profile), ensure_ascii=False, indent=2))
