namespace Threshold.Core.Amplifier;
public sealed class ResponseListener
{
    public object Owner { get; }

    public Action<object?> OnResult { get; }

    public Action<Exception> OnFault { get; }

    public ResponseListener(object owner, Action<object?> onResult, Action<Exception> onFault)
    {
        Owner = owner;
        OnResult = onResult;
        OnFault = onFault;
    }
}
