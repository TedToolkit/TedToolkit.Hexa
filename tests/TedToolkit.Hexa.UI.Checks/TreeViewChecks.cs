using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Gallery;

internal static class TreeViewChecks
{
    internal static unsafe void Run()
    {
        var context = ImGui.CreateContext();
        try
        {
            var io = ImGui.GetIO();
            io.IniFilename = null;
            io.BackendFlags |= ImGuiBackendFlags.RendererHasTextures;
            io.ConfigFlags |= ImGuiConfigFlags.NavEnableKeyboard;
            io.ConfigInputTrickleEventQueue = false;
            io.Fonts.AddFontDefault();
            io.DisplaySize = new(600, 320);
            Check(io);
            CheckGallery(io);
        }
        finally { ImGui.DestroyContext(context); }
    }

    private static void Check(ImGuiIOPtr io)
    {
        var tree = new TreeViewState();
        TreeItem[] items = [new(0, "Group A"), new(1, "Bolt", 1), new(2, "Group B"), new(3, "Bolt", 1)];
        tree.SetItems(items);
        Require(tree.VisibleCount == 2 && !tree.Reveal(42), "roots and missing key");
        tree.SetExpanded(0, true);
        tree.SetExpanded(2, true);
        void Invalid(TreeItem[] invalid)
        {
            try { tree.SetItems(invalid); }
            catch (ArgumentException)
            {
                Require(tree.VisibleCount == 4 && tree.Contains(3), "invalid snapshot leaves previous tree intact");
                return;
            }
            throw new InvalidOperationException("Invalid tree accepted");
        }
        Invalid([new(1, "Root"), new(1, "Duplicate", 1)]);
        Invalid([new(1, "Root"), new(2, "Missing parent", 2)]);
        Invalid([new(1, "Two\nlines")]);
        int? selection = null;
        Vector2 origin = default;
        float pitch = 0, scroll = 0;
        bool changed = false;
        HashSet<int>? membership = null;
        int activated = -1;
        void Frame(bool open = true, bool measure = false)
        {
            ImGui.NewFrame();
            try
            {
                using var window = Ui.Window("Browser").FillViewport().Borderless().Draw(ref open);
                using var child = window.Child().Draw();
                if (child.Visible)
                {
                    origin = ImGui.GetCursorScreenPos();
                    pitch = child.LineHeight;
                    scroll = ImGui.GetScrollY();
                }
                var before = GC.GetAllocatedBytesForCurrentThread();
                var builder = child.TreeView("parts", tree);
                changed = membership is null ? builder.Changed(ref selection) : builder.Activated(membership, out activated);
                if (measure) Require(GC.GetAllocatedBytesForCurrentThread() == before, "tree allocation");
            }
            finally { ImGui.EndFrame(); }
        }

        void Click(int row, bool arrow = false)
        {
            io.AddMousePosEvent(origin.X + (arrow ? 5 : 75), origin.Y + pitch * (row + 0.4f));
            Frame();
            io.AddMouseButtonEvent(0, true);
            Frame();
            io.AddMouseButtonEvent(0, false);
            Frame();
        }

        void Key(ImGuiKey key)
        {
            io.AddKeyEvent(key, true);
            Frame();
            io.AddKeyEvent(key, false);
            Frame();
            Frame();
        }

        Frame();
        Frame();
        Click(3);
        Require(changed && selection == 3, "second duplicate label");
        membership = [1, 3];
        Click(3);
        Require(changed && activated == 3 && membership.Count == 2, "toggle an already selected key");
        Click(2, arrow: true);
        Require(!changed && !tree.IsExpanded(2), "multi-select arrow preserves membership");
        Click(2, arrow: true);
        membership = null;
        Click(2, arrow: true);
        Require(!changed && !tree.IsExpanded(2) && selection == 3, "pointer collapse preserves hidden selection");
        Click(2, arrow: true);
        Require(tree.IsExpanded(2) && selection == 3, "pointer expand");
        // Press the selected bolt and release over a different bolt with exactly the same caption.
        io.AddMousePosEvent(origin.X + 75, origin.Y + pitch * 3.4f);
        Frame();
        io.AddMouseButtonEvent(0, true);
        Frame();
        tree.SetItems([items[2], items[3], items[0], items[1]]);
        io.AddMouseButtonEvent(0, false);
        Frame();
        Require(tree.VisibleCount == 4 && selection == 3 && !changed, "reorder by key");
        tree.SetItems(items.AsSpan(2));
        Frame();
        Require(selection == 3 && tree.VisibleCount == 2, "filter retains matching key");
        tree.SetItems(items.AsSpan(0, 2));
        Frame();
        Require(!tree.Contains(3) && selection == 3 && !changed, "filter does not select a replacement");
        tree.SetItems([]);
        Frame();
        Require(tree.SubmittedCount == 0 && selection == 3, "empty filter");
        tree.SetItems(items);
        io.AddMousePosEvent(800, 800);
        tree.Reveal(0);
        Frame();
        Frame();
        Key(ImGuiKey.RightArrow);
        Require(tree.IsExpanded(0), "keyboard expand");
        Key(ImGuiKey.DownArrow);
        Key(ImGuiKey.Enter);
        Require(selection == 1, "Down and Enter select the focused child");
        Key(ImGuiKey.LeftArrow);
        Key(ImGuiKey.LeftArrow);
        Require(!tree.IsExpanded(0) && selection == 1, "Left returns to parent then collapses");
        Key(ImGuiKey.Space);
        Require(selection == 0, "Space selects parent");
        Key(ImGuiKey.RightArrow);
        Key(ImGuiKey.RightArrow);
        Key(ImGuiKey.Enter);
        Require(selection == 1, "Right enters expanded group");

        var large = new TreeItem[10_000];
        large[0] = new(0, "Root");
        large[1] = new(1, "Assembly", 1);
        for (int i = 2; i < large.Length; i++) large[i] = new(i, "Bolt", 2);
        tree.SetItems(large);
        tree.SetExpanded(0, false);
        Require(tree.Reveal(9999) && tree.VisibleCount == large.Length, "reveal expands every ancestor");
        Frame(open: false);
        Require(tree.SubmittedCount == 0 && !changed && selection == 1, "hidden parent skips submission");
        Frame();
        Require(tree.SubmittedCount < 40, "reveal clips intermediate rows");
        Frame();
        Frame();
        Require(scroll > pitch * 9900 && selection == 1, "scroll to last row without selecting it");
        Key(ImGuiKey.Enter);
        Require(selection == 9999, "pending reveal preserves keyboard focus");
        Key(ImGuiKey.UpArrow);
        Key(ImGuiKey.Space);
        Require(selection == 9998, "navigate adjacent repeated labels");
        for (int i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
        {
            Frame(measure: i >= 0);
            Require(tree.SubmittedCount is > 0 and < 40, "clip 10,000 rows");
        }
        Console.WriteLine($"Tree focus, selection, clipping and reveal passed. {tree.SubmittedCount} of 10,000 rows submitted. {AllocationCheck.Samples} warmed frames allocated 0 managed bytes.");
    }

    private static void CheckGallery(ImGuiIOPtr io)
    {
        var sample = new ModelTree(styled: true);
        for (int i = -AllocationCheck.Warmup; i < AllocationCheck.Samples; i++)
        {
            io.DisplaySize = i % 2 == 0 ? new(980, 640) : new(480, 760);
            ImGui.NewFrame();
            try
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                sample.Draw();
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                if (i >= 0 && bytes != 0)
                    throw new InvalidOperationException($"Model browser frame {i} allocated {bytes} managed bytes.");
            }
            finally { ImGui.EndFrame(); }
        }
        Console.WriteLine($"Model browser passed. {AllocationCheck.Samples} alternating wide and narrow frames allocated 0 managed bytes.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
