using CommunityToolkit.Mvvm.ComponentModel;

namespace TextureCodex.App.ViewModels;

/// <summary>Base for anything hosted as a tab in the main TabControl.</summary>
public abstract partial class TabItemViewModel : ViewModelBase
{
    [ObservableProperty] private string _title = "";
    public virtual bool CanClose => true;
}
