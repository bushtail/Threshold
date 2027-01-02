namespace Threshold.Core.Amplifier;

public sealed class ResponseListenerRegistry
{
    private readonly object _gate = new();
    private readonly Dictionary<string, List<ResponseListener>> _listeners = new(StringComparer.Ordinal);

    public void AddListener(string key, ResponseListener listener)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(listener);

        lock (_gate)
        {
            if (!_listeners.TryGetValue(key, out var entries))
            {
                entries = new List<ResponseListener>();

                _listeners.Add(key, entries);
            }

            if (!entries.Contains(listener))
            {
                entries.Add(listener);
            }
        }
    }

    public ResponseListener? RemoveFirst(string key)
    {
        lock (_gate)
        {
            if (!_listeners.TryGetValue(key, out var entries) || entries.Count == 0)
            {
                return null;
            }

            var listener = entries[0];

            entries.RemoveAt(0);

            RemoveEmptyKey(key, entries);

            return listener;
        }
    }

    public ResponseListener? RemoveLast(string key)
    {
        lock (_gate)
        {
            if (!_listeners.TryGetValue(key, out var entries) || entries.Count == 0)
            {
                return null;
            }

            var index = entries.Count - 1;
            var listener = entries[index];

            entries.RemoveAt(index);

            RemoveEmptyKey(key, entries);

            return listener;
        }
    }

    public IReadOnlyList<ResponseListener> RemoveAll(string key)
    {
        lock (_gate)
        {
            if (!_listeners.Remove(key, out var entries))
            {
                return Array.Empty<ResponseListener>();
            }

            return entries.ToArray();
        }
    }

    public void RemoveListener(object owner)
    {
        ArgumentNullException.ThrowIfNull(owner);

        lock (_gate)
        {
            foreach (var key in _listeners.Keys.ToArray())
            {
                var entries = _listeners[key];

                entries.RemoveAll(listener => Equals(listener.Owner, owner));

                RemoveEmptyKey(key, entries);
            }
        }
    }

    public IReadOnlyList<ResponseListener> TakeAll()
    {
        lock (_gate)
        {
            var listeners = _listeners.Values.SelectMany(entries => entries).ToArray();

            _listeners.Clear();

            return listeners;
        }
    }

    private void RemoveEmptyKey(string key, List<ResponseListener> entries)
    {
        if (entries.Count == 0)
        {
            _listeners.Remove(key);
        }
    }
}
