#include <metal_stdlib>
using namespace metal;
#define lerp mix
#include "Lighting.hlsli"

struct Instance { float4x4 clip; float4x4 normal; float4x4 world; float4 eye, tint, factors; };
struct VertexIn { float3 position [[attribute(0)]]; float3 normal [[attribute(1)]]; };
struct Surface { float4 position [[position]]; float3 normal; float4 color; float3 toEye; float3 world; float4 factors; };

vertex Surface VertexMain(VertexIn v [[stage_in]], constant Instance& u [[buffer(0)]])
{
    float3 world = (u.world * float4(v.position, 1)).xyz;
    return { u.clip * float4(v.position, 1), (u.normal * float4(v.normal, 0)).xyz, u.tint,
        u.eye.xyz - world * u.eye.w, world, u.factors };
}

fragment float4 FragmentMain(Surface input [[stage_in]], constant LightBlock& lights [[buffer(0)]])
{
    return float4(shade(input.normal, input.toEye, input.color, input.world, input.factors, lights), 1);
}
