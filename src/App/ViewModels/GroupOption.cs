namespace TextureCodex.App.ViewModels;

/// <summary>An entry in the group dropdown (a category or package, plus an "All" sentinel).</summary>
public sealed class GroupOption
{
    public string Key { get; init; } = "";     // "" => all
    public int Count { get; init; }
    public bool IsAll => Key.Length == 0;
    public string Display => IsAll ? $"All ({Count})" : $"{Key} ({Count})";
}
