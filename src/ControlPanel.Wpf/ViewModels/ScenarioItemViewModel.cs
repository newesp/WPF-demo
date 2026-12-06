using CommunityToolkit.Mvvm.ComponentModel;
using SmartRoomControl.Shared.Dtos;

namespace SmartRoomControl.Wpf.ViewModels;

public sealed partial class ScenarioItemViewModel : ObservableObject
{
    public ScenarioItemViewModel(ScenarioDto dto)
    {
        Id = dto.Id;
        Name = dto.Name;
        IsBuiltIn = dto.IsBuiltIn;
        Steps = dto.Steps;
    }

    public int Id { get; }
    public string Name { get; }
    public bool IsBuiltIn { get; }
    public IReadOnlyList<MacroStepDto> Steps { get; }

    public string StepCountSummary => $"{Steps.Count} 步驟";

    [ObservableProperty]
    private bool _isActive;

    [ObservableProperty]
    private bool _isRunning;
}
