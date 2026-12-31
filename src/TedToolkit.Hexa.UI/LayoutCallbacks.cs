namespace TedToolkit.Hexa.UI;

/// <summary>Cache a synchronous delegate or an AsyncAction per owner. SaveAsync generates SaveAction.</summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class UiActionAttribute : Attribute;

internal delegate T ReadValue<T>(in RowItem item);

// Store indices, never spans or caller refs. A list belongs to one root and survives frame resets.
internal readonly record struct LayoutCallback(
    LayoutData Owner, int Index, Delegate Handler, object? State, Delegate? Reader, Action<LayoutCallback> Invoke)
{
    internal T Value<T>() => ((ReadValue<T>)Reader!)(in Owner.Span[Index]);

    internal static void Dispatch(List<LayoutCallback>? pending)
    {
        if (pending is not { Count: > 0 }) return;
        try
        {
            foreach (var callback in pending)
            {
                ref readonly var item = ref callback.Owner.Span[callback.Index];
                if (item.Action.Activation.Clicked || item.Changed)
                    callback.Invoke(callback);
            }
        }
        finally
        {
            pending.Clear();
        }
    }
}
