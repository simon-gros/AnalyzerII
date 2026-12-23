using System.Globalization;
using AnalyzerII.Core.Profiles;
using AnalyzerII.Core.Ocr;
using AnalyzerII.Core.Replay;
using AnalyzerII.Core.Shell;

/// <summary>
/// Combat HUD: the native HUD plan through HudReader on synthetic unit frames, the fight tracker's
/// rules, HudWatch crop alternation with a fake OCR worker, and a replay of readings measured on
/// four live recordings (tests/fixtures/hud/live_rows.tsv) through the native number tracks and
/// the fight tracker, against fights verified by eye on the recorded frames.
/// </summary>
internal static class HudTests
{
    private const int W = 600, H = 300;
    private const ulong S = 1_000_000_000;

    public static int Run(List<string> failures)
    {
        var count = 0;
        void Check(bool ok, string description) { count++; if (!ok) failures.Add("Hud: " + description); }
        Reader(Check);
        Tracker(Check);
        Resources(Check);
        Levels(Check);
        foreach (var (read, expected) in new (string?, string?)[] { ("Prideclaw", "Prideclaw"), (" Galestrider ", "Galestrider"),
                     ("Teeri Wellwind", "Teeri Wellwind"), ("Gul'gara the Insatiable", "Gul'gara the Insatiable"), ("Blood-Fang", "Blood-Fang"),
                     ("/ulgara the Insatiable", null), ("|Prideclaw", null), ("Pride:claw", null), ("x", null), ("", null), (null, null), ("Two  spaces", null) })
            Check(HudWatch.CleanName(read) == expected, $"target name read '{read}' -> '{expected}'");
        AuditFights(Check);
        AuditCrits(Check);
        Watch(Check).GetAwaiter().GetResult();
        Replay(Check);
        return count;
    }

    // Gameplay review: the first badge is a baseline; one milestone per level reached in continuous view.
    private static void Levels(Action<bool, string> check)
    {
        var t = new CombatTracker();
        ulong f = 0;
        void Seen(ulong ns) => t.Observe(new HudSnapshot(++f, ns) { PlayerHealthBp = 9000 });
        LevelChanged[] Read(ulong ns, int level) { Seen(ns); return [.. t.ObserveLevel(ns, level).OfType<LevelChanged>()]; }
        check(Read(S, 4) is [{ Kind: LevelKind.Baseline, From: null, To: 4 }] && t.LastLevelKind == LevelKind.Baseline,
            "starting at level 4 is a baseline, not an achievement");
        check(Read(2 * S, 5).Length == 0 && Read(3 * S, 5) is [{ Kind: LevelKind.Reached, From: 4, To: 5 }], "4 to 5 confirmed once");
        check(Read(4 * S, 4).Length == 0 && Read(5 * S, 4) is [{ Kind: LevelKind.Correction, To: 4 }]
            && Read(6 * S, 5).Length == 0 && Read(7 * S, 5) is [{ Kind: LevelKind.Correction, To: 5 }],
            "a reread down and back up never repeats the milestone");
        check(Read(8 * S, 6).Length == 0 && Read(9 * S, 6) is [{ Kind: LevelKind.Reached, To: 6 }], "the next new level is a milestone");
        // Player frame out of view for 11 s (loading screen, relog): the next badge is a new baseline.
        t.Observe(new HudSnapshot(++f, 15 * S) { PlayerHealthBp = null });
        check(Read(21 * S, 9).Length == 0 && Read(22 * S, 9) is [{ Kind: LevelKind.Rebaseline, From: 6, To: 9 }]
            && Read(23 * S, 10).Length == 0 && Read(24 * S, 10) is [{ Kind: LevelKind.Reached, To: 10 }],
            "after a gap a different badge is a new baseline; continuous view resumes milestones");
        var same = new CombatTracker();
        same.Observe(new HudSnapshot(1, S) { PlayerHealthBp = 9000 });
        same.ObserveLevel(S, 3);
        same.Observe(new HudSnapshot(2, 20 * S) { PlayerHealthBp = 9000 });
        check(same.ObserveLevel(20 * S, 3).Count == 0 && same.ObserveLevel(21 * S, 4).Count == 0
            && same.ObserveLevel(22 * S, 4) is [LevelChanged { Kind: LevelKind.Reached }],
            "an unchanged badge after a gap restores continuity");
        var notes = new (ulong, string)[] { (3 * S, ShellViewModel.Describe(new LevelChanged(3 * S, 4, 5))),
            (S, ShellViewModel.Describe(new LevelChanged(S, null, 4) { Kind = LevelKind.Baseline })) };
        var shown = new CombatDashboard().Render(t, null, null, 0, true, notes: notes);
        check(shown.Timeline.Select(e => e.Text).SequenceEqual(["Level 5 reached", "Level 4 at watch start (baseline)"])
            && shown.Tiles.Single(x => x.Id == "level") is { Value: "10", Detail: "Reached during this watch" },
            "Activity and the level card say whether the level was reached or already present");
    }

    // December 22 audit #6: critical height belongs to one live track, and its state is released.
    private static void AuditCrits(Action<bool, string> check)
    {
        var cal = new NumberCalibration(HitKind.DealtPhysical, 0xFFFFFF, 30, 56, 1_500_000_000UL);
        static (NumberLine, uint?) At(uint x, uint glyph, uint? value) =>
            (new NumberLine(new TextBox(x, 400, glyph, glyph), new TextBox(x, 400, glyph, glyph), 2, glyph), value);
        foreach (var (pair, label) in new[] { (new[] { At(100, 90, 25), At(900, 90, 31) }, "two 90 px"),
                     (new[] { At(100, 56, 20), At(900, 90, 31) }, "56 then 90 px"), (new[] { At(100, 90, 31), At(900, 56, 20) }, "90 then 56 px") })
        {
            var tracks = new NumberTracks(cal);
            var hits = tracks.Step(1, S, pair);
            check(hits.Count == 2 && hits.All(h => h.Critical == (h.Value == 25 || h.Value == 31)),
                $"{label} first seen together keep their own critical flags ({string.Join(", ", hits)})");
        }
        var held = new NumberTracks(cal);
        var peak = 0;
        for (ulong f = 1; f <= 30; f++)
        {
            // Two hits stay visible for a second, then new pairs keep arriving for the rest of the run.
            var y = (uint)(f % 6) * 2;
            held.Step(f, f * S / 5, [At(100 + y, 90, (uint)(10 + f / 6)), At(900 + y, 56, (uint)(40 + f / 6))]);
            peak = Math.Max(peak, held.RetainedHeights);
        }
        held.Step(31, 30 * S, []);
        check(peak <= 4 && held.RetainedHeights == 0, $"retained heights stay bounded by live tracks and are released on expiry (peak {peak})");
    }

    // December 22 audit #2, #3 and #5: boundaries, frozen fight evidence and pending settlement.
    private static void AuditFights(Action<bool, string> check)
    {
        ulong frame = 0;
        HudSnapshot U(ulong ns, bool? combat, ushort? hp = 9000, bool? shown = true, bool? dead = false, ushort? target = 5000) =>
            new(++frame, ns) { PlayerInCombat = combat, PlayerHealthBp = hp, TargetShown = shown, TargetDead = dead,
                TargetHealthBp = dead == true ? (ushort)0 : target, Reaction = shown == true ? TargetReaction.Hostile : null };

        // #3 A readable return after a long gap: elapsed time is evaluated before the flag.
        foreach (var (returning, label) in new (bool?, string)[] { (true, "combat"), (false, "idle"), (null, "unknown") })
        {
            var t = new CombatTracker();
            t.Observe(U(S, false));
            t.Observe(U(2 * S, true));
            t.Observe(new Hit(HitKind.DealtPhysical, frame, 2 * S, 40, false));
            var ev = t.Observe(U(13 * S, returning));
            t.Finish();
            var lost = t.Fights[0];
            check(lost is { End: FightEnd.EvidenceLost, StartNs: 2 * S, EndNs: 2 * S, DamageDealt: 40 } && lost.Dps == null
                && t.Fights.Count == (returning == true ? 2 : 1)
                && (returning != true || t.Fights[1] is { JoinedInProgress: true, StartNs: 13 * S } && ev.OfType<FightStarted>().Single().JoinedInProgress)
                && t.Totals.Partial == t.Fights.Count && t.Totals.DurationNs == (returning == true ? 0UL : 0UL) + (t.Fights.Count == 2 ? t.Fights[1].EndNs - 13 * S : 0),
                $"{label} after 11 s closes at the last combat reading; no blind time in duration ({string.Join(", ", t.Fights)})");
        }
        var edge = new CombatTracker();
        edge.Observe(U(S, false));
        edge.Observe(U(2 * S, true));
        edge.Observe(U(12 * S, true));
        edge.Observe(U(13 * S, false));
        edge.Finish();
        check(edge.Fights is [{ End: FightEnd.LeftCombat, StartNs: 2_000_000_000UL, EndNs: 13_000_000_000UL }],
            "exactly the gap limit keeps the fight");

        // #2 End against A at 40%, deselect, select dead B and recover to 70% within eight seconds.
        var swap = new CombatTracker();
        swap.Observe(U(S, false));
        swap.Observe(U(2 * S, true, 9000));
        swap.ObserveTarget("A", 7);
        swap.Observe(U(3 * S, true, 4000));
        swap.Observe(U(4 * S, false, 4000));
        swap.Observe(U(5 * S, false, 5000, shown: false));
        swap.ObserveTarget("B", 9);
        swap.Observe(U(7 * S, false, 6000, dead: true));
        swap.Observe(U(8 * S, false, 7000, dead: true));
        swap.Finish();
        check(swap.Fights is [{ Kills: 0, HealthStartBp: 9000, HealthEndBp: 4000 } a] && a.Target == new FightTarget("A", 7, TargetReaction.Hostile),
            $"A keeps its identity and 40% ending health; dead B adds no kill ({string.Join(", ", swap.Fights)})");
        var renamed = new CombatTracker();
        renamed.Observe(U(S, true));
        renamed.ObserveTarget("A", 7);
        renamed.ObserveTarget("B", 9);
        renamed.Finish();
        check(renamed.Fights[0].Target is { Name: "A", Level: 7 }, "a later selection never renames the fight");
        // Direct swap between two hostile targets: only the name read on the Dead frame can tell.
        var direct = new CombatTracker();
        direct.Observe(U(S, true));
        direct.TargetChanged();
        direct.Observe(U(2 * S, true, dead: true));
        var kept = new CombatTracker();
        kept.Observe(U(S, true));
        kept.Observe(U(2 * S, true, dead: true));
        check(direct.Finish().OfType<FightEnded>().Single().Summary.Kills == 0
            && kept.Finish().OfType<FightEnded>().Single().Summary.Kills == 1, "a changed name on the Dead frame cancels the kill");
        // The recorded death blink (target frame missing for about a second) keeps the kill.
        var blink = new CombatTracker();
        blink.Observe(U(S, true));
        blink.Observe(U(S + S / 2, true, shown: false));
        blink.Observe(U(2 * S + S / 3, true, dead: true));
        var gone = new CombatTracker();
        gone.Observe(U(S, true));
        gone.Observe(U(S + S / 2, true, shown: false));
        gone.Observe(U(3 * S + S / 2, true, dead: true));
        check(blink.Finish().OfType<FightEnded>().Single().Summary.Kills == 1
            && gone.Finish().OfType<FightEnded>().Single().Summary.Kills == 0, "a short death blink keeps the kill; 2 s absent does not");

        // #5 A ends at 5 s, XP first seen at 6 s, B 7-8 s, confirmation at 9 s.
        var rapid = new CombatTracker();
        rapid.Observe(U(S, false));
        rapid.Observe(U(2 * S, true));
        rapid.Observe(U(5 * S, false));
        rapid.Observe(U(7 * S, true));
        rapid.Observe(U(8 * S, false));
        var settled = new List<CombatEvent>();
        settled.AddRange(rapid.Observe(U(9 * S, false)));
        var xp = rapid.ObserveXp(6 * S, 60);
        check(xp is [XpAwarded { InFight: true }] && rapid.Pending == 2, "late XP reaches A after B closed");
        check(rapid.ObserveXp(7 * S + S / 2, 54) is [XpAwarded { InFight: false }] && rapid.AmbiguousXp == 1,
            "XP fitting both A's window and B stays unattributed");
        settled.AddRange(rapid.Observe(U(14 * S, false)));
        settled.AddRange(rapid.Observe(U(17 * S, false)));
        settled.AddRange(rapid.Finish());
        check(settled.OfType<FightEnded>().Select(e => e.Summary.Xp).SequenceEqual([60L, 0L])
            && settled.OfType<FightEnded>().First().AtNs == 5 * S && rapid.Totals is { Count: 2, Xp: 60 },
            "A and B each settle once at their own deadlines; A holds the award");
        var crowd = new CombatTracker();
        crowd.Observe(U(S, false));
        for (ulong i = 0; i < 6; i++) { crowd.Observe(U((2 + i) * S, true)); crowd.Observe(U((2 + i) * S + S / 2, false)); }
        check(crowd.Pending == CombatTracker.PendingLimit && crowd.Fights.Count == 2, "pending fights are bounded");
    }

    private static void Resources(Action<bool, string> check)
    {
        var rule = new LowResourceRule(3000);
        var m = new LowResourceMonitor();
        ulong f = 0;
        LowChange At(ulong ns, ushort? bp) => m.Observe(rule, ++f, ns, bp);
        check(At(S, 2500) == LowChange.None && !m.Low, "one low reading only confirms");
        check(m.Observe(rule, f, S + 1, 2500) == LowChange.None && m.Observe(rule, f + 1, S, 2500) == LowChange.None && !m.Low,
            "repeated frame or older capture never counts as a second sample");
        check(At(2 * S, 3000) == LowChange.Entered && m.Low, "threshold inclusive; second distinct frame enters Low");
        check(At(3 * S, 1000) == LowChange.None, "entry announced once while latched");
        check(At(4 * S, 3499) == LowChange.None && m.Low, "inside the reset gap stays Low");
        check(At(5 * S, null) == LowChange.None && At(6 * S, 2000) == LowChange.None && m.Low,
            "unknown frame keeps the latch: occlusion does not re-announce");
        check(At(7 * S, 3500) == LowChange.Cleared && !m.Low, "threshold plus gap clears");
        check(At(8 * S, 2000) == LowChange.None && At(9 * S, null) == LowChange.None && At(10 * S, 2000) == LowChange.None
            && At(11 * S, 2000) == LowChange.Entered, "unknown interrupts confirmation");
        check(At(12 * S, null) == LowChange.None && At(23 * S, 2000) == LowChange.None && !m.Low
            && At(24 * S, 2000) == LowChange.Entered, "no reading for over 10 s forgets the latch");
        var gap = new LowResourceMonitor();
        check(gap.Observe(rule, 1, S, 2000) == LowChange.None && gap.Observe(rule, 2, 5 * S, 2000) == LowChange.None
            && gap.Observe(rule, 3, 6 * S, 2000) == LowChange.Entered, "a gap over the detector lifetime restarts confirmation");
        check(gap.Observe(rule, 4, 7 * S, 10001) == LowChange.None && gap.Low, "out-of-range fill is unknown");

        check(LowResourceRule.For(PlayerResource.Health, AlertSettings.Default("health"), S).LowBp == 3000
            && LowResourceRule.For(PlayerResource.Mana, AlertSettings.Default("mana"), S).LowBp == 2000
            && LowResourceRule.For(PlayerResource.Health, new(true, false, false, 15), S).LowBp == 3000
            && LowResourceRule.For(PlayerResource.Mana, new(true, false, false, 15, 45), S) is { LowBp: 4500, GapBp: 500, Samples: 2 },
            "defaults 30% health and 20% mana; saved threshold wins");

        var watch = new PlayerResourceWatch();
        var hp = new LowResourceRule(3000);
        var mp = new LowResourceRule(2000);
        HudSnapshot Units(ulong i, ushort? h, ushort? mana) => new(i, i * S) { PlayerHealthBp = h, PlayerManaBp = mana };
        check(watch.Observe(Units(1, 2500, 1500), hp, mp).Length == 0, "both resources confirming");
        var both = watch.Observe(Units(2, 2400, 1500), hp, mp);
        check(both is [{ Resource: PlayerResource.Health, Change: LowChange.Entered, Bp: 2400, LowBp: 3000 },
                { Resource: PlayerResource.Mana, Change: LowChange.Entered, Bp: 1500 }]
            && PlayerResourceWatch.Describe(both[0]) == "Low health: 24% (at or below 30%)", "health and mana tracked independently");
        check(watch.Observe(Units(3, 9000, null), hp, mp) is [{ Resource: PlayerResource.Health, Change: LowChange.Cleared }]
            && watch.IsLow(PlayerResource.Mana) && !watch.IsLow(PlayerResource.Health)
            && PlayerResourceWatch.Describe(watch.Log.Last()) == "Health recovered: 90%", "recovery logged; unknown mana stays latched");
        var panel = new CombatDashboard();
        var tracker = new CombatTracker();
        tracker.Observe(new HudSnapshot(3, 3 * S) { PlayerInCombat = false, PlayerHealthBp = 9000, PlayerManaBp = 1000 });
        var shown = panel.Render(tracker, null, null, 0, true, watch);
        check(shown.Tiles.Single(t => t.Id == "mana").Detail.StartsWith("LOW")
            && shown.Tiles.Single(t => t.Id == "health").Detail.Contains("low at 30%")
            && shown.Timeline.Select(e => e.Text).SequenceEqual(["Health recovered: 90%", "Low health: 24% (at or below 30%)", "Low mana: 15% (at or below 20%)"])
            && shown.Timeline[0].TimeLabel == "0:03",
            "cards flag Low; Activity lists changes newest first with watch time");
        var full = new AnalyzerII.Core.Ledger.LedgerSummary(3, 0, 0, 0, 0, 180, 180);
        check(panel.Render(tracker, null, null, 0, true, awards: full, awardsComplete: false).CombatDetail!
                .Contains("XP read this watch: 180 in 3 awards, in or out of fights. Incomplete: the session ledger is full")
            && !panel.Render(tracker, null, null, 0, true, awards: full).CombatDetail!.Contains("Incomplete"),
            "a full session ledger marks XP read as a lower bound");
        check(!panel.Render(tracker, null, null, 0, false, watch).Tiles.Single(t => t.Id == "mana").Detail.StartsWith("LOW")
            && panel.Render(tracker, null, null, 0, true).Tiles.Single(t => t.Id == "health").Detail == "Player bar fill",
            "expired readings never claim Low; no watch keeps the plain card");
        for (ulong i = 4; i < 100; i += 3)
        {
            watch.Observe(Units(i, 9000, 9000), hp, mp);
            watch.Observe(Units(i + 1, 1000, 1000), hp, mp);
            watch.Observe(Units(i + 2, 1000, 1000), hp, mp);
        }
        check(watch.Log.Count == PlayerResourceWatch.LogLimit, "change log bounded");
    }

    // A small live client: player frame (anchor, ring, bars) and target frame (border, band, bar, dead text).
    private static readonly string Profile = """
    {"schemaVersion":2,"id":"hud-test","source":"live","reference":{"width":600,"height":300,"uiScalePercent":100},
     "scaling":"fixed","pollIntervalMs":500,
     "anchors":[{"id":"player.frame","x":120,"y":200,"rgb":[164,135,97],"tolerance":30},
                {"id":"target.frame","x":420,"y":200,"rgb":[167,133,96],"tolerance":30}],
     "regions":[
       {"id":"player.health","x":20,"y":200,"width":100,"height":1,"anchors":["player.frame"]},
       {"id":"player.mana","x":20,"y":210,"width":100,"height":1,"anchors":["player.frame"]},
       {"id":"player.ring","x":20,"y":180,"width":10,"height":5,"anchors":["player.frame"]},
       {"id":"player.level","x":40,"y":230,"width":56,"height":40,"anchors":["player.frame"]},
       {"id":"player.feedback","x":60,"y":150,"width":40,"height":30,"anchors":["player.frame"]},
       {"id":"target.border","x":420,"y":190,"width":1,"height":20,"anchors":["player.frame"]},
       {"id":"target.health","x":310,"y":200,"width":100,"height":1,"anchors":["target.frame"]},
       {"id":"target.band","x":310,"y":185,"width":10,"height":8,"anchors":["target.frame"]},
       {"id":"target.ring","x":430,"y":180,"width":10,"height":5,"anchors":["target.frame"]},
       {"id":"target.deadtext","x":340,"y":196,"width":30,"height":10,"anchors":["target.frame"]},
       {"id":"target.level","x":440,"y":230,"width":50,"height":40,"anchors":["target.frame"]},
       {"id":"target.name","x":330,"y":170,"width":80,"height":12,"anchors":["target.frame"]}],
     "detectors":[
       {"id":"player.health","kind":"colorCoverage","region":"player.health","unit":"basisPoints","enabled":true,"confidenceFloorBp":0,"staleAfterMs":3000,"threshold":1,"hysteresis":1,
        "fill":{"rgb":[63,146,34],"tolerance":48,"direction":"leftToRight","dividerColumns":[]}},
       {"id":"player.mana","kind":"colorCoverage","region":"player.mana","unit":"basisPoints","enabled":true,"confidenceFloorBp":0,"staleAfterMs":3000,"threshold":1,"hysteresis":1,
        "fill":{"rgb":[16,72,176],"tolerance":60,"direction":"leftToRight","dividerColumns":[]}},
       {"id":"player.combat","kind":"colorState","region":"player.ring","unit":"count","enabled":true,"confidenceFloorBp":0,"staleAfterMs":3000,"threshold":1,"hysteresis":1,
        "states":[{"id":"combat","rgb":[220,30,20],"tolerance":45,"minCoverageBp":5000},{"id":"idle","rgb":[215,175,120],"tolerance":55,"minCoverageBp":5000}]},
       {"id":"player.level","kind":"ocrNumber","region":"player.level","unit":"count","enabled":true,"confidenceFloorBp":9000,"staleAfterMs":60000,"threshold":1,"hysteresis":1},
       {"id":"target.present","kind":"colorState","region":"target.border","unit":"count","enabled":true,"confidenceFloorBp":0,"staleAfterMs":3000,"threshold":1,"hysteresis":1,
        "states":[{"id":"shown","rgb":[173,149,109],"tolerance":30,"minCoverageBp":9000}]},
       {"id":"target.health","kind":"colorCoverage","region":"target.health","unit":"basisPoints","enabled":true,"confidenceFloorBp":0,"staleAfterMs":3000,"threshold":1,"hysteresis":1,
        "fill":{"rgb":[63,146,34],"tolerance":48,"direction":"leftToRight","dividerColumns":[]}},
       {"id":"target.reaction","kind":"colorState","region":"target.band","unit":"count","enabled":true,"confidenceFloorBp":0,"staleAfterMs":3000,"threshold":1,"hysteresis":1,
        "states":[{"id":"hostile","rgb":[76,28,20],"tolerance":20,"minCoverageBp":5000},{"id":"neutral","rgb":[80,78,22],"tolerance":20,"minCoverageBp":5000},{"id":"friendly","rgb":[36,80,34],"tolerance":20,"minCoverageBp":5000}]},
       {"id":"target.combat","kind":"colorState","region":"target.ring","unit":"count","enabled":true,"confidenceFloorBp":0,"staleAfterMs":3000,"threshold":1,"hysteresis":1,
        "states":[{"id":"combat","rgb":[220,30,20],"tolerance":45,"minCoverageBp":5000},{"id":"idle","rgb":[215,175,120],"tolerance":55,"minCoverageBp":5000}]},
       {"id":"target.dead","kind":"colorState","region":"target.deadtext","unit":"count","enabled":true,"confidenceFloorBp":0,"staleAfterMs":3000,"threshold":1,"hysteresis":1,
        "states":[{"id":"dead","rgb":[255,210,0],"tolerance":50,"minCoverageBp":800}]}]}
    """;

    internal static ProfileResolution DashboardProfile(LayoutTarget target) => ProfileResolver.Resolve(
        [new("hud.json", Profile.Replace("\"width\":600,\"height\":300", "\"width\":3840,\"height\":2036"))], "hud-test", target: target);
    internal static byte[] DashboardPixels(LiveCrop crop, int hp = 90) => new Client().Player(true, hp, 80).Target(76, 28, 20, 60).Cut(crop.Region);

    private static HudReader? Prepare() =>
        HudReader.Prepare(ProfileResolver.Resolve([new("hud.json", Profile)], "hud-test", target: new(W, H, 100)));

    /// <summary>Draws a client frame in client coordinates, then cuts the reader's crop.</summary>
    private sealed class Client
    {
        public readonly byte[] Px = new byte[W * H * 4];
        public Client()
        {
            for (var i = 0; i < Px.Length; i += 4) (Px[i], Px[i + 1], Px[i + 2], Px[i + 3]) = (40, 90, 30, 255);
        }
        public Client Rect(int x, int y, int w, int h, int r, int g, int b)
        {
            for (var yy = y; yy < y + h; yy++)
                for (var xx = x; xx < x + w; xx++)
                {
                    var i = (yy * W + xx) * 4;
                    (Px[i], Px[i + 1], Px[i + 2], Px[i + 3]) = ((byte)b, (byte)g, (byte)r, 255);
                }
            return this;
        }
        public Client Player(bool combat, int hp, int mana) => Rect(120, 200, 1, 1, 164, 135, 97)
            .Rect(20, 180, 10, 5, combat ? 220 : 215, combat ? 30 : 175, combat ? 20 : 120)
            .Rect(20, 200, 100, 1, 37, 29, 19).Rect(20, 200, hp, 1, 63, 146, 34)
            .Rect(20, 210, 100, 1, 37, 29, 19).Rect(20, 210, mana, 1, 16, 72, 176);
        public Client Target(int reactionR, int reactionG, int reactionB, int hp, bool dead = false) => Rect(420, 200, 1, 1, 167, 133, 96)
            .Rect(420, 190, 1, 20, 173, 149, 109).Rect(310, 185, 10, 8, reactionR, reactionG, reactionB)
            .Rect(430, 180, 10, 5, 220, 30, 20)
            .Rect(310, 200, 100, 1, 37, 29, 19).Rect(310, 200, hp, 1, 63, 146, 34)
            .Rect(342, 198, dead ? 20 : 0, 6, 255, 210, 0);
        public byte[] Cut(PreviewRegion r)
        {
            var o = new byte[r.Width * r.Height * 4];
            for (var y = 0; y < r.Height; y++)
                Array.Copy(Px, ((r.Y + y) * W + r.X) * 4, o, y * r.Width * 4, r.Width * 4);
            return o;
        }
    }

    private static WindowStatus Frame(LiveCrop crop, byte[] px, ulong id, ulong ns, Guid gen) => new(true, "test")
    {
        Width = W, Height = H, Crop = crop, Pixels = px, Identity = new(gen, id), CaptureNs = ns,
    };

    private static void Reader(Action<bool, string> check)
    {
        using var reader = Prepare();
        check(reader != null, "a calibrated live profile prepares a HUD reader");
        if (reader == null) return;
        var c = reader.Crop.Region;
        check(c is { X: 20, Y: 150, Width: 470, Height: 120 }, $"crop covers detectors, anchors and text regions ({c})");
        check(reader.TextRegion("player.level") is { X: 20, Y: 80, Width: 56 }, "text regions are in crop pixels");
        var gen = Guid.NewGuid();
        var s = reader.Read(Frame(reader.Crop, new Client().Player(true, 75, 40).Target(76, 28, 20, 30).Cut(c), 1, S, gen));
        check(s is { PlayerInCombat: true, PlayerHealthBp: 7500, PlayerManaBp: 4000, TargetShown: true, Reaction: TargetReaction.Hostile,
            TargetHealthBp: 3000, TargetInCombat: true, TargetDead: false }, $"fight frame reads every field ({s})");
        s = reader.Read(Frame(reader.Crop, new Client().Player(false, 100, 100).Cut(c), 2, 2 * S, gen));
        check(s is { PlayerInCombat: false, PlayerHealthBp: 10000, TargetShown: false, TargetHealthBp: null, Reaction: null, TargetDead: null },
            $"no target: shown false, target fields unknown ({s})");
        s = reader.Read(Frame(reader.Crop, new Client().Player(true, 60, 50).Target(80, 78, 22, 0, dead: true).Cut(c), 3, 3 * S, gen));
        check(s is { TargetDead: true, TargetHealthBp: 0, Reaction: TargetReaction.Neutral }, $"dead text is zero health ({s})");
        s = reader.Read(Frame(reader.Crop, new Client().Player(false, 60, 50).Target(36, 80, 34, 0).Cut(c), 4, 4 * S, gen));
        check(s is { TargetDead: false, TargetHealthBp: null, Reaction: TargetReaction.Friendly }, $"an empty bar without dead text is unknown ({s})");
        var hidden = new Client().Player(true, 60, 50).Target(76, 28, 20, 50).Rect(120, 200, 1, 1, 0, 0, 0);
        s = reader.Read(Frame(reader.Crop, hidden.Cut(c), 5, 5 * S, gen));
        check(s is { PlayerInCombat: null, PlayerHealthBp: null, TargetShown: null, TargetHealthBp: null }, $"occluded player anchor is unknown, not empty ({s})");
        check(reader.Read(Frame(reader.Crop, hidden.Cut(c), 5, 6 * S, gen)) == null, "a repeated frame id is not read twice");
        check(reader.Read(Frame(reader.Crop, new byte[16], 6, 7 * S, gen)) == null, "wrong pixel size is refused");
        var other = ProfileResolver.Resolve([new("hud.json", Profile)], "hud-test", target: new(2 * W, 2 * H, 100));
        check(HudReader.Prepare(other) == null, "a fixed profile on another client size prepares nothing");
    }

    private static Hit Dealt(ulong ns, uint value, bool crit = false) => new(HitKind.DealtPhysical, ns / 100_000_000, ns, value, crit);

    private static void Tracker(Action<bool, string> check)
    {
        var t = new CombatTracker();
        HudSnapshot Snap(ulong ns, bool? combat, ushort? targetHp = 5000, bool? dead = false) => new(ns / 100_000_000, ns)
        {
            PlayerInCombat = combat, PlayerHealthBp = 9000, TargetShown = true, TargetHealthBp = targetHp, TargetDead = dead,
            Reaction = TargetReaction.Hostile,
        };
        var ev = t.Observe(Snap(S, false));
        check(ev.Count == 0 && !t.InFight, "idle is not a fight");
        ev = t.Observe(Snap(2 * S, true));
        check(ev is [FightStarted { JoinedInProgress: false }] && t.InFight, "first combat reading starts a fight");
        t.ObserveTarget("Prideclaw", 6);
        t.Observe(Dealt(2 * S + S / 2, 14));
        t.Observe(Dealt(3 * S, 29, crit: true));
        check(t.Observe(Snap(3 * S + S / 2, null, null, null)).Count == 0 && t.InFight, "an unknown frame never ends a fight");
        ev = t.Observe(Snap(4 * S, true, 0, true));
        check(ev is [TargetKilled { Target.Name: "Prideclaw" }], "alive then dead is one kill");
        check(t.Observe(Snap(4 * S + S / 2, true, 0, true)).Count == 0, "a dead target is not killed twice");
        t.Observe(Snap(5 * S, false, 0, true));
        check(!t.InFight && t.Fights.Count == 0, "the fight closes on idle but stays open for late hits");
        t.Observe(Dealt(5 * S + S / 2, 6));
        t.Observe(Dealt(9 * S, 50));
        check(t.StrayHits == 1, "a hit long after the fight is stray");
        check(t.ObserveXp(8 * S, 60) is [XpAwarded { InFight: true }], "kill XP confirmed 3 s after the fight joins it");
        check(t.Totals.Count == 0 && new CombatDashboard().Render(t, null, null, S, true).DamageHistory == null,
            "late hits and XP stay provisional until settlement");
        check(t.Observe(Snap(11 * S, false)).Count == 0, "the fight stays open for XP until the settle time");
        check(t.ObserveXp(14 * S, 40) is [XpAwarded { InFight: false }], "XP long after the fight is not attributed");
        ev = t.Observe(Snap(14 * S, false));
        var f = t.Fights.Single();
        check(ev is [FightEnded] && f is { StartNs: 2 * S, EndNs: 5 * S, End: FightEnd.LeftCombat, Kills: 1, DamageDealt: 49, HitsDealt: 3, Crits: 1 }
            && f.Target == new FightTarget("Prideclaw", 6, TargetReaction.Hostile) && f.Dps is > 16.3 and < 16.4 && f.Xp == 60,
            $"summary after grace: late kill-shot counted, stray hit not ({f})");

        var panel = new CombatDashboard();
        var dashboard = panel.Render(t, null, null, S, true);
        check(ReferenceEquals(dashboard.DamageHistory, panel.Render(t, null, null, S, false).DamageHistory)
            && panel.Render(new(), null, null, S, false).DamageHistory == null,
            "unit expiry reuses settled chart; switching watches clears it");
        string? Value(string id) => dashboard.Tiles.Single(c => c.Id == id).Value;
        check(Value("dealt") == "49" && Value("taken") == null && Value("dps") == f.Dps?.ToString("N1")
            && Value("kills") == "1" && Value("fight-xp") == "60" && dashboard.Timeline is [{ ElapsedNs: 4 * S }],
            "settled fight dashboard reports observed numbers and unknown damage taken");

        t.Finish(); t.Finish();
        check(t.Totals is { Count: 1, Partial: 0, Dealt: 49, HitsDealt: 3, Crits: 1, Kills: 1, Xp: 60, DurationNs: 3 * S },
            "late XP and damage enter watch totals once, even on repeated finish");
        check(dashboard.DamageHistory is { Span: 1, FirstFight: 1, SharedMax: 50 } history
            && history.Series[0].Points is [49] && history.Series[1].Points is [null]
            && history.TimeLabel(0) == "#1" && history.Series[1].PointLabel(0, CultureInfo.InvariantCulture).Contains("gap"),
            "a single fight has shared damage scale, fight number and missing taken gap");
        var many = new CombatTracker();
        many.Observe(Snap(S, false));
        for (ulong i = 1; i <= 70; i++)
        {
            var start = i * 12 * S;
            many.Observe(Snap(start, true));
            many.Observe(Dealt(start + S, 15));
            many.ObserveXp(start + S, 50);
            many.Observe(Snap(start + 2 * S, false));
        }
        many.Finish();
        var longWatch = new CombatDashboard().Render(many, null, null, S, false);
        check(many.Totals is { Count: 70, Dealt: 1050, HitsDealt: 70, Xp: 3500, DurationNs: 140 * S }
            && many.Fights.Count == CombatTracker.HistoryLimit && longWatch.Timeline.Length == 8,
            "equal events survive bounded history eviction and stale unit readings");
        check(longWatch.DamageHistory is { Span: 12 } recent && recent.TimeLabel(0) == "#59" && recent.TimeLabel(11) == "#70"
            && recent.Series[0].Points.All(n => n == 15) && recent.Series[1].Points.All(n => n == null),
            "chart rolls independently without renumbering or turning missing hits into zero");

        // Evidence lost: combat on, then nothing readable for longer than the gap limit.
        var g = new CombatTracker();
        g.Observe(Snap(S, true));
        g.Observe(Snap(5 * S, null, null, null));
        g.Observe(Snap(12 * S, null, null, null));
        check(!g.InFight, "a long gap without a combat reading ends the fight");
        g.Observe(Snap(40 * S, null, null, null));
        check(g.Fights is [{ End: FightEnd.EvidenceLost, EndNs: S }], "evidence-lost fight ends at its last combat reading");

        // Joined in progress and stopped.
        var j = new CombatTracker();
        j.Observe(Snap(S, true));
        var end = j.Finish();
        check(end is [FightEnded { Summary: { JoinedInProgress: true, End: FightEnd.Stopped } }], "combat at the first reading is joined; Finish stops it");

        check(j.Totals.Partial == 1 && g.Totals.Partial == 1 && new CombatTracker().Totals == new CombatTotals(),
            "interrupted fights marked partial once; a new watch has no carry-over");

        // Levels need two equal readings to change, except the first.
        var l = new CombatTracker();
        check(l.ObserveLevel(S, 7) is [LevelChanged { From: null, To: 7 }], "first level reading is accepted");
        check(l.ObserveLevel(2 * S, 8).Count == 0 && l.PlayerLevel == 7, "one different reading is not a level-up");
        check(l.ObserveLevel(3 * S, 8) is [LevelChanged { From: 7, To: 8 }], "a repeated reading confirms the level-up");
        check(l.ObserveLevel(4 * S, 0).Count == 0 && l.ObserveLevel(5 * S, 9).Count == 0 && l.ObserveLevel(6 * S, 8).Count == 0,
            "an invalid reading or a single outlier changes nothing");
    }

    private static async Task Watch(Action<bool, string> check)
    {
        using var reader = Prepare();
        if (reader == null) { check(false, "watch needs a reader"); return; }
        var exe = Path.Combine(AppContext.BaseDirectory, "AnalyzerII.Smoke.exe");
        var opened = 0;
        Task<OcrPreviewClient> Open(CancellationToken stop)
        {
            opened++;
            // The fake worker answers every read with the crop width: player.level is 56 px wide.
            return OcrPreviewClient.StartAsync(exe, Path.GetTempPath(), stop, ["--fake-ocr", "award"]);
        }
        var calibration = new HudCalibration(new(0, 0, W, 140), HudCalibration.Measured4K.Dealt, HudCalibration.Measured4K.Taken);
        var primary = LiveCrop.AnalysisField(calibration.DealtArea, W, H)!;
        var lower = LiveCrop.AnalysisField(new(0, 140, W, 140), W, H)!;
        await using var awards = new AwardWatch([primary, lower], new(0x800070, 24, 56), new(), Open);
        await using var watch = new HudWatch(reader, calibration, Open, award: awards);
        check(watch.NextCrop() == watch.UnitCrop && watch.NextCrop() == watch.TextCrop && watch.NextCrop() == watch.UnitCrop,
            "outside fights crops alternate between unit frames and floating text");
        check(watch.NextCrop() == lower, "the second idle text poll uses the approved XP field");
        var gen = Guid.NewGuid();
        var unit = new Client().Player(false, 100, 100).Cut(reader.Crop.Region);
        var ev = await watch.ObserveAsync(Frame(watch.UnitCrop, unit, 1, S, gen));
        check(ev is [LevelChanged { From: null, To: 56 }] && opened == 1, "the first unit frame reads the player level once");
        var text = new byte[W * 140 * 4];
        ev = await watch.ObserveAsync(Frame(watch.TextCrop, text, 2, S + S / 2, gen));
        check(ev.Count == 0 && watch.TextFrames == 1 && watch.DigitReads == 0, "floating text outside a fight is not read");
        var fight = new Client().Player(true, 90, 80).Target(76, 28, 20, 60).Cut(reader.Crop.Region);
        ev = await watch.ObserveAsync(Frame(watch.UnitCrop, fight, 3, 2 * S, gen));
        check(ev.OfType<FightStarted>().SingleOrDefault() is { Target: { Name: not null, Level: 50, Reaction: TargetReaction.Hostile } },
            $"a fight start reads the target name and level ({string.Join(", ", ev)})");
        var schedule = Enumerable.Range(0, 6).Select(_ => watch.NextCrop()).ToArray();
        check(schedule.Count(c => c == primary) == 2 && schedule.Count(c => c == lower) == 2
            && schedule.Count(c => c == reader.Crop) == 2, "fight polls cover both fields and units twice per six polls");
        var xp = AwardTests.Canvas(2, (100, 40))[..text.Length];
        await watch.ObserveAsync(Frame(lower, xp, 4, 2 * S + S / 2, gen));
        check(watch.TextFrames == 2, "secondary XP field reaches the watch");
        ev = await watch.ObserveAsync(Frame(watch.UnitCrop, new Client().Player(false, 90, 80).Cut(reader.Crop.Region), 5, 3 * S, gen));
        ev = await watch.ObserveAsync(Frame(lower, xp, 6, 3 * S + S / 2, gen));
        check(ev is [AwardRead { Value: 114, Sequence: 1, AtNs: 2 * S + S / 2 }, XpAwarded { InFight: true }] && awards.TotalXp == 114 && opened == 1,
            "secondary XP confirmed after combat reaches the ledger and closing fight");
        var ended = watch.End();
        check(ended.OfType<FightEnded>().SingleOrDefault() is { Summary: { End: FightEnd.LeftCombat, Kills: 0, Xp: 114, HitsDealt: 0 } } && watch.Snapshots == 3,
            "End publishes the closed fight");
        // A single read of an award that never confirmed: stopping ends it as unread, not zero, once.
        var pending = AwardTests.Canvas(2, (300, 40))[..text.Length];
        await watch.ObserveAsync(Frame(lower, pending, 20, 30 * S, gen));
        var unread = awards.Unreadable;
        var stopped = watch.End();
        check(stopped.OfType<AwardRead>().SingleOrDefault() is { Value: null, Sequence: 0 } && awards.Unreadable == unread + 1
            && awards.TotalXp == 114 && awards.End().Count == 0, "stopping ends an unconfirmed award once as unread");
    }

    // Replay of measured readings (derived values only) from four live recordings.
    private static void Replay(Action<bool, string> check)
    {
        var rows = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "hud", "live_rows.tsv"))
            .Where(l => l.Length > 0 && !l.StartsWith('#') && !l.StartsWith("session", StringComparison.Ordinal))
            .Select(l => l.Split('\t')).GroupBy(c => c[0]).ToDictionary(g => g.Key, g => g.ToList());
        check(rows.Values.Sum(r => r.Count) == 226, "fixture holds 226 analysed frames");
        var results = rows.ToDictionary(r => r.Key, r => Run(r.Value));
        string Describe(string session) => string.Join(" | ", results[session].Tracker.Fights.Select(f =>
            $"{f.StartFrame}:{f.Target.Name}/{f.Target.Level}/{f.Target.Reaction} k{f.Kills} d{f.DamageDealt}/{f.HitsDealt}c{f.Crits} t{f.DamageTaken}/{f.HitsTaken} {f.End}"));

        // K2: two fights from idle, each verified frame by frame (one white 31 hidden behind the nameplate is unread).
        var k2 = results["K2"].Tracker.Fights;
        check(k2.Count == 2, $"K2 two fights ({Describe("K2")})");
        var replay = results["K2"].Tracker;
        check(replay.Totals is { Count: 2, Kills: 2, Dealt: 212, Taken: 16, Crits: 1, HitsDealt: 13 }
            && new CombatDashboard().Render(replay, null, null, 0, false).DamageHistory is { } chart
            && chart.Series[0].Points is [93, 119] && chart.Series[1].Points is [9, 7],
            "K2 recorded fights reconcile with watch totals and chronological chart");
        if (k2.Count == 2)
        {
            check(k2[0] is { StartFrame: 5, JoinedInProgress: false, Kills: 1, DamageDealt: 93, HitsDealt: 6, Crits: 1, DamageTaken: 9, HitsTaken: 1, End: FightEnd.LeftCombat }
                && k2[0].Target == new FightTarget("Prideclaw", 6, TargetReaction.Hostile), $"K2 Prideclaw fight ({Describe("K2")})");
            check(k2[1] is { StartFrame: 63, Kills: 1, DamageDealt: 119, HitsDealt: 7, Crits: 0, DamageTaken: 7, HitsTaken: 2 }
                && k2[1].Target == new FightTarget("Galestrider", 5, TargetReaction.Neutral), $"K2 Galestrider fight ({Describe("K2")})");
        }
        // K1: starts mid-fight; the kill-shot 17 after the combat flag drops still counts. Then a
        // second fight with two equal 16s 1.9 s apart at one spot (two hits, not one).
        var k1 = results["K1"].Tracker.Fights;
        check(k1.Count == 2, $"K1 two fights ({Describe("K1")})");
        if (k1.Count == 2)
        {
            check(k1[0] is { StartFrame: 1, JoinedInProgress: true, Kills: 1, DamageDealt: 123, HitsDealt: 7, Crits: 1, DamageTaken: 12, HitsTaken: 2 }
                && k1[0].Target == new FightTarget("Galestrider", 6, TargetReaction.Neutral), $"K1 joined Galestrider fight ({Describe("K1")})");
            check(k1[1] is { StartFrame: 91, JoinedInProgress: false, Kills: 1, DamageDealt: 79, HitsDealt: 5, Crits: 0, DamageTaken: 7, HitsTaken: 1 }
                && k1[1].Target == new FightTarget("Prideclaw", 6, TargetReaction.Hostile), $"K1 Prideclaw fight ({Describe("K1")})");
        }
        // A: one frame per 3 s; seven fights against vultures, four kills seen, level 1 -> 2 after the third kill.
        var a = results["A"];
        check(a.Tracker.Fights.Count == 7 && a.Tracker.Fights.Sum(f => f.Kills) == 4
            && a.Tracker.Fights.All(f => f.Target is { Name: "Juvenile Vuldren", Level: 1, Reaction: TargetReaction.Neutral })
            && a.Tracker.Fights[^1].End == FightEnd.Stopped && a.Tracker.Fights.Sum(f => f.Crits) == 0, $"A fights ({Describe("A")})");
        // The badge changes at frame 36; the second equal reading confirms it at frame 37.
        check(a.Levels.SequenceEqual([1, 2]) && a.LevelUpFrame == 37 && a.Tracker.LastLevelKind == LevelKind.Reached, $"A level 1 -> 2 confirmed at frame 37 ({string.Join(",", a.Levels)} @ {a.LevelUpFrame})");
        // B: travel only.
        check(results["B"].Tracker.Fights.Count == 0 && results["B"].Levels.SequenceEqual([3]), "B has no fights at level 3");
        foreach (var (name, r) in results)
            Console.WriteLine($"  hud replay {name}: {Describe(name)}; stray {r.Tracker.StrayHits}");
    }

    private sealed record Session(CombatTracker Tracker, List<int> Levels, ulong? LevelUpFrame);

    private static Session Run(List<string[]> rows)
    {
        var tracker = new CombatTracker();
        var tracks = new Dictionary<string, NumberTracks>
        {
            ["w"] = new(HudCalibration.Measured4K.Dealt[0]),
            ["y"] = new(HudCalibration.Measured4K.Dealt[1]),
            ["t"] = new(HudCalibration.Measured4K.Taken),
        };
        var levels = new List<int>();
        ulong? levelUp = null;
        static bool? Flag(string v) => v switch { "s0" => true, "s1" => false, _ => null };
        foreach (var c in rows)
        {
            var frame = ulong.Parse(c[1], CultureInfo.InvariantCulture);
            var ns = ulong.Parse(c[2], CultureInfo.InvariantCulture);
            if (c[3] == "resized") continue;
            ushort? Bar(string v) => ushort.TryParse(v, CultureInfo.InvariantCulture, out var bp) ? bp : null;
            bool? shown = c[6] switch { "s0" => true, "none" => false, _ => null };
            bool? dead = shown == true ? c[10] switch { "s0" => true, "none" => false, _ => null } : null;
            var snap = new HudSnapshot(frame, ns)
            {
                PlayerHealthBp = Bar(c[3]), PlayerManaBp = Bar(c[4]), PlayerInCombat = Flag(c[5]), TargetShown = shown,
                TargetHealthBp = shown != true ? null : dead == true ? (ushort)0 : Bar(c[7]),
                Reaction = shown == true ? c[8] switch { "s0" => TargetReaction.Hostile, "s1" => TargetReaction.Neutral, "s2" => TargetReaction.Friendly, _ => null } : null,
                TargetInCombat = shown == true ? Flag(c[9]) : null, TargetDead = dead,
            };
            var wasIn = tracker.InFight;
            var events = tracker.Observe(snap);
            if (shown == true && (events.OfType<FightStarted>().Any() || tracker.InFight))
                tracker.ObserveTarget(c[13] == "-" ? null : c[13], int.TryParse(c[12], CultureInfo.InvariantCulture, out var tl) ? tl : null);
            if (int.TryParse(c[11], CultureInfo.InvariantCulture, out var pl))
                foreach (var change in tracker.ObserveLevel(ns, pl).OfType<LevelChanged>())
                {
                    levels.Add(change.To);
                    if (change.From != null) levelUp = frame;
                }
            var seen = tracks.Keys.ToDictionary(k => k, _ => new List<(NumberLine, uint?)>());
            if (c[14] != "-")
                foreach (var token in c[14].Split(' '))
                {
                    var p = token.Split(':');
                    var xy = p[1].Split(',');
                    var glyph = uint.Parse(p[2], CultureInfo.InvariantCulture);
                    var box = new TextBox(uint.Parse(xy[0], CultureInfo.InvariantCulture), uint.Parse(xy[1], CultureInfo.InvariantCulture), glyph, glyph);
                    seen[p[0]].Add((new NumberLine(box, box, 1, glyph), p[3] == "-" ? null : uint.Parse(p[3], CultureInfo.InvariantCulture)));
                }
            foreach (var (kind, t) in tracks)
            {
                foreach (var hit in t.Step(frame, ns, seen[kind])) tracker.Observe(hit);
                foreach (var at in t.UnreadAt) tracker.ObserveUnread(at);
                t.UnreadAt.Clear();
            }
        }
        foreach (var t in tracks.Values)
            foreach (var hit in t.End()) tracker.Observe(hit);
        tracker.Finish();
        return new(tracker, levels, levelUp);
    }
}
