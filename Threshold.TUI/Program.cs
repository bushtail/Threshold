using System.Collections.ObjectModel;
﻿using Terminal.Gui.App;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Threshold.Core;
using Threshold.Core.Models.Amplifier;

namespace Threshold.TUI;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        try
        {
            await RunAsync(args);

            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Threshold failed: {exception.Message}");

            return 1;
        }
    }

    private static async Task RunAsync(string[] args)
    {
        var assetsDirectory = args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "Resources");
        var dataDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var databasePath = Path.Combine(dataDirectory, "Threshold", "Threshold.db");
        var modelsPath = Path.Combine(assetsDirectory, "amp_models.json");

        if (!File.Exists(modelsPath))
        {
            throw new FileNotFoundException($"Amp configuration not found at {modelsPath}. Pass the assets directory as the first argument.", modelsPath);
        }

        await using var gateway = new ThresholdCore(assetsDirectory, databasePath);
        await gateway.InitializeAsync();

        using var shutdown = new CancellationTokenSource();

        Task? pendingOperation = null;
        IReadOnlyList<DiscoveredAmp> nearbyAmps = Array.Empty<DiscoveredAmp>();
        IReadOnlyList<StoredPreset> library = Array.Empty<StoredPreset>();
        var busy = false;

        using var app = Application.Create().Init();

        try
        {
            var window = new Window { Title = "Threshold" };
            var connectionLabel = new Label { Text = "Disconnected", X = 0, Y = 0, Width = Dim.Fill() };
            var status = new Label { Text = "Scan for an amp to get started.", X = 0, Y = Pos.AnchorEnd(1), Width = Dim.Fill() };

            var scan = new Button { Text = "_Scan", X = 0, Y = 1 };
            var save = new Button { Text = "Save _active preset", X = Pos.Right(scan) + 1, Y = 1 };
            var disconnect = new Button { Text = "_Disconnect", X = Pos.Right(save) + 1, Y = 1 };
            var quit = new Button { Text = "_Quit", X = Pos.Right(disconnect) + 1, Y = 1 };

            var devicesPanel = new FrameView { Title = "Nearby amps", X = 0, Y = 3, Width = Dim.Percent(33), Height = Dim.Fill(2) };
            var slotsPanel = new FrameView { Title = "Amp slots", X = Pos.Right(devicesPanel), Y = 3, Width = Dim.Percent(33), Height = Dim.Fill(2) };
            var libraryPanel = new FrameView { Title = "Local library", X = Pos.Right(slotsPanel), Y = 3, Width = Dim.Fill(), Height = Dim.Fill(2) };

            var devicesView = CreateList();
            var slotsView = CreateList();
            var libraryView = CreateList();
            var hint = new Label { Text = "Enter: connect, select a slot, or recall a library preset.", X = 0, Y = Pos.AnchorEnd(2), Width = Dim.Fill() };

            devicesPanel.Add(devicesView);
            slotsPanel.Add(slotsView);
            libraryPanel.Add(libraryView);
            window.Add(connectionLabel, scan, save, disconnect, quit, devicesPanel, slotsPanel, libraryPanel, hint, status);

            scan.Accepted += (_, _) => Run("Scanning for BLE amps…", token => gateway.ScanAmpsAsync(token), amps =>
            {
                nearbyAmps = amps;
                devicesView.SetSource([.. amps.Select(amp => $"{amp.Device.Name} [{amp.AmpType}]")]);

                status.Text = amps.Count == 0 ? "No supported amps found." : "Select an amp and press Enter.";
            });

            devicesView.Accepted += (_, _) =>
            {
                if (busy || devicesView.Value is not { } selectedIndex || selectedIndex < 0 || selectedIndex >= nearbyAmps.Count)
                {
                    return;
                }

                var target = nearbyAmps[selectedIndex];

                Run($"Connecting to {target.Device.Name}…", async token =>
                {
                    var connection = await gateway.ConnectAsync(target, cancellationToken: token);
                    IReadOnlyList<StoredPreset> presets = Array.Empty<StoredPreset>();
                    string? libraryError = null;

                    // The amp is already connected, so a library failure must not discard the connection or its slots.
                    try
                    {
                        presets = await gateway.Presets.GetLibraryAsync(connection.Amp.AmpType, token);
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        libraryError = exception.Message;
                    }

                    return (Connection: connection, Presets: presets, LibraryError: libraryError);
                }, result =>
                {
                    var connection = result.Connection;
                    var slotLabels = Enumerable.Range(1, connection.Amp.AvailablePresets).Select(number => $"Slot {number:00}").ToArray();

                    slotsView.SetSource([.. slotLabels]);
                    SetLibrary(result.Presets);

                    status.Text = result.LibraryError is null
                        ? $"Connected to {target.Device.Name}."
                        : $"Connected to {target.Device.Name}, but the local library could not be read: {result.LibraryError}";
                });
            };

            slotsView.Accepted += (_, _) =>
            {
                if (busy)
                {
                    return;
                }

                if (gateway.CurrentAmp is not { } connection)
                {
                    status.Text = "Not connected.";

                    return;
                }

                if (slotsView.Value is not int selectedIndex || selectedIndex < 0 || selectedIndex >= connection.Amp.AvailablePresets)
                {
                    return;
                }

                var slotIndex = selectedIndex;

                Run($"Reading slot {slotIndex + 1}…", token => connection.Amp.SelectPresetAsync(slotIndex, token), preset =>
                {
                    status.Text = $"Active: {preset.PresetName.Trim()} (slot {preset.PresetIndex + 1})";
                });
            };

            save.Accepted += (_, _) =>
            {
                if (gateway.CurrentAmp is not { } connection)
                {
                    status.Text = "Not connected.";

                    return;
                }

                Run("Saving the active preset…", async token =>
                {
                    var preset = await connection.Amp.ReadActivePresetAsync(cancellationToken: token);
                    var saved = await gateway.Presets.SaveToLibraryAsync(preset, cancellationToken: token);
                    var presets = await gateway.Presets.GetLibraryAsync(connection.Amp.AmpType, token);

                    return (Saved: saved, Presets: presets);
                }, result =>
                {
                    SetLibrary(result.Presets);

                    status.Text = $"Saved {result.Saved.Name.Trim()} to the local library.";
                });
            };

            libraryView.Accepted += (_, _) =>
            {
                if (busy)
                {
                    return;
                }

                if (gateway.CurrentAmp is not { } connection)
                {
                    status.Text = "Not connected.";

                    return;
                }

                if (libraryView.Value is not int selectedIndex || selectedIndex < 0 || selectedIndex >= library.Count)
                {
                    return;
                }

                var preset = library[selectedIndex];

                Run($"Recalling {preset.Name.Trim()}…", async token =>
                {
                    var active = await connection.Amp.ReadActivePresetAsync(cancellationToken: token);

                    await gateway.Presets.RecallFromLibraryAsync(connection, preset, active.PresetIndex, token);

                    return preset.Name.Trim();
                }, name =>
                {
                    status.Text = $"Queued {name} for recall.";
                });
            };

            disconnect.Accepted += (_, _) => Run("Disconnecting…", async token =>
            {
                await gateway.DisconnectAsync(token);

                return "Disconnected.";
            }, message =>
            {
                status.Text = message;
            });

            quit.Accepted += (_, _) => app.RequestStop();

            gateway.ConnectionStateChanged += OnConnectionStateChanged;

            RefreshConnection();
            app.Run(window);

            void OnConnectionStateChanged(EAmpConnectionState state)
            {
                if (shutdown.IsCancellationRequested)
                {
                    return;
                }

                app.Invoke(() =>
                {
                    if (shutdown.IsCancellationRequested)
                    {
                        return;
                    }

                    // Operations set busy, so a disconnect seen while idle was not requested by the user.
                    if (state == EAmpConnectionState.Disconnected && !busy)
                    {
                        status.Text = "Amp disconnected.";
                    }

                    RefreshConnection();
                });
            }

            void Run<T>(string message, Func<CancellationToken, Task<T>> operation, Action<T> apply)
            {
                if (busy)
                {
                    return;
                }

                busy = true;
                status.Text = message;

                RefreshConnection();

                pendingOperation = CompleteAsync();

                async Task CompleteAsync()
                {
                    try
                    {
                        var result = await operation(shutdown.Token).ConfigureAwait(false);

                        Post(() => apply(result));
                    }
                    catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
                    {
                    }
                    catch (Exception exception)
                    {
                        Post(() => status.Text = exception.Message);
                    }
                }
            }

            void Post(Action apply)
            {
                if (shutdown.IsCancellationRequested)
                {
                    return;
                }

                app.Invoke(() =>
                {
                    if (shutdown.IsCancellationRequested)
                    {
                        return;
                    }

                    busy = false;

                    try
                    {
                        apply();
                    }
                    finally
                    {
                        RefreshConnection();
                    }
                });
            }

            void RefreshConnection()
            {
                var connection = gateway.CurrentAmp;
                var connected = connection is not null;

                connectionLabel.Text = connected ? connection!.Model?.ModelName ?? connection.Amp.AmpType : "Disconnected";
                scan.Enabled = !busy;
                devicesView.Enabled = !busy;
                slotsView.Enabled = connected && !busy;
                libraryView.Enabled = connected && !busy;
                save.Enabled = connected && !busy;
                disconnect.Enabled = connected && !busy;

                if (!connected && !busy)
                {
                    slotsView.SetSource(new ObservableCollection<string>());
                    SetLibrary(Array.Empty<StoredPreset>());
                }
            }

            void SetLibrary(IReadOnlyList<StoredPreset> presets)
            {
                library = presets;

                libraryView.SetSource(new ObservableCollection<string>(presets.Select(preset => preset.Name.Trim())));
            }
        }
        finally
        {
            shutdown.Cancel();

            if (pendingOperation is not null)
            {
                await pendingOperation.ConfigureAwait(false);
            }
        }
    }

    private static ListView CreateList()
    {
        return new ListView
        {
            X = 0,
            Y = 0,
            Width = Dim.Fill(),
            Height = Dim.Fill()
        };
    }
}
