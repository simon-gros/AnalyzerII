# Grinding profiles

Versioned user-selectable activity definitions, separate from P04 screen calibration profiles, the Game Database and the observation ledger. The first example is [Thendal Grove — Juvenile Vuldren (level 3 to 4)](thendal-grove-juvenile-vuldren-xp-3-to-4.json). It references typed pack-scoped identities rather than duplicating NPC stats or assigning a character's actual state. The NPC supplement and existing starter region pack resolve through the same SQLite projection. Profile goals are user preferences; reference compatibility is still unverified.

Inspect the profile offline after building the database with all packs:

```powershell
python game-data/build_database.py --output game-data/reference-v3.sqlite
python game-data/grinding_profiles.py --database game-data/reference-v3.sqlite --profile game-data/grinding-profiles/thendal-grove-juvenile-vuldren-xp-3-to-4.json
python -m unittest discover -s game-data -p test_database.py
```

The inspector only validates and resolves references. It does not start a live session, automate movement, targeting, fighting or looting, or decide if the player is actually at the spot. Future Combat view uses the same local reference reader, event ledger and explicit session controls. User-created profiles belong in local application data and may be exported without character identifiers. No automatic profile switching or commands. See [Combat profiles](../../docs/COMBAT_PROFILES.md).
