using System.Diagnostics;
using System.Numerics;
using TedToolkit.Hexa.Rendering;

internal static partial class AssemblyCost
{
    private enum BatchEdit { Recolor, Animate, SplitMerge, OrderOnly, ValuesOnly, Scattered, Reshuffled }
    private const int GridSide = 64, Visible = GridSide * GridSide, Finishes = 256;
    private const int BatchSamples = 31;

    internal static void MaterialBatches(bool compare, bool profile, bool spread, bool allVisible)
    {
        object owner = new();
        using var mesh = new Triangle(owner);
        foreach (int count in new[] { 128, 1024, Visible })
        {
            if ((profile || spread) && count != Visible) continue;
            var cases = new List<MaterialBatch>();
            try
            {
                foreach (var edit in Enum.GetValues<BatchEdit>())
                {
                    if (!spread && edit == BatchEdit.Reshuffled) continue;
                    if ((profile || spread) && edit is BatchEdit.Recolor or BatchEdit.SplitMerge) continue;
                    if (count != Visible && edit is BatchEdit.OrderOnly or BatchEdit.ValuesOnly) continue;
                    cases.Add(new MaterialBatch(owner, mesh, edit, spread, allVisible));
                }
                // Independent scenes keep the same starting palette and avoid
                // measuring a transition from one workload to the next.
                var warm = Stopwatch.StartNew();
                int round = 0;
                do
                {
                    bool warming = warm.ElapsedMilliseconds < 300 * cases.Count;
                    for (int i = 0; i < cases.Count; i++)
                    {
                        int index = (round & 1) == 0 ? i : cases.Count - 1 - i;
                        cases[index].Measure(count, warming ? -1 : round, compare, profile);
                    }
                    if (!warming) ++round;
                } while (round < BatchSamples);

                double ordered = 0;
                foreach (var item in cases)
                    item.Report(count, profile, ref ordered);
            }
            finally
            {
                foreach (var item in cases) item.Dispose();
            }
        }
    }

    private sealed class MaterialBatch : IDisposable
    {
        private readonly BatchEdit _edit;
        private readonly bool _allVisible;
        private readonly Scene _scene = new(Parts);
        private readonly Recorder _panel;
        private readonly Matrix4x4 _camera;
        private readonly SceneNode[] _targets = new SceneNode[Visible];
        private readonly (SceneNode Node, int Phase)[][]? _orders;
        private readonly int[] _phases = Enumerable.Range(0, AnimationSteps).ToArray();
        private readonly Material _left = Paint(0, Finishes), _right = Paint(1, Finishes);
        private readonly double[] _times = new double[BatchSamples], _writes = new double[BatchSamples];
        private readonly long _initial, _world;

        internal MaterialBatch(object owner, Mesh mesh, BatchEdit edit, bool spread, bool allVisible)
        {
            _edit = edit;
            _allVisible = allVisible;
            _initial = _scene.StorageBytes;
            var slots = Enumerable.Range(0, spread ? Parts : Visible).ToArray();
            if (spread)
            {
                new Random(1234).Shuffle(slots);
                Array.Sort(slots, 0, Visible);
            }
            int rank = 0;
            for (int i = 0; i < Parts; ++i)
            {
                var node = _scene.Add(mesh).Material(Paint(i % Finishes, Finishes));
                if (rank < Visible && i == slots[rank])
                {
                    _targets[rank] = node.Position(rank % GridSide, rank / GridSide, 0);
                    ++rank;
                }
                else node.Position(GridSide + i % Columns, i / Columns, 0);
            }
            const float center = (GridSide - 1) / 2f;
            _camera = Matrix4x4.CreateTranslation(-center, -center, 0.5f) *
                Matrix4x4.CreateScale(2f / GridSide, 2f / GridSide, 1);
            _panel = new Recorder(owner);
            Draw(_panel, _scene, _camera, culling: !_allVisible);
            _world = _scene.WorldUpdates;
            // Draw both permutations even when using only one of them.
            var random = new Random(42);
            var shuffled = (SceneNode[])_targets.Clone();
            random.Shuffle(shuffled);
            if (edit is BatchEdit.OrderOnly or BatchEdit.Scattered) _targets = shuffled;
            random.Shuffle(_phases);
            if (edit == BatchEdit.Reshuffled)
            {
                // Same finish per part as Animate. Only the traversal order changes.
                _orders = new (SceneNode, int)[AnimationSteps / Visible][];
                for (int frame = 0; frame < _orders.Length; ++frame)
                {
                    var order = _orders[frame] = new (SceneNode, int)[Visible];
                    for (int i = 0; i < Visible; ++i) order[i] = (_targets[i], i);
                    random.Shuffle(_orders[frame]);
                }
            }
        }

        internal void Measure(int count, int sample, bool compare, bool profile)
        {
            int frames = AnimationSteps / count;
            bool randomPhase = _edit is BatchEdit.ValuesOnly or BatchEdit.Scattered;
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            long storage = _scene.StorageBytes;
            long writeTicks = 0;
            long start = Stopwatch.GetTimestamp();
            for (int frame = 0; frame < frames; ++frame)
            {
                long writeStart = profile ? Stopwatch.GetTimestamp() : 0;
                var common = (frame & 1) == 0 ? _left : _right;
                bool split = _edit is BatchEdit.Animate or BatchEdit.OrderOnly ||
                    (_edit == BatchEdit.SplitMerge && (frame & 1) != 0);
                if (_orders is not null)
                {
                    foreach (ref var item in _orders[frame].AsSpan())
                        item.Node.Material = Animated(frame, item.Phase);
                }
                else if (randomPhase)
                {
                    for (int i = 0; i < count; ++i) _targets[i].Material = Animated(frame, _phases[i]);
                }
                else if (split)
                {
                    for (int i = 0; i < count; ++i) _targets[i].Material = Animated(frame, i);
                }
                else
                {
                    for (int i = 0; i < count; ++i) _targets[i].Material = common;
                }
                if (profile) writeTicks += Stopwatch.GetTimestamp() - writeStart;
                Draw(_panel, _scene, _camera, culling: !_allVisible);
                var expected = randomPhase ? Animated(frame, _phases[count - 1]) :
                    split || _orders is not null ? Animated(frame, count - 1) : common;
                if (sample >= 0 && (_panel.CommandsVisited != count || (!compare && _panel.BoundsVisited != 0) ||
                    _panel.VisibleParts != (_allVisible ? Parts : Visible) || _targets[count - 1].Material != expected))
                    throw new InvalidOperationException($"Incorrect {_edit} replay.");
            }
            long ticks = Stopwatch.GetTimestamp() - start;
            if (sample < 0) return;
            if (GC.GetAllocatedBytesForCurrentThread() != bytes || _scene.StorageBytes != storage ||
                _scene.WorldUpdates != _world || _panel.Snapshots != 1)
                throw new InvalidOperationException($"{_edit} allocated, grew storage or invalidated the scene.");
            // 256 background finishes + 4,096 animations fit the next power of two.
            long maxStorage = 2 * Visible * IndexedBudget;
            if (!compare && storage - _initial > maxStorage)
                throw new InvalidOperationException("Batch exceeded the shared palette budget.");
            _times[sample] = ticks * 1e6 / Stopwatch.Frequency / frames;
            _writes[sample] = writeTicks * 1e6 / Stopwatch.Frequency / frames;
        }

        internal void Report(int count, bool profile, ref double ordered)
        {
            if (profile)
            {
                Array.Sort(_writes);
                Console.WriteLine($"Write{_edit}, {_writes[BatchSamples / 2]:F3} us");
            }
            Array.Sort(_times);
            double median = _times[BatchSamples / 2];
            Console.WriteLine($"{_edit} {count}, {median:F3} us, {_panel.CommandsVisited} commands, 0 B GC");
            if (_edit == BatchEdit.Animate) ordered = median;
            if (_edit is BatchEdit.OrderOnly or BatchEdit.ValuesOnly or BatchEdit.Scattered or BatchEdit.Reshuffled)
                Console.WriteLine($"  Delta from ordered animation: {(median / ordered - 1) * 100:+0.0;-0.0;0.0}%");
        }

        private static Material Animated(int frame, int index) =>
            Material.Metal(Vector3.One, ((frame * Visible + index) & (AnimationSteps - 1)) / (float)AnimationSteps);

        public void Dispose() => _panel.Dispose();
    }
}
