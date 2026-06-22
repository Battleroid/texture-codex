using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using TextureCodex.App.Services;
using TextureCodex.App.ViewModels;

namespace TextureCodex.App.Views;

public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
        var c = AppState.Instance.Config;
        GameDirBox.Text = c.GameDir ?? "";
        ExportDirBox.Text = c.ExportDir ?? "";
        FormatBox.SelectedIndex = c.ExportFormat == "both" ? 1 : 0;
    }

    private async void OnBrowseGame(object? sender, RoutedEventArgs e)
    {
        string? dir = await PickFolder("Select the Marathon game folder");
        if (dir != null) GameDirBox.Text = dir;
    }

    private async void OnBrowseExport(object? sender, RoutedEventArgs e)
    {
        string? dir = await PickFolder("Select the export folder");
        if (dir != null) ExportDirBox.Text = dir;
    }

    private async System.Threading.Tasks.Task<string?> PickFolder(string title)
    {
        var res = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        { Title = title, AllowMultiple = false });
        return res.Count > 0 ? res[0].TryGetLocalPath() : null;
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();

    private void OnSave(object? sender, RoutedEventArgs e)
    {
        var st = AppState.Instance;
        string oldGame = st.Config.GameDir ?? "";
        string newGame = (GameDirBox.Text ?? "").Trim();
        st.SetGameDir(newGame);
        st.SetExportDir(string.IsNullOrWhiteSpace(ExportDirBox.Text) ? null : ExportDirBox.Text!.Trim());
        st.SetExportFormat(FormatBox.SelectedIndex == 1 ? "both" : "png");

        if (DataContext is MainWindowViewModel vm)
        {
            vm.UpdateGameDirText();
            if (!string.Equals(oldGame, newGame, StringComparison.OrdinalIgnoreCase) && st.GameDirValid)
                vm.LoadIndexCommand.Execute(null);
        }
        Close();
    }
}
