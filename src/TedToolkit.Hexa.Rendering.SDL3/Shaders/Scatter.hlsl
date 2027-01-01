// One, two or four float4s per edit. The last W lane is the instance offset.
StructuredBuffer<float4> edits : register(t0, space0);
RWStructuredBuffer<float4> instances : register(u0, space1);
cbuffer Batch : register(b0, space2) { uint first; uint count; float mapped; uint stride; };

[numthreads(64, 1, 1)]
void ScatterMain(uint3 id : SV_DispatchThreadID)
{
    if (id.x >= count) return;
    uint source = stride * (first + id.x);
    float4 last = edits[source + stride - 1];
    uint dest = 8 * (uint)last.w;
    if (stride == 1)
    {
        instances[dest].w = last.x;
        instances[dest + 1].w = last.y;
        instances[dest + 2].w = last.z;
        return;
    }
    if (stride == 2)
    {
        instances[dest + 6] = edits[source];
        instances[dest + 7] = float4(last.xyz, mapped);
        return;
    }

    // Affine columns, including inherited shear. The inverse rows
    // transform normals. Match the CPU identity fallback for zero scale.
    float3 x = edits[source].xyz;
    float3 y = edits[source + 1].xyz;
    float3 z = edits[source + 2].xyz;
    instances[dest] = float4(x, last.x);
    instances[dest + 1] = float4(y, last.y);
    instances[dest + 2] = float4(z, last.z);
    float3 nx = cross(y, z);
    float det = dot(x, nx);
    if (det == 0)
    {
        instances[dest + 3] = float4(1, 0, 0, 0);
        instances[dest + 4] = float4(0, 1, 0, 0);
        instances[dest + 5] = float4(0, 0, 1, 0);
        return;
    }
    float inv = 1.0f / det;
    instances[dest + 3] = float4(nx * inv, 0);
    instances[dest + 4] = float4(cross(z, x) * inv, 0);
    instances[dest + 5] = float4(cross(x, y) * inv, 0);
}
