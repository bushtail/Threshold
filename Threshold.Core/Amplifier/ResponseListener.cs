namespace Threshold.Core.Amplifier;
public sealed class ResponseListener
{
    public object Owner { get; }

    public Action<object?> OnResult { get; }

    public ResponseListener(object owner, Action<object?> onResult)
    {
        Owner = owner;
        OnResult = onResult;
    }
}
