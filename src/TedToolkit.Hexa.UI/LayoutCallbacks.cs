using System.Runtime.InteropServices;

namespace TedToolkit.Hexa.UI;

/// <summary>Cache a synchronous delegate or an AsyncAction per owner. SaveAsync generates SaveAction.</summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class UiActionAttribute : Attribute;

internal delegate void InvokeCallback(in LayoutCallback callback);
internal delegate T ReadValue<T>(in RowItem item);

// Keep the stateful adapter in a static generic cache. A declaration only copies references.
internal readonly struct ChangeHandler<T>(Delegate action, object? state, InvokeCallback invoke)
{
    internal readonly Delegate Action = action ?? throw new ArgumentNullException(nameof(action));
    internal readonly object? State = state;
    internal readonly InvokeCallback Invoke = invoke;

    internal static ChangeHandler<T> Create(Action<T> action) =>
        new(action, null, static (in LayoutCallback c) => ((Action<T>)c.Handler)(c.Value<T>()));

    internal static ChangeHandler<T> Create<TState>(TState state, Action<TState, T> action) where TState : class =>
        new(action, state, static (in LayoutCallback c) => ((Action<TState, T>)c.Handler)((TState)c.State!, c.Value<T>()));
}

// Store indices, never spans or caller refs. A list belongs to one root and survives frame resets.
internal readonly record struct LayoutCallback(
    LayoutData Owner, int Index, object Handler, object? State, Delegate? Reader, InvokeCallback? Invoke, int Order)
{
    internal T Value<T>() => ((ReadValue<T>)Reader!)(in Owner.Span[Index]);

    // A hit can precede an editor already in the queue or come from a button
    // configured after a later sibling. Preserve subscription order in either case.
    internal static void Queue(LayoutData owner, int index, object handler, int order)
    {
        var pending = owner.Root.Callbacks!;
        var position = pending.Count;
        while (position > 0 && pending[position - 1].Order > order) position--;
        pending.Insert(position, new(owner, index, handler, null, null, null, order));
    }

    internal static void Dispatch(List<LayoutCallback>? pending)
    {
        if (pending is not { Count: > 0 }) return;
        try
        {
            foreach (ref readonly var callback in CollectionsMarshal.AsSpan(pending))
            {
                if (callback.Invoke is null)
                {
                    ButtonBuilder.Invoke(callback.Handler);
                    continue;
                }
                ref readonly var item = ref callback.Owner.Span[callback.Index];
                if (item.Action.Clicked || item.Changed)
                    callback.Invoke(in callback);
            }
        }
        finally
        {
            pending.Clear();
        }
    }
}
