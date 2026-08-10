using System.Collections.ObjectModel;
using AutoMouse.Core;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AutoMouse.ViewModels;

/// <summary>A named group of action steps — one "operation" (macro) in the multi-operation manager.</summary>
public sealed partial class Operation : ObservableObject
{
    [ObservableProperty] private string _name = "Untitled";

    /// <summary>Last saved file path (in-memory only; not persisted into the script json). Set on Save / Load-recent.</summary>
    public string? FilePath { get; set; }

    public ObservableCollection<ActionStep> Steps { get; } = new();
}
