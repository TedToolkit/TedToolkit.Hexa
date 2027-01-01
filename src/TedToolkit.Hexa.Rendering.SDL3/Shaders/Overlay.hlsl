cbuffer Options : register(b0, space3) { float4 selection, tint, texel; };
Texture2D scene : register(t0, space2);
Texture2D tokens : register(t1, space2);
SamplerState nearestColor : register(s0, space2);
SamplerState nearestToken : register(s1, space2);

float4 VertexMain(uint id : SV_VertexID) : SV_Position
{
    return float4(id == 2 ? 3 : -1, id == 1 ? 3 : -1, 0, 1);
}

float4 FragmentMain(float4 p : SV_Position) : SV_Target0
{
    float2 uv = p.xy * texel.xy;
    float4 base = scene.SampleLevel(nearestColor, uv, 0);
    if (selection.z <= 0) return base;
    float center = tokens.SampleLevel(nearestToken, uv, 0).r;
    if (center < selection.x || center > selection.y) return base;
    for (int y = -1; y <= 1; y++)
    for (int x = -1; x <= 1; x++)
    {
        if (x == 0 && y == 0) continue;
        float2 offset = float2(x, y) * texel.xy * selection.z;
        float neighbor = tokens.SampleLevel(nearestToken, uv + offset, 0).r;
        if (neighbor < selection.x || neighbor > selection.y)
            return lerp(base, float4(tint.rgb, 1), tint.a);
    }
    return base;
}
