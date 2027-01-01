// Shared by HLSL and Metal. Lighting and reflection calculations use linear RGB.
float3 fresnel(float3 f0, float cosine)
{
    float grazing = 1.0f - cosine;
    float square = grazing * grazing;
    return f0 + (1.0f - f0) * (square * square * grazing);
}

// A procedural studio with a horizon and two broad light boxes. Roughness
// spreads each reflection and reduces its peak. This is an approximation.
float3 studio(float3 ray, float roughness)
{
    float blur = roughness * roughness;
    float horizon = smoothstep(-0.09f - blur, 0.05f + blur, ray.y);
    float ceiling = smoothstep(0.32f - blur, 0.40f + blur, ray.y);
    float3 base = lerp(float3(0.065f, 0.08f, 0.11f), float3(0.58f, 0.65f, 0.78f), horizon);
    base = lerp(base, float3(0.16f, 0.19f, 0.23f), ceiling);
    float width = 0.06f + blur;
    float main = 1.0f - smoothstep(0.10f, 0.10f + width, abs(ray.x + 0.46f));
    float strip = 1.0f - smoothstep(0.025f, 0.025f + width, abs(ray.z - 0.52f));
    float panels = (2.8f * main + 1.6f * strip) / (1.0f + 9.0f * blur);
    return base + panels * smoothstep(-0.4f, 0.0f, ray.y);
}

float displayChannel(float value)
{
    return value <= 0.0031308f ? 12.92f * value : 1.055f * pow(value, 1.0f / 2.4f) - 0.055f;
}

struct Emitter { float4 source; float4 radiance; };
struct LightBlock { float4 settings; Emitter items[64]; };
#ifdef __METAL_VERSION__
#define LIGHT_BLOCK constant LightBlock&
#else
#define LIGHT_BLOCK LightBlock
cbuffer Lighting : register(b0, space3) { LightBlock lights; };
#endif

// Derive a tangent frame from the UV gradients. Preserve mirrored seams.
float3 mappedNormal(float3 n, float3 detail, float3 dx, float3 dy, float2 du, float2 dv)
{
    float determinant = du.x * dv.y - du.y * dv.x;
    float3 t = dx * dv.y - dy * du.y;
    t -= n * dot(n, t);
    if (abs(determinant) < 1e-12f || dot(t, t) < 1e-20f) return n;
    t = normalize(t) * sign(determinant);
    float3 b = cross(n, t);
    b *= sign(dot(b, dy * du.x - dx * dv.x) * determinant);
    return normalize(t * detail.x + b * detail.y + n * detail.z);
}

float3 shade(float3 normal, float3 toEye, float4 tint, float3 world, float4 factors, LIGHT_BLOCK rig,
    float3 irradiance, float3 prefiltered, float2 lut, float occlusion)
{
    float3 n = normalize(normal);
    if (tint.w == 0.0f)
        return tint.rgb * (0.35f + 0.6f * saturate(dot(n, normalize(float3(-0.45f, 0.85f, 0.65f)))) + 0.1f * n.y);

    const float pi = 3.14159265f;
    const float epsilon = 0.00001f;
    const float minRoughness = 0.09f;
    float metal = factors.x;
    float rough = max(minRoughness, factors.y);
    float3 v = normalize(toEye);
    float nv = max(epsilon, saturate(dot(n, v)));
    float alpha = rough * rough;
    float3 f0 = lerp(float3(0.04f, 0.04f, 0.04f), tint.rgb, metal);
    float3 diffuse = (1.0f - metal) * tint.rgb;
    float3 direct = float3(0, 0, 0);
    for (int i = 0; i < int(rig.settings.x); ++i)
    {
        Emitter light = rig.items[i];
        float3 l = light.source.xyz;
        float3 power = light.radiance.xyz;
        if (light.source.w > 0.0f)
        {
            l -= world;
            float distance2 = max(dot(l, l), epsilon);
            float ratio = distance2 * light.radiance.w;
            float falloff = saturate(1.0f - ratio * ratio);
            power *= falloff * falloff / distance2;
            l *= rsqrt(distance2);
        }
        float3 halfSum = v + l;
        float3 h = halfSum * rsqrt(max(epsilon, dot(halfSum, halfSum)));
        float nl = saturate(dot(n, l));
        float nh = saturate(dot(n, h));
        float a2 = alpha * alpha;
        float denom = (nh * a2 - nh) * nh + 1.0f;
        float distribution = a2 / (pi * denom * denom);
        float ggxV = nl * sqrt(nv * nv * (1.0f - a2) + a2);
        float ggxL = nv * sqrt(nl * nl * (1.0f - a2) + a2);
        float visibility = 0.5f / max(epsilon, ggxV + ggxL);
        float3 f = fresnel(f0, saturate(dot(v, h)));
        direct += ((1.0f - f) * diffuse / pi + distribution * visibility * f) * nl * power;
    }
    float3 envF = lerp(fresnel(f0, nv), f0, rough);
    float3 reflected = studio(reflect(-v, n), rough) * envF * (1.0f - 0.5f * alpha);
    float3 fill = (1.0f - envF) * diffuse * (0.36f + 0.24f * n.y);
    if (rig.settings.w > 0)
    {
        reflected = prefiltered * (f0 * lut.x + lut.y);
        fill = (1.0f - envF) * diffuse * irradiance;
    }
    float3 rgb = (direct + occlusion * rig.settings.y * (fill + reflected)) * rig.settings.z;
    // Compress bright highlights with one scalar to preserve their hue.
    float peak = max(max(rgb.x, rgb.y), rgb.z);
    const float knee = 0.72f;
    if (peak > knee)
        rgb *= (1.0f - (1.0f - knee) * (1.0f - knee) / (1.0f + peak - 2.0f * knee)) / peak;
    return float3(displayChannel(rgb.x), displayChannel(rgb.y), displayChannel(rgb.z));
}
