using JetBrains.Annotations;
using Threshold.Core.Amplifier;
using Threshold.Core.Bluetooth;
using Threshold.Core.Configuration;
using Threshold.Core.Models.Amplifier;
using Threshold.Core.Models.Bluetooth;
using Threshold.Core.Presets;
using Threshold.Core.Storage;

namespace Threshold.Core;

[UsedImplicitly]
public sealed class ThresholdCore : IAsyncDisposable
{
    private readonly AmpManager _ampManager;
    private readonly SQLiteAmpRepository _repository;
    private readonly SemaphoreSlim _connectionGate = new(1, 1);

    private ConnectedAmp? _connection;
    private volatile bool _disposed;

    public ThresholdCore(string assetsDirectory, string databasePath, string? configOverrideDirectory = null)
    {
        var configuration = new AmpConfigurationProvider(assetsDirectory, configOverrideDirectory);

        _repository = new SQLiteAmpRepository(databasePath);
        _ampManager = new AmpManager(new BTManager(), configuration);

        _ampManager.StateChanged += OnAmpStateChanged;

        Presets = new PresetsManager(_repository, new PresetControlDataCodec(configuration));
    }

    public PresetsManager Presets { get; }

    public EAmpConnectionState ConnectionState => _ampManager.CurrentState;

    public ConnectedAmp? CurrentAmp => ConnectionState == EAmpConnectionState.Connected ? _connection : null;

    // Raised on the thread that changed the state (for example a Bluetooth callback), so hosts must marshal to their UI thread.
    public event Action<EAmpConnectionState>? ConnectionStateChanged;

    public Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        return _repository.InitializeAsync(cancellationToken);
    }

    public Task<IReadOnlyList<DiscoveredAmp>> ScanAmpsAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        return _ampManager.ScanAmpsAsync(cancellationToken);
    }

    public Task<IReadOnlyList<DiscoveredBluetoothDevice>> ScanClassicAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        return _ampManager.ScanClassicAsync(cancellationToken);
    }

    // The returned amp session belongs to this client and closes on disconnect.
    public async Task<ConnectedAmp> ConnectAsync(DiscoveredAmp target, int? requestedMTU = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);

        await _connectionGate.WaitAsync(cancellationToken);

        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            await CloseConnectionAsync();

            var connection = await _ampManager.ConnectAmpAsync(target, requestedMTU, cancellationToken);

            _connection = connection;

            return connection;
        }
        finally
        {
            _connectionGate.Release();
        }
    }

    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await _connectionGate.WaitAsync(cancellationToken);

        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            await CloseConnectionAsync();
        }
        finally
        {
            _connectionGate.Release();
        }
    }

    private void OnAmpStateChanged(EAmpConnectionState state)
    {
        ConnectionStateChanged?.Invoke(state);
    }

    private async Task CloseConnectionAsync()
    {
        var previous = _connection;

        _connection = null;

        try
        {
            await _ampManager.DisconnectAsync();
        }
        finally
        {
            previous?.Amp.Dispose();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _connectionGate.WaitAsync();

        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            try
            {
                await CloseConnectionAsync();
            }
            finally
            {
                await _ampManager.DisposeAsync();
            }
        }
        finally
        {
            _connectionGate.Release();
        }
    }
}
