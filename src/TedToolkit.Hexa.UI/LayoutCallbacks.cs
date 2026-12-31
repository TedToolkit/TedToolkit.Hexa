using System.Runtime.InteropServices;

namespace TedToolkit.Hexa.UI;

/// <summary>Cache a synchronous delegate or an AsyncAction per owner. SaveAsync generates SaveAction.</summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class UiActionAttribute : Attribute;

internal delegate void InvokeCallback(in LayoutCallback callback);
internal delegate T ReadValue<T>(in RowItem item);

// Store indices, never spans or caller refs. A list belongs to one root and survives frame resets.
internal readonly record struct LayoutCallback(
    LayoutData Owner, int Index, Delegate Handler, object? State, Delegate? Reader, InvokeCallback Invoke, bool Right)
{
    internal T Value<T>() => ((ReadValue<T>)Reader!)(in Owner.Span[Index]);

    internal static void Dispatch(List<LayoutCallback>? pending)
    {
        if (pending is not { Count: > 0 }) return;
        try
        {
            foreach (ref readonly var callback in CollectionsMarshal.AsSpan(pending))
            {
                ref readonly var item = ref callback.Owner.Span[callback.Index];
                if (item.Kind == ItemKind.Button && !item.Action.Finished) continue;
                if (callback.Right ? item.Action.RightClicked : item.Action.Clicked || item.Changed)
                    callback.Invoke(in callback);
            }
        }
        finally
        {
            pending.Clear();
        }
    }
}
