using System.Windows.Input;

namespace AnalyzerII.Core.Shell;

public enum Tool { Calibration, Abilities, Health, Threat }
public interface IToolWindows { void Open(Tool tool); }
public interface IUiDispatcher { void Post(Action publish); }
public interface IDemoSource { Task<DemoCounts> ReadAsync(CancellationToken cancellation); }
public sealed record DemoCounts(int Abilities, int Health, int Threat);

/// <summary>Remembers only non-sensitive identifiers: the last section and the selected profile id.</summary>
public interface IShellMemory
{
    string? Section { get; }
    string? Profile { get; }
    void Remember(string section, string? profile);
}

/// <summary>Lists tracked and local profile ids. May throw; the shell reports a generic message.</summary>
public interface IProfileSource { IReadOnlyList<string> ListIds(); }

/// <summary>For tests and the designer: nothing is remembered.</summary>
public sealed class NoShellMemory : IShellMemory
{
    public string? Section => null;
    public string? Profile => null;
    public void Remember(string section, string? profile) { }
}

public sealed class ShellCommand(Action execute, Func<bool> enabled) : ICommand
{
    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => enabled();
    public void Execute(object? parameter)
    {
        if (enabled()) execute();
    }
    internal void Refresh() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

/// The UI thread owns state and command calls. Only immutable worker results cross the dispatcher.
public sealed partial class ShellViewModel : ObservableObject, IDisposable
{
    private readonly IDemoSource source;
    private readonly IUiDispatcher ui;
    private CancellationTokenSource? active;
    private bool closed;
    private readonly IShellMemory memory;
    private string status = "Check the bundled synthetic replays before exploring them.";
    private DemoCounts? counts;
    private NavigationSection selectedSection;
    private string? selectedProfile;
    private string profileNote = "";
    private OverviewSnapshot overview = Shell.Overview.Empty;

    public ShellCommand Calibration { get; }
    public ShellCommand Abilities { get; }
    public ShellCommand Health { get; }
    public ShellCommand Threat { get; }
    public ShellCommand Check { get; }
    public ShellCommand Cancel { get; }
    public string Status { get => status; private set => Set(ref status, value); }
    public DemoCounts? Counts { get => counts; private set => Set(ref counts, value); }
    public bool Busy => active != null;

    public IReadOnlyList<NavigationSection> Sections => Navigation.Sections;
    /// <summary>Open the selected section's tool window, if it has one.</summary>
    public ShellCommand OpenSection { get; }
    public ShellCommand NextSection { get; }
    public ShellCommand PreviousSection { get; }

    public NavigationSection SelectedSection
    {
        get => selectedSection;
        set
        {
            // Ignore null (a list clearing its selection) and anything outside the catalog.
            if (closed || value is null || !Sections.Contains(value) || !Set(ref selectedSection, value)) return;
            HidePreview();
            OpenSection.Refresh();
            memory.Remember(value.Id, selectedProfile);
        }
    }

    /// <summary>Tracked and local profile ids. Read at startup and again by <see cref="ReloadProfiles"/>. Empty when none could be read.</summary>
    public IReadOnlyList<string> Profiles { get => profiles; private set => Set(ref profiles, value); }
    private IReadOnlyList<string> profiles = [];
    private readonly IProfileSource? profileSource;

    /// <summary>
    /// Re-read profile ids after the calibration editor created a profile or saved a calibration.
    /// A still-listed selection is kept; a removed one is cleared. If <paramref name="changedProfile"/>
    /// is the selected profile, any reviewed watch is stopped so the changed calibration is reviewed again.
    /// A failed read keeps the current list.
    /// </summary>
    public void ReloadProfiles(string? changedProfile = null)
    {
        if (closed) return;
        var ids = ReadProfiles(profileSource, out var note);
        if (note.Length > 0 && ids.Count == 0 && Profiles.Count > 0) { ProfileNote = note; return; }
        if (!ids.SequenceEqual(Profiles)) Profiles = ids;
        if (selectedProfile is string current && !ids.Contains(current))
        {
            CancelReading();
            selectedProfile = null;
            Raise(nameof(SelectedProfile));
            note = $"Profile '{current}' is no longer available. Choose another profile.";
        }
        else if (changedProfile != null && changedProfile == selectedProfile)
        {
            CancelReading();
            note = $"Calibration for '{changedProfile}' changed. Review the field again before watching.";
        }
        ProfileNote = note;
    }
    public string? SelectedProfile
    {
        get => selectedProfile;
        set
        {
            if (closed || value is null || !Profiles.Contains(value) || !Set(ref selectedProfile, value)) return;
            CancelReading();
            ProfileNote = "";
            memory.Remember(selectedSection.Id, value);
        }
    }
    public string ProfileNote { get => profileNote; private set => Set(ref profileNote, value); }

    /// <summary>Diagnostics event log (P08.05). Loading is done by the host off the UI thread.</summary>
    public EventLogViewModel EventLog { get; } = new();

    /// <summary>What the Overview shows. Empty until a session exists or sample data is requested.</summary>
    public OverviewSnapshot Overview { get => overview; private set => Set(ref overview, value); }

    /// <summary>
    /// Opt-in synthetic dashboard. Never persisted, so every launch starts without sample values.
    /// Turning it off restores the empty dashboard; it never leaves sample values behind.
    /// </summary>
    public bool ShowSample
    {
        get => overview.IsSample;
        set
        {
            if (!CanSample || value == overview.IsSample) return;
            Overview = value ? Shell.Overview.Sample() : Shell.Overview.Empty;
            Raise();
        }
    }

    public string CharacterNote => "Character and realm selection arrives with Battle.net login (P34).";

    public ShellViewModel(IToolWindows windows, IDemoSource source, IUiDispatcher ui)
        : this(windows, source, ui, new NoShellMemory(), null) { }

    public ShellViewModel(IToolWindows windows, IDemoSource source, IUiDispatcher ui, IShellMemory memory, IProfileSource? profiles, IWindowMonitor? monitor = null,
        IAlertSink? alerts = null, AnalyzerII.Core.History.CombatHistoryStore? history = null)
    {
        History = history;
        if (history is { Enabled: true } && history.Load() is { Problem: null, LastCharacter: { } last }) characterLabel = last;
        this.source = source;
        this.ui = ui;
        this.memory = memory;
        this.monitor = monitor;
        this.alerts = alerts;
        StartMonitor = new(StartWindow, () => CanChooseWindow && monitor != null && ProcessId > 0);
        StartSession = new(() => _ = StartDemoAsync(), () => !closed && source is IHealthDemoSource
            && Phase is ReplayPhase.Idle or ReplayPhase.Complete or ReplayPhase.Failed or ReplayPhase.Disconnected);
        PauseSession = new(TogglePause, () => !closed && Phase is ReplayPhase.Playing or ReplayPhase.Paused
            or ReplayPhase.Monitoring or ReplayPhase.LivePaused);
        StopSession = new(EndDemo, () => !closed && Phase is not (ReplayPhase.Idle or ReplayPhase.Stopping));
        selectedSection = Navigation.Find(memory.Section);
        profileSource = profiles;
        this.profiles = ReadProfiles(profiles, out var note);
        if (memory.Profile is string remembered)
        {
            if (Profiles.Contains(remembered)) selectedProfile = remembered;
            else if (note.Length == 0) note = $"Saved profile '{remembered}' was not found. Choose another profile.";
        }
        profileNote = note;
        OpenSection = new(() => { if (selectedSection.OpensTool is Tool tool) windows.Open(tool); },
            () => !closed && selectedSection.OpensTool is not null);
        NextSection = new(() => Step(1), () => !closed);
        PreviousSection = new(() => Step(-1), () => !closed);
        ShellCommand Open(Tool tool) => new(() => windows.Open(tool), () => !closed);
        Calibration = Open(Tool.Calibration);
        Abilities = Open(Tool.Abilities);
        Health = Open(Tool.Health);
        Threat = Open(Tool.Threat);
        Check = new(() => _ = CheckAsync(), () => !closed && !Busy);
        Cancel = new(CancelCheck, () => !closed && active is { IsCancellationRequested: false });
    }

    private static IReadOnlyList<string> ReadProfiles(IProfileSource? profiles, out string note)
    {
        note = "";
        if (profiles is null) return [];
        try
        {
            var ids = profiles.ListIds().Where(UiPreferences.IsProfileId).Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal).ToList();
            if (ids.Count == 0) note = "No profiles found.";
            return ids;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Paths stay out of the UI; the type is enough to tell a missing folder from bad JSON.
            System.Diagnostics.Trace.TraceError("Profile listing failed: {0}", ex.GetType().Name);
            note = "Profiles could not be read. Open Profiles / Calibration to check the profile folder.";
            return [];
        }
    }

    private void Step(int delta)
    {
        var index = (IndexOf(selectedSection) + delta + Sections.Count) % Sections.Count;
        SelectedSection = Sections[index];
    }

    private int IndexOf(NavigationSection section)
    {
        for (var i = 0; i < Sections.Count; i++) if (Sections[i] == section) return i;
        return 0;
    }

    private void Refresh()
    {
        Raise(nameof(Busy));
        Check.Refresh();
        Cancel.Refresh();
    }

    private void CancelCheck()
    {
        Status = "Cancelling demo check...";
        active!.Cancel();
        Cancel.Refresh();
    }

    private async Task CheckAsync()
    {
        var job = new CancellationTokenSource();
        active = job;
        Counts = null;
        Status = "Checking synthetic replays...";
        Refresh();
        DemoCounts? result = null;
        try
        {
            result = await source.ReadAsync(job.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (job.IsCancellationRequested) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // ICommand has no awaiting caller. Recover the controls even for a failed
            // provider, without exposing file names or replay contents in diagnostics.
            System.Diagnostics.Trace.TraceError("Demo validation failed: {0}", ex.GetType().Name);
        }

        ui.Post(() =>
        {
            if (closed) return;
            var cancelled = job.IsCancellationRequested;
            active = null;
            job.Dispose();
            Counts = cancelled ? null : result;
            Status = cancelled ? "Demo check cancelled." : result == null
                ? "Demo check failed. Restore the bundled JSON files and matching native library, then retry."
                : "All three synthetic replays verified.";
            Refresh();
        });
    }

    public void Dispose()
    {
        if (closed) return;
        closed = true;
        EndDemo();
        active?.Cancel();
        active?.Dispose();
        active = null;
        Refresh();
        foreach (var command in new[] { Calibration, Abilities, Health, Threat, OpenSection, NextSection, PreviousSection }) command.Refresh();
    }
}
