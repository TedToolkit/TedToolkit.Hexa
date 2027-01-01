using System.Numerics;
using System.Text;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

/// <summary>Editor state captured immediately after native submission.</summary>
public readonly record struct TextResponse(string Value, bool Changed, bool Submitted, bool Active);

/// <summary>Single-line or multiline UTF-8 editor with a bounded temporary buffer.</summary>
public readonly record struct TextInputBuilder
{
    // Leave room for a single UTF-8 byte and its terminator. Bound stack use per submission.
    private const int MinimumBufferBytes = 2;
    private const int DefaultBufferBytes = 4096;
    private const int MaxStackBufferBytes = 16384;

    private readonly string _label;
    private readonly int _rows;
    private string? Hint { get; init; }
    private bool IsDisabled { get; init; }
    private bool Locked { get; init; }
    private int Capacity { get; init; }

    internal TextInputBuilder(string label, int rows = 1)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        if (rows <= 0) throw new ArgumentOutOfRangeException(nameof(rows));
        _label = label;
        _rows = rows;
        Capacity = DefaultBufferBytes;
    }

    /// <summary>Sets a hint shown while a single-line editor is empty.</summary>
    public TextInputBuilder Placeholder(string text)
    {
        if (_rows > 1)
            throw new InvalidOperationException("Native hints require a single-line input.");
        return this with { Hint = text };
    }

    /// <summary>Sets the UTF-8 editing capacity in bytes, including the terminator (2 to 16384).</summary>
    public TextInputBuilder BufferSize(int bytes)
    {
        if (bytes is < MinimumBufferBytes or > MaxStackBufferBytes)
            throw new ArgumentOutOfRangeException(nameof(bytes));
        return this with { Capacity = bytes };
    }

    /// <summary>Disables interaction.</summary>
    public TextInputBuilder Disabled(bool disabled = true) => this with { IsDisabled = disabled };

    /// <summary>Allows selection and copying without editing.</summary>
    public TextInputBuilder ReadOnly(bool readOnly = true) => this with { Locked = readOnly };

    /// <summary>Notify the handler if the submitted value changes.</summary>
    public Change OnChange(Action<string> action) => new(this, action);

    /// <summary>An editor with a synchronous value handler.</summary>
    public readonly ref struct Change
    {
        private readonly TextInputBuilder _editor;
        private readonly Action<string> _action;

        internal Change(scoped in TextInputBuilder editor, Action<string> action)
        {
            _editor = editor;
            _action = action ?? throw new ArgumentNullException(nameof(action));
        }

        /// <summary>Submit once and return to the current UI.</summary>
        public Ui Draw(string value)
        {
            if (_editor.Changed(ref value)) _action(value);
            return Ui.Current;
        }
    }

    /// <summary>Submits the input and writes back the result.</summary>
    public Ui Draw(scoped ref string value)
    {
        Response(ref value);
        return Ui.Current;
    }

    /// <summary>Writes back the input and reports an actual edit.</summary>
    public bool Changed(ref string value) => Response(ref value).Changed;

    /// <summary>Returns a property edit without using a setter delegate.</summary>
    public bool Changed(string value, out string next)
    {
        var result = Response(value);
        next = result.Value;
        return result.Changed;
    }

    /// <summary>Submits once and writes back the result.</summary>
    public TextResponse Response(ref string value)
    {
        var result = Response(value);
        value = result.Value;
        return result;
    }

    /// <summary>Captures the native result. Enter submits only single-line editable inputs.</summary>
    public TextResponse Response(string value) => Submit(value, 0);

    internal void Validate(string value, bool inRow)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (inRow && (_rows != 1 || !_label.StartsWith("##", StringComparison.Ordinal)))
            throw new ArgumentException("Row editors require a single line and a hidden ## ID.");

        if (value.Contains('\0') || Encoding.UTF8.GetByteCount(value) >= Capacity)
            throw new ArgumentException("Text must fit the UTF-8 buffer and contain no NUL.", nameof(value));
    }

    internal unsafe TextResponse Submit(string value, float width)
    {
        if (WindowScope.Hidden) return new(value, false, false, false);
        Validate(value, false);
        Span<byte> bytes = stackalloc byte[Capacity];
        var length = Encoding.UTF8.GetBytes(value, bytes);
        bytes[length] = 0;
        var flags = Locked ? ImGuiInputTextFlags.ReadOnly : ImGuiInputTextFlags.None;
        using var disabled = ImGuiRaii.Disabled(enable: IsDisabled);
        var submitted = false;
        fixed (byte* buffer = bytes)
        {
            if (_rows > 1)
            {
                var height = ImGui.GetTextLineHeight() * _rows + 2 * ImGui.GetStyle().FramePadding.Y;
                ImGui.InputTextMultiline(_label, buffer, (nuint)Capacity, new Vector2(-1, height), flags);
            }
            else
            {
                if (width > 0)
                    ImGui.SetNextItemWidth(width);
                flags |= ImGuiInputTextFlags.EnterReturnsTrue;
                submitted = ImGui.InputTextWithHint(_label, Hint ?? "", buffer, (nuint)Capacity, flags);
            }
        }

        var changed = ImGui.IsItemEdited() && !Locked && !IsDisabled;
        if (changed)
        {
            var next = Encoding.UTF8.GetString(bytes[..bytes.IndexOf((byte)0)]);
            changed = !string.Equals(next, value, StringComparison.Ordinal);
            if (changed)
                value = next;
        }

        return new TextResponse(value, changed, submitted && !Locked && !IsDisabled, ImGui.IsItemActive());
    }
}
