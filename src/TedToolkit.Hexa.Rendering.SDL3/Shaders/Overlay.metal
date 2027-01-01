#include <metal_stdlib>
using namespace metal;
struct Options { float4 selection, tint, texel; };
vertex float4 VertexMain(uint id [[vertex_id]])
{
    return float4(id == 2 ? 3 : -1, id == 1 ? 3 : -1, 0, 1);
}

fragment float4 FragmentMain(float4 p [[position]], constant Options& o [[buffer(0)]],
    texture2d<float> scene [[texture(0)]], texture2d<float> tokens [[texture(1)]],
    sampler nearestColor [[sampler(0)]], sampler nearestToken [[sampler(1)]])
{
    float4 selection = o.selection, tint = o.tint, texel = o.texel;
    float2 uv = p.xy * texel.xy;
    float4 base = scene.sample(nearestColor, uv, level(0));
    if (selection.z <= 0) return base;
    float center = tokens.sample(nearestToken, uv, level(0)).r;
    if (center < selection.x || center > selection.y) return base;
    for (int y = -1; y <= 1; y++)
    for (int x = -1; x <= 1; x++)
    {
        if (x == 0 && y == 0) continue;
        float2 offset = float2(x, y) * texel.xy * selection.z;
        float neighbor = tokens.sample(nearestToken, uv + offset, level(0)).r;
        if (neighbor < selection.x || neighbor > selection.y)
            return mix(base, float4(tint.rgb, 1), tint.a);
    }
    return base;
}
