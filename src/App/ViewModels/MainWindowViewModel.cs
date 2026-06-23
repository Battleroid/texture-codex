using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TextureCodex.App.Services;
using Tiger;

namespace TextureCodex.App.ViewModels;

public sealed partial class MainWindowViewModel : ViewModelBase
{
    public LibraryViewModel Library { get; } = new();
    [ObservableProperty] private ObservableCollection<TabItemViewModel> _tabs = new();
    [ObservableProperty] private TabItemViewModel? _selectedTab;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private double _progressValue;
    [ObservableProperty] private string _progressText = "";
    [ObservableProperty] private string _statusText = "Ready.";
    [ObservableProperty] private bool _indexLoaded;
    [ObservableProperty] private string _gameDirText = "";

    private readonly DispatcherTimer _flushTimer;

    public MainWindowViewModel()
    {
        Tabs.Add(Library);
        SelectedTab = Library;
        Library.OpenRequested = OpenInTab;
        Library.ExportRequested = (list, label) => DoExport(list, label, byCategory: false);
        UpdateGameDirText();

        // Persist the thumbnail cache periodically so re-browsing is instant across sessions.
        _flushTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _flushTimer.Tick += (_, _) => AppState.Instance.FlushCaches();
        _flushTimer.Start();

        if (AppState.Instance.GameDirValid)
            _ = LoadIndex();        // auto-index on startup for a nicer first run
        else
            StatusText = "Set the Marathon game folder in Settings, then Load.";
    }

    public void OnClosing() => AppState.Instance.FlushCaches();

    public void UpdateGameDirText()
    {
        var c = AppState.Instance.Config;
        GameDirText = string.IsNullOrEmpty(c.GameDir) ? "no game folder set" : c.GameDir!;
    }

    [RelayCommand]
    private async Task LoadIndex()
    {
        var st = AppState.Instance;
        if (IsBusy) return;
        if (!st.GameDirValid) { StatusText = "Set a valid Marathon game folder in Settings."; return; }
        IsBusy = true; ProgressValue = 0; ProgressText = "Loading…";
        try
        {
            TextureManager mgr = await Task.Run(() => st.BuildIndex((p, m) =>
                Dispatcher.UIThread.Post(() => { ProgressValue = p; ProgressText = m; })));
            Library.SetTextures(mgr);
            IndexLoaded = true;
            StatusText = $"{mgr.Textures.Count:N0} textures in {mgr.PackageCount} packages";
            BuildGroupsInBackground();
        }
        catch (Exception ex) { StatusText = "Load failed: " + ex.Message; }
        finally { IsBusy = false; }
    }

    /// <summary>Compute (or load cached) asset groups off the UI thread, then enable the toggle.</summary>
    private void BuildGroupsInBackground()
    {
        _ = Task.Run(() =>
        {
            try
            {
                var g = AppState.Instance.BuildOrLoadGroups((_, _) => { });
                Dispatcher.UIThread.Post(() => Library.SetGroups(g));
            }
            catch { }
        });
    }

    public void OpenInTab(TextureEntry e)
    {
        // Dedupe: focus an existing tab for this texture.
        var existing = Tabs.OfType<FullViewTabViewModel>().FirstOrDefault(t => t.Entry.TagHash == e.TagHash);
        if (existing != null) { SelectedTab = existing; return; }
        var tab = new FullViewTabViewModel(e);
        Tabs.Add(tab);
        SelectedTab = tab;
    }

    [RelayCommand]
    private void CloseTab(TabItemViewModel? tab)
    {
        if (tab is null || !tab.CanClose) return;
        int i = Tabs.IndexOf(tab);
        Tabs.Remove(tab);
        if (SelectedTab == tab)
            SelectedTab = Tabs.Count > 0 ? Tabs[Math.Max(0, Math.Min(i, Tabs.Count - 1))] : Library;
    }

    // ---- export ----

    [RelayCommand] private Task ExportSelected() => DoExport(Library.SelectedEntries, "selected", false);
    [RelayCommand] private Task ExportListed() => DoExport(Library.ListedEntries, "listed", true);
    [RelayCommand] private Task ExportAll() => DoExport(Library.AllEntries, "all", true);

    private async Task DoExport(IReadOnlyList<TextureEntry> list, string label, bool byCategory)
    {
        var st = AppState.Instance;
        if (st.Manager == null || IsBusy) return;
        if (list.Count == 0) { StatusText = "Nothing to export."; return; }
        IsBusy = true; ProgressValue = 0; ProgressText = $"Exporting {label}…";
        bool dds = st.Config.ExportFormat == "both";
        string dir = st.EffectiveExportDir;
        try
        {
            int n = await TextureExporter.ExportBulk(st.Manager, list, dir, dds, byCategory,
                (p, m) => Dispatcher.UIThread.Post(() => { ProgressValue = p; ProgressText = m; }),
                CancellationToken.None);
            StatusText = $"Exported {n} textures to {dir}";
        }
        catch (Exception ex) { StatusText = "Export failed: " + ex.Message; }
        finally { IsBusy = false; st.FlushCaches(); }
    }
}
