using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.UI;

internal static class WindowBuilderChecks
{
    private static readonly Vector2 Initial = new(640, 420);
    private static readonly Vector2 Resized = new(540, 360);
    private const int ChildHeight = 96;

    internal static unsafe void Run()
    {
        // Factories and every configuration step work even without a current frame.
        var template = Ui.Window("Builder lifetime").Size(Initial.X, Initial.Y);
        var full = template.FillViewport().Borderless();
        var pane = Ui.Current.Child().Key(0).Height(ChildHeight).Border();
        var context = ImGui.CreateContext();
        try
        {
            var io = ImGui.GetIO();
            io.IniFilename = null;
            io.DisplaySize = new(1024, 768);
            io.BackendFlags |= ImGuiBackendFlags.RendererHasTextures;
            io.Fonts.AddFontDefault();
            var open = true;
            ImGui.NewFrame();
            try
            {
                ImGui.SetNextWindowPos(Vector2.Zero);
                using var window = Draw(in template, ref open);
                Require(window.Visible && ImGui.GetWindowSize() == Initial, "first draw applies size immediately");
                var parent = ImGui.GetID("probe");
                var copy = pane.Height(ChildHeight * 2).Key(1);
                Require(ImGui.GetID("probe") == parent, "child configuration leaves parent current");
                using (var first = pane.Draw())
                {
                    Require(ImGui.GetID("probe") != parent && ImGui.GetWindowSize().Y == ChildHeight,
                        "zero key and original child size");
                    ImGui.TextUnformatted("Native text before any wrapper call");
                }
                using (var second = copy.Draw())
                    Require(ImGui.GetWindowSize().Y == ChildHeight * 2, "child configuration copies are independent");
                Require(ImGui.GetID("probe") == parent, "empty child restores the native parent");
            }
            finally { ImGui.EndFrame(); }

            // A disabled draw cannot leave a pending viewport size or flags for the next window.
            ImGui.NewFrame();
            try
            {
                open = false;
                using (var closed = full.Draw(ref open))
                using (var hidden = pane.Draw())
                    Require(!closed.Visible && !hidden.Visible, "closed subtree");
                using var restored = template.Draw();
                Require(ImGui.GetWindowSize() == Initial, "closed draw leaves no native configuration");
                ImGui.SetWindowSize(Resized, ImGuiCond.Always);
            }
            finally { ImGui.EndFrame(); }

            open = true;
            var close = CloseFrame(in template, ref open);
            io.AddMousePosEvent(close.X, close.Y);
            CloseFrame(in template, ref open);
            io.AddMouseButtonEvent(0, true);
            CloseFrame(in template, ref open);
            io.AddMouseButtonEvent(0, false);
            CloseFrame(in template, ref open);
            Require(!open, "native close writes through to the caller");
            io.AddMousePosEvent(io.DisplaySize.X, io.DisplaySize.Y);

            CheckParentScopes();
            for (var i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                ImGui.NewFrame();
                try
                {
                    open = (i & 1) == 0;
                    using var window = full.Draw(ref open);
                    Require(window.Visible == open, "builder uses the flag from this draw");
                    if (open) Require(ImGui.GetWindowSize() == io.DisplaySize, "viewport sizing");
                    using var child = pane.Draw();
                    Require(child.Visible == open, "child inherits visibility on reuse");
                }
                finally { ImGui.EndFrame(); }
                Require(i < 0 || GC.GetAllocatedBytesForCurrentThread() == before, "reused builder allocation");
            }
            Console.WriteLine($"Native size, close flag and reused builders passed. {AllocationCheck.Samples} frames allocated 0 managed bytes.");
        }
        finally
        {
            LayoutStorage.Release();
            ImGui.DestroyContext(context);
        }
    }

    private static void CheckParentScopes()
    {
        static uint Child(int parent)
        {
            using var key = Ui.Current.Key(parent);
            using var child = Ui.Current.Child().Height(ChildHeight).Draw();
            return ImGui.GetID("child probe");
        }

        static (uint First, uint Second, uint Other) Frame(bool reverse)
        {
            ImGui.NewFrame();
            try
            {
                using var window = Ui.Window("Automatic IDs").FillViewport().Borderless().Draw();
                var other = reverse ? Child(2) : 0;
                var first = Child(1);
                if (!reverse) other = Child(2);
                var second = Child(1);
                Require(first != second && first != other && second != other, "independent child ordinals");
                return (first, second, other);
            }
            finally { ImGui.EndFrame(); }
        }

        var expected = Frame(false);
        Require(Frame(true) == expected && Frame(false) == expected, "parent order cannot renumber children");
    }

    // This signature also verifies at compile time that the returned scope borrows neither argument.
    private static WindowScope Draw(scoped in WindowBuilder builder, scoped ref bool open) => builder.Draw(ref open);

    private static Vector2 CloseFrame(scoped in WindowBuilder builder, scoped ref bool open)
    {
        ImGui.NewFrame();
        try
        {
            using var window = builder.Draw(ref open);
            Require(ImGui.GetWindowSize() == Resized, "initial sizing respects a subsequent resize");
            var halfTitle = ImGui.GetFrameHeight() / 2;
            return ImGui.GetWindowPos() + new Vector2(Resized.X - halfTitle, halfTitle);
        }
        finally { ImGui.EndFrame(); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
