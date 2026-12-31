#include <metal_stdlib>
using namespace metal;

struct Instance { float4x4 clip; float4x4 normal; float4 tint; };
struct VertexIn { float3 position [[attribute(0)]]; float3 normal [[attribute(1)]]; };
struct Surface { float4 position [[position]]; float3 normal; float4 color; };

vertex Surface VertexMain(VertexIn v [[stage_in]], constant Instance& u [[buffer(0)]])
{
    return { u.clip * float4(v.position, 1), (u.normal * float4(v.normal, 0)).xyz, u.tint };
}

fragment float4 FragmentMain(Surface input [[stage_in]])
{
    float3 n = normalize(input.normal);
    float3 key = normalize(float3(-0.45, 0.85, 0.65));
    float brightness = 0.35 + 0.6 * saturate(dot(n, key)) + 0.1 * n.y;
    return float4(input.color.rgb * brightness, 1);
}
