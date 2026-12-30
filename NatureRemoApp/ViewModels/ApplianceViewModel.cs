using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NatureRemo;

namespace NatureRemoApp.ViewModels;

/// <summary>A button shown on an appliance card.</summary>
public sealed record ButtonItem(string Label, ICommand Command);

/// <summary>
/// Wraps one <see cref="Appliance"/> for the UI. The kind of appliance is decided by which
/// sub-objects it has (AirCon / Tv / Light / Signals), not by the Type string.
/// </summary>
public sealed partial class ApplianceViewModel : ObservableObject
{
    private readonly Appliance _source;
    private readonly NatureRemoApi _api;
    private readonly Func<Func<Task>, Task> _run;

    public ApplianceViewModel(Appliance source, NatureRemoApi api, Func<Func<Task>, Task> run)
    {
        _source = source;
        _api = api;
        _run = run;

        Buttons = BuildButtons();

        var modes = source.AirCon?.Range?.Modes;
        if (modes is { Count: > 0 })
        {
            IsAc = true;
            Modes = [.. modes.Keys];
            StateText = Describe(source.Settings);

            var current = source.Settings?.Mode;
            SelectedMode = current is not null && Modes.Contains(current) ? current : Modes[0];
        }
    }

    public string Id => _source.Id;
    public string Nickname => _source.Nickname;
    public string TypeText => _source.Type;

    /// <summary>Sidebar icon (Segoe Fluent Icons glyph). Change the codes here to restyle the menu.</summary>
    public string IconGlyph =>
        IsAc ? "" :
        _source.Tv is not null ? "" :
        _source.Light is not null ? "" :
        "";

    // ---- air conditioner ---------------------------------------------------

    public bool IsAc { get; }
    public IReadOnlyList<string> Modes { get; } = [];

    [ObservableProperty] private string? _selectedMode;
    [ObservableProperty] private IReadOnlyList<string> _temps = [];
    [ObservableProperty] private string? _selectedTemp;
    [ObservableProperty] private IReadOnlyList<string> _vols = [];
    [ObservableProperty] private string? _selectedVol;
    [ObservableProperty] private IReadOnlyList<string> _dirs = [];
    [ObservableProperty] private string? _selectedDir;
    [ObservableProperty] private string _stateText = "";

    // The available temperatures / volumes / directions depend on the operation mode.
    partial void OnSelectedModeChanged(string? value)
    {
        var prevTemp = SelectedTemp;
        var prevVol = SelectedVol;
        var prevDir = SelectedDir;

        AirConRangeMode? range = null;
        var modes = _source.AirCon?.Range?.Modes;
        if (value is not null && modes is not null)
            modes.TryGetValue(value, out range);

        Temps = range?.Temp ?? [];
        Vols = range?.Vol ?? [];
        Dirs = range?.Dir ?? [];

        // Prefer the previous choice, then the last known device settings, then the first item.
        var settings = _source.Settings?.Mode == value ? _source.Settings : null;
        SelectedTemp = Pick(Temps, prevTemp, settings?.Temp);
        SelectedVol = Pick(Vols, prevVol, settings?.Vol);
        SelectedDir = Pick(Dirs, prevDir, settings?.Dir);
    }

    private static string? Pick(IReadOnlyList<string> items, params string?[] preferred) =>
        preferred.FirstOrDefault(p => p is not null && items.Contains(p)) ?? items.FirstOrDefault();

    private static string Describe(AirConParams? s) => s switch
    {
        null => "",
        { Button: "power-off" } => "Power: off (last command sent)",
        _ => $"{s.Mode} / {s.Temp} / vol {s.Vol} / dir {s.Dir} (last command sent)",
    };

    [RelayCommand]
    private Task ApplyAcAsync() => _run(async () =>
    {
        // Sending settings also powers the unit on. Empty values are not sent.
        var s = await _api.UpdateAirconSettingsAsync(
            Id,
            operationMode: SelectedMode,
            temperature: SelectedTemp,
            airVolume: SelectedVol,
            airDirection: SelectedDir);
        StateText = Describe(s);
    });

    [RelayCommand]
    private Task PowerOffAsync() => _run(async () =>
    {
        var s = await _api.UpdateAirconSettingsAsync(Id, button: "power-off");
        StateText = Describe(s);
    });

    // ---- TV / light / learned signals --------------------------------------

    public IReadOnlyList<ButtonItem> Buttons { get; }
    public bool HasButtons => Buttons.Count > 0;
    public bool HasNoControls => !IsAc && !HasButtons;

    private List<ButtonItem> BuildButtons()
    {
        var items = new List<ButtonItem>();

        foreach (var b in _source.Tv?.Buttons ?? [])
            items.Add(Make(LabelOf(b), () => _api.SendTvInfraredSignalAsync(Id, b.Name)));

        foreach (var b in _source.Light?.Buttons ?? [])
            items.Add(Make(LabelOf(b), () => _api.SendLightInfraredSignalAsync(Id, b.Name)));

        foreach (var s in _source.Signals ?? [])
            items.Add(Make(s.Name, () => _api.SendSignalAsync(s.Id)));

        return items;
    }

    private static string LabelOf(NatureRemo.Button b) =>
        string.IsNullOrWhiteSpace(b.Label) ? b.Name : b.Label;

    private ButtonItem Make(string label, Func<Task> send) =>
        new(label, new AsyncRelayCommand(() => _run(send)));
}
