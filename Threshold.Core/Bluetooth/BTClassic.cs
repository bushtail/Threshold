using InTheHand.Net;
using InTheHand.Net.Sockets;
using Threshold.Core.Abstractions;

namespace Threshold.Core.Bluetooth;

public sealed class BTClassic : IBluetoothClassicClient
{
    private BluetoothClient? _client;

    public bool IsConnected => _client?.Connected == true;

    public async Task<Stream> ConnectAsync(string deviceIdentifier, Guid serviceUUID, CancellationToken cancellationToken = default)
    {
        if (_client is not null)
        {
            throw new InvalidOperationException("A Bluetooth connection is already open.");
        }

        var address = BluetoothAddress.Parse(deviceIdentifier);
        var client = new BluetoothClient();

        _client = client;

        try
        {
            await client.ConnectAsync(address, serviceUUID).WaitAsync(cancellationToken);

            return client.GetStream();
        }
        catch
        {
            client.Dispose();

            _client = null;

            throw;
        }
    }

    public Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        _client?.Dispose();

        _client = null;

        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync();
    }
}
