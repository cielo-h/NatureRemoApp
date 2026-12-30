using System;
using System.Collections.ObjectModel;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NatureRemo;
using NatureRemoApp.Services;

namespace NatureRemoApp.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    // One HttpClient for the whole app. NatureRemoApi does not dispose a client it did not create.
    private static readonly HttpClient SharedHttp = new();

    // Commands are sent one at a time to avoid hammering the rate-limited API.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private NatureRemoApi? _api;

    public MainViewModel()
    {
        // Set the field directly so that loading does not write the value back.
        _themeIndex = AppSettings.LoadThemeIndex();
    }

    // ---- connection ----------------------------------------------------------

    [ObservableProperty] private string _token = "";
    [ObservableProperty] private bool _rememberToken = true;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _status = "Enter your Nature Remo access token and press Connect.";

    /// <summary>One entry per appliance; the sidebar menu is built from this list.</summary>
    public ObservableCollection<ApplianceViewModel> Appliances { get; } = [];

    // ---- what the content area shows ----------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowConnectBar), nameof(ShowDetail), nameof(ShowPlaceholder))]
    private bool _isConnected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDetail), nameof(ShowPlaceholder))]
    private bool _showSettings;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDetail), nameof(ShowPlaceholder))]
    private ApplianceViewModel? _selectedAppliance;

    public bool ShowConnectBar => !IsConnected;
    public bool ShowDetail => IsConnected && !ShowSettings && SelectedAppliance is not null;
    public bool ShowPlaceholder => IsConnected && !ShowSettings && SelectedAppliance is null;

    // ---- theme ---------------------------------------------------------------

    /// <summary>0 = follow the system, 1 = light, 2 = dark.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Theme))]
    private int _themeIndex;

    public Microsoft.UI.Xaml.ElementTheme Theme => ThemeIndex switch
    {
        1 => Microsoft.UI.Xaml.ElementTheme.Light,
        2 => Microsoft.UI.Xaml.ElementTheme.Dark,
        _ => Microsoft.UI.Xaml.ElementTheme.Default, // follows the system theme, including live changes
    };

    partial void OnThemeIndexChanged(int value) => AppSettings.SaveThemeIndex(value);

    // ---- commands ------------------------------------------------------------

    /// <summary>Loads the saved token (if any) and connects.</summary>
    public async Task InitializeAsync()
    {
        var saved = TokenStore.Load();
        if (string.IsNullOrEmpty(saved)) return;

        Token = saved;
        await ConnectAsync();
    }

    /// <summary>Fetches all appliances and rebuilds the sidebar menu. Also used to reload.</summary>
    [RelayCommand]
    private async Task ConnectAsync()
    {
        var token = Token.Trim();
        if (token.Length == 0)
        {
            Status = "Enter an access token first.";
            return;
        }

        IsBusy = true;
        Status = "Loading appliances...";
        try
        {
            _api?.Dispose();
            var api = _api = new NatureRemoApi(token, SharedHttp);

            var appliances = await api.GetAppliancesAsync();

            SelectedAppliance = null;
            Appliances.Clear();
            foreach (var appliance in appliances)
                Appliances.Add(new ApplianceViewModel(appliance, api, RunAsync));

            IsConnected = true;
            if (RememberToken) TokenStore.Save(token);

            Status = $"{appliances.Count} appliance(s) loaded. Remaining requests: {api.RateLimit.Remaining?.ToString() ?? "?"}";
        }
        catch (NatureRemoException ex)
        {
            Status = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Forget()
    {
        TokenStore.Clear();
        Token = "";
        SelectedAppliance = null;
        Appliances.Clear();
        _api?.Dispose();
        _api = null;
        IsConnected = false;
        Status = "Saved token removed.";
    }

    /// <summary>Runs one operation, serialized, and reports the result in the status bar.</summary>
    public async Task RunAsync(Func<Task> action)
    {
        await _gate.WaitAsync();
        try
        {
            Status = "Sending...";
            await action();
            Status = $"Done. Remaining requests: {_api?.RateLimit.Remaining?.ToString() ?? "?"}";
        }
        catch (NatureRemoException ex)
        {
            Status = ex.Message;
        }
        finally
        {
            _gate.Release();
        }
    }
}
