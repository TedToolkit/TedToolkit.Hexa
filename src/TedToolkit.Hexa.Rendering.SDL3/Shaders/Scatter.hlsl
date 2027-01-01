// Two float4s per edit. The last lane carries an exact batch-local offset.
// Only the last two of eight instance attributes change.
StructuredBuffer<float4> edits : register(t0, space0);
RWStructuredBuffer<float4> instances : register(u0, space1);
cbuffer Batch : register(b0, space2) { uint first; uint count; float mapped; uint padding; };

[numthreads(64, 1, 1)]
void ScatterMain(uint3 id : SV_DispatchThreadID)
{
    if (id.x >= count) return;
    uint source = 2 * (first + id.x);
    float4 factors = edits[source + 1];
    uint dest = 8 * (uint)factors.w;
    instances[dest + 6] = edits[source];
    instances[dest + 7] = float4(factors.xyz, mapped);
}
