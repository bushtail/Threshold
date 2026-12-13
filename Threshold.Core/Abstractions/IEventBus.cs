namespace Threshold.Core.Abstractions;

public interface IEventBus
{
    void AddListener(string eventName, object listener, Action<object?, object?> callback);
    void AddListener(string eventName, object listener, int priority, Action<object?, object?> callback);
    void RemoveListener(object listener);
    void RemoveListener(string eventName, object listener);
    void SendEvent(string eventName, object? sender = null, object? message = null);
}
