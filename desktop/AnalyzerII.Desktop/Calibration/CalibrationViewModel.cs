using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using AnalyzerII.Core.Ocr;
using AnalyzerII.Core.Shell;
using AnalyzerII.Core.Profiles;
using AnalyzerII.Core.Replay;
using Microsoft.Win32;

namespace AnalyzerII.Desktop.Calibration;

public sealed record ElementRow(string Kind, string Id, string Summary)
{
    public override string ToString() => $"{Kind} {Id}  {Summary}";
}

public sealed class DetectorRow(CalibrationViewModel owner, string id, bool enabled) : ObservableObject
{
    private bool _enabled = enabled;
    public string Id { get; } = id;
    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (Set(ref _enabled, value))
                owner.SetDetectorEnabled(Id, value);
        }
    }
}

/// <summary>Overlay shape in client pixels: regions are rectangles, anchors 1x1 cells.</summary>
public sealed record OverlayItem(string Kind, string Id, double X, double Y, double Width, double Height, bool Selected)
{
    public Brush Stroke => Selected ? Brushes.Orange : Kind == "anchor" ? Brushes.Cyan : Brushes.LimeGreen;
    public double Thickness => Selected ? 2 : 1;
}

/// <summary>
/// Calibration editor state (P04.03). All profile semantics live in <see cref="CalibrationDraft"/>
/// and the Rust core; this class only maps UI gestures and renders the resolved preview.
/// Frame decoding runs off the UI thread; everything else runs on it.
/// </summary>
public sealed class CalibrationViewModel : ObservableObject, IAsyncDisposable
{
    private OcrPreviewClient? _ocr;
    private string? _modelsDir = Environment.GetEnvironmentVariable("ANALYZER_OCR_MODELS");
    private int _previewScale = 1;
    private string _previewText = "";
    private bool _previewBusy;
    private Recording? _recording;
    private FramePixels? _frame;
    private CalibrationDraft? _draft;
    private List<ProfileDocument> _catalog = [];
    private ProfileCatalog? _profiles;
    private string? _catalogDir;
    private int _frameIndex;
    private int _loadGeneration;
    private WriteableBitmap? _frameImage;
    private double _zoom = 0.5;
    private string? _selectedProfileId;
    private ElementRow? _selectedElement;
    private string _status = "Open a recording and a profile folder.";
    private string _diagnostics = "";
    private string _newId = "";
    private uint _uiScale = 100;

    public CalibrationViewModel()
    {
        OpenRecordingCommand = new RelayCommand(OpenRecording);
        OpenCatalogCommand = new RelayCommand(OpenCatalog);
        AdoptReferenceCommand = new RelayCommand(AdoptReference, () => _draft is not null && _frame is not null);
        SaveCommand = new RelayCommand(Save, () => _draft is { Preview.Ok: true });
        ResetCommand = new RelayCommand(() => Edit(d => d.Reset()), () => _draft is not null);
        ImportCommand = new RelayCommand(Import, () => _selectedProfileId is not null);
        ExportCommand = new RelayCommand(Export, () => _draft is not null);
        AddRegionCommand = new RelayCommand(AddRegion, () => _draft is not null && IsNewIdUsable);
        AddAnchorCommand = new RelayCommand(AddAnchor, () => _draft is not null && IsNewIdUsable);
        PreviewCommand = new RelayCommand(() => _ = PreviewAsync(), () => !_previewBusy && _frame is not null && SelectedRegionRect() is not null);
        OpenModelsCommand = new RelayCommand(OpenModels);
        NewLocalProfileCommand = new RelayCommand(NewLocalProfile, () => _profiles is not null && _selectedProfileId is not null && _newId.Length > 0);
        _catalogDir = FindTrackedProfiles();
        if (_catalogDir is not null)
            LoadCatalog(_catalogDir);
    }

    public RelayCommand OpenRecordingCommand { get; }
    public RelayCommand OpenCatalogCommand { get; }
    public RelayCommand AdoptReferenceCommand { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand ResetCommand { get; }
    public RelayCommand ImportCommand { get; }
    public RelayCommand ExportCommand { get; }
    public RelayCommand AddRegionCommand { get; }
    public RelayCommand AddAnchorCommand { get; }
    public RelayCommand PreviewCommand { get; }
    public RelayCommand OpenModelsCommand { get; }
    public RelayCommand NewLocalProfileCommand { get; }

    public string PreviewText { get => _previewText; private set => Set(ref _previewText, value); }
    public string ModelsLabel => _modelsDir is null ? "OCR models: not set" : "OCR models: " + _modelsDir;

    /// <summary>Pixel replication for the preview (Settings::scale, 1..4).</summary>
    public int PreviewScale
    {
        get => _previewScale;
        set => Set(ref _previewScale, Math.Clamp(value, 1, 4));
    }

    public ObservableCollection<string> ProfileIds { get; } = [];
    public ObservableCollection<ElementRow> Elements { get; } = [];
    public ObservableCollection<DetectorRow> Detectors { get; } = [];
    public ObservableCollection<OverlayItem> Overlay { get; } = [];

    public string? RecordingPath => _recording?.Directory;
    public string? CatalogPath => _catalogDir;
    public int FrameCount => _recording?.Frames.Count ?? 0;
    public int MaxFrameIndex => Math.Max(0, FrameCount - 1);
    public WriteableBitmap? FrameImage { get => _frameImage; private set => Set(ref _frameImage, value); }
    public double FrameWidth => _frame?.Width ?? 0;
    public double FrameHeight => _frame?.Height ?? 0;
    public string FrameLabel => _frame is null ? "no frame" : $"frame {_frame.FrameId}  {_frame.Width}x{_frame.Height}  ({_frameIndex + 1}/{FrameCount})";
    public string Status { get => _status; private set => Set(ref _status, value); }
    public string Diagnostics { get => _diagnostics; private set => Set(ref _diagnostics, value); }
    public bool IsDirty => _draft?.IsDirty ?? false;

    public double Zoom
    {
        get => _zoom;
        set => Set(ref _zoom, Math.Clamp(value, 0.1, 16));
    }

    public int FrameIndex
    {
        get => _frameIndex;
        set
        {
            if (Set(ref _frameIndex, Math.Clamp(value, 0, MaxFrameIndex)))
                _ = LoadFrameAsync();
        }
    }

    public uint UiScalePercent
    {
        get => _uiScale;
        set
        {
            if (Set(ref _uiScale, Math.Clamp(value, 25u, 400u)))
                UpdateTarget();
        }
    }

    public string NewId { get => _newId; set => Set(ref _newId, value.Trim()); }
    private bool IsNewIdUsable => _newId.Length > 0 && Elements.All(e => e.Id != _newId);

    public string? SelectedProfileId
    {
        get => _selectedProfileId;
        set
        {
            if (!Set(ref _selectedProfileId, value) || value is null)
                return;
            try
            {
                _draft = CalibrationDraft.Create(_catalog, value, Target());
                Status = $"Editing local override for '{value}'. Baseline files are never modified.";
                var saved = CalibrationDraft.DefaultPath(value);
                if (File.Exists(saved))
                {
                    var loaded = CalibrationDraft.Import(_catalog, value, File.ReadAllText(saved), Target(), out var error);
                    if (loaded is not null)
                    {
                        _draft = loaded;
                        Status = $"Loaded saved local override {saved}.";
                    }
                    else
                    {
                        Status = $"Saved override not applied ({error?.Path}: {error?.Message}); starting empty. The file is unchanged.";
                    }
                }
            }
            catch (Exception e) when (e is InvalidOperationException or ProfileAbiException)
            {
                _draft = null;
                Status = e.Message;
            }
            Refresh();
        }
    }

    public ElementRow? SelectedElement
    {
        get => _selectedElement;
        set
        {
            if (Set(ref _selectedElement, value))
                RebuildOverlay();
        }
    }

    public void SetDetectorEnabled(string id, bool enabled) => Edit(d => d.SetDetectorEnabled(id, enabled));

    /// <summary>Click on the frame: moves the selected anchor there and samples its colour.</summary>
    public void OnClientClick(int x, int y)
    {
        if (_draft is null || _frame is null || _selectedElement is not { Kind: "anchor" } anchor)
            return;
        Edit(d => d.SampleAnchor(anchor.Id, _frame, x, y));
    }

    /// <summary>Drag on the frame: sets the selected region to the dragged client rectangle.</summary>
    public void OnClientDrag(int x, int y, int width, int height)
    {
        if (_draft is null || _frame is null || _selectedElement is not { Kind: "region" } region || width < 1 || height < 1)
            return;
        Edit(d => d.SelectRegion(region.Id, _frame, x, y, width, height));
    }

    private LayoutTarget? Target() =>
        _frame is null ? null : new LayoutTarget((uint)_frame.Width, (uint)_frame.Height, _uiScale);

    private void UpdateTarget()
    {
        if (_draft is null)
            return;
        _draft.SetTarget(Target());
        Refresh();
    }

    private void Edit(Action<CalibrationDraft> change)
    {
        if (_draft is null)
            return;
        try
        {
            change(_draft);
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or ProfileAbiException)
        {
            Status = e.Message;
        }
        Refresh();
    }

    private void OpenRecording()
    {
        var dialog = new OpenFolderDialog { Title = "Open an analyzer recording (folder with replay.tsv)" };
        var recordings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnalyzerII", "recordings");
        if (Directory.Exists(recordings))
            dialog.InitialDirectory = recordings;
        if (dialog.ShowDialog() == true)
            LoadRecording(dialog.FolderName);
    }

    /// <summary>Opens a replay directory and shows <paramref name="frameIndex"/> (0-based).</summary>
    public void LoadRecording(string directory, int frameIndex = 0)
    {
        try
        {
            _recording = Recording.Open(directory);
        }
        catch (RecordingException e)
        {
            Status = $"{e.Code}: {e.Message}";
            return;
        }
        Raise(nameof(RecordingPath));
        Raise(nameof(FrameCount));
        Raise(nameof(MaxFrameIndex));
        _frameIndex = Math.Clamp(frameIndex, 0, MaxFrameIndex);
        Raise(nameof(FrameIndex));
        _ = LoadFrameAsync();
    }

    private async Task LoadFrameAsync()
    {
        if (_recording is null)
            return;
        var generation = ++_loadGeneration;
        var entry = _recording.Frames[_frameIndex];
        Status = $"Loading frame {entry.FrameId}...";
        FramePixels frame;
        try
        {
            frame = await Task.Run(() => _recording.Load(entry));
        }
        catch (RecordingException e)
        {
            Status = $"{e.Code}: {e.Message}";
            return;
        }
        if (generation != _loadGeneration)
            return; // a newer request superseded this one
        var bitmap = new WriteableBitmap(frame.Width, frame.Height, 96, 96, PixelFormats.Bgr32, null);
        bitmap.WritePixels(new Int32Rect(0, 0, frame.Width, frame.Height), frame.Bgra, frame.Stride, 0);
        bitmap.Freeze();
        _frame = frame;
        FrameImage = bitmap;
        Raise(nameof(FrameWidth));
        Raise(nameof(FrameHeight));
        Raise(nameof(FrameLabel));
        Status = "Frame loaded.";
        UpdateTarget();
        RebuildOverlay();
    }

    private void OpenCatalog()
    {
        var dialog = new OpenFolderDialog { Title = "Open a profile folder (tracked baselines)" };
        if (_catalogDir is not null)
            dialog.InitialDirectory = _catalogDir;
        if (dialog.ShowDialog() == true)
            LoadCatalog(dialog.FolderName);
    }

    private void LoadCatalog(string dir)
    {
        try
        {
            _profiles = ProfileCatalog.Load(dir, ProfileCatalog.DefaultLocalDirectory);
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Status = e.Message;
            return;
        }
        _catalogDir = dir;
        _catalog = [.. _profiles.Documents];
        ProfileIds.Clear();
        foreach (var id in _profiles.ProfileIds)
            ProfileIds.Add(id);
        Raise(nameof(CatalogPath));
        var local = _profiles.ProfileIds.Count(_profiles.IsLocal);
        Status = $"{ProfileIds.Count} profile(s): {ProfileIds.Count - local} tracked in {dir}, {local} local in {ProfileCatalog.DefaultLocalDirectory}.";
    }

    /// <summary>Creates a local profile with the typed id that extends the selected profile.</summary>
    private void NewLocalProfile()
    {
        if (_profiles is null || _selectedProfileId is null)
            return;
        var id = _newId;
        var baseId = _selectedProfileId;
        try
        {
            var path = _profiles.CreateLocalProfile(id, baseId);
            LoadCatalog(_catalogDir!);
            NewId = "";
            SelectedProfileId = id;
            Status = $"Created local profile '{id}' extending '{baseId}' at {path}.";
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or IOException or ProfileAbiException)
        {
            Status = e.Message;
        }
    }

    private void AdoptReference()
    {
        if (_frame is null)
            return;
        Edit(d => d.AdoptReference(_frame, _uiScale));
    }

    private void AddRegion()
    {
        var anchor = Elements.FirstOrDefault(e => e.Kind == "anchor")?.Id;
        var id = _newId;
        Edit(d => d.SetRegion(id, 0, 0, 1, 1, anchor is null ? [] : [anchor]));
        NewId = "";
        SelectedElement = Elements.FirstOrDefault(e => e.Kind == "region" && e.Id == id);
        Status = $"Region '{id}' added: drag on the frame to place it.";
    }

    private void AddAnchor()
    {
        var id = _newId;
        Edit(d => d.SetAnchor(id, 0, 0, 0, 0, 0, tolerance: 8));
        NewId = "";
        SelectedElement = Elements.FirstOrDefault(e => e.Kind == "anchor" && e.Id == id);
        Status = $"Anchor '{id}' added: click a stable pixel on the frame to sample it.";
    }

    private void Save()
    {
        if (_draft is null)
            return;
        var path = CalibrationDraft.DefaultPath(_draft.ProfileId);
        try
        {
            _draft.Save(path, _profiles?.ProtectedDirectories ?? (_catalogDir is null ? [] : [_catalogDir]));
            Status = $"Saved local override to {path}.";
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Status = e.Message;
        }
        Raise(nameof(IsDirty));
    }

    private void Import()
    {
        if (_selectedProfileId is null)
            return;
        var dialog = new OpenFileDialog { Filter = "Profile override (*.json)|*.json" };
        if (dialog.ShowDialog() != true)
            return;
        var draft = CalibrationDraft.Import(_catalog, _selectedProfileId, File.ReadAllText(dialog.FileName), Target(), out var error);
        if (draft is null)
        {
            Status = $"Import refused: {error?.Path}: {error?.Message}";
            return;
        }
        _draft = draft;
        Status = $"Imported {dialog.FileName}.";
        Refresh();
    }

    private void Export()
    {
        if (_draft is null)
            return;
        var dialog = new SaveFileDialog { Filter = "Profile override (*.json)|*.json", FileName = _draft.ProfileId + ".override.json" };
        if (dialog.ShowDialog() != true)
            return;
        var full = Path.GetFullPath(dialog.FileName);
        if (_catalogDir is not null && full.StartsWith(Path.GetFullPath(_catalogDir) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            Status = "Refusing to export into the tracked profile folder.";
            return;
        }
        File.WriteAllText(full, _draft.ToOverrideJson());
        Status = $"Exported to {full}.";
    }

    private void Refresh()
    {
        var keep = _selectedElement;
        Elements.Clear();
        Detectors.Clear();
        var preview = _draft?.Preview;
        if (preview?.Layout is { } layout)
        {
            foreach (var a in layout.Anchors)
                Elements.Add(new ElementRow("anchor", a.Id, $"({a.X},{a.Y}) rgb {a.Rgb[0]},{a.Rgb[1]},{a.Rgb[2]} ±{a.Tolerance}"));
            foreach (var r in layout.Regions)
                Elements.Add(new ElementRow("region", r.Id, $"{r.X},{r.Y} {r.Width}x{r.Height}"));
        }
        else if (preview?.Profile is { } profile)
        {
            foreach (var a in profile.GetProperty("anchors").EnumerateArray())
                Elements.Add(new ElementRow("anchor", a.GetProperty("id").GetString()!, "(reference only)"));
            foreach (var r in profile.GetProperty("regions").EnumerateArray())
                Elements.Add(new ElementRow("region", r.GetProperty("id").GetString()!, "(reference only)"));
        }
        if (preview?.Profile is { } p)
            foreach (var d in p.GetProperty("detectors").EnumerateArray())
                Detectors.Add(new DetectorRow(this, d.GetProperty("id").GetString()!, d.GetProperty("enabled").GetBoolean()));
        _selectedElement = keep is null ? null : Elements.FirstOrDefault(e => e.Kind == keep.Kind && e.Id == keep.Id);
        Raise(nameof(SelectedElement));
        Raise(nameof(IsDirty));
        Diagnostics = preview switch
        {
            null => "",
            { Ok: false, Error: { } e } => $"Invalid: {e.Path}: {e.Message}{(e.Source is null ? "" : $"  [{e.Source}]")}",
            { LayoutError: { } e } => $"Valid profile, but not usable on this frame: {e.Path}: {e.Message}",
            { Layout: { } l } => $"Valid. Chain: {string.Join(" > ", preview.Chain ?? [])}\n"
                + (l.Exact ? "Exact reference: click/drag editing enabled." : $"Scaled {l.ScaleNum}/{l.ScaleDen}: editing needs the reference size (Adopt reference)."),
            _ => $"Valid. Chain: {string.Join(" > ", preview.Chain ?? [])}. Load a frame to lay it out.",
        };
        RebuildOverlay();
    }

    private void RebuildOverlay()
    {
        Overlay.Clear();
        if (_draft?.Preview.Layout is not { } layout)
            return;
        foreach (var r in layout.Regions)
            Overlay.Add(new OverlayItem("region", r.Id, r.X, r.Y, r.Width, r.Height, _selectedElement is { Kind: "region" } s && s.Id == r.Id));
        foreach (var a in layout.Anchors)
            Overlay.Add(new OverlayItem("anchor", a.Id, a.X - 2, a.Y - 2, 5, 5, _selectedElement is { Kind: "anchor" } s && s.Id == a.Id));
    }

    private PlacedRegion? SelectedRegionRect() =>
        _selectedElement is { Kind: "region" } s ? _draft?.Preview.Layout?.Regions.FirstOrDefault(r => r.Id == s.Id) : null;

    private void OpenModels()
    {
        var dialog = new OpenFolderDialog { Title = "Choose the verified local OCR model folder" };
        if (dialog.ShowDialog() != true)
            return;
        _modelsDir = dialog.FolderName;
        Raise(nameof(ModelsLabel));
        _ = StopOcrAsync();
    }

    /// <summary>Reads the selected region on the current frame through the OCR preview service.</summary>
    private async Task PreviewAsync()
    {
        if (_frame is not { } frame || SelectedRegionRect() is not { } r)
            return;
        _previewBusy = true;
        try
        {
            if (_ocr is null)
            {
                if (_modelsDir is null)
                {
                    PreviewText = "Choose the OCR model folder first (or set ANALYZER_OCR_MODELS).";
                    return;
                }
                var service = FindOcrService();
                if (service is null)
                {
                    PreviewText = "analyzer-ocr-service.exe not found (set ANALYZER_OCR_SERVICE or build it with the medium feature).";
                    return;
                }
                PreviewText = "Starting OCR service...";
                _ocr = await OcrPreviewClient.StartAsync(service, _modelsDir);
            }
            var result = await _ocr.ReadAsync(frame, r.X, r.Y, r.Width, r.Height, _previewScale);
            PreviewText = result.Ok
                ? $"'{result.Text}'  number: {result.Number?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none (not a single value)"}\n"
                  + $"min confidence: {(result.MinConfidence is double c ? c.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) : "n/a")}  "
                  + $"{result.Micros / 1000.0:0.0} ms  {_ocr.Provider}, scale {_previewScale}, frame {frame.FrameId}"
                : $"Not read: {result.Error}";
        }
        catch (Exception e) when (e is OcrPreviewException or IOException or ArgumentException)
        {
            PreviewText = $"OCR preview unavailable: {e.Message}";
            await StopOcrAsync();
        }
        finally
        {
            _previewBusy = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private async Task StopOcrAsync()
    {
        if (_ocr is { } ocr)
        {
            _ocr = null;
            await ocr.DisposeAsync();
        }
    }

    public ValueTask DisposeAsync() => new(StopOcrAsync());

    /// <summary>ANALYZER_OCR_SERVICE, next to the app, or (development) target/release above it.</summary>
    private static string? FindOcrService()
    {
        const string name = "analyzer-ocr-service.exe";
        if (Environment.GetEnvironmentVariable("ANALYZER_OCR_SERVICE") is { Length: > 0 } configured)
            return File.Exists(configured) ? configured : null;
        var local = Path.Combine(AppContext.BaseDirectory, name);
        if (File.Exists(local))
            return local;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "target", "release", name);
            if (File.Exists(candidate))
                return candidate;
        }
        return null;
    }

    /// <summary>Development convenience: the repository's tracked profiles folder above the executable.</summary>
    private static string? FindTrackedProfiles()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "profiles");
            if (File.Exists(Path.Combine(candidate, "profile-v2.schema.json")))
                return candidate;
        }
        return null;
    }
}
