namespace AnalyzerII.Core.Shell;

/// <summary>
/// One sidebar entry (P08.03). <see cref="Phase"/> is the roadmap phase that delivers the view.
/// A section is <see cref="Available"/> only when it opens working, tested functionality today;
/// planned sections show their phase and never sample or placeholder metrics.
/// </summary>
public sealed record NavigationSection(
    string Id,
    string Title,
    string Group,
    string Phase,
    string Summary,
    Tool? OpensTool = null,
    bool Available = false)
{
    public string AutomationName => Available ? Title : $"{Title}, planned for {Phase}";
}

public static class Navigation
{
    public const string DefaultSectionId = "overview";

    /// <summary>The fixed P08.03 order. Ids are stable: they are persisted as the last opened section.</summary>
    public static IReadOnlyList<NavigationSection> Sections { get; } =
    [
        new("overview", "Overview", "Session", "P08.04", "Replay tools available now. The live dashboard arrives in P08.04.", Available: true),
        new("cooldowns", "Cooldowns", "Combat", "P05", "Ability readiness, cooldown timers and priority order from replays.", Tool.Abilities, true),
        new("health", "Health", "Combat", "P06", "Entity health cards, trends and threshold alerts from replays.", Tool.Health, true),
        new("threat", "Threat", "Combat", "P07", "Party threat table, role trends and defensive advice from replays.", Tool.Threat, true),
        new("combat", "Combat", "Combat", "P27", "Grinding profiles by enemy and area, manual goals, measured experience, gold and drops."),
        new("combat-analytics", "Combat Analytics", "Combat", "P17", "Damage, healing and encounter summaries."),
        new("maxdps", "MaxDPS", "Combat", "P31", "Target-dummy rotation trials and training feedback."),
        new("status-effects", "Status Effects", "Combat", "P20", "Buff, debuff and status-effect monitoring."),
        new("fishing", "Fishing", "Activities", "P13", "Catch ledger, catch rate and fishing helper."),
        new("inventory", "Inventory & Resources", "Activities", "P15", "Bag capacity, resources and consumables."),
        new("progression", "Progression", "Activities", "P16", "Experience, levels and goals."),
        new("learning-curve", "Learning Curve", "Activities", "P35", "Class knowledge and cross-character learning."),
        new("loot", "Loot & Currency", "Economy", "P17", "Loot, currency and drop records."),
        new("earnings", "Earnings & Drops", "Economy", "P32", "EXP/hour, gold/hour and individual drops/hour."),
        new("reference", "Reference Library", "Economy", "P33", "Edition-specific item and source reference data."),
        new("efficiency", "Efficiency", "History", "P19", "Active time, idle time and efficiency analysis."),
        new("sessions", "Sessions / History", "History", "P19", "Past sessions and historical statistics."),
        new("profiles", "Profiles / Calibration", "Setup", "P04", "Edit interface regions on a recording and save local overrides.", Tool.Calibration, true),
        new("settings", "Settings", "Setup", "P08.06", "Appearance and alert preferences. Session and export settings arrive in P08.06.", Available: true),
        new("diagnostics", "Diagnostics", "Setup", "P18", "Verify the bundled synthetic replays. Capture health monitoring arrives in P18.", Available: true),
    ];

    /// <summary>Resolve a persisted id. Unknown, empty or malformed ids fall back to the overview.</summary>
    public static NavigationSection Find(string? id) =>
        Sections.FirstOrDefault(s => s.Id == id) ?? Sections[0];
}
