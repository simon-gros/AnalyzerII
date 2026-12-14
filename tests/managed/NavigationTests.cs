using AnalyzerII.Core.Shell;

internal static class NavigationTests
{
    private sealed class Memory(string? section, string? profile) : IShellMemory
    {
        public string? Section { get; private set; } = section;
        public string? Profile { get; private set; } = profile;
        public int Writes { get; private set; }
        public void Remember(string section, string? profile) { Section = section; Profile = profile; Writes++; }
    }

    private sealed class Profiles(Func<IReadOnlyList<string>> list) : IProfileSource
    {
        public IReadOnlyList<string> ListIds() => list();
    }

    private sealed class Windows : IToolWindows
    {
        public List<Tool> Opened { get; } = [];
        public void Open(Tool tool) => Opened.Add(tool);
    }

    private sealed class NoDemos : IDemoSource
    {
        public Task<DemoCounts> ReadAsync(CancellationToken cancellation) => throw new InvalidOperationException("not used");
    }

    private sealed class Inline : IUiDispatcher { public void Post(Action publish) => publish(); }

    public static int Run(List<string> failures)
    {
        var count = 0;
        void Check(bool ok, string description) { count++; if (!ok) failures.Add("Navigation: " + description); }

        // Catalog: the P08.03 list, stable unique ids, honest availability.
        var sections = Navigation.Sections;
        string[] required = ["Overview", "Cooldowns", "Health", "Threat", "Fishing", "Inventory & Resources", "Progression",
            "Learning Curve", "Loot & Currency", "Earnings & Drops", "Reference Library", "Combat", "Combat Analytics", "MaxDPS",
            "Status Effects", "Efficiency", "Sessions / History", "Profiles / Calibration", "Settings", "Diagnostics"];
        Check(sections.Count == required.Length && required.All(t => sections.Any(s => s.Title == t)), "all roadmap sections present");
        Check(sections.Select(s => s.Id).Distinct().Count() == sections.Count, "unique ids");
        Check(sections.All(s => UiPreferences.IsSectionId(s.Id)), "ids are persistable");
        Check(sections[0].Id == Navigation.DefaultSectionId, "overview first");
        Check(sections.Where(s => s.OpensTool is not null).All(s => s.Available), "tool sections are available");
        Check(sections.Where(s => s.OpensTool is not null).Select(s => s.OpensTool!.Value).Order().SequenceEqual(Enum.GetValues<Tool>()), "every tool reachable once");
        Check(sections.Where(s => !s.Available).All(s => s.AutomationName.Contains(s.Phase) && s.Phase.StartsWith('P')), "planned sections name their phase");
        Check(Navigation.Find("nope") == sections[0] && Navigation.Find(null) == sections[0] && Navigation.Find("threat").Title == "Threat", "lookup falls back to overview");

        // Restore remembered state; unknown profile is reported, not invented.
        var memory = new Memory("threat", "gone");
        var windows = new Windows();
        using (var vm = new ShellViewModel(windows, new NoDemos(), new Inline(), memory, new Profiles(() => ["starter", "demo", "demo", "bad id", "local-1"])))
        {
            Check(vm.SelectedSection.Id == "threat" && memory.Writes == 0, "restores section without writing");
            Check(vm.Profiles.SequenceEqual(["demo", "local-1", "starter"]), "profiles sorted, distinct, invalid ids dropped");
            Check(vm.SelectedProfile is null && vm.ProfileNote.Contains("'gone'"), "missing saved profile reported");
            Check(vm.OpenSection.CanExecute(null), "tool section can open");
            vm.OpenSection.Execute(null);
            Check(windows.Opened.SequenceEqual([Tool.Threat]), "open routes to the section's tool");

            vm.SelectedProfile = "starter";
            Check(memory.Profile == "starter" && memory.Section == "threat" && vm.ProfileNote == "", "profile choice remembered");
            vm.SelectedProfile = "not-listed";
            vm.SelectedProfile = null;
            Check(vm.SelectedProfile == "starter" && memory.Writes == 1, "unknown or null profile ignored");

            vm.SelectedSection = sections.First(s => s.Id == "fishing");
            Check(memory.Section == "fishing" && memory.Profile == "starter" && !vm.OpenSection.CanExecute(null), "planned section remembered, nothing to open");
            vm.SelectedSection = null!;
            vm.SelectedSection = new NavigationSection("fake", "Fake", "X", "P99", "", Tool.Health, true);
            Check(vm.SelectedSection.Id == "fishing" && memory.Writes == 2, "null or foreign section ignored");

            vm.SelectedSection = sections[^1];
            vm.NextSection.Execute(null);
            Check(vm.SelectedSection == sections[0], "next wraps to the first section");
            vm.PreviousSection.Execute(null);
            Check(vm.SelectedSection == sections[^1], "previous wraps to the last section");

            Check(!vm.StartSession.CanExecute(null) && vm.SessionState == "No session" && vm.SessionDetail.Contains("Offline"), "no demo without a replay provider");
            Check(vm.CharacterNote.Contains("P34"), "character selector explains P34");
            vm.Dispose();
            var writes = memory.Writes;
            vm.SelectedSection = sections[1];
            vm.OpenSection.Execute(null);
            Check(memory.Writes == writes && windows.Opened.Count == 1 && !vm.NextSection.CanExecute(null), "closed shell ignores navigation");
        }

        // Profile listing failure keeps the shell usable and hides the exception text.
        using (var vm = new ShellViewModel(windows, new NoDemos(), new Inline(), new Memory(null, null),
                   new Profiles(() => throw new DirectoryNotFoundException(@"C:\private\profiles"))))
        {
            Check(vm.Profiles.Count == 0 && vm.ProfileNote.Contains("could not be read") && !vm.ProfileNote.Contains("private"), "listing failure message is generic");
            Check(vm.SelectedSection.Id == "overview", "default section");
        }
        using (var vm = new ShellViewModel(windows, new NoDemos(), new Inline(), new Memory("bad section!", null), new Profiles(() => [])))
            Check(vm.SelectedSection.Id == "overview" && vm.ProfileNote == "No profiles found.", "bad saved section and empty catalog");

        // Original constructor still works without memory or profiles.
        using (var vm = new ShellViewModel(windows, new NoDemos(), new Inline()))
            Check(vm.Profiles.Count == 0 && vm.ProfileNote == "" && vm.SelectedSection.Id == "overview", "legacy constructor");

        return count;
    }
}
