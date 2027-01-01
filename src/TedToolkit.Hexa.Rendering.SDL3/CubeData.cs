using System.Buffers.Binary;

namespace TedToolkit.Hexa.Rendering.SDL3;

// Deliberately limited to uncompressed, non-array RGBA16F cubemaps in native face order.
internal sealed class CubeData
{
    internal readonly byte[] Bytes;
    internal readonly int Size;
    internal readonly int[] Offsets;

    internal CubeData(string stem)
    {
        Bytes = File.ReadAllBytes(File.Exists(stem + ".ktx2") ? stem + ".ktx2" : stem + ".ktx");
        ReadOnlySpan<byte> v1 = [0xab, 75, 84, 88, 32, 49, 49, 0xbb, 13, 10, 26, 10];
        ReadOnlySpan<byte> v2 = [0xab, 75, 84, 88, 32, 50, 48, 0xbb, 13, 10, 26, 10];
        bool modern = Bytes.AsSpan().StartsWith(v2);
        Require(modern || Bytes.AsSpan().StartsWith(v1));
        Require(Bytes.Length >= (modern ? 80 : 64));
        if (modern)
            Require(U32(12) == 97 && U32(16) == 2 && U32(44) == 0); // VK_FORMAT_R16G16B16A16_SFLOAT
        else
            Require(U32(12) == 0x04030201 && U32(16) == 0x140b && U32(20) == 2 &&
                    U32(24) == 0x1908 && U32(28) == 0x881a); // GL_HALF_FLOAT, GL_RGBA, GL_RGBA16F
        int header = modern ? 20 : 36;
        Size = (int)U32(header);
        Require(Size > 0 && Size <= 16384 && U32(header + 4) == Size && U32(header + 8) == 0 &&
            U32(header + 12) == 0 && U32(header + 16) == 6);
        int levels = (int)U32(header + 20);
        Require(levels > 0 && levels <= 1 + System.Numerics.BitOperations.Log2((uint)Size));
        Offsets = new int[levels];
        long cursor = modern ? 80 + levels * 24 : 64L + U32(60);
        Require(cursor <= Bytes.Length);
        for (int i = 0; i < levels; ++i)
        {
            long side = Size >> i;
            long face = side * side * 8;
            if (modern)
            {
                int entry = 80 + i * 24;
                long offset = BinaryPrimitives.ReadInt64LittleEndian(Bytes.AsSpan(entry));
                Require(offset >= cursor && offset <= Bytes.Length - 6 * face &&
                    BinaryPrimitives.ReadInt64LittleEndian(Bytes.AsSpan(entry + 8)) == 6 * face &&
                    BinaryPrimitives.ReadInt64LittleEndian(Bytes.AsSpan(entry + 16)) == 6 * face);
                Offsets[i] = (int)offset;
            }
            else
            {
                Require(cursor + 4 + 6 * face <= Bytes.Length && U32((int)cursor) == face);
                Offsets[i] = (int)(cursor + 4);
                cursor += 4 + 6 * face;
            }
        }
    }

    private uint U32(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(Bytes.AsSpan(offset));
    private static void Require(bool valid)
    {
        if (!valid) throw new InvalidDataException("Expected a complete uncompressed RGBA16F KTX cubemap.");
    }
}
