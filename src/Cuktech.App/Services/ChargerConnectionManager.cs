using Cuktech.App.Ble;
using Cuktech.App.UI;
using Cuktech.Core.Client;
using Cuktech.Core.Config;
using Cuktech.Core.Device;
using Microsoft.Win32;

namespace Cuktech.App.Services;

public enum ConnectionPhase
{
    NotConfigured,
    Disconnected,
    Connecting,
    Connected,
    Reconnecting,
    Error
}

public sealed class ChargerConnectionManager : IAsyncDisposable
{
    private const int MaxHistorySamples = 60;

    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private readonly object _historyLock = new();
    private readonly Queue<double> _powerHistory = new(MaxHistorySamples);

    private CuktechUltraClient? _client;
    private CancellationTokenSource? _loopCts;
    private Task? _backgroundTask;
    private bool _disposed;

    public AppConfig Config { get; private set; }
    public ConnectionPhase Phase { get; private set; } = ConnectionPhase.Disconnected;
    public string StatusMessage { get; private set; }
    public ChargerStateSnapshot LatestState { get; private set; } = new ChargerState().Snapshot();

    public event Action<ChargerStateSnapshot>? StateUpdated;
    public event Action<ConnectionPhase, string>? StatusChanged;
    public event Action<string>? CommandError;

    public ChargerConnectionManager(AppConfig config)
    {
        Config = config;
        StatusMessage = AppStrings.Preparing(config.Language);
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    public double[] GetPowerHistory()
    {
        lock (_historyLock)
        {
            return _powerHistory.ToArray();
        }
    }

    public void Start() => RestartLoop();

    public void UpdateConfig(AppConfig newConfig, bool save = true)
    {
        Config = newConfig;
        if (save) ConfigStore.Save(Config);
        RestartLoop();
    }

    public void ReconnectNow() => RestartLoop();

    public void RefreshLocalizedStatus()
    {
        var l = Config.Language;
        string msg = Phase switch
        {
            ConnectionPhase.NotConfigured => AppStrings.NotConfigured(l),
            ConnectionPhase.Connecting => AppStrings.ConnectingDetail(l),
            ConnectionPhase.Connected => string.IsNullOrWhiteSpace(LatestState.FirmwareRevision)
                ? AppStrings.Connected(l)
                : $"{AppStrings.Connected(l)} · FW {LatestState.FirmwareRevision}",
            ConnectionPhase.Reconnecting => AppStrings.ConnectionLost(l),
            _ => StatusMessage
        };
        SetStatus(Phase, msg);
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume && !_disposed)
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(2500).ConfigureAwait(false);
                if (!_disposed) RestartLoop();
            });
        }
    }

    private void RestartLoop()
    {
        if (_disposed) return;

        var oldCts = _loopCts;
        _loopCts = new CancellationTokenSource();
        var ct = _loopCts.Token;

        oldCts?.Cancel();
        oldCts?.Dispose();

        _backgroundTask = Task.Run(() => RunConnectionLoopAsync(ct), ct);
    }

    private void SetStatus(ConnectionPhase phase, string message)
    {
        Phase = phase;
        StatusMessage = message;
        StatusChanged?.Invoke(phase, message);
    }

    private void OnClientStateChanged(ChargerStateSnapshot snap)
    {
        LatestState = snap;
        if (snap.Connected)
        {
            lock (_historyLock)
            {
                if (_powerHistory.Count >= MaxHistorySamples)
                    _powerHistory.Dequeue();
                _powerHistory.Enqueue(snap.TotalPowerW);
            }
        }
        StateUpdated?.Invoke(snap);
    }

    private async Task RunConnectionLoopAsync(CancellationToken ct)
    {
        await DisposeClientAsync().ConfigureAwait(false);

        if (!Config.HasCredentials)
        {
            LatestState = new ChargerState().Snapshot();
            StateUpdated?.Invoke(LatestState);
            SetStatus(ConnectionPhase.NotConfigured, AppStrings.NotConfigured(Config.Language));
            return;
        }

        int backoffSeconds = 2;

        while (!ct.IsCancellationRequested)
        {
            var lang = Config.Language;
            try
            {
                SetStatus(
                    backoffSeconds == 2 ? ConnectionPhase.Connecting : ConnectionPhase.Reconnecting,
                    AppStrings.ConnectingDetail(lang));

                IBleTransport transport = new WinRtBleTransport(Config.Mac, Config.BleAddress, TimeSpan.FromSeconds(10));
                var client = new CuktechUltraClient(transport, Config.Token);

                var lostTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                client.StateChanged += OnClientStateChanged;
                client.ConnectionLost += () => lostTcs.TrySetResult();

                await _lifecycleLock.WaitAsync(ct).ConfigureAwait(false);
                try
                {
                    _client = client;
                }
                finally
                {
                    _lifecycleLock.Release();
                }

                var initialSnap = await client.ConnectAsync(fetchInitialState: true, ct).ConfigureAwait(false);

                if (!string.IsNullOrWhiteSpace(transport.ResolvedAddress) &&
                    !string.Equals(Config.BleAddress, transport.ResolvedAddress, StringComparison.OrdinalIgnoreCase))
                {
                    Config.BleAddress = transport.ResolvedAddress;
                    try { ConfigStore.Save(Config); } catch { }
                }

                backoffSeconds = 2;
                OnClientStateChanged(initialSnap);
                SetStatus(
                    ConnectionPhase.Connected,
                    $"{AppStrings.Connected(Config.Language)} · FW {initialSnap.FirmwareRevision}");

                int pollSec = Math.Clamp(Config.PollIntervalSeconds, 0, 60);
                int consecutivePollFailures = 0;

                while (!ct.IsCancellationRequested && client.IsConnected && !lostTcs.Task.IsCompleted)
                {
                    var delayTask = Task.Delay(TimeSpan.FromSeconds(pollSec > 0 ? pollSec : 5), ct);
                    var finished = await Task.WhenAny(delayTask, lostTcs.Task).ConfigureAwait(false);
                    if (finished == lostTcs.Task || ct.IsCancellationRequested)
                        break;

                    if (pollSec > 0 && client.IsConnected)
                    {
                        try
                        {
                            await client.RefreshTelemetryAsync(ct).ConfigureAwait(false);
                            consecutivePollFailures = 0;
                        }
                        catch (OperationCanceledException)
                        {
                            break;
                        }
                        catch
                        {
                            consecutivePollFailures++;
                            if (consecutivePollFailures >= 3)
                                break;
                        }
                    }
                }

                if (!ct.IsCancellationRequested)
                {
                    SetStatus(ConnectionPhase.Reconnecting, AppStrings.ConnectionLost(Config.Language));
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                SetStatus(ConnectionPhase.Error, ex.Message);
            }
            finally
            {
                await DisposeClientAsync().ConfigureAwait(false);
            }

            if (ct.IsCancellationRequested)
                break;

            SetStatus(ConnectionPhase.Reconnecting, $"{AppStrings.ReconnectingIn(Config.Language, backoffSeconds)} ({StatusMessage})");
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(backoffSeconds), ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            backoffSeconds = Math.Min(backoffSeconds * 2, 15);
        }
    }

    private async Task DisposeClientAsync()
    {
        CuktechUltraClient? old;
        await _lifecycleLock.WaitAsync().ConfigureAwait(false);
        try
        {
            old = _client;
            _client = null;
        }
        finally
        {
            _lifecycleLock.Release();
        }

        if (old is not null)
        {
            old.StateChanged -= OnClientStateChanged;
            try { await old.DisposeAsync().ConfigureAwait(false); } catch { }
        }
    }

    private async Task ExecuteCommandAsync(Func<CuktechUltraClient, Task> action)
    {
        var client = _client;
        if (client is null || !client.IsConnected)
        {
            CommandError?.Invoke(AppStrings.NotConnectedErr(Config.Language));
            return;
        }

        try
        {
            await action(client).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            CommandError?.Invoke(AppStrings.CommandFailed(Config.Language, ex.Message));
        }
    }

    public Task RefreshNowAsync() => ExecuteCommandAsync(c => c.RefreshAsync());
    public Task SetPortEnabledAsync(string port, bool enabled) => ExecuteCommandAsync(c => c.SetPortEnabledAsync(port, enabled));
    public Task SetSceneModeAsync(SceneMode mode) => ExecuteCommandAsync(c => c.SetSceneModeAsync(mode));
    public Task SetPortTimerAsync(string port, int minutes) => ExecuteCommandAsync(c => c.SetPortTimerAsync(port, minutes));
    public Task SetUsbAAlwaysOnAsync(bool enabled) => ExecuteCommandAsync(c => c.SetUsbAAlwaysOnAsync(enabled));
    public Task SetScreenTimeoutAsync(ScreenTimeout timeout) => ExecuteCommandAsync(c => c.SetScreenTimeoutAsync(timeout));
    public Task SetScreenOffWhileIdleAsync(bool enabled) => ExecuteCommandAsync(c => c.SetScreenOffWhileIdleAsync(enabled));
    public Task SetScreenDirectionLockAsync(bool locked) => ExecuteCommandAsync(c => c.SetScreenDirectionLockAsync(locked));
    public Task SetProtocolSwitchesV2Async(ExtendedProtocolSwitches switches) => ExecuteCommandAsync(c => c.SetProtocolSwitchesV2Async(switches));
    public Task SetProtocolSwitchesV1Async(LegacyProtocolSwitches switches) => ExecuteCommandAsync(c => c.SetProtocolSwitchesV1Async(switches));
    public Task ResetSettingsAsync() => ExecuteCommandAsync(c => c.ResetSettingsAsync());

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;

        _loopCts?.Cancel();
        if (_backgroundTask is not null)
        {
            try { await _backgroundTask.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); } catch { }
        }
        _loopCts?.Dispose();
        await DisposeClientAsync().ConfigureAwait(false);
        _lifecycleLock.Dispose();
    }
}
