// Warm the code on a throwaway scene. The measured run starts with fresh
// scene and panel storage and keeps the original eight setup frames.
internal struct PoseAllocationCheck(string workload, bool warmup)
{
    internal const int SetupFrames = 8;
    internal int Frames => warmup ? 128 : 1024;
    private long _warmupBytes;

    internal void Verify(int frame, long edits, long draw)
    {
        if (frame < 0 || (edits == 0 && draw == 0)) return;
        if (warmup)
        {
            _warmupBytes += edits + draw;
            return;
        }

        throw new InvalidOperationException(
            $"{workload} frame {frame} allocated {edits} B in edits and {draw} B in submission.");
    }

    internal void Report() => Console.WriteLine(warmup
        ? $"{workload} warmup after setup: {_warmupBytes} B over {Frames} frames."
        : $"{workload} fresh scene: 0 B in each of {Frames} frames.");
}
