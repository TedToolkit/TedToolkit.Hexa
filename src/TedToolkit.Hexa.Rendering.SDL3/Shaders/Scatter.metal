#include <metal_stdlib>
using namespace metal;

struct Batch { uint first; uint count; float mapped; uint padding; };

kernel void ScatterMain(constant Batch& batch [[buffer(0)]],
                        device const float4* edits [[buffer(1)]],
                        device float4* instances [[buffer(2)]],
                        uint id [[thread_position_in_grid]])
{
    if (id >= batch.count) return;
    uint source = 2 * (batch.first + id);
    float4 factors = edits[source + 1];
    uint dest = 8 * uint(factors.w);
    instances[dest + 6] = edits[source];
    instances[dest + 7] = float4(factors.xyz, batch.mapped);
}
